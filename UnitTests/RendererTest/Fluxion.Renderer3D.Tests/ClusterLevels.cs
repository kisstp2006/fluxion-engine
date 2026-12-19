// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;

/// <summary>A mesh's levels of detail: a ball far away drawn from coarser meshlets than near, and at every distance
/// between its outline the finest level's to within a pixel, so that no change of level shows; and drawn smaller to be
/// upscaled, from the levels of the picture's own size.</summary>
static class ClusterLevels
{
    private const float Near = 2.5f, Middle = 16, Far = 120;
    private const int Steps = 12;
    /// <summary>An error no level is below on the screen: the finest level everywhere.</summary>
    private const float FinestOnly = Scene3D.LeastLodErrorPixels;
    private const int Lit = 128;
    /// <summary>The share of the picture's size the world is drawn at to be upscaled.</summary>
    private const float Upscaled = 0.5f;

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
