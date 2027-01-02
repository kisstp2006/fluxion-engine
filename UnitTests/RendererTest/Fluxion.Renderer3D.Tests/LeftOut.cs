// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What a frame leaves out because no one would see it, and what a game leaves out because it says so: things behind a wall, levels
/// of detail finer than asked, things too far off, lamps that reach no surface of a tile and the code a plain surface needs none of. What
/// only saves time leaves the picture as it is.</summary>
static class LeftOut
{
    private const int Settled = 3, Behind = 24;
    private const float Range = 10, Nearer = 8, Farther = 12;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        BehindAWall(graphics, files, path, check);
        FinerAndCoarser(graphics, files, path, check);
        FarOff(graphics, files, path, check);
        SamePicture(graphics, files, path, check);
        SamePictureThrough(graphics, files, path, check);
        SameWithJustWhatIsThere(graphics, files, path, check);
        OneIsReadiedAtATime(graphics, check);
        Dispersed(graphics, files, path, check);
    }

    private static void BehindAWall(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Place(stage.Mesh("wall", Mesh3D.Box(new Vector3(30, 30, 0.2f), stage.Colour("wall", new Vector4(0.8f, 0.3f, 0.2f, 1)))), Vector3.Zero);
        var ball = stage.Mesh("ball", Mesh3D.Sphere(0.4f, 32, 16, stage.Colour("ball", Vector4.One)));
        for (var at = 0; at < Behind; at++) stage.Place(ball, new Vector3(at % 6 - 2.5f, at / 6 - 1.5f, -3));
        var picture = stage.Draw(Settled);
        var culled = stage.Renderer.ReadStats();
        stage.Renderer.OcclusionCulling = false;
        var whole = stage.Draw(Settled);
        var drawn = stage.Renderer.ReadStats();
        check(culled.InstancesSeen == 1 && drawn.InstancesSeen == Behind + 1, $"{path}: of {Behind} balls behind a wall {culled.InstancesSeen - 1} are drawn, and all {drawn.InstancesSeen - 1} where hidden things are not looked for");
        check(Pictures.Differing(picture, whole) == 0, $"{path}: and the picture is the same");
    }

    private static void FinerAndCoarser(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, 192, 96, stage.Colour("white", Vector4.One))), Vector3.Zero);
        stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, Farther);
        int Seen(float scale)
        {
            stage.Renderer.DetailScale = scale;
            stage.Draw(Settled);
            return stage.Renderer.ReadStats().MeshletsSeen;
        }
        var (coarse, usual, fine) = (Seen(0.25f), Seen(1), Seen(4));
        check(coarse < usual && usual < fine, $"{path}: a ball is drawn from more meshlets the finer its detail is asked: {coarse}, {usual} and {fine}");
        stage.Renderer.DetailScale = 1;
        stage.Scene.LodErrorPixels = 0.25f;
        stage.Draw(Settled);
        check(stage.Renderer.ReadStats().MeshletsSeen == fine, $"{path}: four times as fine is a quarter of the world's own error");
    }

    /// <summary>A solid thing and one seen through, each nearer and farther than it says it is seen, and as another distance is asked of all.</summary>
    private static void FarOff(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var isSolid in (bool[])[true, false])
        {
            using var stage = new Stage(graphics, files, path);
            stage.Scene.DebugView = DebugView3D.None;
            var glowing = stage.Resources.Add("glowing", new Material { Unlit = true, Color = new Vector4(0, 1, 0, isSolid ? 1 : 0.5f), AlphaMode = isSolid ? AlphaMode3D.Opaque : AlphaMode3D.Blend });
            var thing = stage.Place(stage.Mesh("thing", Mesh3D.Sphere(1, 32, 16, glowing)), Vector3.Zero);
            var what = $"{path}: {(isSolid ? "a solid thing" : "a thing seen through")}";
            bool Shown(float away, float from, float to, float scale = 1)
            {
                (thing.Get<MeshInstance3D>().Value.VisibleFrom, thing.Get<MeshInstance3D>().Value.VisibleTo) = (from, to);
                stage.Renderer.DrawDistance = scale;
                stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, away);
                var picture = stage.Draw(Settled);
                return picture[(int)(graphics.Height / 2 * graphics.Width + graphics.Width / 2) * 4 + 1] > 40;
            }
            check(Shown(Farther, 0, 0), $"{what} is seen from any distance as it starts");
            check(Shown(Nearer, 0, Range) && !Shown(Farther, 0, Range), $"{what} seen up to {Range} m is there at {Nearer} m and not at {Farther} m");
            check(!Shown(Nearer, Range, 0) && Shown(Farther, Range, 0), $"{what} seen from {Range} m on is not there at {Nearer} m and is at {Farther} m");
            check(Shown(Farther, 0, Range, 2) && !Shown(Nearer, 0, Range, 0.5f), $"{what} is seen twice as far, and half as far, where that is asked of all");
        }
    }

    /// <summary>A plain, a varnished and an OpenPBR ball in the light of many small lamps, lit as usual and without what saves time.</summary>
    private static void SamePicture(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        var materials = new[]
        {
            new Material { Color = new Vector4(0.7f, 0.2f, 0.2f, 1), Roughness = 0.4f },
            new Material { Color = new Vector4(0.2f, 0.7f, 0.2f, 1), Roughness = 0.6f, Clearcoat = 1, ClearcoatRoughness = 0.1f },
            new Material { Color = new Vector4(0.2f, 0.2f, 0.7f, 1), Roughness = 0.3f, OpenPbr = new() },
        };
        for (var at = 0; at < materials.Length; at++)
            stage.Place(stage.Mesh($"ball {at}", Mesh3D.Sphere(0.8f, 48, 24, stage.Resources.Add($"look {at}", materials[at]))), new Vector3((at - 1) * 1.8f, 0, 0));
        for (var at = 0; at < 40; at++)
            stage.World.Spawn(Transform3D.At(at % 8 - 3.5f, at / 8 - 2, 1.4f), new PointLight3D { Intensity = 20, Range = 1.5f });
        var picture = stage.Draw(Settled);
        check(picture.Any(channel => channel > 60), $"{path}: the balls are lit");
        void Same(string what, Action<SceneRenderer3D, bool> turn)
        {
            turn(stage.Renderer, false);
            var without = stage.Draw(Settled);
            turn(stage.Renderer, true);
            check(Pictures.Differing(picture, without) == 0, $"{path}: the picture is the same without {what} ({Pictures.Differing(picture, without)} pixels differ)");
        }
        Same("the lamps' tiles", (renderer, on) => renderer.LightTiles = on);
        Same("a shader for each kind of surface", (renderer, on) => renderer.ShadersByKind = on);
        Same("looking for what is hidden", (renderer, on) => renderer.OcclusionCulling = on);
    }

    /// <summary>Surfaces of each kind where a frame has some of the rare things: drawn with the code for just those, and with the code for all.</summary>
    private static void SameWithJustWhatIsThere(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        Material[] materials =
        [
            new() { Color = new Vector4(0.7f, 0.2f, 0.2f, 1), Roughness = 0.4f },
            new() { Color = new Vector4(0.2f, 0.7f, 0.2f, 1), Roughness = 0.6f, Clearcoat = 1, ClearcoatRoughness = 0.1f },
            new() { Color = new Vector4(0.2f, 0.2f, 0.7f, 1), Roughness = 0.3f, OpenPbr = new() },
            new() { Color = new Vector4(0.9f, 0.8f, 0.3f, 0.5f), Roughness = 0.3f, AlphaMode = AlphaMode3D.Blend },
        ];
        for (var at = 0; at < materials.Length; at++)
            stage.Place(stage.Mesh($"ball {at}", Mesh3D.Sphere(0.6f, 48, 24, stage.Resources.Add($"look {at}", materials[at]))), new Vector3((at - 1.5f) * 1.3f, 0, 0));
        stage.World.Spawn(Transform3D.At(0, 2, 3), new PointLight3D { Intensity = 300, Range = 12 });
        var exact = stage.Renderer.ExactShadings;
        exact.Waits = true;

        void Same(string what)
        {
            var before = exact.Count;
            var picture = stage.Draw(Settled);
            var made = exact.Count - before;
            check(graphics.Device.Backend == Backend.D3D11 ? made == 0 : made == materials.Length, $"{path}: with {what} each kind of surface has a shader for just that ({made})");
            stage.Renderer.ShadersByKind = false;
            var differing = Pictures.Differing(picture, stage.Draw(Settled));
            stage.Renderer.ShadersByKind = true;
            check(picture.Any(channel => channel > 60) && differing == 0, $"{path}: with {what} the picture is the one of the code for all ({differing} pixels differ)");
        }
        var decal = stage.World.Spawn(Transform3D.At(-1, 0.2f, 0.5f), new Decal3D { Tint = new Color(0.9f, 0.9f, 0.1f), Size = new Vector3(1.5f, 0.4f, 2) });
        Same("a decal");
        stage.World.Spawn(Transform3D.At(0, 2.5f, 1.5f) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2) }, new AreaLight3D { Width = 1.5f, Height = 0.5f, Intensity = 400 });
        Same("a decal and an area light");
        decal.Despawn();
        Same("an area light");
    }

    /// <summary>A view that comes to have glass asks for a shader of each kind of surface in the same frame: they are compiled one after the other, and no frame waits.</summary>
    private static void OneIsReadiedAtATime(GraphicsDevice graphics, Action<bool, string> check)
    {
        var readied = new List<TaskCompletionSource>();
        using var exact = new ExactShadings3D(graphics.Device, _ =>
        {
            readied.Add(new());
            return readied[^1].Task;
        }, static _ => throw new InvalidOperationException("nothing is compiled yet"));
        void Frames(int count, params ReadOnlySpan<MaterialFeatures> kinds)
        {
            for (var frame = 0; frame < count; frame++)
                foreach (var kind in kinds) exact.Of(new("mesh-shade", kind | MaterialFeatures.FrameGlass));
        }
        Frames(100, MaterialFeatures.None, MaterialFeatures.Clearcoat, MaterialFeatures.Transmission);
        check(readied.Count == 1, $"of three shadings that frames ask for one is readied at a time ({readied.Count})");
        readied[0].SetResult();
        Frames(1, MaterialFeatures.Clearcoat, MaterialFeatures.Transmission);
        check(readied.Count == 2, $"once it is there, the next is ({readied.Count})");
    }

    /// <summary>Panes of many kinds one behind another, each shaded by code of its own kind and then all by the same.</summary>
    private static void SamePictureThrough(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var way in (Transparency3D[])[Transparency3D.Sorted, Transparency3D.WeightedBlended]) SamePictureThrough(graphics, files, path, way, check);
    }

    private static void SamePictureThrough(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Transparency3D way, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        var wall = stage.Resources.Add("wall", new Material { Color = new Vector4(0.6f, 0.5f, 0.3f, 1), Roughness = 0.6f });
        stage.Place(stage.Mesh("wall", Mesh3D.Box(new Vector3(8, 8, 0.2f), wall)), new Vector3(0, 0, -2));
        Material[] panes =
        [
            new() { Color = new Vector4(0.9f, 0.3f, 0.2f, 0.4f), Roughness = 0.4f, AlphaMode = AlphaMode3D.Blend },
            new() { Roughness = 0.1f, Transmission = 1, Thickness = 0.1f },
            new() { Roughness = 0.05f, Transmission = 1, Thickness = 0.3f, Dispersion = 2 },
            new() { Color = new Vector4(0.2f, 0.8f, 0.3f, 0.5f), Roughness = 0.5f, Clearcoat = 1, ClearcoatRoughness = 0.1f, AlphaMode = AlphaMode3D.Blend },
            new() { Color = new Vector4(0.3f, 0.3f, 0.9f, 0.5f), SheenColor = new Vector3(0.8f, 0.6f, 1), SheenRoughness = 0.4f, AlphaMode = AlphaMode3D.Blend },
            new() { Color = new Vector4(0.8f, 0.8f, 0.8f, 0.3f), Roughness = 0.2f, OpenPbr = new(), AlphaMode = AlphaMode3D.Blend },
            new() { Roughness = 0.1f, Transmission = 1, OpenPbr = new() },
        ];
        for (var at = 0; at < panes.Length; at++)
        {
            panes[at].Transparency = way;
            var pane = stage.Mesh($"pane {at}", Mesh3D.Sphere(0.55f, 32, 16, stage.Resources.Add($"pane look {at}", panes[at])));
            stage.Place(pane, new Vector3((at % 4 - 1.5f) * 0.9f, at / 4 * 1.1f - 0.6f, at * 0.15f));
        }
        stage.World.Spawn(Transform3D.At(1.5f, 2, 3), new PointLight3D { Intensity = 600, Range = 12 });
        stage.World.Spawn(Transform3D.At(0, 2.5f, 1.5f) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2) }, new AreaLight3D { Width = 1.5f, Height = 0.5f, Intensity = 400 });
        var picture = stage.Draw(Settled);
        stage.Renderer.ShadersByKind = false;
        var differing = Pictures.Differing(picture, stage.Draw(Settled));
        check(picture.Any(channel => channel > 60) && differing == 0, $"{path}: things seen through, {way}, are the same without a shader for each kind of them ({differing} pixels differ)");
    }

    /// <summary>A glass ball before an edge from dark to bright: with dispersion the edge seen through it has colours.</summary>
    private static void Dispersed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var (without, with) = (ColouredBy(graphics, files, path, 0), ColouredBy(graphics, files, path, 5));
        check(with > without + 20, $"{path}: a glass that takes light apart shows colours at the edges behind it: {with} pixels, {without} without");
    }

    private static int ColouredBy(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float dispersion)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        var bright = stage.Resources.Add("bright", new Material { Unlit = true, Color = Vector4.One });
        for (var at = 0; at < 9; at += 2) stage.Place(stage.Mesh($"stripe {at}", Mesh3D.Box(new Vector3(0.3f, 6, 0.1f), bright)), new Vector3(at * 0.35f - 1.4f, 0, -1.5f));
        var glass = stage.Resources.Add("glass", new Material { Roughness = 0, Transmission = 1, Thickness = 0.8f, Dispersion = dispersion });
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.9f, 48, 24, glass)), Vector3.Zero);
        var picture = stage.Draw(Settled);
        var coloured = 0;
        for (var at = 0; at < picture.Length; at += 4)
            if (Math.Abs(picture[at] - picture[at + 2]) > 24) coloured++;
        return coloured;
    }
}
