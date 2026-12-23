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
/// still shown is drawn no more. So do pictures.</summary>
static class LettingGo
{
    private const int Warming = 4, Swaps = 40;
    private const long Budget = 16 << 20;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        PicturesSwapped(graphics, files, path, check);
        FarApart(graphics, path, check);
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

    /// <summary>What comes into the room of what left, and what comes at the end, is written there and nothing in between.</summary>
    private static void FarApart(GraphicsDevice graphics, GeometryPath3D path, Action<bool, string> check)
    {
        const int Kept = 100_000, Room = 1000, Capacity = Kept * 2;
        using var list = new GpuList<uint>(graphics.Device, "far apart", Capacity);
        list.Add(new uint[Kept]);
        list.Upload();
        list.GiveBack(0, Room);
        foreach (var count in (ReadOnlySpan<int>)[Room, Room * 2]) list.Changed(list.Reserve(count), count);
        list.Upload();
        check(list.WrittenCount == Room * 3, $"{path}: {Room * 3} items far apart in {Kept} are written alone ({list.WrittenCount})");
        list.Upload();
        check(list.WrittenCount == 0, $"{path}: and once ({list.WrittenCount})");
    }

    /// <summary>Pictures let go leave the GPU, kept whole or streamed: one after another shown in place of the last takes the
    /// place of one before, and what still names one let go is drawn without a picture, not with the next that came.</summary>
    private static void PicturesSwapped(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Side = 128;
        foreach (var streamed in (bool[])[false, true])
        {
            using var stage = new Stage(graphics, files, path);
            var table = stage.Renderer.Materials;
            if (!table.Bindless) return;
            if (streamed) table.Streaming.Budget = Budget;
            var what = $"{path}: pictures {(streamed ? "streamed" : "kept whole")} swapped";
            var (shown, forgotten) = (new Material(), new Material());
            stage.Place(stage.Mesh("shown", Mesh3D.Box(Vector3.One, stage.Resources.Add("shown", shown))), new Vector3(-1, 0, 0));
            stage.Place(stage.Mesh("forgotten", Mesh3D.Box(Vector3.One, stage.Resources.Add("forgotten", forgotten))), new Vector3(1, 0, 0));
            var held = default(Handle<Picture>);
            var (before, wrong) = (0, 0);
            for (var swap = 0; swap <= Swaps; swap++)
            {
                var last = held;
                var red = swap % 2 == 0;
                held = stage.Resources.Add($"picture {swap}", Plain(red ? (byte)255 : (byte)0, red ? (byte)0 : (byte)255));
                shown.Picture = held;
                if (swap == 0) forgotten.Picture = held;
                if (!last.IsNone) stage.Resources.Release(last);
                var drawn = stage.Draw();
                var colour = Pictures.At(drawn, graphics.Width, stage.PixelOf(new Vector3(-1, 0, 0.5f)));
                var beside = Pictures.At(drawn, graphics.Width, stage.PixelOf(new Vector3(1, 0, 0.5f)));
                if (!Pictures.Near(colour, red ? 255 : 0, red ? 0 : 255, 0) || swap > 0 && !Pictures.Near(beside, 255, 255, 255)) wrong++;
                if (swap == Warming * 2) before = table.PictureCount;
            }
            check(wrong == 0, $"{what} {Swaps} times: each is drawn as it is, and one let go as none ({wrong} frames wrong)");
            check(Limit.AtMost(table.PictureCount, before), $"{what}: they take the places of those before ({before} at first, {table.PictureCount} at last)");
            check(table.PicturesKept <= 2, $"{what}: only those named are kept ({table.PicturesKept})");
        }

        static Picture Plain(byte red, byte green)
        {
            var texels = new byte[Side * Side * 4];
            for (var at = 0; at < texels.Length; at += 4) (texels[at], texels[at + 1], texels[at + 3]) = (red, green, 255);
            return Picture.FromRgba(Side, Side, texels);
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
