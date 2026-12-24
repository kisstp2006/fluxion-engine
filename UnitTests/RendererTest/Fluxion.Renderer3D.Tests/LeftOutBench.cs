// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The processor's time over what is not seen: characters that are hidden and still move, gathered; and frames
/// with sprites and labels beside the view, and those in which one of a kind not seen before comes into it.</summary>
static class LeftOutBench
{
    private const int Characters = 200, Joints = 128, Sprites = 2000, Labels = 200, Frames = 300, Warm = 40, Beside = 500, Away = -50;

    public static void Run(GraphicsDevice graphics, GameFiles files)
    {
        HiddenCharacters(graphics, files);
        Flat(graphics, files);
        // The first stage has the runtime compile what the second is timed over.
        FirstSeen(graphics, files, [SpriteBlend.Subtractive, SpriteBlend.Subtractive], timed: false);
        FirstSeen(graphics, files, [SpriteBlend.Alpha, SpriteBlend.Additive, SpriteBlend.Multiply], timed: true);
    }

    private static void HiddenCharacters(GraphicsDevice graphics, GameFiles files)
    {
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        var plain = Mesh3D.Sphere(1, 24, 12);
        var joints = new ushort[plain.VertexCount * 4];
        var weights = new Vector4[plain.VertexCount];
        for (var vertex = 0; vertex < plain.VertexCount; vertex++) (joints[vertex * 4], weights[vertex]) = ((ushort)(vertex % Joints), Vector4.UnitX);
        var mesh = stage.Mesh("character", new Mesh3D(plain.Positions, plain.Normals, plain.Uvs, plain.Indices, plain.Surfaces) { Joints = joints, Weights = weights });
        var characters = new Entity[Characters];
        for (var at = 0; at < Characters; at++)
        {
            characters[at] = stage.Place(mesh, new Vector3(at, 0, 0));
            characters[at].Get<MeshInstance3D>().Value.Visible = false;
        }
        Measure($"{Characters} hidden characters of {Joints} joints gathered", frame =>
        {
            foreach (var character in characters) stage.Deformations.Bones(character.Id, Joints).Fill(Matrix4x4.CreateTranslation(frame % 2, 0, 0));
        }, () => stage.Renderer.Scene.Gather(stage.World, 1));
    }

    private static void Flat(GraphicsDevice graphics, GameFiles files)
    {
        using var stage = Particles.Dark(graphics, files, GeometryPath3D.Compute, out _);
        var picture = stage.Resources.Add("sprite", Picture.Solid(255, 0, 0));
        for (var at = 0; at < Sprites; at++) stage.World.Spawn(Transform3D.At(Beside + at % 50, at / 50, Away), new Sprite3D { Picture = picture });
        for (var at = 0; at < Labels; at++) stage.World.Spawn(Transform3D.At(Beside + at % 50, at / 50, Away), new Text3D { Size = 32, PixelSize = 0.01f }).SetText("Somebody beside");
        Measure($"{Sprites} sprites and {Labels} labels beside the view, a frame", _ => { }, () => graphics.DrawOnly(stage.Renderer));
    }

    private static void FirstSeen(GraphicsDevice graphics, GameFiles files, SpriteBlend[] blends, bool timed)
    {
        using var stage = Particles.Dark(graphics, files, GeometryPath3D.Compute, out _);
        var picture = stage.Resources.Add("sprite", Picture.Solid(255, 0, 0));
        var sprites = Array.ConvertAll(blends, blend => stage.World.Spawn(Transform3D.At(Beside, 0, 0), new Sprite3D { Picture = picture, Blend = blend }));
        for (var frame = 0; frame < Warm; frame++) graphics.DrawOnly(stage.Renderer);
        for (var at = 0; at < sprites.Length; at++)
        {
            sprites[at].Get<Transform3D>().Value.Position.X = 0;
            var from = Stopwatch.GetTimestamp();
            graphics.DrawOnly(stage.Renderer);
            var taken = Stopwatch.GetElapsedTime(from);
            if (timed) Console.WriteLine($"leftoutbench, the first sprite drawn {blends[at]} comes into view: {taken.TotalMilliseconds:F3} ms ({stage.Renderer.FlatDrawn} drawn)");
            for (var frame = 0; frame < Warm; frame++) graphics.DrawOnly(stage.Renderer);
        }
    }

    private static void Measure(string what, Action<int> before, Action timed)
    {
        var times = new List<double>();
        for (var frame = 0; frame < Warm + Frames; frame++)
        {
            before(frame);
            var from = Stopwatch.GetTimestamp();
            timed();
            if (frame >= Warm) times.Add(Stopwatch.GetElapsedTime(from).TotalMilliseconds);
        }
        times.Sort();
        Console.WriteLine($"leftoutbench, {what}: fastest {times[0]:F3} ms, median {times[Frames / 2]:F3} ms");
    }
}
