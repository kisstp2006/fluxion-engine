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
/// with sprites and labels beside the view.</summary>
static class LeftOutBench
{
    private const int Characters = 200, Joints = 128, Sprites = 2000, Labels = 200, Frames = 300, Warm = 40, Beside = 500, Away = -50;

    public static void Run(GraphicsDevice graphics, GameFiles files)
    {
        HiddenCharacters(graphics, files);
        Flat(graphics, files);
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
        using var stage = new Stage(graphics, files, GeometryPath3D.Compute);
        var picture = stage.Resources.Add("sprite", Picture.Solid(255, 0, 0));
        for (var at = 0; at < Sprites; at++) stage.World.Spawn(Transform3D.At(Beside + at % 50, at / 50, Away), new Sprite3D { Picture = picture });
        for (var at = 0; at < Labels; at++) stage.World.Spawn(Transform3D.At(Beside + at % 50, at / 50, Away), new Text3D { Size = 32, PixelSize = 0.01f }).SetText("Somebody beside");
        Measure($"{Sprites} sprites and {Labels} labels beside the view, a frame", _ => { }, () => graphics.DrawOnly(stage.Renderer));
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
