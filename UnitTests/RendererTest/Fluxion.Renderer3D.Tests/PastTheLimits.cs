// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Worlds with more of something than a frame has room for: the nearest are there, though they came last, and the log says once
/// that others are not.</summary>
static class PastTheLimits
{
    /// <summary>Frames for what is farther to give its place back and what is nearer to take it.</summary>
    private const int Settling = 4;
    /// <summary>Frames for the lists' lengths to be read back twice, which is done now and then.</summary>
    private const int FramesTillSaid = 24;
    private const float Far = 60;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        FogVolumes(graphics, files, path, check);
        Lamps(graphics, files, path, check);
        ToonCharacters(graphics, files, path, check);
        Probes(graphics, files, path, check);
        Geometry(graphics, files, path, check);
        ListRoom(graphics, files, path, check);
        Runs(graphics, files, path, check);
    }

    /// <summary>The place of one of many far things, away from what the camera looks at.</summary>
    private static Vector3 FarPlace(int at) => new(Far + at % 32, 0, -at / 32);

    private static bool SaidOnce(int before) => Log.WarningCount == before + 1;

    private static void FogVolumes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        for (var at = 0; at < FogRenderer3D.MostVolumes; at++) stage.World.Spawn(Transform3D.At(FarPlace(at)), new FogVolume3D { Size = Vector3.One, Density = 0.1f });
        var empty = Middle(stage, stage.Draw(Settling));
        var said = Log.WarningCount;
        stage.World.Spawn(new Transform3D(), new FogVolume3D { Size = new Vector3(2), Density = 3, EmissionColor = Color.White, EmissionIntensity = 1e6f });
        var glowing = Middle(stage, stage.Draw(Settling));
        check(Limit.Above(glowing, empty + 50) && SaidOnce(said), $"{path}: a fog volume before the camera is shown, though as many as there is room for came first ({glowing} against {empty})");
    }

    private static int Middle(Stage stage, byte[] picture) => Pictures.At(picture, stage.Graphics.Width, ((int)stage.Graphics.Width / 2, (int)stage.Graphics.Height / 2)).G;

    private static void Lamps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.Place(stage.Mesh("wall", Mesh3D.Box(new Vector3(4, 4, 0.1f), stage.Colour("white", Vector4.One))), Vector3.Zero);
        stage.World.Spawn(new Environment3D { AmbientIntensity = 0 });
        for (var at = 0; at < LightList.MostBinned; at++) stage.World.Spawn(Transform3D.At(FarPlace(at)), new PointLight3D { Range = 1 });
        var dark = Middle(stage, stage.Draw(Settling));
        var said = Log.WarningCount;
        stage.World.Spawn(Transform3D.At(0, 0, 2), new PointLight3D { Range = 10, Intensity = 1e6f }, new Shadow3D());
        var lit = Middle(stage, stage.Draw(Settling));
        check(Limit.Above(lit, dark + 50) && SaidOnce(said) && stage.Renderer.ShadowViews > 0, $"{path}: a lamp before the wall lights it and casts its shadow, though as many as there is room for came first ({lit} against {dark})");
    }

    private static void ToonCharacters(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Crowd = 24, Slots = ToonRenderer3D.MostCharacters, Shadows = 4;
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        var mesh = stage.Mesh("character", Mesh3D.Sphere(0.3f, 16, 8, stage.Resources.Add("toon", new Material { Name = "toon", Toon = new ToonSurface() })));
        var characters = new Entity[Crowd];
        // The first is the farthest.
        for (var at = 0; at < Crowd; at++)
        {
            characters[at] = stage.World.Spawn(Transform3D.At(0, 0, at - Crowd), new ToonCharacter3D());
            stage.Place(mesh, Vector3.Zero).SetParent(characters[at]);
        }
        stage.World.Spawn(new Transform3D { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -1) }, new DirectionalLight3D());
        var said = Log.WarningCount;
        stage.Draw(Settling);
        (int Slots, int Shadows) NearestWith()
        {
            var (slots, shadows) = (0, 0);
            // Which end of the row is near is where the camera stands.
            var inOrder = stage.Camera.Get<Transform3D>().Value.Position.Z > 0 ? characters.Reverse() : characters;
            foreach (var (place, character) in inOrder.Index())
            {
                var has = stage.Renderer.Toon.PlacesOf(character.Id);
                if (has.Slot && place < Slots) slots++;
                if (has.Shadow && place < Shadows) shadows++;
            }
            return (slots, shadows);
        }
        check(NearestWith() == (Slots, Shadows) && Log.WarningCount == said + 2, $"{path}: of {Crowd} toon characters the nearest have their slots and their own shadows {NearestWith()}");
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0, -Crowd - 5) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) };
        stage.Draw(Settling);
        check(NearestWith() == (Slots, Shadows) && Log.WarningCount == said + 2, $"{path}: and from the other side those nearest there {NearestWith()}");
    }

    private static void Probes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, stage.Colour("white", Vector4.One))), Vector3.Zero);
        var asked = QualityPreset3D.Of(Quality3D.Low) with { ShadowAtlasSize = 1024, MostShadowedLights = 3 };
        stage.Renderer.Use(asked);
        for (var at = 0; at < ProbeRenderer3D.UsualMost; at++) stage.World.Spawn(Transform3D.At(FarPlace(at)), new ReflectionProbe3D { Extents = Vector3.One / 2 });
        var said = Log.WarningCount;
        stage.Draw();
        check(stage.Renderer.Probes!.CapturedWith is { ShadowAtlasSize: 1024, MostShadowedLights: 3, ContactShadowSteps: 4, MostSunCascades: 2, FogCellPixels: 8 },
              $"{path}: a reflection probe is drawn with what the renderer is set to ({stage.Renderer.Probes.CapturedWith})");
        var near = stage.World.Spawn(new Transform3D(), new ReflectionProbe3D { Extents = Vector3.One });
        stage.Draw(Settling);
        check(stage.Renderer.Probes.HasSlot(near.Id) && SaidOnce(said), $"{path}: a reflection probe before the camera has its light, though as many as there is room for came first");
        stage.Renderer.ShadowAtlasSize = 8192;
        stage.Draw();
        check(stage.Renderer.Probes.CapturedWith is { ShadowAtlasSize: 4096 }, $"{path}: but for a shadow atlas larger than a small picture has a use for");
    }

    /// <summary>The lists hold what the instances there are can draw: little for one ball, and enough for a crowd in the very frame it comes in.</summary>
    private static void ListRoom(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Across = 24, Down = 16, Balls = Across * Down;
        const long SmallBytes = 8 << 20;
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.Scene.LodErrorPixels = 0.001f;
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.5f, 64, 32, stage.Colour("white", Vector4.One)));
        var first = stage.Place(ball, Vector3.Zero);
        stage.Draw(Settling);
        var one = stage.Renderer.ListRoom;
        first.Get<Transform3D>().Value.Position.X += 0.1f;
        stage.Draw();
        var moving = stage.Renderer.ListRoom.FullCorners;
        stage.Draw(2);
        check(one.Bytes < SmallBytes && one.FullCorners == 0 && moving == (path == GeometryPath3D.Compute ? one.Drawable.Vertices : 0) && stage.Renderer.ListRoom.FullCorners == 0,
              $"{path}: one ball's lists take {one.Bytes >> 10} KB, and where its corners were is kept while it moves ({moving} of {one.Drawable.Vertices})");
        for (var at = 0; at < Balls; at++) stage.Place(ball, new Vector3(at % Across - Across / 2 + 0.5f, at / Across - Down / 2 + 0.5f, 0));
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0, 24);
        stage.Draw();
        var (asTheyCame, later) = (stage.Renderer.ReadStats(), default(Renderer3DStats));
        stage.Draw(Settling);
        later = stage.Renderer.ReadStats();
        check(asTheyCame.Overflow == 0 && asTheyCame.Clusters >= later.Clusters && later.Clusters > Balls && asTheyCame.Clusters <= stage.Renderer.ListRoom.Drawable.Meshlets,
              $"{path}: a crowd is drawn whole in the frame it comes in: {asTheyCame.Clusters} meshlets, {asTheyCame.Overflow} left out, {later.Clusters} a while after, of {stage.Renderer.ListRoom.Drawable.Meshlets} at the most");
    }

    /// <summary>Many instances of a mesh of many meshlets: the lists grow for them, and where they may not it is said.</summary>
    private static void Geometry(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Across = 32, Down = 24, Balls = Across * Down;
        // As many as the lists are made for before a scene asks for more.
        const uint Width = 1024, Height = 768, FewClusters = 1 << 14;
        using var stage = new Stage(graphics, files, path);
        stage.Scene.LodErrorPixels = 0.001f;
        stage.Renderer.MostListed = stage.Renderer.MostListed with { Clusters = FewClusters };
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.5f, 64, 32, stage.Colour("white", Vector4.One)));
        for (var at = 0; at < Balls; at++) stage.Place(ball, new Vector3(at % Across - Across / 2 + 0.5f, at / Across - Down / 2 + 0.5f, 0));
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, Down);
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = Width, Height = Height, Format = GraphicsDevice.ColorFormat, Usage = Usage.RenderTarget | Usage.Sampled });
        int Shown()
        {
            var picture = stage.DrawInto(target, 24);
            var shown = 0;
            for (var at = 0; at < picture.Length; at += 4)
                if (picture[at] > 0.9f) shown++;
            return shown;
        }
        var said = Log.WarningCount;
        var some = Shown();
        check(SaidOnce(said), $"{path}: a frame with more geometry than its lists may hold says so once");
        stage.Renderer.MostListed = stage.Renderer.MostListed with { Clusters = 1 << 21 };
        var all = Shown();
        // A ball of a metre covers its circle.
        var pixelsAMetre = Height / (2 * MathF.Tan(MathF.PI / 6) * Down);
        var expected = Balls * MathF.PI / 4 * pixelsAMetre * pixelsAMetre;
        Console.WriteLine($"  {path}: {some} pixels of {expected:F0} with {FewClusters} meshlets at the most, {all} with as many as there are, of {stage.Renderer.ReadStats().Clusters}");
        check(Limit.Above(all, expected * 0.95f) && Limit.Below(some, all * 0.9), $"{path}: and many instances of one mesh are all drawn, their lists made longer ({all} pixels of {expected:F0})");
        graphics.Device.Destroy(target);
    }

    /// <summary>One draw takes so many groups at most, a run of meshlets each: it is asked for no more, and what is left out is said once.</summary>
    private static void Runs(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Across = 24, Balls = Across * Across;
        const uint Few = 100;
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.Renderer.MostListed = stage.Renderer.MostListed with { Items = Few };
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.5f, 16, 8, stage.Colour("white", Vector4.One)));
        for (var at = 0; at < Balls; at++) stage.Place(ball, new Vector3(at % Across - Across / 2 + 0.5f, at / Across - Across / 2 + 0.5f, 0));
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, Across);
        var said = Log.WarningCount;
        stage.Draw(FramesTillSaid);
        check(stage.Renderer.MostItemGroups == Few && SaidOnce(said),
              $"{path}: of {Balls} balls one draw asks for {stage.Renderer.MostItemGroups} groups where it may ask for {Few}, and that others are left out is said {Log.WarningCount - said} times");
    }
}
