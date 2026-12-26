// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What a scene on its way holds taken in before it opens, a little a call: its first frame then has nothing of
/// that left to do, and is drawn as one that was given it all at once.</summary>
static class Readying
{
    private const string Room = "res://room.glb", Other = "res://other.glb";
    private const int Boxes = 5;
    /// <summary>Far more calls than there are things to take in, with time for the fields made beside them.</summary>
    private const int MostCalls = 5000;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        byte[] expected;
        using (var fresh = Lighting.Lit(graphics, files, path, out _))
        {
            fresh.Draw();
            expected = Show(fresh, Given(fresh));
        }
        MadeBeside(graphics, files, path, check);
        // One after the other: a small card has no room for two renderers' tables of pictures.
        Scene(graphics, files, path, expected, check);
        Model(graphics, files, path, expected, check);
    }

    /// <summary>A mesh that code makes in the background is cut into meshlets there, is unseen until then, and looks as one made at once.</summary>
    private static void MadeBeside(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        static Mesh3D Ball() => Mesh3D.Sphere(1, 64, 32);
        using var stage = Lighting.Lit(graphics, files, path, out var environment);
        stage.Camera.Get<Camera3D>().Value.Jitter = false;
        environment.Get<Environment3D>().Value.AmbientIntensity = 1000;
        var empty = stage.Draw(2);
        using var held = new ManualResetEventSlim();
        var ball = stage.Place(stage.Resources.MakeAsync("ball beside", () =>
        {
            held.Wait();
            return Ball();
        }), Vector3.Zero);
        check(Limit.AtMost(Pictures.Differing(stage.Draw(2), empty), 0), $"{path}: a mesh that is still being made is not drawn");
        held.Set();
        stage.Resources.FinishAll();
        check(stage.Resources.Get(ball.Get<MeshInstance3D>().Value.Mesh) is { MeshletBytes: > 0 }, $"{path}: one made in the background has been cut there");
        var beside = stage.Draw(2);
        ball.Get<MeshInstance3D>().Value.Mesh = stage.Mesh("ball at once", Ball());
        check(Pictures.Differing(beside, empty) > 0 && Limit.AtMost(Pictures.Differing(stage.Draw(2), beside), 0), $"{path}: and looks as one made at once");
    }

    private static void Scene(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, byte[] expected, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Draw();
        var boxes = Given(stage);
        var elsewhere = stage.Mesh(Other + "#mesh/0", Mesh3D.Box(Vector3.One));
        var scene = new SceneContents(stage.Resources);
        scene.AddFile(Room);
        scene.AddComponent(nameof(GlobalIllumination3D));

        var (calls, last, fell) = (0, 0f, false);
        while (last < 1 && calls++ < MostCalls)
        {
            var now = stage.Renderer.Ready(scene, TimeSpan.Zero);
            // What is started late, the fields' making, may take a little of what was done back, but never all.
            fell |= now <= 0 && last > 0;
            last = now;
            Thread.Sleep(last > 0.5f ? 1 : 0);
        }
        var pool = stage.Renderer.Pool;
        check(last >= 1 && !fell && calls >= Boxes, $"{path}: with no time to spare one mesh is taken in a call, all in the end: {calls} calls, {last}");
        check(Array.TrueForAll(boxes, box => pool.Holds(stage.Resources.Get(box)!)), $"{path}: the scene's meshes are on the GPU before it opens");
        check(!pool.Holds(stage.Resources.Get(elsewhere)!), $"{path}: and those of a file it does not name are not");
        var (written, revision) = (stage.Renderer.Materials.WrittenRevision, pool.Revision);
        var readied = Show(stage, boxes);
        check(stage.Renderer.Materials.WrittenRevision == written && pool.Revision == revision, $"{path}: its first frame puts no material or mesh there");
        check(Limit.AtMost(Pictures.Differing(readied, expected), 0), $"{path}: and draws what one given it all at once does");
    }

    /// <summary>A model taken in step by step beside the frames: none of them is left to put its meshes or materials there.</summary>
    private static void Model(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, byte[] expected, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Draw();
        var boxes = Given(stage);
        var (renderer, pool) = (stage.Renderer, stage.Renderer.Pool);
        var (calls, last, held) = (0, 0f, false);
        while (last < 1 && calls++ < MostCalls)
        {
            last = renderer.Ready(boxes, TimeSpan.Zero);
            var (written, revision) = (renderer.Materials.WrittenRevision, pool.Revision);
            stage.Draw();
            held |= renderer.Materials.WrittenRevision != written || pool.Revision != revision;
        }
        check(last >= 1 && calls > Boxes, $"{path}: a model is taken in one thing a call, all in the end: {calls} calls, {last}");
        check(!held, $"{path}: and the frames between find nothing of it left to put on the GPU");
        check(Limit.AtMost(Pictures.Differing(Show(stage, boxes), expected), 0), $"{path}: and it is drawn as one given all at once");
    }

    /// <summary>A model's boxes as an importer leaves them: parts of one file, each with a material and a picture.</summary>
    private static Handle<Mesh3D>[] Given(Stage stage)
    {
        var boxes = new Handle<Mesh3D>[Boxes];
        for (var box = 0; box < Boxes; box++)
        {
            var shade = (byte)(255 * (box + 1) / Boxes);
            var picture = stage.Resources.Add($"{Room}#image/{box}", new Picture(1, 1, Format.Rgba8UnormSrgb, [[shade, 255, (byte)(255 - shade), 255]]));
            var material = stage.Resources.Add($"{Room}#material/{box}", new Material { Picture = picture, Roughness = 1 });
            boxes[box] = stage.Mesh($"{Room}#mesh/{box}", Mesh3D.Box(new Vector3(0.6f), material));
        }
        return boxes;
    }

    private static byte[] Show(Stage stage, Handle<Mesh3D>[] boxes)
    {
        for (var box = 0; box < boxes.Length; box++) stage.Place(boxes[box], new Vector3(box - (boxes.Length - 1) / 2f, 0, 0));
        stage.World.Spawn(new Fluxion.Core.Spatial.Transform3D { Rotation = Quaternion.CreateFromYawPitchRoll(0.4f, -0.6f, 0) }, new DirectionalLight3D { Illuminance = 4000 });
        return stage.Draw();
    }
}
