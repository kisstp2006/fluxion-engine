// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Any world drawn into a picture from outside it, as a tool's window shows it: the camera that stands in no world,
/// its lamp, several renderers over the same resources, when the picture has settled, what is under the pointer, and the edge
/// round what is picked.</summary>
static class EditorView
{
    private const uint Width = 320, Height = 240;
    private static readonly Vector4 Red = new(0.8f, 0.05f, 0.05f, 1), Green = new(0.05f, 0.7f, 0.05f, 1);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var resources = new ResourceManager(files);        Resources3D.MakeKeepable(resources);
        var box = resources.Add("box", Mesh3D.Box(Vector3.One));
        var red = resources.Add("red", new Material { Color = Red });
        var green = resources.Add("green", new Material { Color = Green });
        // A world with a camera that looks away, one with nothing but its boxes, and one lit by a lamp of its own.
        var watched = World(box, red);
        var camera = watched.Spawn(Transform3D.At(0, 0, 50), new Camera3D(), Exposure3D.At(10));
        var bare = World(box, green);
        var lamp = World(box, red);
        lamp.Spawn(new Transform3D { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) }, new DirectionalLight3D());

        var picture = graphics.CreatePicture(Width, Height, "a tool's window");
        try
        {
            var view = new ViewCamera3D { Placed = Transform3D.At(1.2f, 0.9f, 3) };
            view.Placed.LookAt(Vector3.Zero, Vector3.UnitY);
            byte[] first;
            var world3D = graphics.World3D;
            using (var renderer = Make(graphics, resources, path))
            using (var beside = Make(graphics, resources, path))
            {
                first = Drawn(graphics, renderer, watched, view, picture);
                Save(first, "any-world");
                check(IsRed(Middle(first)), $"{path}: a world is seen through a camera outside it, lit by its lamp {Middle(first)}");
                check(!renderer.Settled && Equals(graphics.World3D, world3D), $"{path}: and what is drawn over the game's own world is not told of it");
                var second = Drawn(graphics, beside, bare, view, picture);
                check(IsGreen(Middle(second)), $"{path}: a second renderer draws another world of the same resources {Middle(second)}");
                var again = Drawn(graphics, renderer, watched, view, picture);
                check(Near(Middle(again), Middle(first)), $"{path}: and the first one's own is as it was {Middle(again)}");
                check(IsGreen(Middle(Drawn(graphics, renderer, bare, view, picture))), $"{path}: one renderer draws one world after another");
                view.Headlamp = false;
                check(Brightness(Middle(Drawn(graphics, renderer, watched, view, picture))) < 30, $"{path}: with the camera's lamp off a world with no light is dark {Middle(Read(graphics, picture))}");
                view.Headlamp = true;
                check(Brightness(Middle(Drawn(graphics, renderer, lamp, view, picture))) < Brightness(Middle(first)) - 30,
                      $"{path}: and a world with a light of its own, from behind, has no lamp");
                view.DebugView = DebugView3D.Unlit;
                check(IsRed(Middle(Drawn(graphics, renderer, lamp, view, picture))), $"{path}: a debug view of the camera's own is shown");
                view.DebugView = DebugView3D.None;

                Settle(graphics, renderer, watched, view, picture, path, check);
                Outline(graphics, resources, renderer, watched, view, picture, path, check);
            }
            using (var made = Make(graphics, resources, path))
                check(Near(Middle(Drawn(graphics, made, watched, view, picture)), Middle(first)), $"{path}: a renderer made again after another was disposed draws the same meshes and materials");
            Pick(resources, watched, view, box, path, check);
            Windows(graphics, resources, watched, view, path, check);
            MadeWhenAsked(graphics.Device.Backend, path, check);
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }

    private static GameWorld World(Handle<Mesh3D> box, Handle<Material> material)
    {
        var world = new GameWorld(new FrameTime(1f / 60));
        world.ModuleOrAdd<Scene3D>();
        world.ModuleOrAdd<Deformations3D>();
        world.Spawn(new Environment3D { AmbientIntensity = 0 });
        world.Spawn(new Transform3D(), MeshInstance3D.Of(box), Material3D.Of(material));
        return world;
    }

    private static SceneRenderer3D Make(GraphicsDevice graphics, ResourceManager resources, GeometryPath3D path)
    {
        var renderer = new SceneRenderer3D(graphics, resources, path);
        new RenderingSettings3D { Quality = Quality3D.Medium, RenderScale = 1 }.ApplyTo(renderer);
        return renderer;
    }

    private static byte[] Drawn(GraphicsDevice graphics, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture, int frames = 24)
    {
        var started = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < frames; frame++) renderer.Render(world, view, new RenderTarget(default, picture, Width, Height, Color4.Black));
        if (Stopwatch.GetElapsedTime(started).TotalSeconds > 1) Console.WriteLine($"  {frames} frames took {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        return Read(graphics, picture);
    }

    private static byte[] Read(GraphicsDevice graphics, Texture picture)
    {
        var pixels = new byte[Width * Height * 4];
        graphics.Device.ReadTexture(picture, pixels);
        return pixels;
    }

    private static void Settle(GraphicsDevice graphics, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture, GeometryPath3D path, Action<bool, string> check)
    {
        const int MostFrames = 2000;
        int Frames()
        {
            var frames = 0;
            while (!renderer.Settled && frames < MostFrames)
            {
                renderer.Render(world, view, new RenderTarget(default, picture, Width, Height, Color4.Black));
                frames++;
            }
            return frames;
        }
        var taken = Frames();
        check(renderer.Settled, $"{path}: a still picture settles, in {taken} frames");
        view.Placed.Position += Vector3.UnitX * 0.2f;
        Drawn(graphics, renderer, world, view, picture, 1);
        check(!renderer.Settled, $"{path}: and is not settled when its camera moved");
        taken = Frames();
        check(renderer.Settled && taken <= renderer.FramesToSettle + 2, $"{path}: but is again after so many frames, {taken}");
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>()) chunk.Column<Transform3D>(0)[0].Position.Y += 0.1f;
        Drawn(graphics, renderer, world, view, picture, 1);
        check(!renderer.Settled, $"{path}: nor when a mesh moved");
        Frames();
        renderer.Disturb();
        check(!renderer.Settled, $"{path}: nor when it is told of a change");
        view.Placed.Position -= Vector3.UnitX * 0.2f;
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>()) chunk.Column<Transform3D>(0)[0].Position.Y -= 0.1f;
    }

    private static void Outline(GraphicsDevice graphics, ResourceManager resources, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture,
                                GeometryPath3D path, Action<bool, string> check)
    {
        var plain = Drawn(graphics, renderer, world, view, picture);
        using var outline = new Outline3D(graphics, resources) { Color = new Vector4(1, 0.6f, 0, 1) };
        var picked = new List<Entity>();
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>()) picked.Add(world.EntityOf(chunk.Entities[0]));
        outline.Draw(picked, view, new RenderTarget(default, picture, Width, Height, null));
        var drawn = Read(graphics, picture);
        Save(drawn, "outline");
        int changed = 0, orange = 0;
        for (var at = 0; at < drawn.Length; at += 4)
        {
            if (Math.Abs(drawn[at] - plain[at]) + Math.Abs(drawn[at + 1] - plain[at + 1]) > 30) changed++;
            if (drawn[at] > 200 && drawn[at + 1] is > 110 and < 230 && drawn[at + 2] < 80) orange++;
        }
        check(orange is > 300 and < 3000, $"{path}: an edge goes round what is picked, {orange} pixels of it");
        check(changed < 4000 && Near(Middle(drawn), Middle(plain)), $"{path}: and the rest of the picture is as it was, {changed} pixels changed");
    }

    private static void Pick(ResourceManager resources, GameWorld world, ViewCamera3D view, Handle<Mesh3D> box, GeometryPath3D path, Action<bool, string> check)
    {
        var picker = new Picker3D(resources);
        var behind = world.Spawn(new Transform3D { Position = -view.Placed.Position, Scale = new Vector3(2) }, MeshInstance3D.Of(box));
        var ray = view.RayThrough(new Vector2(Width, Height) / 2, Width, Height)!.Value;
        var met = new List<Picked3D>();
        picker.PickAt(world, ray.From, ray.Along, met);
        check(met.Count == 2 && met[0].Distance < met[1].Distance && met[1].Entity == behind, $"{path}: a ray meets what it goes through, the nearest first");
        check(Vector3.Dot(met[0].Normal, ray.Along) < 0 && MathF.Abs(MathF.Max(MathF.Abs(met[0].Point.X), MathF.Max(MathF.Abs(met[0].Point.Y), MathF.Abs(met[0].Point.Z))) - 0.5f) < 0.01f,
              $"{path}: where it meets the box's side, and the way out of it {met[0].Point} {met[0].Normal}");
        behind.Get<MeshInstance3D>().Value.Visible = false;
        picker.PickAt(world, ray.From, ray.Along, met);
        check(met.Count == 1, $"{path}: what is hidden is not met");
        check(picker.PickAt(world, new Vector3(0, 10, 0), Vector3.UnitY) is null, $"{path}: nor is what lies behind the ray");
        check(view.PixelOf(Vector3.Zero, Width, Height) is { } middle && Vector2.Distance(middle, new Vector2(Width, Height) / 2) < 0.1f, $"{path}: a point of the world is found on the picture");
        var bounds = picker.BoundsOf(behind)!.Value.Upright;
        check(Vector3.Distance(bounds.High - bounds.Low, new Vector3(2)) < 0.001f, $"{path}: a mesh's box is as large as it is placed");

        const int Many = 100_000, Row = 317;
        for (var at = 0; at < Many; at++) world.Spawn(Transform3D.At(at % Row * 2 - Row, -5, -at / Row * 2f), MeshInstance3D.Of(box));
        for (var time = 0; time < 5; time++) picker.PickAt(world, ray.From, ray.Along, met);
        var started = Stopwatch.GetTimestamp();
        picker.PickAt(world, ray.From, ray.Along, met);
        var taken = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        Console.WriteLine($"  {path}: a ray through {Many} meshes takes {taken:0.0} ms");
        check(taken < 50, $"{path}: a ray through {Many} meshes is quick, {taken:0.0} ms");
    }

    /// <summary>Two hidden windows on the one device, each drawn, given another size, drawn again, and closed.</summary>
    private static void Windows(GraphicsDevice graphics, ResourceManager resources, GameWorld world, ViewCamera3D view, GeometryPath3D path, Action<bool, string> check)
    {
        using var context = Fluxion.Platform.Context.Create();
        Fluxion.Platform.Window Open() => context.CreateWindow(new Fluxion.Platform.WindowOptions { Title = "a tool's panel", Width = 200, Height = 150, Visible = false });
        var (one, other) = (Open(), Open());
        using (var renderer = Make(graphics, resources, path))
        using (var first = new WindowSurface(graphics, (nint)one.NativeHandle, 200, 150))
        using (var second = new WindowSurface(graphics, (nint)other.NativeHandle, 200, 150))
        {
            for (var frame = 0; frame < 6; frame++)
            {
                if (frame == 3) first.Resize(260, 180);
                foreach (var window in (WindowSurface[])[first, second])
                {
                    renderer.Render(world, view, window.Target(Color4.Black));
                    window.Present();
                }
            }
            first.Resize(0, 0);
            check((first.Width, first.Height, second.Width) == (260, 180, 200), $"{path}: two windows are drawn by one device, each of its own size, and one with no inside keeps its last");
        }
    }

    /// <summary>A program that says so has no 3D renderer until something asks for it, and draws with it from then on.</summary>
    private static void MadeWhenAsked(Backend backend, GeometryPath3D path, Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), "fluxion-3d-when-asked");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer3D"]},"rendering_3d":{"made_when_asked":true}}""");
        using var application = new Fluxion.Core.Application.GameApplication(new Fluxion.Core.Application.GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, GraphicsBackend = backend, CapturePath = Path.Combine(folder, "frame.png"),
            Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer3D"], ShowConsole = false,
        });
        application.RunFrame();
        var service = application.Plugins.Service<Graphics3D>();
        check(service.MadeRenderer is null, $"{path}: a renderer made when asked for is not there before");
        check(service.Renderer is { } made && ReferenceEquals(service.MadeRenderer, made) && ReferenceEquals(service.Renderer, made), $"{path}: and is made once, as it is asked for");
        application.RunFrame();
    }

    private static (int R, int G, int B) Middle(byte[] pixels) => Pictures.At(pixels, Width, ((int)Width / 2, (int)Height / 2));
    private static bool IsRed((int R, int G, int B) colour) => colour.R > 90 && colour.R > colour.G * 1.5f && colour.R > colour.B * 1.5f;
    private static bool IsGreen((int R, int G, int B) colour) => colour.G > 90 && colour.G > colour.R * 1.5f && colour.G > colour.B * 1.5f;
    private static int Brightness((int R, int G, int B) colour) => Math.Max(colour.R, Math.Max(colour.G, colour.B));
    private static bool Near((int R, int G, int B) one, (int R, int G, int B) other) => Math.Abs(one.R - other.R) + Math.Abs(one.G - other.G) + Math.Abs(one.B - other.B) <= 12;

    /// <summary>Keeps a picture to be looked at, in the folder FLUXION_TEST_PICTURES names.</summary>
    private static void Save(byte[] pixels, string name)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), Fluxion.Image.Image.EncodePng(pixels, (int)Width, (int)Height));
    }
}
