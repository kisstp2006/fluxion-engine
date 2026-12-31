// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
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
        using var resources = new ResourceManager(files);
        Resources3D.MakeKeepable(resources);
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
                SeesLight(graphics, renderer, lamp, view, picture, path, check);
                UnderASky(graphics, renderer, lamp, view, picture, path, check);
                Outline(graphics, resources, renderer, watched, view, picture, path, check);
                Veil(graphics, resources, renderer, watched, view, picture, path, check);
                Ghosts(graphics, resources, renderer, watched, view, picture, path, check);
            }
            using (var made = Make(graphics, resources, path))
                check(Near(Middle(Drawn(graphics, made, watched, view, picture)), Middle(first)), $"{path}: a renderer made again after another was disposed draws the same meshes and materials");
            OpensInSteps(graphics, resources, watched, view, picture, first, path, check);
            ManyPictures(graphics, resources, box, view, picture, path, check);
            PickFlat(resources, view, path, check);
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
        new RenderingSettings3D { Quality = "medium", RenderScale = 1 }.ApplyTo(renderer);
        return renderer;
    }

    /// <summary>A renderer that opens a time at a go beside one that goes on drawing: both draw what they would alone, and one let go
    /// of half-way leaves the device as it was.</summary>
    private static void OpensInSteps(GraphicsDevice graphics, ResourceManager resources, GameWorld world, ViewCamera3D view, Texture picture, byte[] alone,
                                     GeometryPath3D path, Action<bool, string> check)
    {
        const int FewSteps = 5;
        using var beside = Make(graphics, resources, path);
        using (var opening = SceneRenderer3D.Begin(graphics, resources, path))
        {
            var (steps, goesOn, early) = (0, true, false);
            while (!opening.Continue(TimeSpan.FromMilliseconds(1)))
            {
                early |= opening.Renderer is not null;
                if (opening.IsCompiling) Thread.Sleep(1);
                else if (++steps % FewSteps == 0) goesOn &= IsRed(Middle(Drawn(graphics, beside, world, view, picture, 1)));
            }
            check(steps > FewSteps && !early, $"{path}: a renderer opens a time at a go, in {steps} steps, and is not given out before it is there");
            check(goesOn, $"{path}: another goes on drawing meanwhile");
            using var opened = opening.Renderer!;
            new RenderingSettings3D { Quality = "medium", RenderScale = 1 }.ApplyTo(opened);
            var drawn = Middle(Drawn(graphics, opened, world, view, picture));
            check(Near(drawn, Middle(alone)), $"{path}: and it draws what one made at once does {drawn}");
            check(opening.Continue(TimeSpan.Zero), $"{path}: once open it stays so");
        }
        using (var given = SceneRenderer3D.Begin(graphics, resources, path))
            for (var steps = 0; steps < FewSteps;)
                if (!given.Continue(TimeSpan.Zero) && !given.IsCompiling) steps++;
        using (SceneRenderer3D.Begin(graphics, resources, path)) { }
        check(Near(Middle(Drawn(graphics, beside, world, view, picture)), Middle(alone)), $"{path}: one let go of before it was there leaves the others drawing");
        using var atOnce = SceneRenderer3D.Begin(graphics, resources, path);
        check(atOnce.Continue(Timeout.InfiniteTimeSpan) && atOnce.Renderer is not null, $"{path}: and one with no end of time is there at once");
        atOnce.Renderer?.Dispose();
        if (graphics.Device.Backend == Backend.D3D11) FailsToOpen(graphics, resources, check);
    }

    /// <summary>A renderer this device cannot have says so each time it is asked for, and is never given out.</summary>
    private static void FailsToOpen(GraphicsDevice graphics, ResourceManager resources, Action<bool, string> check)
    {
        using var opening = SceneRenderer3D.Begin(graphics, resources, GeometryPath3D.MeshShaders);
        for (var ask = 0; ask < 2; ask++)
        {
            var isSaid = false;
            try
            {
                opening.Continue(Timeout.InfiniteTimeSpan);
            }
            catch (NotSupportedException)
            {
                isSaid = true;
            }
            check(isSaid && opening.Renderer is null, $"a renderer that cannot be made says so, asked {ask + 1} times");
        }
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
        check(!renderer.Settled && renderer.QuietFrames == 0, $"{path}: and is not settled when its camera moved");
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

    /// <summary>A settled picture does not stay so when what lights it, or how it is shown, is changed.</summary>
    private static void SeesLight(GraphicsDevice graphics, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture, GeometryPath3D path, Action<bool, string> check)
    {
        void Noticed(string what, Action change)
        {
            for (var frame = 0; frame < 2000 && !renderer.Settled; frame++) Drawn(graphics, renderer, world, view, picture, 1);
            Drawn(graphics, renderer, world, view, picture, 1);
            check(renderer.Settled, $"{path}: a still world stays settled, before {what}");
            change();
            Drawn(graphics, renderer, world, view, picture, 1);
            check(!renderer.Settled, $"{path}: a picture is not settled after {what}");
        }
        Drawn(graphics, renderer, world, view, picture, 1);
        Noticed("its light changed", () =>
        {
            foreach (var chunk in world.Entities.Query<DirectionalLight3D>()) chunk.Column<DirectionalLight3D>(0)[0].Illuminance *= 0.5f;
        });
        Noticed("its light turned", () =>
        {
            foreach (var chunk in world.Entities.Query<Transform3D, DirectionalLight3D>()) chunk.Column<Transform3D>(0)[0].Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 3);
        });
        Noticed("its environment changed", () =>
        {
            foreach (var chunk in world.Entities.Query<Environment3D>()) chunk.Column<Environment3D>(0)[0].Contrast = 1.2f;
        });
        var sky = world.Spawn(new Sky3D { CloudCoverage = 0.3f });
        Noticed("the clouds of its sky changed", () =>
        {
            foreach (var chunk in world.Entities.Query<Sky3D>()) chunk.Column<Sky3D>(0)[0].CloudScale *= 2;
        });
        sky.Despawn();
        MeshInstance3D shape = default;
        foreach (var chunk in world.Entities.Query<MeshInstance3D>()) shape = chunk.Column<MeshInstance3D>(0)[0];
        var further = world.Spawn(new Transform3D(), shape);
        Noticed("one of its things went", further.Despawn);
        Noticed("another way to show it", () => view.DebugView = DebugView3D.Unlit);
        Noticed("being lit again", () => view.DebugView = DebugView3D.None);
        Noticed("settings given to its renderer", () => new RenderingSettings3D().ApplyTo(renderer));
    }

    /// <summary>A sky with clouds comes to rest too where the world's time stands still, and not while the wind moves them.</summary>
    private static void UnderASky(GraphicsDevice graphics, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture, GeometryPath3D path, Action<bool, string> check)
    {
        const int MostFrames = 2000;
        world.Spawn(new Sky3D());
        var frames = 0;
        do Drawn(graphics, renderer, world, view, picture, 1);
        while (!renderer.Settled && ++frames < MostFrames);
        check(renderer.Settled, $"{path}: a picture under a sky with clouds settles, in {frames} frames");
        for (var frame = 0; frame < renderer.FramesToSettle; frame++)
        {
            Drawn(graphics, renderer, world, view, picture, 1);
            if (!renderer.Settled) break;
        }
        check(renderer.Settled, $"{path}: and stays so");
        GoesOn(renderer.FramesToSettle);
        check(!renderer.Settled, $"{path}: not while time goes on and the wind moves its clouds");
        foreach (var chunk in world.Entities.Query<Sky3D>()) chunk.Column<Sky3D>(0)[0].CloudWindSpeed = 0;
        frames = 0;
        do GoesOn(1);
        while (!renderer.Settled && ++frames < MostFrames);
        check(renderer.Settled, $"{path}: where no wind blows it settles though time goes on, in {frames} frames");
        GoesOn(renderer.FramesToSettle);
        check(renderer.Settled, $"{path}: and stays so");
        var fewer = Read(graphics, picture);
        foreach (var chunk in world.Entities.Query<Sky3D>()) chunk.Column<Sky3D>(0)[0].CloudCoverage = 0.8f;
        Drawn(graphics, renderer, world, view, picture, 1);
        check(!renderer.Settled, $"{path}: until its clouds are others");
        const int Soon = 40, Late = 240;
        var soon = Drawn(graphics, renderer, world, view, picture, Soon);
        var late = Drawn(graphics, renderer, world, view, picture, Late);
        var kept = Apart(soon, late) / Apart(fewer, late);
        check(Limit.AtMost(kept, 0.2), $"{path}: other clouds are seen as they are after {Soon} frames, and not mixed with how they were ({kept:P0} of the change still to come)");
        Backdrop(graphics, renderer, world, view, picture, path, check);

        void GoesOn(int frames)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                world.Look(1 / 60f);
                Drawn(graphics, renderer, world, view, picture, 1);
            }
        }
    }

    /// <summary>How far two pictures are from each other, on the mean.</summary>
    private static double Apart(byte[] one, byte[] other)
    {
        long sum = 0;
        for (var at = 0; at < one.Length; at++) sum += Math.Abs(one[at] - other[at]);
        return (double)sum / one.Length;
    }

    /// <summary>A colour of the tool's own behind a world with a sky, which goes on lighting it.</summary>
    private static void Backdrop(GraphicsDevice graphics, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture, GeometryPath3D path, Action<bool, string> check)
    {
        (int, int) corner = (4, 4);
        var before = Drawn(graphics, renderer, world, view, picture);
        view.Backdrop = new Color(0.2f, 0.6f, 0.4f);
        Drawn(graphics, renderer, world, view, picture, 1);
        check(!renderer.Settled, $"{path}: a picture with another backdrop has not settled");
        var alone = Drawn(graphics, renderer, world, view, picture);
        Save(alone, "backdrop");
        check(Pictures.At(alone, Width, corner) == (51, 153, 102), $"{path}: behind all is the tool's own colour, as it was given {Pictures.At(alone, Width, corner)}");
        check(Near(Middle(alone), Middle(before)), $"{path}: and the sky lights what is before it as it did {Middle(alone)}, {Middle(before)}");
        view.Backdrop = null;
        var again = Drawn(graphics, renderer, world, view, picture);
        check(Near(Pictures.At(again, Width, corner), Pictures.At(before, Width, corner)), $"{path}: without one the sky is there again {Pictures.At(again, Width, corner)}, {Pictures.At(before, Width, corner)}");
    }

    /// <summary>More pictures than a renderer's table begins with, in a renderer and in one made after it: those
    /// placed before the table grew are drawn as those after it.</summary>
    private static void ManyPictures(GraphicsDevice graphics, ResourceManager resources, Handle<Mesh3D> box, ViewCamera3D view, Texture picture, GeometryPath3D path, Action<bool, string> check)
    {
        // A table of pictures grows past 2048. Without one they are layers of a texture, made with room for twice as many as there
        // are and no more than the device has.
        var hasTable = (graphics.Device.Caps.Features & Features.Bindless) != 0;
        var most = (int)graphics.Device.Caps.Limits.MaxTextureLayers;
        var many = hasTable ? 2200 : most / 2 + 100;
        const int Side = 256;
        var texels = new byte[Side * Side * 4];
        for (var at = 0; at < texels.Length; at += 4) (texels[at], texels[at + 3]) = (220, 255);
        var red = resources.Add("red picture", Picture.FromRgba(Side, Side, texels));
        var world = World(box, resources.Add("pictured red", new Material { Picture = red }));
        var first = Entity.None;
        foreach (var chunk in world.Entities.Query<MeshInstance3D>()) first = world.EntityOf(chunk.Entities[0]);

        void Draws(SceneRenderer3D renderer, bool isRed, string what)
        {
            var middle = Middle(Drawn(graphics, renderer, world, view, picture, 12));
            check(isRed ? IsRed(middle) : IsGreen(middle), $"{path}: {what} {middle}");
        }
        // Solid ones are alike in every texel: they share a layer's bytes, or two thousand would take most of a gigabyte.
        var green = MaterialTable.LayerOf(Picture.Solid(0, 200, 0), MaterialTable.DefaultLayerSide);
        void Add(int from, int to)
        {
            for (var at = from; at < to; at++)
            {
                var own = Picture.Solid(0, 200, (byte)(at & 15));
                own.Layer = green;
                world.Spawn(Transform3D.At(at % 50 - 25, -20, -at / 50) with { Scale = new Vector3(0.1f) }, MeshInstance3D.Of(box),
                            Material3D.Of(resources.Add($"pictured {at}", new Material { Picture = resources.Add($"green {at}", own) })));
            }
        }
        using (var renderer = Make(graphics, resources, path))
        {
            Draws(renderer, true, "a pictured surface is drawn");
            using (var beside = Make(graphics, resources, path)) Draws(beside, true, "and by a second renderer");
            Add(0, many);
            Draws(renderer, true, "and is as it was after so many more that the table of pictures grew");
            var last = resources.Add("last", new Material { Picture = resources.Add("last picture", Picture.Solid(0, 200, 0)) });
            first.Get<Material3D>().Value.Material = last;
            Draws(renderer, false, "a picture placed after the table grew is drawn");
            if (!hasTable)
            {
                Add(many, most);
                Draws(renderer, false, "and is still where the device has no layers left for more");
                first.Get<Material3D>().Value.Material = resources.Load<Material>($"pictured {most - 1}");
                var middle = Middle(Drawn(graphics, renderer, world, view, picture, 12));
                check(middle.R > 90 && !IsRed(middle) && !IsGreen(middle), $"{path}: a picture there is no layer for is drawn white {middle}");
                first.Get<Material3D>().Value.Material = last;
            }
        }
        using var made = Make(graphics, resources, path);
        Draws(made, false, "and by a renderer made after both were gone, its table grown too");
    }

    /// <summary>Sprites under a pointer, turned as they stand or to the camera, before and behind a mesh.</summary>
    private static void PickFlat(ResourceManager resources, ViewCamera3D view, GeometryPath3D path, Action<bool, string> check)
    {
        var picker = new Picker3D(resources);
        var world = World(resources.Load<Mesh3D>("box"), default);
        var shown = resources.Add("sprite", Picture.FromRgba(100, 50, new byte[100 * 50 * 4]));
        var toward = Vector3.Normalize(view.Placed.Position);
        var facing = world.Spawn(new Transform3D { Position = toward * 1.5f }, Sprite3D.Of(shown) with { Billboard = Billboard3D.Enabled });
        var flat = world.Spawn(new Transform3D { Position = -toward * 2, Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.3f) }, Sprite3D.Of(shown, 0.02f));
        var met = new List<Picked3D>();
        var middle = new Vector2(Width, Height) / 2;
        picker.PickAt(world, view, middle, Width, Height, met);
        check(met.Count == 3 && met[0].Entity == facing && met[2].Entity == flat, $"{path}: sprites are met with the meshes, the nearest first ({met.Count})");
        check(met.All(picked => Vector3.Dot(picked.Normal, view.Placed.Position - picked.Point) > 0), $"{path}: each on the side that is seen");
        // The sprite that faces the camera is a metre wide and half as high.
        var up = Vector3.Transform(Vector3.UnitY, view.Placed.Rotation);
        bool At(Vector3 off)
        {
            picker.PickAt(world, view, view.PixelOf(toward * 1.5f + off, Width, Height)!.Value, Width, Height, met);
            return met.Any(picked => picked.Entity == facing);
        }
        check(At(up * 0.23f) && !At(up * 0.27f), $"{path}: and only where they are");
        check(picker.BoundsOf(flat) is { } bounds && Vector3.Distance(bounds.High - bounds.Low, new Vector3(2, 1, 0)) < 1e-4f, $"{path}: a sprite's box is told {picker.BoundsOf(flat)}");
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
        var nothing = world.Spawn(new Transform3D(), MeshInstance3D.Of(resources.Add("nothing", new Mesh3D([], [], [], [], []))));
        outline.Draw([nothing, Entity.None], view, new RenderTarget(default, picture, Width, Height, null));
        check(new Picker3D(resources).PickAt(world, Vector3.UnitZ * 9, -Vector3.UnitZ) is { } met && met.Entity != nothing, $"{path}: a mesh of no triangles is neither outlined nor met");
        nothing.Despawn();
        SeveralShapes(graphics, resources, renderer, world, view, picture, outline, path, check);
    }

    /// <summary>A veil lies over all but what is worked at, and over what stands before that.</summary>
    private static void Veil(GraphicsDevice graphics, ResourceManager resources, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture,
                             GeometryPath3D path, Action<bool, string> check)
    {
        const int NearColour = 12;
        var blue = new Vector4(0, 0, 1, 0.75f);
        using var veil = new Veil3D(graphics, resources) { Color = blue };
        List<Entity> worked = [];
        foreach (var chunk in world.Entities.Query<Transform3D, MeshInstance3D>()) worked.Add(world.EntityOf(chunk.Entities[0]));
        var (wanted, depth) = (renderer.DepthWanted, renderer.CreatePictureDepth(Width, Height));
        (renderer.DepthWanted, renderer.DepthInto) = (true, depth);
        var (forward, right) = (Vector3.Transform(-Vector3.UnitZ, view.Placed.Rotation), Vector3.Transform(Vector3.UnitX, view.Placed.Rotation));
        // It hides the right half of what is worked at.
        var before = view.Placed.Position + forward * 1.2f + right * 0.3f;
        var screen = world.Spawn(Transform3D.At(before) with { Rotation = view.Placed.Rotation }, MeshInstance3D.Of(resources.Add("screen", Mesh3D.Box(new Vector3(0.6f, 0.4f, 0.01f)))));
        try
        {
            var plain = Drawn(graphics, renderer, world, view, picture);
            veil.Draw(worked, view, new RenderTarget(default, picture, Width, Height, null), depth);
            var drawn = Read(graphics, picture);
            Save(drawn, "veil");
            check(Same(-20, 0), $"{path}: what is worked at is seen as it is");
            check(Veiled(20, 0) && Veiled(-150, -110), $"{path}: a veil lies over all else, and over what stands before it");
            veil.Draw([screen], view, new RenderTarget(default, picture, Width, Height, null), depth);
            Drawn(graphics, renderer, world, view, picture);
            veil.Draw([], view, new RenderTarget(default, picture, Width, Height, null), depth);
            drawn = Read(graphics, picture);
            check(Same(-150, -110), $"{path}: with nothing to work at there is no veil");

            int At(int x, int y) => (((int)Height / 2 + y) * (int)Width + (int)Width / 2 + x) * 4;
            bool Same(int x, int y) => Enumerable.Range(At(x, y), 3).All(at => Math.Abs(drawn[at] - plain[at]) <= NearColour);
            bool Veiled(int x, int y) => Enumerable.Range(0, 3).All(part => Math.Abs(drawn[At(x, y) + part] - (plain[At(x, y) + part] * (1 - blue.W) + blue[part] * blue.W * byte.MaxValue)) <= NearColour);
        }
        finally
        {
            screen.Despawn();
            (renderer.DepthWanted, renderer.DepthInto) = (wanted, default);
            graphics.Device.Destroy(depth);
        }
    }

    /// <summary>Things are seen faintly where they stood, also one that bends, and an edge goes round a bent one where it is.</summary>
    private static void Ghosts(GraphicsDevice graphics, ResourceManager resources, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture,
                               GeometryPath3D path, Action<bool, string> check)
    {
        const int Near = 6, LeastTurned = 25, Many = 60, Figures = 5;
        const double MostTime = 1;
        var (wanted, depth) = (renderer.DepthWanted, renderer.CreatePictureDepth(Width, Height));
        (renderer.DepthWanted, renderer.DepthInto) = (true, depth);
        var (forward, right, up) = (Turned(-Vector3.UnitZ), Turned(Vector3.UnitX), Turned(Vector3.UnitY));
        var middle = view.Placed.Position + forward * 2;
        var target = new RenderTarget(default, picture, Width, Height, null);
        var (box, solid) = (Mesh3D.Box(new Vector3(0.2f)), resources.Add("ghosted cube", Mesh3D.Box(new Vector3(0.2f))));
        var cube = world.Spawn(Transform3D.At(middle - right * 0.6f), MeshInstance3D.Of(solid));
        var bent = world.Spawn(Transform3D.At(middle), MeshInstance3D.Of(resources.Add("bent cube", new Mesh3D(box.Positions, box.Normals, box.Uvs, box.Indices, box.Surfaces)
        {
            Joints = new ushort[box.VertexCount * 4], Weights = [.. Enumerable.Repeat(Vector4.UnitX, box.VertexCount)],
        })));
        var deformations = world.ModuleOrAdd<Deformations3D>();
        using var ghosts = new Ghosts3D(graphics, resources);
        try
        {
            // Whoever bends things is asked for it, though no frame went by.
            var lift = 0.5f;
            void Bend() => deformations.Bones(bent.Id, 1)[0] = Matrix4x4.CreateTranslation(up * lift);
            deformations.Asked += Bend;
            using var before = ghosts.Take([cube, bent]);
            cube.Get<Transform3D>().Value.Position = middle + right * 0.6f;
            lift = -0.5f;
            Bend();
            world.Look();
            var plain = Drawn(graphics, renderer, world, view, picture);
            ghosts.Draw([(before, new Vector4(0, 0, 1, 0.8f))], view, target, depth);
            var drawn = Read(graphics, picture);
            Save(drawn, "ghosts");
            check(Bluer(middle - right * 0.6f) > LeastTurned, $"{path}: a thing is seen where it stood ({Bluer(middle - right * 0.6f)})");
            check(Bluer(middle + up * 0.5f) > LeastTurned, $"{path}: and one that bends as it was bent then ({Bluer(middle + up * 0.5f)})");
            check(Math.Abs(Bluer(middle + right * 0.6f)) < Near && Math.Abs(Bluer(middle - up * 0.5f)) < Near, $"{path}: where they stand now they are as they were");

            // It stands before both.
            var screen = world.Spawn(Transform3D.At(view.Placed.Position + forward) with { Rotation = view.Placed.Rotation }, MeshInstance3D.Of(resources.Add("ghosts screen", Mesh3D.Box(new Vector3(2, 2, 0.01f)))));
            world.Look();
            plain = Drawn(graphics, renderer, world, view, picture);
            ghosts.Draw([(before, new Vector4(0, 0, 1, 0.8f))], view, target, depth);
            drawn = Read(graphics, picture);
            check(Math.Abs(Bluer(middle - right * 0.6f)) < Near && Math.Abs(Bluer(middle + up * 0.5f)) < Near, $"{path}: what stands before them hides them");
            screen.Despawn();

            world.Look();
            plain = Drawn(graphics, renderer, world, view, picture);
            using (var outline = new Outline3D(graphics, resources) { Color = new Vector4(0, 0, 1, 1) }) outline.Draw([bent], view, target);
            drawn = Read(graphics, picture);
            check(Edge(middle - up * 0.5f) > 0 && Edge(middle) == 0, $"{path}: the edge of one that bends goes round it as it is bent ({Edge(middle - up * 0.5f)}, {Edge(middle)})");

            // A figure of many parts, several times over.
            List<Entity> parts = [.. Enumerable.Range(0, Many).Select(at => world.Spawn(Transform3D.At(middle + right * (at * 0.01f)), MeshInstance3D.Of(solid)))];
            world.Look();
            Ghost3D[] many = [.. Enumerable.Range(0, Figures).Select(_ => ghosts.Take(parts))];
            (Ghost3D, Vector4)[] all = [.. many.Select(ghost => (ghost, Vector4.One))];
            ghosts.Draw(all, view, target, depth);
            var time = Least(20, () => ghosts.Draw(all, view, target, depth));
            check(time < MostTime, $"{path}: {Figures} figures of {Many} parts are drawn in {time:0.00} ms");
            foreach (var ghost in many) ghost.Dispose();
            foreach (var part in parts) part.Despawn();

            int At(Vector3 place) => view.PixelOf(place, Width, Height) is { } at ? ((int)at.Y * (int)Width + (int)at.X) * 4 : 0;
            int Bluer(Vector3 place) => drawn[At(place) + 2] - plain[At(place) + 2] - (drawn[At(place)] - plain[At(place)]);
            int Edge(Vector3 place)
            {
                const int Around = 24;
                var found = 0;
                for (var y = -Around; y <= Around; y++)
                    for (var x = -Around; x <= Around; x++)
                    {
                        var at = At(place) + (y * (int)Width + x) * 4;
                        if (drawn[at + 2] > 240 && drawn[at] < 15 && plain[at + 2] < 240) found++;
                    }
                return found;
            }
        }
        finally
        {
            cube.Despawn();
            bent.Despawn();
            (renderer.DepthWanted, renderer.DepthInto) = (wanted, default);
            graphics.Device.Destroy(depth);
        }

        Vector3 Turned(Vector3 way) => Vector3.Transform(way, view.Placed.Rotation);
        static double Least(int times, Action work)
        {
            var least = double.MaxValue;
            for (var time = 0; time < times; time++)
            {
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                work();
                least = Math.Min(least, System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }
            return least;
        }
    }

    /// <summary>Things of two shapes, each outlined where it stands, once though it is chosen twice, and ten thousand quickly.</summary>
    private static void SeveralShapes(GraphicsDevice graphics, ResourceManager resources, SceneRenderer3D renderer, GameWorld world, ViewCamera3D view, Texture picture,
                                      Outline3D outline, GeometryPath3D path, Action<bool, string> check)
    {
        const int Many = 10_000, LeastOfEdge = 20, Around = 40, MostTime = 60;
        Handle<Mesh3D> cube = resources.Add("small cube", Mesh3D.Box(new Vector3(0.3f))), slab = resources.Add("slab", Mesh3D.Box(new Vector3(0.4f, 0.1f, 0.3f)));
        var (forward, right) = (Vector3.Transform(-Vector3.UnitZ, view.Placed.Rotation), Vector3.Transform(Vector3.UnitX, view.Placed.Rotation));
        var middle = view.Placed.Position + forward * 4;
        (Vector3 Place, Handle<Mesh3D> Mesh)[] wanted = [(middle - right, cube), (middle, slab), (middle + right, cube)];
        List<Entity> things = [.. wanted.Select(each => world.Spawn(Transform3D.At(each.Place.X, each.Place.Y, each.Place.Z), MeshInstance3D.Of(each.Mesh)))];
        Drawn(graphics, renderer, world, view, picture);
        outline.Draw([.. things, things[0]], view, new RenderTarget(default, picture, Width, Height, null));
        var drawn = Read(graphics, picture);
        Save(drawn, "outline-several");
        var seen = CameraView3D.From(view.Lens, view.Placed, Width, Height, 0).PlainViewProjection;
        foreach (var (place, _) in wanted)
        {
            var clip = Vector4.Transform(new Vector4(place, 1), seen);
            var (atX, atY, orange) = ((int)((clip.X / clip.W + 1) / 2 * Width), (int)((1 - clip.Y / clip.W) / 2 * Height), 0);
            for (var y = Math.Max(atY - Around, 0); y < Math.Min(atY + Around, (int)Height); y++)
                for (var x = Math.Max(atX - Around, 0); x < Math.Min(atX + Around, (int)Width); x++)
                {
                    var pixel = (y * (int)Width + x) * 4;
                    if (drawn[pixel] > 200 && drawn[pixel + 1] is > 110 and < 230 && drawn[pixel + 2] < 80) orange++;
                }
            check(orange > LeastOfEdge, $"{path}: each of several is outlined where it stands, {orange} pixels at {atX}, {atY}");
        }
        for (var index = things.Count; index < Many; index++) things.Add(world.Spawn(Transform3D.At(index % 100 - 50, -5, -index / 100), MeshInstance3D.Of(cube)));
        var best = double.MaxValue;
        for (var time = 0; time < 5; time++)
        {
            var started = Stopwatch.GetTimestamp();
            outline.Draw(things, view, new RenderTarget(default, picture, Width, Height, null));
            best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
        check(best < MostTime, $"{path}: {Many} things are outlined in {best:0.0} ms");
        foreach (var thing in things) thing.Despawn();
    }

    private static void Pick(ResourceManager resources, GameWorld world, ViewCamera3D view, Handle<Mesh3D> box, GeometryPath3D path, Action<bool, string> check)
    {
        var picker = new Picker3D(resources);
        var behind = world.Spawn(new Transform3D { Position = -view.Placed.Position, Scale = new Vector3(2) }, MeshInstance3D.Of(box));
        var ray = view.RayThrough(new Vector2(Width, Height) / 2, Width, Height)!.Value;
        var met = new List<Picked3D>();
        var sorted = picker.Ready(world, ray.From, ray.Along);
        check(sorted.Wait(TimeSpan.FromSeconds(10)) && picker.Ready(world, ray.From, ray.Along).IsCompleted, $"{path}: the meshes a ray could meet are sorted beside the game, and once");
        picker.PickAt(world, ray.From, ray.Along, met);
        check(met.Count == 2 && met[0].Distance < met[1].Distance && met[1].Entity == behind, $"{path}: a ray meets what it goes through, the nearest first");
        check(Vector3.Dot(met[0].Normal, ray.Along) < 0 && MathF.Abs(MathF.Max(MathF.Abs(met[0].Point.X), MathF.Max(MathF.Abs(met[0].Point.Y), MathF.Abs(met[0].Point.Z))) - 0.5f) < 0.01f,
              $"{path}: where it meets the box's side, and the way out of it {met[0].Point} {met[0].Normal}");
        behind.Get<MeshInstance3D>().Value.Visible = false;
        picker.PickAt(world, ray.From, ray.Along, met);
        check(met.Count == 1, $"{path}: what is hidden is not met");
        check(picker.PickAt(world, new Vector3(0, 10, 0), Vector3.UnitY) is null, $"{path}: nor is what lies behind the ray");
        var nearest = picker.PickAt(world, ray.From, ray.Along)!.Value;
        check(picker.PickAt(nearest.Entity, ray.From, ray.Along) is { } alone && alone == nearest && picker.PickAt(nearest.Entity, ray.From, -ray.Along) is null, $"{path}: one thing asked alone is met where it is in the world, and no other is");
        check(view.PixelOf(Vector3.Zero, Width, Height) is { } middle && Vector2.Distance(middle, new Vector2(Width, Height) / 2) < 0.1f, $"{path}: a point of the world is found on the picture");
        var bounds = picker.BoundsOf(behind)!.Value.Upright;
        var leaning = new Box3D(new(-1, 0, -3), new(2, 1, 0.5f), new() { Position = new(4, -5, 6), Rotation = Quaternion.CreateFromYawPitchRoll(0.7f, -1.1f, 2.3f), Scale = new(2, -0.5f, 3) });
        var corners = Enumerable.Range(0, 8).Select(leaning.Corner).ToArray();
        check(Vector3.Distance(leaning.Upright.Low, corners.Aggregate(Vector3.Min)) < 1e-4f && Vector3.Distance(leaning.Upright.High, corners.Aggregate(Vector3.Max)) < 1e-4f, "an upright box goes round the corners of a leaning one");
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
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer2D","Renderer3D"]},"rendering_3d":{"made_when_asked":true}}""");
        using var application = new Fluxion.Core.Application.GameApplication(new Fluxion.Core.Application.GameApplicationOptions
        {
            // Vulkan has no device in software.
            Backend = Fluxion.Platform.Backend.None, GraphicsBackend = backend, SoftwareCapture = backend != Backend.Vulkan, CapturePath = Path.Combine(folder, "frame.png"),
            Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Renderer3D"], ShowConsole = false,
        });
        application.RunFrame();
        var service = application.Plugins.Service<Graphics3D>();
        check(service.MadeRenderer is null, $"{path}: a renderer made when asked for is not there before");
        check(service.Renderer is { } made && ReferenceEquals(service.MadeRenderer, made) && ReferenceEquals(service.Renderer, made), $"{path}: and is made once, as it is asked for");
        application.RunFrame();

        // A world no state made, readied by the plugins as one of the game's is.
        var world = new GameWorld(new FrameTime(1f / 60));
        application.Plugins.AddSystemsTo(world);
        var label = world.Spawn(new Transform3D(), new Text3D());
        label.SetText("Hello");
        var view = new ViewCamera3D { Placed = Transform3D.At(0, 0, 2) };
        var met = new List<Picked3D>();
        service.Picker.PickAt(world, view, new Vector2(Width, Height) / 2, Width, Height, met);
        check(met is [{ Distance: > 1.9f and < 2.1f }] && met[0].Entity == label, $"{path}: a label of any world is met where its words are");
        var box = service.Picker.BoundsOf(label)!.Value.Upright;
        check(box.High.X - box.Low.X > box.High.Y - box.Low.Y && box.Low.X < 0, $"{path}: and its box is as wide as they are {box}");
        service.Picker.PickAt(world, view, new Vector2(2, 2), Width, Height, met);
        check(met.Count == 0, $"{path}: and nowhere else");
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
