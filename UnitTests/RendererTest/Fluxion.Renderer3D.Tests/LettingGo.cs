// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>Meshes let go leave the GPU: one mesh after another shown in place of the last, still and bent, takes no
/// more room than the first few did, and is drawn as one that never took another's place; and one let go while it is
/// still shown is drawn no more.</summary>
static class LettingGo
{
    private const int Warming = 4, Swaps = 40;
    private const long Budget = 16 << 20;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var bent in (bool[])[false, true])
        {
            var what = $"{path}: {(bent ? "bent" : "still")} meshes swapped";
            byte[] expected, empty, afterwards;
            using (var fresh = new Stage(graphics, files, path))
            {
                empty = fresh.Draw();
                Show(fresh, fresh.Place(default, Vector3.Zero), Swaps, bent);
                expected = fresh.Draw(2);
            }
            using var stage = new Stage(graphics, files, path);
            stage.Renderer.GeometryBudget = Budget;
            var beside = stage.Place(stage.Mesh("beside", Mesh3D.Box(Vector3.One, stage.Colour("blue", new(0, 0, 1, 1)))), new Vector3(0, 0, 20));
            var shown = stage.Place(default, Vector3.Zero);
            var held = default(Handle<Mesh3D>);
            var (before, after) = (0L, 0L);
            for (var swap = 0; swap <= Swaps; swap++)
            {
                var last = held;
                held = Show(stage, shown, swap, bent);
                if (!last.IsNone) stage.Resources.Release(last);
                stage.Draw();
                if (swap <= Warming) before = Math.Max(before, RoomOf(stage));
                after = Math.Max(after, RoomOf(stage));
            }
            check(before > 0 && Limit.AtMost(after, before * 1.5), $"{what} {Swaps} times take no more room: {before} items at first, {after} at most");
            check(stage.Renderer.Pool.Entries.Count(entry => entry is not null) == 2, $"{what}: only those shown are kept");
            check(Limit.AtMost(Pictures.Differing(stage.Draw(2), expected), 0), $"{what}: the last is drawn as if it were the first");
            stage.Resources.Release(held);
            afterwards = stage.Draw(2);
            check(Limit.AtMost(Pictures.Differing(afterwards, empty), 0), $"{what}: one let go while shown is drawn no more");
            check(beside.IsAlive && stage.Renderer.Pool.Entries.Count(entry => entry is not null) == 1, $"{what}: the one beside it stays");
        }
    }

    /// <summary>The meshes' distance fields, which the light from everywhere is traced through, leave with them: many
    /// boxes one after another in a lit room take no more of the fields' atlas than the first.</summary>
    public static void Fields(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.World.Spawn(new GlobalIllumination3D());
        var white = Lighting.Matte(stage, "white", Vector4.One);
        stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(6, 0.2f, 6), white)), new Vector3(0, -1, 0));
        var shown = stage.Place(default, Vector3.Zero);
        var held = default(Handle<Mesh3D>);
        var fields = stage.Renderer.Gi!.Fields;
        var before = 0L;
        for (var swap = 0; swap <= Swaps; swap++)
        {
            var last = held;
            shown.Get<MeshInstance3D>().Value.Mesh = held = stage.Mesh($"box {swap}", Mesh3D.Box(new Vector3(1, 1 + swap % 4 * 0.1f, 1), white));
            if (!last.IsNone) stage.Resources.Release(last);
            GlobalIllumination.AwaitFields(stage);
            if (swap == Warming) before = fields.PackedVoxels;
        }
        check(before > 0 && Limit.AtMost(fields.PackedVoxels, before * 1.5), $"{path}: boxes swapped {Swaps} times in a lit room take {fields.PackedVoxels} voxels of the atlas, {before} at first");
        check(fields.MadeCount == 2 && fields.TakenCount == 2, $"{path}: and only the two shown are in the field ({fields.MadeCount} made, {fields.TakenCount} taken)");
    }

    private static long RoomOf(Stage stage)
    {
        var pool = stage.Renderer.Pool;
        return (long)pool.Vertices.Count + pool.Meshlets.Count + pool.MeshletData.Count + pool.Meshes.Count + pool.Levels.Count + pool.SkinVertices.Count
             + pool.MeshletSkins.Count + pool.MeshletBones.Count + stage.Renderer.Scene.Bones.Count + stage.Renderer.Scene.Bounds.Count;
    }

    /// <summary>A ball, each time of other sizes and triangles, shown by <paramref name="entity"/>; bent, its upper half
    /// hangs from a second joint moved aside.</summary>
    private static Handle<Mesh3D> Show(Stage stage, Entity entity, int number, bool bent)
    {
        var mesh = Mesh3D.Sphere(1 + number % 3 * 0.25f, 24 + number % 5 * 8, 12 + number % 7 * 4, stage.Colour($"red {number}", new(1, 0, 0, 1)));
        if (bent)
        {
            var joints = new ushort[mesh.VertexCount * 4];
            for (var vertex = 0; vertex < mesh.VertexCount; vertex++) joints[vertex * 4] = (ushort)(mesh.Positions[vertex].Y > 0 ? 1 : 0);
            var weights = new Vector4[mesh.VertexCount];
            Array.Fill(weights, Vector4.UnitX);
            mesh = new Mesh3D(mesh.Positions, mesh.Normals, mesh.Uvs, mesh.Indices, mesh.Surfaces) { Joints = joints, Weights = weights };
            var bones = stage.Deformations.Bones(entity.Id, 2);
            (bones[0], bones[1]) = (Matrix4x4.Identity, Matrix4x4.CreateTranslation(0.5f, 0, 0));
        }
        var handle = stage.Mesh($"ball {number}", mesh);
        entity.Get<MeshInstance3D>().Value.Mesh = handle;
        return handle;
    }
}
