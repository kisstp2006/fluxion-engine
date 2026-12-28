// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;

/// <summary>A mesh's levels of detail: a ball far away drawn from coarser meshlets than near, and at every distance
/// between its outline the finest level's to within a pixel, so that no change of level shows; and drawn smaller to be
/// upscaled, from the levels of the picture's own size; and a bent ball from the levels its size on the screen asks for,
/// whether its node or its bones make it that large.</summary>
static class ClusterLevels
{
    private const float Near = 2.5f, Middle = 16, Far = 120;
    private const int Steps = 12;
    /// <summary>An error no level is below on the screen: the finest level everywhere.</summary>
    private const float FinestOnly = Scene3D.LeastLodErrorPixels;
    private const int Lit = 128;
    /// <summary>The share of the picture's size the world is drawn at to be upscaled.</summary>
    private const float Upscaled = 0.5f;
    /// <summary>How many of a skinned mesh's own units a metre is, where its node has a scale that its bones undo: as an exporter leaves it.</summary>
    private const float OwnUnits = 12;
    /// <summary>How far a ball glides whose bones are not written again: under a pixel, seen from <see cref="Middle"/> away.</summary>
    private const float Glide = 0.01f;
    /// <summary>How many meshlets the rounding of such scales may add or take.</summary>
    private const int Rounding = 2;
    /// <summary>How many pixels that rounding may change.</summary>
    private const int SameDrawing = 4;
    /// <summary>Frames in which what moves is known to, its shadow is drawn and what that took is told.</summary>
    private const int ShadowFrames = 16;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var ball = Mesh3D.Sphere(1, 192, 96, stage.Colour("white", Vector4.One));
        var levels = 0;
        foreach (var meshlet in ball.Meshlets) levels = Math.Max(levels, meshlet.Level + 1);
        stage.Place(stage.Mesh("ball", ball), Vector3.Zero);
        var (near, middle, finest) = (Drawn(stage, Near, 1).Stats, Drawn(stage, Middle, 1).Stats, Drawn(stage, Middle, FinestOnly).Stats);
        // Meshlets kept, which both paths count.
        check(middle.MeshletsSeen > 0 && Limit.Below(middle.MeshletsSeen * 4, finest.MeshletsSeen),
              $"{path}: a ball {Middle} away is drawn from coarser meshlets of its {levels} levels: {middle.MeshletsSeen}, not {finest.MeshletsSeen}");
        check(Limit.Above(near.MeshletsSeen, middle.MeshletsSeen), $"{path}: and near from finer ones: {near.MeshletsSeen}, against {middle.MeshletsSeen} {Middle} away");
        var (worst, worstRing, worstAt) = (0, 0, 0f);
        for (var step = 0; step <= Steps; step++)
        {
            var distance = Near * MathF.Pow(Far / Near, (float)step / Steps);
            var cut = Drawn(stage, distance, 1).Picture;
            var whole = Drawn(stage, distance, FinestOnly).Picture;
            // An outline moved by under a pixel differs at most in a ring of pixels round it.
            var ring = (int)MathF.Ceiling(2 * MathF.Sqrt(MathF.PI * Covered(whole))) + 1;
            var differing = Pictures.Differing(cut, whole);
            if (differing * worstRing >= worst * ring) (worst, worstRing, worstAt) = (differing, ring, distance);
        }
        check(Limit.AtMost(worst, worstRing), $"{path}: at every distance its outline is the finest level's to within a pixel (at worst {worst} pixels of a ring of {worstRing}, {worstAt:F1} away)");
        // Drawn smaller and upscaled, the picture still shows its own pixels: the levels are chosen for its size, as when
        // drawn whole. A ball alone hides none of its meshlets behind others, so the culling tests each meshlet of the
        // chosen levels once.
        stage.Scene.DebugView = DebugView3D.None;
        stage.Camera.Get<Camera3D>().Value.Jitter = true;
        var full = Drawn(stage, Middle, 1).Stats;
        stage.Renderer.RenderScale = Upscaled;
        var upscaled = Drawn(stage, Middle, 1).Stats;
        var drawn = stage.Renderer.DrawnSize;
        stage.Renderer.RenderScale = 1;
        check(drawn.Height < stage.Graphics.Height && Limit.AtMost(Math.Abs(upscaled.MeshletsTested - full.MeshletsTested), 0),
              $"{path}: drawn at {drawn.Width}x{drawn.Height} and upscaled, a ball {Middle} away is drawn from the levels its picture's size shows: {upscaled.MeshletsTested} meshlets, against {full.MeshletsTested} drawn whole");
        InUnitsOfItsOwn(graphics, files, path, check);
    }

    /// <summary>A skinned ball a metre in radius whose node is a twelfth as large and whose bone makes up for it, and one the other way round: each is
    /// drawn, and casts its shadow, from as many meshlets as the ball whose node and bone leave it as it is, and is as near to its finest level; and once
    /// its node alone has moved, it is still drawn as that ball is.</summary>
    private static void InUnitsOfItsOwn(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var plain = InUnits(graphics, files, path, 1);
        check(Limit.Below(plain.Stats.MeshletsSeen * 2, plain.Finest.MeshletsSeen) && plain.ShadowMeshlets > 0,
              $"{path}: a bent ball {Middle} away is drawn from coarser meshlets: {plain.Stats.MeshletsSeen}, not {plain.Finest.MeshletsSeen}, and casts a shadow of {plain.ShadowMeshlets} meshlets");
        foreach (var bone in (ReadOnlySpan<float>)[OwnUnits, 1 / OwnUnits])
        {
            var own = InUnits(graphics, files, path, bone);
            var what = $"{path}: a ball whose node is scaled by {1 / bone:0.###} and whose bone by {bone:0.###}";
            check(Limit.AtMost(Math.Abs(own.Stats.MeshletsSeen - plain.Stats.MeshletsSeen), Rounding) && own.Stats.OutsideFrustum == 0,
                  $"{what} is drawn from {own.Stats.MeshletsSeen} meshlets, as the one neither scales is from {plain.Stats.MeshletsSeen}");
            check(Limit.AtMost(own.Moved, own.Ring), $"{what} has its outline within a pixel of the finest level's ({own.Moved} pixels of a ring of {own.Ring})");
            check(Limit.AtMost(Math.Abs(own.Glided.MeshletsSeen - plain.Glided.MeshletsSeen), Rounding) && own.Glided.OutsideFrustum == 0,
                  $"{what} is drawn from {own.Glided.MeshletsSeen} meshlets once its node alone has moved, as the one neither scales is from {plain.Glided.MeshletsSeen}");
            var differing = Pictures.Differing(own.Gliding, plain.Gliding);
            Console.WriteLine($"SAY {what}: {own.Glided.MeshletsSeen} against {plain.Glided.MeshletsSeen} meshlets glided, {own.Stats.MeshletsSeen} against {plain.Stats.MeshletsSeen} before, {differing} pixels differ, covered {Covered(own.Gliding)} against {Covered(plain.Gliding)}, shadow {own.ShadowMeshlets} against {plain.ShadowMeshlets}");
            check(Limit.AtMost(differing, SameDrawing), $"{what} looks as the one neither scales once its node alone has moved ({differing} pixels differ)");
            check(Limit.AtMost(Math.Abs((double)own.ShadowMeshlets - plain.ShadowMeshlets), Rounding),
                  $"{what} casts a shadow of {own.ShadowMeshlets} meshlets, as the one neither scales does of {plain.ShadowMeshlets}");
        }
    }

    /// <summary>What a ball of the size is drawn from whose bone is scaled by <paramref name="bone"/> and whose node by as much less, how many pixels
    /// that is off its finest level and the ring round it, how it looks and what it is drawn from once its node alone has
    /// moved, and the meshlets its shadow is drawn from.</summary>
    private static (Renderer3DStats Stats, Renderer3DStats Finest, int Moved, int Ring, byte[] Gliding, Renderer3DStats Glided, uint ShadowMeshlets) InUnits(
        GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float bone)
    {
        using var stage = new Stage(graphics, files, path);
        var ball = Mesh3D.Sphere(1, 192, 96, stage.Colour("white", Vector4.One));
        var weights = new Vector4[ball.VertexCount];
        Array.Fill(weights, Vector4.UnitX);
        const int jointsAVertex = 4;
        var skinned = new Mesh3D(ball.Positions, ball.Normals, ball.Uvs, ball.Indices, ball.Surfaces) { Joints = new ushort[ball.VertexCount * jointsAVertex], Weights = weights };
        var placed = stage.Place(stage.Mesh("ball", skinned), Vector3.Zero, scale: new Vector3(1 / bone));
        void Bend() => stage.Deformations.Bones(placed.Id, 1)[0] = Matrix4x4.CreateScale(bone);
        Bend();
        var (cut, stats) = Drawn(stage, Middle, 1);
        var (whole, finest) = Drawn(stage, Middle, FinestOnly);
        var ring = (int)MathF.Ceiling(2 * MathF.Sqrt(MathF.PI * Covered(whole))) + 1;
        placed.Get<Transform3D>().Value.Position = new Vector3(Glide, 0, 0);
        var (gliding, glided) = Drawn(stage, Middle, 1);

        stage.Scene.LodErrorPixels = 1;
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(Transform3D.At(0, Middle, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
            new SpotLight3D { Intensity = 1000, Range = 2 * Middle, Angle = 0.5f }, new Shadow3D());
        for (var frame = 0; frame < ShadowFrames; frame++)
        {
            // Bent anew, so that it counts as moving and its shadow is drawn in every frame.
            Bend();
            stage.Draw();
        }
        return (stats, finest, Pictures.Differing(cut, whole), ring, gliding, glided, stage.Renderer.ShadowStatistics.MoverKept);
    }

    /// <summary>The ball seen from <paramref name="distance"/> away, its levels chosen for an error of
    /// <paramref name="errorPixels"/>, once the depth pyramid holds it.</summary>
    private static (byte[] Picture, Renderer3DStats Stats) Drawn(Stage stage, float distance, float errorPixels)
    {
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, distance);
        stage.Scene.LodErrorPixels = errorPixels;
        var picture = stage.Draw(2);
        return (picture, stage.Renderer.ReadStats());
    }

    private static int Covered(byte[] picture)
    {
        var count = 0;
        for (var at = 0; at < picture.Length; at += 4)
            if (picture[at] > Lit) count++;
        return count;
    }
}
