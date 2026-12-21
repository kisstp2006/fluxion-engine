// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>The GPU's time over the passes the materials add, in a frame such as a game's close-up asks of them: a
/// skin-lit ball a third of the picture's height, its light spread under its surface, with glass balls, blended sheets
/// and a bank of weighted cards before it; the passes' medians over frames, against their shares of the frame's
/// budget.</summary>
static class MaterialsBench
{
    /// <summary>The budget's shares, in milliseconds: light under surfaces, and what is drawn after the opaque.</summary>
    public const double SubsurfaceShare = 0.3, TransparentShare = 0.4;
    private const int WarmFrames = 32, Frames = 64, CardsAcross = 12, CardsDown = 4, Sheets = 6;
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private static readonly string[] SubsurfacePasses = ["subsurface", "subsurface back"];
    private static readonly string[] TransparentPasses =
        ["colour pyramid", "colour pyramid levels", "weighted transparency", "weighted revealage", "weighted composite", "transparent"];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(new Environment3D { AmbientIntensity = 200 });
        stage.Camera.Add(Exposure3D.At(10));
        var skin = stage.Resources.Add("skin", new Material { Name = "skin", Color = new Vector4(0.8f, 0.6f, 0.5f, 1), Roughness = 0.5f, Subsurface = 1 });
        stage.Place(stage.Mesh("head", Mesh3D.Sphere(1, 128, 64, skin)), new Vector3(0, 0, -1));
        var glass = stage.Resources.Add("glass", new Material { Name = "glass", Color = Vector4.One, Roughness = 0.2f, Transmission = 1, Thickness = 0.4f });
        var ball = stage.Mesh("glass ball", Mesh3D.Sphere(0.3f, 64, 32, glass));
        for (var at = 0; at < 3; at++) stage.Place(ball, new Vector3(-1 + at, -0.6f, 1.2f));
        var tint = stage.Resources.Add("tint", new Material { Name = "tint", Color = new Vector4(0.3f, 0.5f, 0.9f, 0.4f), AlphaMode = AlphaMode3D.Blend });
        var sheet = stage.Mesh("sheet", Mesh3D.Plane(0.8f, tint));
        for (var at = 0; at < Sheets; at++) stage.Place(sheet, new Vector3(-1.5f + at * 0.5f, 0.9f, 0.5f + at * 0.05f), FacingCamera);
        var leaf = stage.Resources.Add("card", new Material
        {
            Name = "card", Color = new Vector4(0.4f, 0.7f, 0.2f, 0.5f), AlphaMode = AlphaMode3D.Blend, Transparency = Transparency3D.WeightedBlended, DoubleSided = true,
        });
        var card = stage.Mesh("card", Mesh3D.Plane(0.3f, leaf));
        for (var down = 0; down < CardsDown; down++)
            for (var across = 0; across < CardsAcross; across++)
                stage.Place(card, new Vector3(-3.3f + across * 0.6f, -1.9f + down * 0.3f, 0.8f + (across + down) % 3 * 0.1f), FacingCamera);
        var placed = Transform3D.At(Vector3.Zero) with
        {
            Rotation = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(new Vector3(-1, -0.5f, -0.6f)), Vector3.UnitY)),
        };
        stage.World.Spawn(placed, new DirectionalLight3D { Illuminance = 20000 });
        for (var frame = 0; frame < WarmFrames; frame++) stage.Draw();
        stage.Renderer.ProfilePasses = true;
        var (subsurface, transparent) = (new List<double>(), new List<double>());
        for (var frame = 0; frame < Frames; frame++)
        {
            stage.Draw();
            stage.Renderer.ReadStats();
            var (spread, after) = (0.0, 0.0);
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings())
            {
                if (SubsurfacePasses.Contains(pass)) spread += milliseconds;
                if (TransparentPasses.Contains(pass)) after += milliseconds;
            }
            if (spread > 0) subsurface.Add(spread);
            if (after > 0) transparent.Add(after);
        }
        if (Environment.GetEnvironmentVariable("FLUXION_BENCH_PASSES") == "1")
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings()) Console.WriteLine($"    {path} {pass}: {milliseconds:F3} ms");
        stage.Renderer.ProfilePasses = false;
        Console.WriteLine($"{label}, the materials' passes: light under surfaces {Median(subsurface):F3} ms (share {SubsurfaceShare} ms), " +
                          $"what is drawn after the opaque {Median(transparent):F3} ms (share {TransparentShare} ms)");
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }
}
