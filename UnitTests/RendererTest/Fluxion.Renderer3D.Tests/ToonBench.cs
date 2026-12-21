// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>The GPU's time over what toon characters ask of a frame such as a game's shot of its cast: four of them, a
/// body, legs, a face and hair each, a third of the picture's height, outlined, line-drawn and shadowing themselves
/// under a sun; the toon passes' median over frames and the shading's, against their shares of the frame's budget, and
/// the shading of the same cast drawn by PBR beside it.</summary>
static class ToonBench
{
    /// <summary>The budget's shares, in milliseconds: the toon lines, outlines and own shadows, and the shading.</summary>
    public const double LinesShare = 0.3, ShadingShare = 2.0;
    private const int WarmFrames = 32, Frames = 64, Cast = 4;
    private const float Apart = 1.6f, SunLux = 20_000, Ambient = 3000, Exposure = 12;
    private static readonly string[] LinePasses = ["toon own shadows", "toon outlines' prepass", "toon outlines", "line art"];
    private const string ShadingPass = "shade";

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string label)
    {
        var (lines, toonShading) = Time(graphics, files, path, toon: true);
        var (_, pbrShading) = Time(graphics, files, path, toon: false);
        Console.WriteLine($"{label}, toon: lines, outlines and own shadows {lines:F3} ms (share {LinesShare} ms), shading {toonShading:F3} ms " +
                          $"(share {ShadingShare} ms; the same cast by PBR {pbrShading:F3} ms)");
    }

    private static (double Lines, double Shading) Time(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool toon)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(new Environment3D { AmbientIntensity = Ambient });
        stage.World.Spawn(new ToonLighting3D());
        stage.Camera.Add(Exposure3D.At(Exposure));
        var skin = Look(stage, "skin", new Vector3(0.95f, 0.8f, 0.72f), toon, ToonPart3D.Face);
        var hair = Look(stage, "hair", new Vector3(0.35f, 0.2f, 0.15f), toon, ToonPart3D.Hair);
        var cloth = Look(stage, "cloth", new Vector3(0.3f, 0.35f, 0.7f), toon, ToonPart3D.Body);
        var body = stage.Mesh("body", Mesh3D.Sphere(1, 128, 64, cloth));
        var leg = stage.Mesh("leg", Mesh3D.Sphere(1, 48, 24, cloth));
        var head = stage.Mesh("head", Mesh3D.Sphere(0.17f, 96, 48, skin));
        var locks = stage.Mesh("hair", Mesh3D.Sphere(0.19f, 96, 48, hair));
        for (var at = 0; at < Cast; at++)
        {
            var headPlace = stage.World.Spawn(Transform3D.At(0, 1.55f, 0));
            var root = stage.World.Spawn(Transform3D.At((at - (Cast - 1) / 2f) * Apart, -1.4f, 0), new ToonCharacter3D { Head = headPlace.Id });
            headPlace.SetParent(root);
            stage.Place(body, new Vector3(0, 1.0f, 0), scale: new Vector3(0.28f, 0.42f, 0.18f)).SetParent(root);
            stage.Place(leg, new Vector3(-0.1f, 0.35f, 0), scale: new Vector3(0.08f, 0.35f, 0.08f)).SetParent(root);
            stage.Place(leg, new Vector3(0.1f, 0.35f, 0), scale: new Vector3(0.08f, 0.35f, 0.08f)).SetParent(root);
            stage.Place(head, new Vector3(0, 1.55f, 0)).SetParent(root);
            stage.Place(locks, new Vector3(0, 1.6f, -0.05f)).SetParent(root);
        }
        var toward = Vector3.Normalize(new Vector3(0.6f, 0.7f, 0.5f));
        stage.World.Spawn(Transform3D.At(toward * 10) with { Rotation = DarkAndBright.Facing(-toward) }, new DirectionalLight3D { Illuminance = SunLux });
        for (var frame = 0; frame < WarmFrames; frame++) stage.Draw();
        stage.Renderer.ProfilePasses = true;
        var (lines, shading) = (new List<double>(), new List<double>());
        for (var frame = 0; frame < Frames; frame++)
        {
            stage.Draw();
            stage.Renderer.ReadStats();
            var (drawn, shaded) = (0.0, 0.0);
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings())
            {
                if (LinePasses.Contains(pass)) drawn += milliseconds;
                if (pass == ShadingPass) shaded += milliseconds;
            }
            if (drawn > 0) lines.Add(drawn);
            if (shaded > 0) shading.Add(shaded);
        }
        if (Environment.GetEnvironmentVariable("FLUXION_BENCH_PASSES") == "1")
            foreach (var (pass, milliseconds) in stage.Renderer.ReadPassTimings()) Console.WriteLine($"    {path} {(toon ? "toon" : "PBR")} {pass}: {milliseconds:F3} ms");
        stage.Renderer.ProfilePasses = false;
        return (Median(lines), Median(shading));
    }

    /// <summary>A toon look outlined a few millimetres wide, or a PBR one of the same colour.</summary>
    private static Handle<Material> Look(Stage stage, string name, Vector3 colour, bool toon, ToonPart3D part)
    {
        var material = new Material { Name = name, Color = new Vector4(colour, 1), Roughness = 0.6f };
        if (toon)
        {
            var surface = new ToonSurface
            {
                ShadeColor = colour * 0.6f, Part = part, OutlineWidthMode = OutlineWidth3D.World, OutlineWidth = 0.004f, OutlineLightingMix = 1,
                ParametricRimColor = new Vector3(0.3f), RimLightingMix = 1,
            };
            if (part == ToonPart3D.Hair) (surface.HighlightColor, surface.AngelRingColor) = (new Vector3(0.5f), new Vector3(0.4f));
            material.Toon = surface;
        }
        return stage.Resources.Add(name, material);
    }

    private static double Median(List<double> values)
    {
        if (values.Count == 0) return 0;
        values.Sort();
        return values[values.Count / 2];
    }
}
