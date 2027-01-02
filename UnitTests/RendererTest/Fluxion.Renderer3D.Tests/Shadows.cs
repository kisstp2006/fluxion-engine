// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Shadows: each scene drawn without and then with them, the lit surfaces checked to be as lit as before (no
/// acne) and the shadows checked to be where they fall, touching what casts them (no peter-panning): a box under the sun
/// at noon and by moonlight; a low lamp grazing a bumpy wall, dim and bright; a spot over a ball; a point light's cube
/// round four boxes; a box moving and then standing still; the camera sliding so the sun's cascades scroll; a card cut
/// out where its texture transform puts the cut; a ball of few flat faces as round as one of many; and the moments the fog and what lets light through read.</summary>
static class Shadows
{
    /// <summary>How far a lit pixel may be from the same without shadows, and the most a shadow may let through.</summary>
    private const float LitTolerance = 0.04f, GrazingTolerance = 0.1f, Shadowed = 0.15f, AtTheFoot = 0.35f;
    /// <summary>Frames while every caster still counts as moving, and enough after for them to stand still.</summary>
    private const int FirstFrames = 3, StillFrames = ShadowCastersStill + 10, ShadowCastersStill = 30;
    private const float Aimed = 0.5f, Grey = 0.8f;
    /// <summary>How far light goes under the scattering ground, in metres: far less than a shadow is wide.</summary>
    private const float ScatteredAcross = 0.005f;
    /// <summary>Where the camera looks at the sun's box from: above its shadow, which falls toward it, so that nothing
    /// stands between.</summary>
    private static readonly Vector3 SunCamera = new(-3, 5, 4), SunTarget = new(-0.8f, 0, 0);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        WideEdge(graphics, files, path, check, "lamp", new PointLight3D { Intensity = WideLux * WideHeight * WideHeight, Unit = LightUnit3D.Candela, Range = 20, Radius = 0.5f });
        WideEdge(graphics, files, path, check, "sun", new DirectionalLight3D { Illuminance = WideLux, AngularSize = 0.4f });
        BeamThroughGlass(graphics, files, path, check);
        RoundInShade(graphics, files, path, check);
        foreach (var (name, lux) in (ReadOnlySpan<(string, float)>)[("noon", 100_000f), ("moonlight", 0.3f)])
        {
            SunOnBox(graphics, files, path, check, name, lux, ShadowFilter3D.Soft);
            SunOnBox(graphics, files, path, check, name, lux, ShadowFilter3D.Hard);
        }
        SunOnBox(graphics, files, path, check, "noon", 100_000, ShadowFilter3D.Moments);
        foreach (var (name, lumens) in (ReadOnlySpan<(string, float)>)[("dim", 20f), ("bright", 20_000f)]) LowLamp(graphics, files, path, check, name, lumens);
        foreach (var (ground, material) in GroundsOfEveryShading()) Spot(graphics, files, path, check, ground, material);
        SmallCaster(graphics, files, path, check);
        SmallAndFar(graphics, files, path, check);
        Cube(graphics, files, path, check);
        LampBudget(graphics, files, path, check);
        SharedAtlas(graphics, files, path, check);
        BehindAreaLights(graphics, files, path, check);
        HiddenLamps(graphics, files, path, check);
        HiddenAtEdges(graphics, files, path, check);
        Contact(graphics, files, path, check);
        ContactSeenLow(graphics, files, path, check);
        ContactOfAWire(graphics, files, path, check);
        Moving(graphics, files, path, check);
        RectanglesApart(path, check);
        SquaresMarked(path, check);
        MovingApart(graphics, files, path, check);
        ManyMoving(graphics, files, path, check);
        SlenderMoving(graphics, files, path, check, isSun: true);
        SlenderMoving(graphics, files, path, check, isSun: false);
        DustAlone(graphics, files, path, check);
        PlainShadow(graphics, files, path, check);
        StrengthAndSoftness(graphics, files, path, check);
        DetailShown(graphics, files, path, check);
        ThroughGlass(graphics, files, path, check, "lamp", new PointLight3D { Intensity = WideLux * WideHeight * WideHeight, Unit = LightUnit3D.Candela, Range = 20 }, behind: -1.7f);
        ThroughGlass(graphics, files, path, check, "sun", new DirectionalLight3D { Illuminance = WideLux }, behind: -1.2f);
        TurnedDown(graphics, files, path, check);
        Scrolling(graphics, files, path, check);
        WalkedPast(graphics, files, path, check);
        DayPassing(graphics, files, path, check);
        SeenClose(graphics, files, path, check);
        FittedAfterTheFirst(graphics, files, path, check);
        ComeIntoView(graphics, files, path, check);
        CutOut(graphics, files, path, check);
        foreach (var filter in (ReadOnlySpan<ShadowFilter3D>)[ShadowFilter3D.Soft, ShadowFilter3D.Hard]) RoundBall(graphics, files, path, check, filter);
        CastersFollowed(graphics, files, path, check);
    }

    /// <summary>What moves is drawn into the shadows as moving, also where another world with more in it, all of it moving,
    /// was drawn before.</summary>
    private static void CastersFollowed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Many = 64, Few = 4;
        using var stage = new Stage(graphics, files, path);
        using var crowded = new GameWorld();
        var box = MeshInstance3D.Of(stage.Mesh("box", Mesh3D.Box(Vector3.One)));
        for (var at = 0; at < Many; at++) crowded.Spawn(Transform3D.At(at, 0, 0), box);
        for (var at = 0; at < Few; at++) stage.World.Spawn(Transform3D.At(at, 0, 0), box);
        var scene = stage.Renderer.Scene;
        var casters = new ShadowCasters();
        void Next(GameWorld world)
        {
            scene.Gather(world, 1);
            casters.Update(scene);
        }
        Next(crowded);
        for (var frame = 0; frame <= ShadowCasters.StillAfterFrames; frame++) Next(stage.World);
        check(casters.Moving.Count == 0, $"{path}: what stands still long enough is not among what moves ({casters.Moving.Count})");
        for (var at = 0; at < Many; at++) stage.World.Spawn(Transform3D.At(at, 2, 0), box);
        Next(stage.World);
        check(casters.Moving.Count == Many, $"{path}: what came is among what moves ({casters.Moving.Count} of {Many})");
    }

    /// <summary>A stage lit only by its lights, its camera at <paramref name="from"/> looking at <paramref name="at"/>,
    /// exposed so that <paramref name="nits"/> shows half white.</summary>
    internal static Stage Lit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Vector3 from, Vector3 at, float nits)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(nits / (Aimed * 1.2f)));
        return stage;
    }

    private static void Capture(Stage stage, GeometryPath3D path, string name, byte[] picture)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_SHADOW_PICTURES") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        var graphics = stage.Graphics;
        File.WriteAllBytes(Path.Combine(folder, $"{graphics.Device.Backend}-{path}-{name}.png"),
            Fluxion.Image.Image.EncodePng(picture, (int)graphics.Width, (int)graphics.Height));
    }

    // One lamp more than the default has in full. Each spotlight owns exactly one view.
    private static void LampBudget(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int lamps = 65, full = 8;
        using var stage = Lit(graphics, files, path, new Vector3(0, 5, 5), Vector3.Zero, 100);
        Ground(stage);
        for (var i = 0; i < lamps; i++)
        {
            var lamp = stage.World.Spawn(Transform3D.At((i % 8 - 3.5f) * 0.4f, 1, (i / 8 - 4) * 0.4f)
                with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) }, new SpotLight3D { Intensity = 10, Range = 2, Angle = 0.5f });
            lamp.Add(new Shadow3D());
        }
        stage.Draw(FirstFrames);
        check(stage.Renderer.ShadowStatistics is { Views: lamps, LampsWithout: 0 }, $"{path}, {lamps} spotlights have a shadow each, the last a plainer one");
        stage.Renderer.MostShadowedLights = full;
        stage.Draw(FirstFrames);
        var sides = Enumerable.Range(0, stage.Renderer.ShadowStatistics.Views).Select(stage.Renderer.ShadowViewSide).ToArray();
        check(sides.Length == lamps && sides.Count(side => side == sides.Max()) == full && sides[0] == sides.Max(),
              $"{path}, {full} of them have it in full, the others' tiles are smaller ({sides.Max()} and {sides.Min()} texels)");
        // With one in full, a small lamp at the camera goes before a far one the camera is only just in the reach of.
        stage.World.Spawn(Transform3D.At(0, 5, 40), new PointLight3D { Intensity = 10, Range = 36 }).Add(new Shadow3D());
        stage.World.Spawn(Transform3D.At(0, 4.5f, 4.5f) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) }, new SpotLight3D { Intensity = 10, Range = 2, Angle = 0.5f }).Add(new Shadow3D());
        stage.Renderer.MostShadowedLights = 1;
        stage.Draw(FirstFrames);
        check(stage.Renderer.ShadowViewSide(0) > stage.Renderer.ShadowViewSide(1), $"{path}, the lamp beside the camera keeps its full shadow before a far, larger one");
        stage.Renderer.MostShadowedLights = 0;
        stage.Draw(FirstFrames);
        check(stage.Renderer.ShadowStatistics is { Views: 0, LampsWithout: > 0 }, $"{path}, with none in full no lamp has a shadow, and that is said");
    }

    /// <summary>A lamp past the most there are in full: a wall hides its light all the same, and what moves has its shadow with it a few frames later.</summary>
    private static void PlainShadow(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float candela = 2_000, height = 3, range = 12;
        const int turns = 4;
        using var stage = Lit(graphics, files, path, new Vector3(0, 6, 6), Vector3.Zero, candela / (height * height) * Grey / MathF.PI);
        Ground(stage);
        // The lamp nearest to the camera has the one shadow there is in full.
        stage.World.Spawn(Transform3D.At(0, 6, 7), new PointLight3D { Intensity = 1, Unit = LightUnit3D.Candela, Range = 3 }, new Shadow3D());
        var lamp = stage.World.Spawn(Transform3D.At(0, height, 0), new PointLight3D { Intensity = candela, Unit = LightUnit3D.Candela, Range = range, Radius = 0.02f });
        Box(stage, new Vector3(0.1f, 2, 4), new Vector3(1, 1, 0));
        var thing = Box(stage, new Vector3(0.5f), new Vector3(-1, 1, -1));
        stage.Renderer.MostShadowedLights = 1;
        Vector3 behindWall = new(1.6f, 0, 0), open = new(0, 0, 1.5f), under = new(-1.5f, 0, -1.5f), later = new(-1.5f, 0, 0.9f);
        var without = stage.Draw(StillFrames);
        lamp.Add(new Shadow3D());
        var with = stage.Draw(StillFrames);
        Compare(stage, without, with, [open, later], LitTolerance, [behindWall, under], Shadowed, $"{path}, a lamp past the most in full", check);
        for (var step = 1; step <= 8; step++)
        {
            thing.Get<Transform3D>().Value.Position = new Vector3(-1, 1, -1 + step * 0.2f);
            stage.Draw(1);
        }
        with = stage.Draw(turns);
        Compare(stage, without, with, [open, under], LitTolerance, [behindWall, later], Shadowed, $"{path}, a lamp past the most in full, after a box moved", check);
    }

    /// <summary>What turns behind an area light has none of its shadow drawn again, and what turns before it has.</summary>
    private static void BehindAreaLights(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, new Vector3(0, 5, 5), Vector3.Zero, 100);
        Ground(stage);
        var place = Transform3D.At(0, 2, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) };
        stage.World.Spawn(place, new AreaLight3D { Intensity = 100, Range = 8, Width = 0.5f, Height = 0.5f }, new Shadow3D());
        var blade = stage.Place(stage.Mesh("blade", Mesh3D.Box(Vector3.One, Lighting.Matte(stage, "blade", Vector4.One))), new Vector3(0, 3.2f, 0));
        int PiecesWhileTurning(float height)
        {
            // The ground has stood long enough by then not to count as moving.
            for (var frame = 0; frame < StillFrames; frame++)
            {
                blade.Get<Transform3D>().Value = Transform3D.At(0, height, 0) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, frame * 0.2f), Scale = new Vector3(0.6f) };
                stage.Draw();
            }
            return stage.Renderer.ShadowStatistics.MoverPieces;
        }
        var behind = PiecesWhileTurning(3.2f);
        var before = PiecesWhileTurning(0.8f);
        check(before > 0 && behind == 0, $"{path}, a cube turning behind an area light has no shadow drawn again ({behind} views, {before} before it)");
    }

    /// <summary>Lamps share the atlas: one alone is given a sharper view than each of many, a view is made larger again
    /// once the others are gone, and none goes without.</summary>
    private static void SharedAtlas(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int many = 40;
        using var stage = Lit(graphics, files, path, new Vector3(0, 5, 5), Vector3.Zero, 100);
        Ground(stage);
        Entity Lamp(int at) => stage.World.Spawn(Transform3D.At((at % 8 - 3.5f) * 0.4f, 1, (at / 8 - 2) * 0.4f) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
            new SpotLight3D { Intensity = 10, Range = 8, Angle = 0.5f }, new Shadow3D());
        var (atlas, first) = (stage.Renderer.ShadowAtlasSize, Lamp(0));
        stage.Draw(FirstFrames);
        var (alone, _) = stage.Renderer.ShadowViewSides;
        var others = Enumerable.Range(1, many - 1).Select(Lamp).ToArray();
        stage.Draw(FirstFrames);
        var (largest, smallest) = stage.Renderer.ShadowViewSides;
        check(stage.Renderer.ShadowStatistics.Views == many && largest < alone && smallest * smallest * (long)many <= (long)atlas * atlas && smallest > 0,
            $"{path}, {many} lamps share the atlas: views {smallest} to {largest} across, and {alone} for one alone");
        foreach (var other in others) other.Despawn();
        stage.Draw(FirstFrames);
        check(stage.Renderer.ShadowViewSides.Largest == alone, $"{path}, a lamp left alone has its sharp view back");
    }

    // Only the screen-space ray can see this low lip as a caster. Its shadow must
    // start at its foot and end before the far sample on the same flat surface.
    private static void Contact(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000;
        using var stage = Lit(graphics, files, path, new Vector3(-0.2f, 0.9f, 0.25f), Vector3.Zero, lux * Grey / MathF.PI);
        Ground(stage);
        var lip = Box(stage, new Vector3(0.2f, 0.07f, 0.4f), new Vector3(0.1f, 0.035f, 0));
        lip.Get<MeshInstance3D>().Value.CastShadow = false;
        var sun = Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -1, 0)));
        sun.Add(new Shadow3D { ContactLength = 0 });
        var off = stage.Draw(FirstFrames);
        sun.Get<Shadow3D>().Value.ContactLength = 0.15f;
        var on = stage.Draw(FirstFrames);
        Capture(stage, path, "contact-off", off);
        Capture(stage, path, "contact-on", on);
        check(Limit.Above(At(stage, off, new Vector3(-0.03f, 0, 0)), 0.1f), $"{path}: the contact test starts with a lit floor");
        Compare(stage, off, on, [new(-0.18f, 0, 0), new(-0.03f, 0, 0.3f)], LitTolerance,
            [new(-0.03f, 0, 0)], Shadowed, $"{path}, contact shadow alone", check);
    }

    /// <summary>A bare floor seen from low down and far off, where a pixel spans more of it than the contact ray's start is
    /// above it: the ray must not take the floor for something in its way.</summary>
    private static void ContactSeenLow(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000;
        using var stage = Lit(graphics, files, path, new Vector3(0, 2, 8), new Vector3(0, 0, -4), lux * Grey / MathF.PI);
        Ground(stage);
        var sun = Sun(stage, lux, Vector3.Normalize(new Vector3(1, -1, 0.5f)));
        sun.Add(new Shadow3D { ContactLength = 0 });
        var off = stage.Draw(FirstFrames);
        sun.Get<Shadow3D>().Value.ContactLength = 0.1f;
        var on = stage.Draw(FirstFrames);
        var darkest = 1f;
        for (var x = -2f; x <= 2; x += 0.5f)
            for (var z = -6f; z <= 4; z += 0.5f)
                darkest = MathF.Min(darkest, At(stage, on, new Vector3(x, 0, z)) / At(stage, off, new Vector3(x, 0, z)));
        check(Limit.AtLeast(darkest, 1 - LitTolerance), $"{path}: a contact shadow takes no light off the bare floor it stands on ({darkest:P0} let through where least)");
    }

    /// <summary>A wire three millimetres thick, three centimetres over the floor: the depth says only where it begins, and the
    /// contact ray must not take it for a wall that goes down to the floor. A bar as thick as it is wide darkens the same places.</summary>
    private static void ContactOfAWire(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Lux = 100_000, Up = 0.03f, Wire = 0.003f;
        foreach (var gathered in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = Lit(graphics, files, path, new Vector3(-0.015f, 0.2f, 0.01f), new Vector3(-0.015f, 0, 0), Lux * Grey / MathF.PI);
            stage.Renderer.TemporalAntialiasing = gathered;
            Ground(stage);
            var sun = Sun(stage, Lux, Vector3.Normalize(new Vector3(-1, -1, 0)));
            sun.Add(new Shadow3D());
            var bare = stage.Draw(StillFrames);
            foreach (var (name, thick) in (ReadOnlySpan<(string, float)>)[("wire", Wire), ("bar", Up)])
            {
                var caster = Box(stage, new Vector3(thick, thick, 0.4f), new Vector3(0, Up, 0), name);
                caster.Get<MeshInstance3D>().Value.CastShadow = false;
                var drawn = stage.Draw(StillFrames);
                Capture(stage, path, $"contact-{name}-{(gathered ? "gathered" : "alone")}", drawn);
                caster.Despawn();
                var (least, most) = (1f, 0f);
                // The sun is 45 degrees up: the wire's own shadow lies three centimetres beside it, and these places before that.
                for (var beside = 0.022f; beside >= 0.016f; beside -= 0.002f)
                {
                    var place = new Vector3(-beside, 0, 0);
                    var let = At(stage, drawn, place) / At(stage, bare, place);
                    (least, most) = (MathF.Min(least, let), MathF.Max(most, let));
                }
                var what = $"{path}, {(gathered ? "frames gathered" : "each frame alone")}, the contact shadow";
                if (name == "wire") check(Limit.AtLeast(least, 1 - LitTolerance), $"{what} of a wire is no broader than the wire ({least:P0} let through where least)");
                else check(Limit.AtMost(most, AtTheFoot), $"{what} of a thick bar is there ({most:P0} let through at most)");
            }
        }
    }

    /// <summary>A card a metre up, the right of its picture cut out and the picture turned round by the material's
    /// texture transform, under the sun 45 degrees up toward +x: the shadow is of the half the transform keeps, as the
    /// card is drawn, and not of the half its mesh's own places would keep.</summary>
    private static void CutOut(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000;
        using var stage = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
        Ground(stage);
        var picture = stage.Resources.Add("cut-out", new Picture(2, 1, Format.Rgba8UnormSrgb, [[255, 255, 255, 255, 255, 255, 255, 0]])
        {
            Sampling = PictureSampling.Nearest | PictureSampling.ClampU | PictureSampling.ClampV,
        });
        var card = stage.Resources.Add("card", new Material
        {
            Picture = picture, AlphaMode = AlphaMode3D.Mask, PictureScale = new Vector2(-1, 1), PictureOffset = Vector2.UnitX,
        });
        stage.Place(stage.Mesh("card", Mesh3D.Plane(2, card)), new Vector3(0, 1, 0));
        Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -1, 0))).Add(new Shadow3D());
        var drawn = stage.Draw(FirstFrames);
        // The kept half, x from 0 to 1, falls on the ground from -1 to 0; the cut one would from -2 to -1.
        var (kept, cut) = (At(stage, drawn, new Vector3(-0.3f, 0, 0)), At(stage, drawn, new Vector3(-1.5f, 0, 0)));
        check(Limit.AtMost(kept, cut * Shadowed), $"{path}, a card cut out where its texture transform puts the cut: its shadow is of what is kept ({kept / cut:P0} let through)");
    }

    private static Entity Ground(Stage stage) =>
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(20, Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1)))), Vector3.Zero);

    private static Entity Box(Stage stage, Vector3 size, Vector3 at, string name = "box") =>
        stage.Place(stage.Mesh(name, Mesh3D.Box(size, Lighting.Matte(stage, "white", Vector4.One))), at);

    /// <summary>The same grey, shaded each way a lit surface can be: every one takes its shadows by itself.</summary>
    private static IEnumerable<(string Name, Material Material)> GroundsOfEveryShading()
    {
        var grey = new Vector4(Grey, Grey, Grey, 1);
        yield return ("plain ground", new Material { Color = grey, Specular = 0, Roughness = 1 });
        yield return ("OpenPBR ground", new Material { Color = grey, Roughness = 1, OpenPbr = new OpenPbrSurface { SpecularWeight = 0 } });
        yield return ("scattering ground", new Material { Color = grey, Specular = 0, Roughness = 1, Subsurface = 1, SubsurfaceRadius = new Vector3(ScatteredAcross) });
    }

    /// <summary>The light at each point, a few pixels round it, as the picture shows it.</summary>
    internal static float At(Stage stage, byte[] picture, Vector3 point) =>
        Lighting.Around(picture, stage.Graphics.Width, stage.PixelOf(point), 1);

    /// <summary>Whether each lit point is as lit as without shadows, and each shadowed one no more lit than so much of it.</summary>
    private static void Compare(Stage stage, byte[] without, byte[] with, ReadOnlySpan<Vector3> lit, float tolerance, ReadOnlySpan<Vector3> dark,
                                float most, string what, Action<bool, string> check)
    {
        var worstLit = 0f;
        foreach (var point in lit)
        {
            var (before, after) = (At(stage, without, point), At(stage, with, point));
            worstLit = MathF.Max(worstLit, MathF.Abs(after - before) / MathF.Max(before, 1e-4f));
        }
        check(Limit.AtMost(worstLit, tolerance), $"{what}: the lit surfaces as lit as without shadows (worst {worstLit:P1} off)");
        var worstDark = 0f;
        foreach (var point in dark) worstDark = MathF.Max(worstDark, At(stage, with, point) / MathF.Max(At(stage, without, point), 1e-4f));
        check(Limit.AtMost(worstDark, most), $"{what}: the shadows where they fall ({worstDark:P0} of the light let through at most)");
    }

    internal static Entity Sun(Stage stage, float lux, Vector3 way) =>
        stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(way) }, new DirectionalLight3D { Illuminance = lux });

    /// <summary>A ball of few flat faces, its shadow on, under a sun from its side: as light all over as a ball of many
    /// without shadows, so that neither its own shadow nor the light's end follows the faces' edges.</summary>
    private static void RoundBall(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, ShadowFilter3D filter)
    {
        const float lux = 100_000, radius = 1, inside = 0.8f, most = 0.03f;
        const int fine = 256, coarse = 32, across = 41;
        byte[] DrawBall(int segments, bool shadowed)
        {
            using var stage = Lit(graphics, files, path, new Vector3(0, 0, 3), Vector3.Zero, lux * Grey / MathF.PI);
            stage.Renderer.ShadowFilter = filter;
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(radius, segments, segments / 2, Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1)))), Vector3.Zero);
            var sun = Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -0.6f, 0)));
            if (shadowed) sun.Add(new Shadow3D());
            var picture = stage.Draw(FirstFrames);
            Capture(stage, path, $"ball-{filter}-{segments}", picture);
            return picture;
        }
        var (smooth, faced) = (DrawBall(fine, false), DrawBall(coarse, true));
        using var seen = Lit(graphics, files, path, new Vector3(0, 0, 3), Vector3.Zero, lux);
        seen.Draw(1);
        var (worst, brightest) = (0f, 0f);
        for (var row = 0; row < across; row++)
            for (var column = 0; column < across; column++)
            {
                var at = new Vector2(column, row) * (2f / (across - 1)) - Vector2.One;
                if (at.Length() > inside) continue;
                var point = new Vector3(at, MathF.Sqrt(1 - at.LengthSquared())) * radius;
                var wanted = At(seen, smooth, point);
                (worst, brightest) = (MathF.Max(worst, MathF.Abs(At(seen, faced, point) - wanted)), MathF.Max(brightest, wanted));
            }
        check(Limit.Above(brightest, 0.2) && Limit.AtMost(worst / MathF.Max(brightest, 1e-4f), most),
              $"{path}, {filter}: a ball of flat faces is lit as a round one ({worst / MathF.Max(brightest, 1e-4f):P1} of its brightest off at most)");
    }

    /// <summary>A ball of few flat faces under a board, by a wide lamp beside it: the light on it ends as round as on a ball of many, and does not
    /// follow the faces; and no line is drawn across it where it turns from the middle of the lamp, which it still sees some of there.</summary>
    private static void RoundInShade(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lumens = 20_000, lampSize = 1.5f, mostApart = 0.06f, deepestLine = 0.02f, leastLight = 0.3f;
        const int fine = 256, coarse = 24, firstDegree = 50, lastDegree = 110;
        var lamp = new Vector3(1, 2.2f, 0.8f);
        // Bright enough that the wide edge of the shadow is well seen.
        var nits = lumens / (4 * MathF.PI) / lamp.LengthSquared() * Grey / MathF.PI / 4;
        byte[] DrawBall(int segments)
        {
            using var stage = Lit(graphics, files, path, new Vector3(0, 0, 3), Vector3.Zero, nits);
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, segments, segments / 2, Lighting.Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1)))), Vector3.Zero);
            Box(stage, new Vector3(0.8f, 0.05f, 0.5f), new Vector3(0.4f, 0.95f, 1), "board");
            stage.World.Spawn(Transform3D.At(lamp) with { Rotation = DarkAndBright.Facing(-Vector3.Normalize(lamp)) },
                AreaLight3D.Rectangle(lampSize, lampSize, lumens) with { Range = 8 }, new Shadow3D());
            var picture = stage.Draw(FirstFrames);
            Capture(stage, path, $"ball-in-shade-{segments}", picture);
            return picture;
        }
        var (smooth, faced) = (DrawBall(fine), DrawBall(coarse));
        using var seen = Lit(graphics, files, path, new Vector3(0, 0, 3), Vector3.Zero, nits);
        seen.Draw(1);
        var toLamp = Vector3.Normalize(lamp);
        var (apart, line) = (0f, 0f);
        foreach (var aside in (ReadOnlySpan<Vector3>)[new(-0.6f, -0.3f, 1), new(-0.3f, -0.9f, 0.9f), new(0.3f, -0.9f, 0.9f)])
        {
            // From where the lamp is overhead, over the place turned from its middle, to where none of it is seen.
            var along = Vector3.Normalize(aside - toLamp * Vector3.Dot(aside, toLamp));
            float Light(byte[] picture, int degrees)
            {
                var (sin, cos) = MathF.SinCos(float.DegreesToRadians(degrees));
                return At(seen, picture, toLamp * cos + along * sin);
            }
            for (var degrees = firstDegree; degrees <= lastDegree; degrees++)
            {
                apart = MathF.Max(apart, MathF.Abs(Light(faced, degrees) - Light(smooth, degrees)));
                line = MathF.Max(line, MathF.Min(Light(smooth, degrees - 2), Light(smooth, degrees + 2)) - Light(smooth, degrees));
            }
            check(Limit.Above(Light(smooth, firstDegree), leastLight) && Limit.AtMost(Light(smooth, lastDegree), deepestLine), $"{path}: a wide lamp lights a ball to where it is out of sight");
        }
        check(Limit.AtMost(apart, mostApart), $"{path}: a wide lamp lights a ball of flat faces as a round one ({apart:0.000} off at most)");
        check(Limit.AtMost(line, deepestLine), $"{path}: no line is drawn on a ball where it turns from the middle of a wide lamp ({line:0.000} darker at most)");
    }

    /// <summary>A box a metre across on the ground, the sun 45 degrees up toward +x: its shadow a metre long toward -x.</summary>
    private static void SunOnBox(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string name, float lux,
                                 ShadowFilter3D filter)
    {
        var way = Vector3.Normalize(new Vector3(-1, -1, 0));
        var nits = lux * MathF.Sqrt(0.5f) * Grey / MathF.PI;
        using var stage = Lit(graphics, files, path, SunCamera, SunTarget, nits);
        stage.Renderer.ShadowFilter = filter;
        Ground(stage);
        Box(stage, Vector3.One, new Vector3(0, 0.5f, 0));
        var sun = Sun(stage, lux, way);
        var without = stage.Draw(FirstFrames);
        sun.Add(new Shadow3D());
        Vector3[] lit = [new(-2.5f, 0, 0), new(-1, 0, 1.5f), new(0, 0, 2), new(2, 0, 1.5f), new(-1.5f, 0, -1.5f), new(-0.6f, 0, 0.8f)];
        // Hard and soft edges touch the box; moments are soft by their nature, a texel or two off it.
        Vector3[] dark = filter == ShadowFilter3D.Moments ? [new(-1, 0, 0), new(-1, 0, 0.3f)] : [new(-1, 0, 0), new(-0.7f, 0, -0.3f), new(-1.3f, 0, 0.3f)];
        var what = $"{path}, sun at {name}, {filter}";
        Capture(stage, path, $"{name}-{filter}-off", without);
        foreach (var (frames, when) in (ReadOnlySpan<(int, string)>)[(FirstFrames, "moving"), (StillFrames, "still")])
        {
            var with = stage.Draw(frames);
            Compare(stage, without, with, lit, LitTolerance, dark, Shadowed, $"{what}, casters {when}", check);
            Capture(stage, path, $"{name}-{filter}-{when}", with);
            if (filter == ShadowFilter3D.Moments) continue;
            var foot = At(stage, with, new Vector3(-0.53f, 0, 0)) / MathF.Max(At(stage, without, new Vector3(-0.53f, 0, 0)), 1e-4f);
            check(Limit.AtMost(foot, AtTheFoot), $"{what}, casters {when}: the shadow starts at the box's foot ({foot:P0} let through 3 cm from it)");
        }
        if (name == "noon" && filter == ShadowFilter3D.Hard)
        {
            // The atlas is cached. Switching filters must still populate the moment texture.
            stage.Renderer.ShadowFilter = ShadowFilter3D.Moments;
            Compare(stage, without, stage.Draw(1), lit, LitTolerance, [new(-1, 0, 0)], Shadowed, $"{what}, switched to moments", check);
        }
        // Draw reads pixels after the last submission, but the renderer polls its
        // asynchronous counters at the start of the next frame. Give a pending
        // pre-cache readback time to retire and a fresh sample time to arrive.
        for (var attempt = 0; attempt < 3 && stage.Renderer.ShadowStatistics.StillKept == 0; attempt++)
        {
            stage.Draw(FirstFrames * 3);
            stage.Draw(1);
        }
        var statistics = stage.Renderer.ShadowStatistics;
        check(statistics.Views is 4 or 5 && statistics.StillKept > 0, $"{what}: four cascades drawn, and one over all the sun shadows where they do not reach it, {statistics.StillKept} meshlets of still casters kept");
    }

    /// <summary>A lamp ten centimetres off a wall and a metre and a half from three small boxes on it, its light grazing the
    /// wall: the flat wall as lit as without shadows, each box's shadow long behind it and starting at its foot.</summary>
    private static void LowLamp(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string name, float lumens)
    {
        var lamp = new Vector3(-1.5f, 0, 0.2f);
        // The wall at the boxes: the lamp's candela over the distance squared, at the grazing angle's cosine.
        var candela = lumens / (4 * MathF.PI);
        var nits = candela / (1.5f * 1.5f) * (0.2f / 1.5f) * Grey / MathF.PI;
        using var stage = Lit(graphics, files, path, new Vector3(0, 0, 3), Vector3.Zero, nits);
        var wallMaterial = Lighting.Matte(stage, "wall", new Vector4(Grey, Grey, Grey, 1));
        stage.Place(stage.Mesh("wall", Mesh3D.Plane(8, wallMaterial)), Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2));
        foreach (var at in (ReadOnlySpan<Vector3>)[new(0, 0, 0.05f), new(0.4f, 0.5f, 0.05f), new(-0.3f, -0.5f, 0.05f)])
            Box(stage, new Vector3(0.1f), at, "bump");
        var light = stage.World.Spawn(Transform3D.At(lamp), new PointLight3D { Intensity = lumens, Range = 6, Radius = 0.01f });
        var without = stage.Draw(FirstFrames);
        light.Add(new Shadow3D());
        Vector3[] lit = [new(-0.8f, 0, 0), new(-0.5f, 0.3f, 0), new(-0.6f, -0.25f, 0), new(0.5f, 0.25f, 0), new(1, -0.3f, 0), new(0.8f, 0.8f, 0)];
        // Each box's shadow along the lamp's rays past it, until a ray over its top reaches the wall.
        Vector3[] dark = [new(0.3f, 0, 0), new(0.6f, 0, 0), new(0.7f, 0.579f, 0), new(0, -0.625f, 0)];
        var what = $"{path}, low lamp on a bumpy wall, {name}";
        Capture(stage, path, $"wall-{name}-off", without);
        foreach (var (frames, when) in (ReadOnlySpan<(int, string)>)[(FirstFrames, "moving"), (StillFrames, "still")])
        {
            var with = stage.Draw(frames);
            Capture(stage, path, $"wall-{name}-{when}", with);
            Compare(stage, without, with, lit, GrazingTolerance, dark, Shadowed, $"{what}, casters {when}", check);
            var foot = At(stage, with, new Vector3(0.09f, 0, 0)) / MathF.Max(At(stage, without, new Vector3(0.09f, 0, 0)), 1e-4f);
            check(Limit.AtMost(foot, AtTheFoot), $"{what}, casters {when}: the shadow starts at the box's foot ({foot:P0} let through 4 cm from it)");
        }
    }

    /// <summary>A spot three metres up looking down past a ball a metre up: under the ball dark, round it lit, on ground
    /// shaded each way.</summary>
    private static void Spot(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string ground, Material material)
    {
        var candela = 2000f / (4 * MathF.PI);
        using var stage = Lit(graphics, files, path, new Vector3(0, 4, 4), Vector3.Zero, candela / 9 * Grey / MathF.PI);
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(20, stage.Resources.Add(ground, material))), Vector3.Zero);
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.3f, 32, 16, Lighting.Matte(stage, "white", Vector4.One))), new Vector3(0, 1, 0));
        var spot = stage.World.Spawn(Transform3D.At(0, 3, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
            new SpotLight3D { Intensity = 2000, Range = 10, Angle = 0.8f, Blend = 0.1f });
        var without = stage.Draw(FirstFrames);
        spot.Add(new Shadow3D());
        var with = stage.Draw(StillFrames);
        Capture(stage, path, $"spot-{ground.Replace(' ', '-')}", with);
        Compare(stage, without, with, [new(1, 0, 0), new(-1, 0, 0.5f), new(0.6f, 0, -1)], LitTolerance, [new(0, 0, 0), new(0.15f, 0, 0.1f)], Shadowed,
            $"{path}, a spot over a ball on {ground}", check);
    }

    /// <summary>A small cube over the ground under a lamp far larger than it: what looks for the shadow's caster has to find the cube also
    /// where all of its readings round the point fall beside it.</summary>
    private static void SmallCaster(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Side = 0.015f, Above = 0.03f, LampUp = 3;
        var candela = 2000f / (4 * MathF.PI);
        using var stage = Lit(graphics, files, path, new Vector3(0, 0.1f, 0.1f), Vector3.Zero, candela / (LampUp * LampUp) * Grey / MathF.PI);
        Ground(stage);
        var spot = stage.World.Spawn(Transform3D.At(0, LampUp, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
            new SpotLight3D { Intensity = 2000, Range = 10, Angle = 0.5f, Radius = 0.11f });
        spot.Add(new Shadow3D());
        var without = stage.Draw(StillFrames);
        Box(stage, new Vector3(Side), new Vector3(0, Above, 0), "cube");
        var with = stage.Draw(StillFrames);
        Capture(stage, path, "small-caster", with);
        Compare(stage, without, with, [new(0.02f, 0, 0), new(-0.02f, 0, 0)], LitTolerance, [new(0, 0, 0), new(0.002f, 0, 0), new(-0.002f, 0, 0)],
            Shadowed, $"{path}, a spot over a small cube", check);
    }

    /// <summary>The shadow a nose throws over a face, seen from near under a lamp so far away and so wide that it is made of few texels,
    /// each of them many pixels wide: what looks for its caster misses it nearly everywhere but right under it, and its edge is still to
    /// be as soft as its texels are wide, not cut off where the caster was missed.</summary>
    private static void SmallAndFar(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Head = 0.3f, Nose = 0.05f, LampAway = 14, Candela = 20_000, SeenFrom = 1.8f, Beside = 1.2f, Reaches = 2.2f,
            WellLit = 0.3f, Steepest = 0.2f;
        var toLamp = Vector3.Normalize(new Vector3(-1, 0.6f, 0.7f));
        using var stage = Lit(graphics, files, path, new Vector3(0, 0, Head + SeenFrom), Vector3.Zero, Candela / (LampAway * LampAway) * toLamp.Z * Grey / MathF.PI);
        stage.Camera.Get<Camera3D>().Value.FieldOfView = 8 * MathF.PI / 180;
        var skin = Lighting.Matte(stage, "skin", new Vector4(Grey, Grey, Grey, 1));
        stage.Place(stage.Mesh("head", Mesh3D.Sphere(Head, 128, 64, skin)), Vector3.Zero);
        var spot = stage.World.Spawn(Transform3D.At(toLamp * LampAway) with { Rotation = DarkAndBright.Facing(-toLamp) },
            new SpotLight3D { Intensity = Candela * 4 * MathF.PI, Range = 2 * LampAway, Angle = 30 * MathF.PI / 180, Radius = 0.12f });
        spot.Add(new Shadow3D { ContactLength = 0 });
        var bare = stage.Draw(StillFrames);
        var light = Lighting.Around(bare, graphics.Width, stage.PixelOf(new Vector3(0, 0, Head)));
        stage.Place(stage.Mesh("nose", Mesh3D.Sphere(Nose, 48, 24, skin)), new Vector3(0, 0, Head));
        var shaded = stage.Draw(StillFrames);
        Capture(stage, path, "small-and-far", shaded);
        // Beside the nose and under it, away from the lamp, as far as the bare face is well lit.
        (int X, int Y) On(float x, float y) => stage.PixelOf(new Vector3(x, y, MathF.Sqrt(Head * Head - x * x - y * y)));
        float Of(byte[] picture, int x, int y) => Lighting.Around(picture, graphics.Width, (x, y), 0);
        float Let(int x, int y) => Of(shaded, x, y) / Of(bare, x, y);
        var ((left, top), (right, bottom)) = (On(Nose * Beside, 0), On(Nose * Reaches, -Nose * Reaches));
        var (steepest, darkest) = (0f, 1f);
        for (var y = top; y < bottom; y++)
            for (var x = left; x < right && Of(bare, x + 1, y + 1) > light * WellLit; x++)
            {
                darkest = MathF.Min(darkest, Let(x, y));
                steepest = MathF.Max(steepest, MathF.Max(MathF.Abs(Let(x, y) - Let(x + 1, y)), MathF.Abs(Let(x, y) - Let(x, y + 1))));
            }
        Console.WriteLine($"  {path}: a nose's shadow under a far lamp: {steepest:P0} of the light from a pixel to the next at most, {darkest:P0} let through at least");
        check(Limit.AtMost(darkest, Shadowed), $"{path}: a small shadow under a far lamp is there ({darkest:P0} let through)");
        check(Limit.AtMost(steepest, Steepest), $"{path}: and its edge is soft, however few texels it is made of ({steepest:P0} of the light from a pixel to the next)");
    }

    /// <summary>A point light a metre up among four boxes: a shadow behind each, the cube's every side used.</summary>
    private static void Cube(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var candela = 2000f / (4 * MathF.PI);
        using var stage = Lit(graphics, files, path, new Vector3(0.3f, 7, 0.5f), Vector3.Zero, candela / 4 * Grey / MathF.PI);
        Ground(stage);
        foreach (var at in (ReadOnlySpan<Vector3>)[new(1, 0.25f, 0), new(-1, 0.25f, 0), new(0, 0.25f, 1), new(0, 0.25f, -1)])
            Box(stage, new Vector3(0.5f), at);
        var light = stage.World.Spawn(Transform3D.At(0, 1, 0), new PointLight3D { Intensity = 2000, Range = 8, Radius = 0.02f });
        var without = stage.Draw(FirstFrames);
        light.Add(new Shadow3D());
        var with = stage.Draw(StillFrames);
        Capture(stage, path, "light", with);
        Compare(stage, without, with, [new(0.6f, 0, 0.6f), new(-0.6f, 0, -0.6f), new(1.5f, 0, 1.5f), new(-1.2f, 0, 1.4f)], LitTolerance,
            [new(1.8f, 0, 0), new(-1.8f, 0, 0), new(0, 0, 1.8f), new(0, 0, -1.8f)], Shadowed, $"{path}, a point light among four boxes", check);
    }

    /// <summary>Rooms side by side without a roof, a lamp of another kind in each, seen from above while a box slides
    /// through one: the lamps the walls hide from a room are left out of its shading, and the picture stays the same.</summary>
    private static void HiddenLamps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int rooms = 4;
        const float side = 2.5f, wall = 0.15f, height = 1.6f, candela = 100;
        using var stage = Lit(graphics, files, path, new Vector3(0.4f, 11, 3), Vector3.Zero, candela * Grey / MathF.PI);
        Ground(stage);
        var walls = stage.Mesh("wall", Mesh3D.Box(new Vector3(rooms * side + wall, height, wall), Lighting.Matte(stage, "white", Vector4.One)));
        for (var at = 0; at <= rooms; at++)
        {
            var away = (at - rooms / 2) * side;
            stage.Place(walls, new Vector3(0, height / 2, away));
            stage.Place(walls, new Vector3(away, height / 2, 0)).Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2);
        }
        var down = DarkAndBright.Facing(-Vector3.UnitY);
        for (var room = 0; room < rooms * rooms; room++)
        {
            var middle = new Vector3((room % rooms - (rooms - 1) / 2f) * side, height * 0.6f, (room / rooms - (rooms - 1) / 2f) * side);
            var place = Transform3D.At(middle + new Vector3(0.3f, 0, -0.2f)) with { Rotation = down };
            var lamp = (room % 5) switch
            {
                0 => stage.World.Spawn(place, new PointLight3D { Intensity = candela * 10, Range = 12, Radius = 0.05f }),
                1 => stage.World.Spawn(place, new PointLight3D { Intensity = candela * 10, Range = 12 }),
                2 => stage.World.Spawn(place, new SpotLight3D { Intensity = candela * 10, Range = 12, Angle = 0.6f }),
                3 => stage.World.Spawn(place, new AreaLight3D { Intensity = candela * 10, Range = 12, Width = 0.5f, Height = 0.3f }),
                _ => stage.World.Spawn(place, new AreaLight3D { Shape = AreaShape3D.Tube, Intensity = candela * 10, Range = 12, Width = 0.6f, Height = 0.05f }),
            };
            lamp.Add(new Shadow3D());
        }
        // A slab over a slope, whose lit part beside its shadow is nearer to the lamp than the part in it; and a toon ball,
        // which shows its shade under the lamps the walls hide.
        Box(stage, new Vector3(0.7f, 0.05f, 0.7f), new Vector3(side * 0.5f, 0.45f, side * 0.5f));
        stage.Place(stage.Mesh("slope", Mesh3D.Box(new Vector3(1.6f, 0.05f, 1.6f), Lighting.Matte(stage, "slope", Vector4.One))), new Vector3(side * 0.5f, 0.2f, side * 0.5f),
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.5f));
        var toon = stage.Resources.Add("toon", new Material { Name = "toon", Toon = new ToonSurface { ShadeColor = new Vector3(0.6f, 0.3f, 0.3f) } });
        stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.35f, material: toon)), new Vector3(-side * 0.5f, 0.4f, side * 0.5f));
        var box = Box(stage, new Vector3(0.4f), new Vector3(-side, 0.3f, 0.6f));
        stage.Draw(StillFrames);
        foreach (var filter in (ReadOnlySpan<ShadowFilter3D>)[ShadowFilter3D.Soft, ShadowFilter3D.Hard, ShadowFilter3D.Moments])
        {
            stage.Renderer.ShadowFilter = filter;
            box.Get<Transform3D>().Value.Position.X += 0.3f;
            var picture = stage.Draw(FirstFrames);
            Capture(stage, path, $"hidden-lamps-{filter}", picture);
            stage.Renderer.LightsHiddenToo = true;
            var every = stage.Draw(1);
            stage.Scene.DebugView = DebugView3D.LightCount;
            var reaching = Counted(stage.Draw(1));
            stage.Renderer.LightsHiddenToo = false;
            var lighting = Counted(stage.Draw(1));
            stage.Scene.DebugView = DebugView3D.None;
            check(Limit.AtMost(Pictures.Differing(picture, every), 0), $"{path}, {rooms * rooms} rooms with a lamp each, {filter} shadows: as lit without the lamps the walls hide");
            check(filter == ShadowFilter3D.Moments || lighting < reaching, $"{path}, {filter} shadows: the walls hide lamps from the shading ({lighting} counted, {reaching} with them)");
        }
    }

    /// <summary>The soft edge of a shadow seen close by, on ground that leans to a lamp with a size: the lamp is left out of no
    /// tile where some of its light still arrives.</summary>
    private static void HiddenAtEdges(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float candela = 100, dim = 0.05f;
        using var stage = Lit(graphics, files, path, new Vector3(0.2f, 0.25f, 0.45f), new Vector3(0.2f, 0, 0), candela * dim * Grey / MathF.PI);
        var matte = Lighting.Matte(stage, "white", Vector4.One);
        var ground = stage.Place(stage.Mesh("ground", Mesh3D.Box(new Vector3(6, 0.05f, 6), matte)), Vector3.Zero);
        stage.Place(stage.Mesh("slab", Mesh3D.Box(new Vector3(0.5f, 0.02f, 0.5f), matte)), new Vector3(0.35f, 0.35f, 0));
        var (lampAt, edge) = (new Vector3(1.4f, 1.2f, 0), new Vector3(0.6f, 0.36f, 0));
        var lamp = stage.World.Spawn(Transform3D.At(lampAt), new PointLight3D { Intensity = candela, Range = 8, Radius = 0.08f }, new Shadow3D());
        var differing = 0;
        foreach (var leans in (ReadOnlySpan<float>)[-0.6f, -0.2f, 0.2f, 0.4f, 0.6f])
        foreach (var radius in (ReadOnlySpan<float>)[0, 0.05f, 0.2f, 0.5f])
        {
            ground.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, leans);
            // Where the slab's edge on the lamp's side throws its shadow, the camera near enough for a tile to show little of it.
            var (top, way) = (new Vector2(lampAt.X, lampAt.Y), new Vector2(edge.X - lampAt.X, edge.Y - lampAt.Y));
            var (up, thick) = (new Vector2(-MathF.Sin(leans), MathF.Cos(leans)), 0.025f);
            var hit = top + way * ((thick - Vector2.Dot(top, up)) / Vector2.Dot(way, up));
            var at = new Vector3(hit, 0);
            var from = at + new Vector3(up, 0) * 0.12f + new Vector3(0, 0, 0.12f);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(from) with { Rotation = DarkAndBright.Facing(at - from) };
            lamp.Get<PointLight3D>().Value.Radius = radius;
            var picture = stage.Draw(StillFrames);
            Capture(stage, path, $"hidden-edge-{leans}-{radius}", picture);
            stage.Renderer.LightsHiddenToo = true;
            var every = stage.Draw(1);
            stage.Renderer.LightsHiddenToo = false;
            differing += Pictures.Differing(picture, every);
        }
        check(Limit.AtMost(differing, 0), $"{path}, a shadow's soft edge close by is the same with every lamp walked");
    }

    /// <summary>The lights counted all over a light count view, as its colours say: from blue through green toward red.</summary>
    private static long Counted(byte[] picture)
    {
        var sum = 0L;
        for (var at = 0; at < picture.Length; at += 4) sum += picture[at] + picture[at + 1] - picture[at + 2];
        return sum;
    }

    /// <summary>The view of the shadows' detail: a texel twice as wide, or seen from half as far, is a sixth further from blue to red, and where no shadow is it is dark.</summary>
    private static void DetailShown(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int fine = 2048;
        const float lux = 1_000, near = 4, far = 20, octave = 1 / 6f, tolerance = 0.02f, dark = 0.1f;
        using var stage = Lit(graphics, files, path, new Vector3(0, near, near), Vector3.Zero, lux * Grey / MathF.PI);
        Ground(stage);
        var shadow = Sun(stage, lux, -Vector3.UnitY);
        stage.Scene.DebugView = DebugView3D.ShadowDetail;
        var without = Shown(new Vector3(0, near, near), fine);
        shadow.Add(new Shadow3D { Cascades = 1, MaxDistance = far });
        var usual = Level(Shown(new Vector3(0, near, near), fine));
        var coarse = Level(Shown(new Vector3(0, near, near), fine / 2));
        var away = Level(Shown(new Vector3(0, near, near) * 2, fine));
        check(Limit.AtMost(without.Length(), dark), $"{path}, the shadows' detail: dark where there is no shadow ({without:0.00})");
        check(Limit.AtMost(MathF.Abs(coarse - usual - octave), tolerance) && Limit.AtMost(MathF.Abs(usual - away - octave), tolerance),
              $"{path}, the shadows' detail: {usual:0.000} of the way from blue to red, {coarse:0.000} with texels twice as wide, {away:0.000} from twice as far");

        Vector3 Shown(Vector3 eye, int atlas)
        {
            stage.Renderer.ShadowAtlasSize = atlas;
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(-eye) };
            var picture = stage.Draw(FirstFrames);
            Capture(stage, path, $"detail-{atlas}-{eye.Y}", picture);
            float Share(int channel) => Lighting.Around(picture, stage.Graphics.Width, stage.PixelOf(Vector3.Zero), channel: channel);
            return new Vector3(Share(0), Share(1), Share(2));
        }

        // How far from blue through green to red a colour is, as the shader gives them.
        static float Level(Vector3 colour) => (colour.X > 0.01f ? 3 + colour.X - colour.Y : 1 - colour.Z + colour.Y) / 4;
    }

    /// <summary>A box sliding along under the sun, then standing: its shadow where it is, none where it was.</summary>
    private static void Moving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000;
        using var stage = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
        Ground(stage);
        var box = Box(stage, Vector3.One, new Vector3(0, 0.5f, -1.5f));
        Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -1, 0))).Add(new Shadow3D());
        stage.Draw(StillFrames);
        var started = stage.Draw(1);
        for (var step = 1; step <= 30; step++)
        {
            box.Get<Transform3D>().Value = Transform3D.At(0, 0.5f, -1.5f + step * 0.1f);
            stage.Draw(1);
        }
        var moved = stage.Draw(1);
        var stood = stage.Draw(StillFrames);
        foreach (var (picture, when) in (ReadOnlySpan<(byte[], string)>)[(moved, "moving"), (stood, "standing again")])
        {
            var (now, before) = (At(stage, picture, new Vector3(-1, 0, 1.5f)), At(stage, picture, new Vector3(-1, 0, -1.5f)));
            var lit = At(stage, started, new Vector3(-1, 0, 1.5f));
            check(Limit.AtMost(now, lit * Shadowed) && Limit.AtLeast(before, At(stage, started, new Vector3(-2.5f, 0, -1.5f)) * (1 - LitTolerance)),
                $"{path}, a box {when}: its shadow where it is ({now / lit:P0} let through), none where it was");
        }
        // Standing still, then told to cast none: its cached shadow is drawn again without it.
        box.Get<MeshInstance3D>().Value.CastShadow = false;
        var gone = stage.Draw(FirstFrames);
        var (shadowless, open) = (At(stage, gone, new Vector3(-1, 0, 1.5f)), At(stage, started, new Vector3(-1, 0, 1.5f)));
        check(Limit.AtLeast(shadowless, open * (1 - LitTolerance)), $"{path}, a still box told to cast no shadow: none left ({shadowless / open:P0} let through)");
    }

    /// <summary>Rectangles added by chance: no more than asked for, none meets another, and each that was added lies in one of them.</summary>
    private static void RectanglesApart(GeometryPath3D path, Action<bool, string> check)
    {
        const int rounds = 500, added = 24, side = 4096, longest = 500;
        var chance = new Random(1);
        var isSo = true;
        for (var round = 0; round < rounds; round++)
        {
            var most = chance.Next(1, TexelRects.Most + 1);
            var (rects, all) = (new TexelRects(), new List<TexelRect>());
            for (var at = 0; at < added; at++)
            {
                var (left, top) = (chance.Next(side), chance.Next(side));
                all.Add(new TexelRect(left, top, left + chance.Next(1, longest), top + chance.Next(1, longest)));
                rects.Add(all[^1], most);
                var kept = rects.All.ToArray();
                isSo &= kept.Length <= most && all.All(rect => kept.Any(one => one.Holds(rect))) && !kept.Any(one => kept.Any(other => one != other && one.Meets(other)));
            }
        }
        check(isSo, $"{path}, where things moved in a shadow is told by a few rectangles that do not meet");
    }

    /// <summary>Rectangles marked by chance in a window that moves about: what is told of them holds each, meets nothing else that is told, and is hardly more than they are.</summary>
    private static void SquaresMarked(GeometryPath3D path, Action<bool, string> check)
    {
        const int rounds = 300, added = 12, longest = 300, moves = 3, plenty = 4096;
        var chance = new Random(2);
        var (holds, apart, close) = (true, true, true);
        for (var round = 0; round < rounds; round++)
        {
            var side = 256 << chance.Next(5);
            // What leaves the window is forgotten; a square that it touched at the edge may still come back.
            var (squares, all, unforgotten) = (new TexelSquares(), new List<TexelRect>(), new List<TexelRect>());
            for (var at = 0; at < added; at++)
            {
                var (left, top) = (chance.Next(side), chance.Next(side));
                all.Add(new TexelRect(left, top, left + chance.Next(1, longest), top + chance.Next(1, longest)).Within(side));
                unforgotten.Add(all[^1]);
                squares.Mark(all[^1], side);
            }
            for (var move = 0; move < moves; move++)
            {
                var (across, down) = (chance.Next(-side / 4, side / 4), chance.Next(-side / 4, side / 4));
                squares.Shift(across, down, side);
                TexelRect Moved(TexelRect rect) => new(rect.Left + across, rect.Top + down, rect.Right + across, rect.Bottom + down);
                unforgotten = [.. unforgotten.Select(Moved)];
                all = [.. all.Select(rect => Moved(rect).Within(side)).Where(static rect => !rect.IsEmpty)];
            }
            var pieces = new List<ShadowPiece>();
            squares.AddTo(pieces, round, side, plenty);
            holds &= all.All(rect => pieces.Sum(piece => piece.Rect.Shared(rect) is { IsEmpty: false } shared ? shared.Area : 0) == rect.Area);
            apart &= !pieces.Any(one => pieces.Any(other => one != other && one.Rect.Meets(other.Rect)));
            // A square, and one more for each time it moved by a part of one, on either side of what was marked.
            var margin = Math.Max(side / 64, 16) * (1 + moves);
            close &= pieces.All(piece => piece.View == round && unforgotten.Any(rect => new TexelRect(rect.Left - margin, rect.Top - margin, rect.Right + margin, rect.Bottom + margin).Meets(piece.Rect)));
            pieces.Clear();
            squares.AddTo(pieces, round, side, most: 1);
            holds &= pieces.Count <= 1 && all.All(rect => pieces[0].Rect.Holds(rect));
        }
        check(holds && apart && close, $"{path}, where many things moved in a shadow is told by squares: they hold all of it {holds}, do not meet {apart}, are near it {close}");
    }

    /// <summary>A field of small boxes that all move under a sun: the shadow is copied about where they are and not all over, and the picture is that of boxes that stand there.</summary>
    private static void ManyMoving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int across = 14, steps = 6, mostDiffering = 40;
        const float lux = 100_000, apart = 1.5f, mostCopied = 0.3f;
        Vector3 size = new(0.2f), step = new(0.02f, 0, 0.01f);
        (Stage Stage, Entity[] Boxes) Placed(Vector3 from)
        {
            var made = Lit(graphics, files, path, SunCamera, SunTarget, lux * Grey / MathF.PI);
            Ground(made);
            var boxes = Enumerable.Range(0, across * across).Select(at => Box(made, size, from + new Vector3((at % across - across / 2) * apart, size.Y / 2, (at / across - across / 2) * apart))).ToArray();
            Sun(made, lux, -Vector3.UnitY).Add(new Shadow3D());
            made.Draw(StillFrames);
            return (made, boxes);
        }
        var (stage, moving) = Placed(Vector3.Zero);
        using var _ = stage;
        var moved = Array.Empty<byte>();
        for (var at = 0; at < steps; at++)
        {
            foreach (var box in moving) box.Get<Transform3D>().Value.Position += step;
            moved = stage.Draw(1);
        }
        var drawn = stage.Renderer.ShadowStatistics;
        var views = Enumerable.Range(0, drawn.Views).Sum(view => (long)stage.Renderer.ShadowViewSide(view) * stage.Renderer.ShadowViewSide(view));
        check(drawn.CopiedTexels > 0 && Limit.AtMost(drawn.CopiedTexels, views * mostCopied), $"{path}, a field of {moving.Length} boxes that move: {drawn.CopiedTexels} of {views} texels of shadow are copied");
        var (still, _) = Placed(steps * step);
        using (still)
        {
            var differing = Pictures.Differing(moved, still.Draw(1));
            check(Limit.AtMost(differing, mostDiffering), $"{path}, a field of boxes that moved has the shadows of boxes that stand there ({differing} pixels differ)");
        }
    }

    private const float WideLux = 1_000, WideHeight = 4, PlateHeight = 2;

    /// <summary>A place on the ground under a plate whose edge is over its middle, the light straight above the edge.</summary>
    private static Stage UnderPlate<TLight>(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, TLight light, out Entity lamp) where TLight : unmanaged
    {
        const float wide = 3, thin = 0.02f;
        var stage = Lit(graphics, files, path, new Vector3(0, 1.2f, 2.5f), Vector3.Zero, WideLux * Grey / MathF.PI);
        Ground(stage);
        Box(stage, new Vector3(wide, thin, wide), new Vector3(-wide / 2, PlateHeight, 0));
        lamp = stage.World.Spawn(Transform3D.At(0, WideHeight, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) }, light);
        return stage;
    }

    /// <summary>The edge of a plate's shadow goes from dark to lit as the plate lets go of the light's disc, however many texels wide that is.</summary>
    private static void WideEdge<TLight>(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string name, TLight light)
        where TLight : unmanaged
    {
        const float mostOff = 0.07f;
        const int steps = 9, gathered = 48;
        // Half as wide as the edge: what a lamp's ball, or a sun's disc, is on the ground past an edge that is halfway to it or so high above it.
        var half = light is PointLight3D lamp ? lamp.Radius * PlateHeight / (WideHeight - PlateHeight) : PlateHeight * MathF.Tan(((DirectionalLight3D)(object)light).AngularSize / 2);
        using var stage = UnderPlate(graphics, files, path, light, out var placed);
        var without = stage.Draw(gathered);
        placed.Add(new Shadow3D { ContactLength = 0 });
        var with = stage.Draw(gathered);
        Capture(stage, path, $"wide-edge-{name}", with);
        var worst = 0f;
        var told = new List<string>();
        for (var step = -steps; step <= steps; step++)
        {
            var across = step / (float)steps;
            var at = new Vector3(across * half, 0, 0);
            var found = At(stage, with, at) / At(stage, without, at);
            // The share of a disc on one side of a line.
            var wanted = 0.5f + (MathF.Asin(across) + across * MathF.Sqrt(1 - across * across)) / MathF.PI;
            worst = MathF.Max(worst, MathF.Abs(found - wanted));
            told.Add($"{found:0.00}/{wanted:0.00}");
        }
        check(Limit.AtMost(worst, mostOff), $"{path}, a wide {name}'s shadow goes from dark to lit as its disc comes out, {worst:0.00} off at most ({string.Join(' ', told)})");
    }

    /// <summary>A shadow of half the strength takes half the light it did, and one of no softness has a sharp edge, whatever reads them.</summary>
    private static void StrengthAndSoftness(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float strength = 0.5f, tolerance = 0.03f, aside = 0.25f;
        const int gathered = 48;
        Vector3 dark = new(-1, 0, 0), halfLit = new(-aside, 0, 0);
        foreach (var filter in (ReadOnlySpan<ShadowFilter3D>)[ShadowFilter3D.Soft, ShadowFilter3D.Moments])
        {
            using var stage = UnderPlate(graphics, files, path,
                new PointLight3D { Intensity = WideLux * WideHeight * WideHeight, Unit = LightUnit3D.Candela, Range = 20, Radius = 0.5f }, out var lamp);
            stage.Renderer.ShadowFilter = filter;
            var without = stage.Draw(gathered);
            lamp.Add(new Shadow3D { ContactLength = 0, Strength = strength });
            var through = At(stage, stage.Draw(gathered), dark) / At(stage, without, dark);
            check(Limit.AtMost(MathF.Abs(through - (1 - strength)), tolerance), $"{path}, {filter}: a shadow of half the strength lets {through:0.00} of the light through");
            if (filter != ShadowFilter3D.Soft) continue;
            lamp.Get<Shadow3D>().Value.Strength = 1;
            var soft = At(stage, stage.Draw(gathered), halfLit) / At(stage, without, halfLit);
            lamp.Get<Shadow3D>().Value.Softness = 0;
            var sharp = At(stage, stage.Draw(gathered), halfLit) / At(stage, without, halfLit);
            check(soft > tolerance && Limit.AtMost(sharp, tolerance), $"{path}: {aside} m inside a shadow {soft:0.00} of the light comes through its soft edge, {sharp:0.00} through that of no softness");
        }
    }

    private const float Opacity = 0.5f;
    private static readonly Vector3 Tint = new(0.9f, 0.5f, 0.1f);
    /// <summary>What a <see cref="Pane"/> leaves of light: as solid as half a wall it lets three quarters through, half of it tinted.</summary>
    private static readonly Vector3 Tinted = Vector3.Lerp(Vector3.One, Tint, Opacity) * (1 - Opacity * Opacity);

    private static Entity Pane(Stage stage, float side, Vector3 at)
    {
        const float thickness = 0.02f;
        var glass = stage.Resources.Add("glass", new Material { Name = "glass", Color = new Vector4(Tint, Opacity), AlphaMode = AlphaMode3D.Blend, Specular = 0, Roughness = 1 });
        return stage.Place(stage.Mesh("pane", Mesh3D.Box(new Vector3(side, thickness, side), glass)), at);
    }

    /// <summary>A lamp's beam in the air is tinted past a pane.</summary>
    private static void BeamThroughGlass(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float candela = 4_000, height = 4, paneHeight = 2.4f, tolerance = 0.08f;
        var middle = new Vector3(0, 1, 0);
        using var stage = Lit(graphics, files, path, new Vector3(0, 1, 6), middle, candela / (height * height) * Grey / MathF.PI);
        stage.World.Spawn(Transform3D.At(0, height, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
            new SpotLight3D { Intensity = candela, Unit = LightUnit3D.Candela, Range = 10, Angle = 0.25f, Volumetric = 1 }, new Shadow3D());
        var without = stage.Draw(StillFrames);
        Pane(stage, 3, new Vector3(0, paneHeight, 0));
        var with = stage.Draw(StillFrames);
        Capture(stage, path, "glass-beam", with);
        float Of(byte[] picture, int channel) => Lighting.Around(picture, stage.Graphics.Width, stage.PixelOf(middle), channel: channel);
        var left = new Vector3(Of(with, 0) / Of(without, 0), Of(with, 1) / Of(without, 1), Of(with, 2) / Of(without, 2));
        check(Limit.AtMost((left - Tinted).Length(), tolerance), $"{path}: past a pane {left:0.00} of a beam is left in the air, {Tinted:0.00} of it should be");
    }

    /// <summary>What a pane lets through of a light: what is behind it is tinted, and nothing before it or beside it; the tint goes with the pane, and a pane that
    /// casts no shadow has none.</summary>
    private static void ThroughGlass<TLight>(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string name, TLight light, float behind)
        where TLight : unmanaged
    {
        const float tolerance = 0.04f, paneHeight = 1, across = -1, before = -0.6f;
        using var stage = Lit(graphics, files, path, new Vector3(0, 3, 5), Vector3.Zero, WideLux * Grey / MathF.PI);
        Ground(stage);
        Box(stage, new Vector3(0.2f), new Vector3(before, 2, 0));
        var pane = Pane(stage, 1.2f, new Vector3(across, paneHeight, 0));
        var lamp = stage.World.Spawn(Transform3D.At(0, WideHeight, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) }, light);
        var without = stage.Draw(FirstFrames);
        lamp.Add(new Shadow3D { ContactLength = 0 });
        Vector3 ground = new(behind, 0, 0), otherSide = new(-behind, 0, 0), top = new(before, 2.1f, 0);
        foreach (var filter in (ReadOnlySpan<ShadowFilter3D>)[ShadowFilter3D.Soft, ShadowFilter3D.Moments])
        {
            stage.Renderer.ShadowFilter = filter;
            var with = stage.Draw(FirstFrames);
            Capture(stage, path, $"glass-{name}-{filter}", with);
            Say("behind a pane", with, ground, Tinted);
            Say("before a pane", with, top, Vector3.One);
            Say("beside a pane", with, otherSide, Vector3.One);
            void Say(string where, byte[] picture, Vector3 at, Vector3 wanted)
            {
                var found = Left(picture, at);
                check(Limit.AtMost(Vector3.Abs(found - wanted).Length(), tolerance), $"{path}, {filter}: {where} {found:0.00} of a {name}'s light is left, {wanted:0.00} of it should be");
            }
        }
        pane.Get<Transform3D>().Value.Position.X = -across;
        var moved = stage.Draw(FirstFrames);
        check(Limit.AtMost((Left(moved, ground) - Vector3.One).Length(), tolerance) && Limit.AtMost((Left(moved, otherSide) - Tinted).Length(), tolerance),
              $"{path}: the tint of a {name}'s light goes with the pane ({Left(moved, ground):0.00}, {Left(moved, otherSide):0.00})");
        pane.Get<MeshInstance3D>().Value.CastShadow = false;
        var none = stage.Draw(FirstFrames);
        check(Limit.AtMost((Left(none, otherSide) - Vector3.One).Length(), tolerance), $"{path}: a pane that casts no shadow leaves a {name}'s light as it is ({Left(none, otherSide):0.00})");

        Vector3 Left(byte[] picture, Vector3 at)
        {
            var pixel = stage.PixelOf(at);
            float Share(int channel) => Lighting.Around(picture, stage.Graphics.Width, pixel, channel: channel) / MathF.Max(Lighting.Around(without, stage.Graphics.Width, pixel, channel: channel), 1e-4f);
            return new Vector3(Share(0), Share(1), Share(2));
        }
    }

    /// <summary>Of two lamps with shadows, one that shows its dust in the air: only its shadow is blurred for the fog. Once the other shows its dust too, its
    /// beam is that of a lamp that always did.</summary>
    private static void DustAlone(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int mostDiffering = 20;
        const float candela = 4_000, height = 4, apart = 1.5f, dusty = 1;
        (Stage Stage, Entity Other) Placed(float dustOfOther)
        {
            var made = Lit(graphics, files, path, new Vector3(0, 3, 7), new Vector3(0, 1, 0), candela / (height * height) * Grey / MathF.PI);
            Ground(made);
            Entity Lamp(float across, float dust)
            {
                Box(made, new Vector3(0.5f), new Vector3(across, 2, 0));
                return made.World.Spawn(Transform3D.At(across, height, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                    new SpotLight3D { Intensity = candela, Unit = LightUnit3D.Candela, Range = 10, Angle = 0.35f, Volumetric = dust }, new Shadow3D());
            }
            Lamp(-apart, dusty);
            return (made, Lamp(apart, dustOfOther));
        }
        var (both, _) = Placed(dusty);
        using (both)
        {
            both.Draw(1);
            var ofBoth = both.Renderer.ShadowStatistics.MomentTexels;
            var expected = both.Draw(StillFrames);
            var (one, other) = Placed(0);
            using (one)
            {
                one.Draw(1);
                var ofOne = one.Renderer.ShadowStatistics.MomentTexels;
                check(ofOne > 0 && ofOne * 2 == ofBoth, $"{path}, of two lamps' shadows {ofOne} texels are blurred for the fog where one shows its dust, {ofBoth} where both do");
                one.Draw(StillFrames);
                other.Get<SpotLight3D>().Value.Volumetric = dusty;
                var differing = Pictures.Differing(expected, one.Draw(StillFrames));
                check(Limit.AtMost(differing, mostDiffering), $"{path}, a lamp that shows its dust from now on has the beam of one that always did ({differing} pixels differ)");
            }
        }
    }

    /// <summary>A pole that slides through the air: no more of the shadow is copied than a slender box takes, and none of the pole is cut off.</summary>
    private static void SlenderMoving(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, bool isSun)
    {
        const int mostDiffering = 20, steps = 6;
        // The ball round both is the same. Both are told in squares, of which a pole thinner than one takes more than its share.
        const float lux = 1_000, height = 3, mostOfCube = 0.65f;
        Vector3 pole = new(0.1f, 0.1f, 2), place = new(0, 1, 0), step = new(0.07f, 0, 0);
        var cubeSide = pole.Length() / MathF.Sqrt(3);
        var light = isSun ? "sun" : "lamp";
        (Stage Stage, Entity Thing) Placed(Vector3 size, Vector3 at)
        {
            var made = Lit(graphics, files, path, new Vector3(0, 4, 4), Vector3.Zero, lux * Grey / MathF.PI);
            Ground(made);
            var thing = Box(made, size, at);
            if (isSun) Sun(made, lux, -Vector3.UnitY).Add(new Shadow3D());
            else
                made.World.Spawn(Transform3D.At(0, height, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                    new SpotLight3D { Intensity = lux * height * height, Unit = LightUnit3D.Candela, Range = 10, Angle = 0.8f }, new Shadow3D());
            made.Draw(StillFrames);
            return (made, thing);
        }
        long Drawn(Vector3 size, out byte[] picture)
        {
            var (stage, thing) = Placed(size, place);
            using (stage)
            {
                picture = [];
                for (var at = 1; at <= steps; at++)
                {
                    thing.Get<Transform3D>().Value.Position = place + at * step;
                    picture = stage.Draw(1);
                }
                return stage.Renderer.ShadowStatistics.CopiedTexels;
            }
        }
        var cube = Drawn(new Vector3(cubeSide), out _);
        var slender = Drawn(pole, out var moved);
        check(slender > 0 && Limit.AtMost(slender, cube * mostOfCube), $"{path}, a pole that slides under a {light} has {slender} texels of its shadow drawn, a cube as far across {cube}");
        var (still, _) = Placed(pole, place + steps * step);
        using (still)
        {
            var differing = Pictures.Differing(moved, still.Draw(1));
            check(Limit.AtMost(differing, mostDiffering), $"{path}, a pole that slid under a {light} has the shadow of one that stood there ({differing} pixels differ)");
        }
    }

    /// <summary>Two small boxes far apart under a sun: as they move, little more is drawn than for each alone, and the picture is that of boxes that stand
    /// there. Where nothing moved as much as a shadow shows, nothing is drawn, and what creeps has its shadow with it all the same.</summary>
    private static void MovingApart(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int mostDiffering = 20;
        const float lux = 100_000, least = 0.0002f, creeping = 0.1f;
        const int steps = 10;
        Vector3 size = new(0.4f), one = new(-3, 0.2f, 1), other = new(2, 0.2f, -3), step = new(0.07f, 0, 0.03f);
        (Stage Stage, Entity One, Entity Other) Placed(Vector3 first, Vector3 second)
        {
            var made = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
            Ground(made);
            var boxes = (Box(made, size, first), Box(made, size, second));
            Sun(made, lux, Vector3.Normalize(new Vector3(-1, -1, 0))).Add(new Shadow3D());
            made.Draw(StillFrames);
            return (made, boxes.Item1, boxes.Item2);
        }
        var (stage, near, far) = Placed(one, other);
        using var _ = stage;
        long Drawn(bool isNear, bool isFar, int at)
        {
            if (isNear) near.Get<Transform3D>().Value.Position = one + at * step;
            if (isFar) far.Get<Transform3D>().Value.Position = other + at * step;
            stage.Draw(1);
            return stage.Renderer.ShadowStatistics.CopiedTexels;
        }
        var (first, second, both) = (0L, 0L, 0L);
        for (var at = 1; at <= steps; at++) first = Drawn(true, false, at);
        stage.Draw(StillFrames);
        for (var at = 1; at <= steps; at++) second = Drawn(false, true, at);
        stage.Draw(StillFrames);
        for (var at = steps; at >= 0; at--) both = Drawn(true, true, at);
        check(first > 0 && second > 0 && Limit.AtMost(both, (first + second) * 1.1), $"{path}, two boxes that move far apart draw {both} texels of shadow, each alone {first} and {second}");

        var moved = stage.Draw(1);
        check(stage.Renderer.ShadowStatistics.MoverPieces == 0, $"{path}, boxes that stopped are not drawn into the shadow again");
        Same(moved, one, other, "after moving");
        var (drawn, frames) = (0, (int)(creeping / least));
        for (var at = 1; at <= frames; at++)
        {
            near.Get<Transform3D>().Value.Position = one + new Vector3(at * least, 0, 0);
            stage.Draw(1);
            drawn += stage.Renderer.ShadowStatistics.MoverPieces > 0 ? 1 : 0;
        }
        check(drawn > 0 && Limit.AtMost(drawn, frames / 2), $"{path}, a box that creeps is drawn into the shadow in {drawn} of {frames} frames");
        Same(stage.Draw(1), one + new Vector3(frames * least, 0, 0), other, "after creeping");

        void Same(byte[] picture, Vector3 first, Vector3 second, string when)
        {
            var (still, _, _) = Placed(first, second);
            using (still)
            {
                var differing = Pictures.Differing(picture, still.Draw(1));
                check(Limit.AtMost(differing, mostDiffering), $"{path}, the shadows {when} are those of boxes that stood there ({differing} pixels differ)");
            }
        }
    }

    /// <summary>A lamp of each kind turned down to nothing: the picture is as without it, and nothing is drawn into its shadow. Turned up again, after a
    /// still box was put elsewhere and another slid along, its shadows are where the boxes are from the first frame on.</summary>
    private static void TurnedDown(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float bright = 2000;
        const int steps = 6;
        Vector3 stillBefore = new(-1, 0.3f, 0), stillAfter = new(-0.6f, 0.3f, 0.8f), slidingBefore = new(1, 0.3f, -0.6f), step = new(-0.1f, 0, 0.1f);
        using var stage = Lit(graphics, files, path, new Vector3(0, 5, 5), Vector3.Zero, 100);
        using var other = Lit(graphics, files, path, new Vector3(0, 5, 5), Vector3.Zero, 100);
        (Entity Still, Entity Sliding, Entity[] Lamps) Place(Stage into, Vector3 still, Vector3 sliding)
        {
            Ground(into);
            var down = Transform3D.At(0.5f, 3, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) };
            into.World.Spawn(Transform3D.At(2, 3, 2), new PointLight3D { Intensity = bright / 4, Range = 12, Radius = 0.05f }, new Shadow3D());
            return (Box(into, new Vector3(0.6f), still, "still"), Box(into, new Vector3(0.6f), sliding, "sliding"),
            [
                into.World.Spawn(down, new PointLight3D { Intensity = bright, Range = 10, Radius = 0.1f }, new Shadow3D()),
                into.World.Spawn(down with { Position = new Vector3(-2, 3, 0) }, new SpotLight3D { Intensity = bright, Range = 10, Angle = 0.8f, Radius = 0.1f }, new Shadow3D()),
                into.World.Spawn(down with { Position = new Vector3(0, 3, 2) }, new AreaLight3D { Intensity = bright, Range = 10, Width = 0.5f, Height = 0.5f }, new Shadow3D()),
            ]);
        }
        void Turn(Entity[] lamps, float intensity)
        {
            lamps[0].Get<PointLight3D>().Value.Intensity = intensity;
            lamps[1].Get<SpotLight3D>().Value.Intensity = intensity;
            lamps[2].Get<AreaLight3D>().Value.Intensity = intensity;
        }
        var (still, sliding, lamps) = Place(stage, stillBefore, slidingBefore);
        stage.Draw(StillFrames);
        sliding.Get<Transform3D>().Value.Position = slidingBefore + step;
        stage.Draw();
        var moversWhileUp = stage.Renderer.ShadowStatistics.MoverPieces;
        Turn(lamps, 0);
        still.Get<Transform3D>().Value.Position = stillAfter;
        for (var at = 1; at <= steps; at++)
        {
            sliding.Get<Transform3D>().Value.Position = slidingBefore + at * step;
            stage.Draw();
        }
        var moversWhileDown = stage.Renderer.ShadowStatistics.MoverPieces;
        var down = stage.Draw(StillFrames);
        Turn(lamps, bright);
        var up = stage.Draw();

        var (_, _, others) = Place(other, stillAfter, slidingBefore + steps * step);
        var anew = other.Draw(StillFrames);
        Turn(others, 0);
        other.Draw();
        foreach (var lamp in others) lamp.Get<Shadow3D>().Value.Enabled = false;
        var without = other.Draw(StillFrames);
        Capture(stage, path, "turned-up", up);
        var (whileDown, whileUp) = (Pictures.Differing(down, without), Pictures.Differing(up, anew));
        check(down.Any(static channel => channel > 60) && whileDown == 0, $"{path}, lamps turned down to nothing: the picture is as without them ({whileDown} pixels differ)");
        check(whileUp == 0, $"{path}, lamps turned up again: their shadows are where things are now ({whileUp} pixels differ)");
        check(moversWhileDown > 0 && moversWhileDown < moversWhileUp, $"{path}, lamps turned down: what moves is drawn into the shadow of the one left on alone ({moversWhileDown} views of {moversWhileUp})");
    }

    /// <summary>A floor under a roof far above it, seen from so near that the sun's shadow is fitted to a small part of it:
    /// the roof still shades it.</summary>
    private static void SeenClose(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000, roofHeight = 4, eyeHeight = 0.25f;
        using var stage = Lit(graphics, files, path, new Vector3(0, eyeHeight, 0.1f), Vector3.Zero, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
        Ground(stage);
        var sun = Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -1, 0)));
        var open = At(stage, stage.Draw(FirstFrames), Vector3.Zero);
        Box(stage, new Vector3(4, 0.2f, 4), new Vector3(roofHeight, roofHeight, 0), "roof");
        sun.Add(new Shadow3D());
        var picture = stage.Draw(StillFrames);
        Capture(stage, path, "seen-close", picture);
        var under = At(stage, picture, Vector3.Zero);
        check(Limit.AtMost(under, open * Shadowed), $"{path}, a floor seen from {eyeHeight} m: the roof {roofHeight} m over it shades it ({under / open:P0} let through)");
    }

    /// <summary>A board filling the view, as a door is before it opens, taken away: what comes into view behind it is in
    /// the sun's shadow from its first frame on, before the shadows are fitted to how far is seen.</summary>
    private static void ComeIntoView(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000;
        const int framesAfter = 12;
        using var stage = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
        Ground(stage);
        var sun = Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -1, 0)));
        var open = At(stage, stage.Draw(FirstFrames), SunTarget);
        sun.Add(new Shadow3D());
        Box(stage, new Vector3(1.5f, 0.1f, 1.5f), new Vector3(1.2f, 2, 0), "roof");
        var board = Box(stage, new Vector3(4, 0.02f, 4), Vector3.Lerp(SunCamera, SunTarget, 0.1f), "board");
        stage.Draw(StillFrames);
        board.Get<Transform3D>().Value = Transform3D.At(0, -5, 0);
        var most = 0f;
        for (var frame = 0; frame < framesAfter; frame++)
        {
            var picture = stage.Draw(1);
            if (frame == 0) Capture(stage, path, "come-into-view", picture);
            most = MathF.Max(most, At(stage, picture, SunTarget));
        }
        check(Limit.AtMost(most, open * Shadowed), $"{path}, a board taken from before the camera: what is behind it is in shadow from the first frame on ({most / open:P0} let through at most)");
    }

    /// <summary>A sun that was there from the first frame on, of which nobody knew yet how far the camera sees, has shadows as sharp as one
    /// that comes once that is known: also where the camera sees nearly as far as the sun shadows.</summary>
    private static void FittedAfterTheFirst(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000, wall = 15.5f, nearer = 8, reach = 25;
        using var stage = Lit(graphics, files, path, new Vector3(0, 0, wall), Vector3.Zero, lux * Grey / MathF.PI);
        Box(stage, new Vector3(40, 40, 0.1f), Vector3.Zero, "wall");
        Box(stage, Vector3.One, new Vector3(0, 0, wall - nearer));
        var way = Vector3.Normalize(new Vector3(-1, -1, -1));
        var shadow = new Shadow3D { Cascades = 2, MaxDistance = reach };
        Sun(stage, lux, way).Add(shadow);
        stage.Draw(StillFrames);
        var first = stage.Renderer.ShadowViewTexels;
        Sun(stage, lux, way).Add(shadow);
        stage.Draw(FirstFrames);
        var both = stage.Renderer.ShadowViewTexels;
        check(both.Length == first.Length * 2 && both.AsSpan(0, first.Length).SequenceEqual(both.AsSpan(first.Length)),
            $"{path}, a sun there from the first frame has shadows as sharp as one that came later: texels of {string.Join(", ", both)} metres");
    }

    /// <summary>A sun that turns by less than shows draws nothing still again; one that turns slowly has its views follow it, not all in one frame, and its shadow
    /// is where that of a sun put there at once is.</summary>
    private static void DayPassing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000, trembles = 1e-6f, turnsAFrame = 1e-4f, most = 0.01f;
        const int frames = 300;
        using var stage = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
        Ground(stage);
        Box(stage, Vector3.One, new Vector3(0, 0.5f, 0));
        var sun = Sun(stage, lux, WayAt(0));
        sun.Add(new Shadow3D());
        stage.Draw(StillFrames);
        var drawn = 0;
        for (var frame = 0; frame < StillFrames; frame++)
        {
            Turn(frame % 2 * trembles);
            stage.Draw(1);
            drawn += stage.Renderer.ShadowStatistics.StillPieces;
        }
        check(drawn == 0, $"{path}, a sun that trembles by less than shows: {drawn} pieces of what stands still drawn again");

        var (all, atOnce) = (0, 0);
        for (var frame = 1; frame <= frames; frame++)
        {
            Turn(frame * turnsAFrame);
            stage.Draw(1);
            all += stage.Renderer.ShadowStatistics.StillPieces;
            atOnce = Math.Max(atOnce, stage.Renderer.ShadowStatistics.StillPieces);
        }
        var slowly = stage.Draw(1);
        Turn(1);
        stage.Draw(1);
        Turn(frames * turnsAFrame);
        var put = stage.Draw(1);
        var whole = stage.Renderer.ShadowStatistics.StillPieces;
        var apart = 0.0;
        for (var at = 0; at < put.Length; at++) apart += Math.Abs(put[at] - slowly[at]);
        apart /= put.Length * 255.0;
        check(all > 0 && atOnce < whole, $"{path}, a sun that turns slowly: {all} pieces drawn again in {frames} frames, at most {atOnce} in one, of {whole}");
        check(apart < most, $"{path}, a sun that has turned slowly: its picture is {apart:P2} from that of one put there");

        void Turn(float angle) => sun.Get<Transform3D>().Value = sun.Get<Transform3D>().Value with { Rotation = DarkAndBright.Facing(WayAt(angle)) };
        static Vector3 WayAt(float angle) => Vector3.Normalize(Vector3.Transform(new Vector3(-1, -1, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle)));
    }

    /// <summary>The camera sliding sideways over a box under the sun: the cascades scroll and draw only what comes in,
    /// and the shadow stays as it was.</summary>
    private static void Scrolling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float lux = 100_000;
        using var stage = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
        Ground(stage);
        Box(stage, Vector3.One, new Vector3(0, 0.5f, 0));
        var sun = Sun(stage, lux, Vector3.Normalize(new Vector3(-1, -1, 0)));
        var without = stage.Draw(FirstFrames);
        sun.Add(new Shadow3D());
        stage.Draw(StillFrames);
        for (var step = 0; step < 20; step++)
        {
            var eye = SunCamera + new Vector3(MathF.Sin(step * 0.3f) * 3, 0, 0);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(SunTarget - eye) };
            stage.Draw(1);
        }
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(SunCamera) with { Rotation = DarkAndBright.Facing(SunTarget - SunCamera) };
        var with = stage.Draw(1);
        Compare(stage, without, with, [new(-2.5f, 0, 0), new(-1, 0, 1.5f), new(0, 0, 2), new(-1.5f, 0, -1.5f)], LitTolerance,
            [new(-1, 0, 0), new(-0.7f, 0, -0.3f)], Shadowed, $"{path}, cascades scrolled", check);
    }

    /// <summary>A walk past many posts under the sun: what came into the shadows on the way is as in a picture of a camera that was there from the start, also where the card
    /// knows from afar which places are wholly lit or dark.</summary>
    private static void WalkedPast(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int posts = 24, steps = 80, mostDiffering = 60;
        const float lux = 100_000, apart = 1.3f, stride = 0.25f;
        Vector3 size = new(0.15f, 1.5f, 0.15f);
        Stage Placed()
        {
            var made = Lit(graphics, files, path, SunCamera, SunTarget, lux * MathF.Sqrt(0.5f) * Grey / MathF.PI);
            Ground(made);
            for (var at = 0; at < posts; at++) Box(made, size, new Vector3(at * apart, size.Y / 2, at % 3 - 1));
            Sun(made, lux, Vector3.Normalize(new Vector3(-1, -1, 0))).Add(new Shadow3D());
            return made;
        }
        static void Stand(Stage stage, int step)
        {
            var along = new Vector3(step * stride, 0, 0);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(SunCamera + along) with { Rotation = DarkAndBright.Facing(SunTarget - SunCamera) };
        }
        using var walked = Placed();
        walked.Draw(StillFrames);
        for (var step = 1; step <= steps; step++)
        {
            Stand(walked, step);
            walked.Draw(1);
        }
        using var stood = Placed();
        Stand(stood, steps);
        stood.Draw(StillFrames);
        var differing = Pictures.Differing(walked.Draw(1), stood.Draw(1));
        check(Limit.AtMost(differing, mostDiffering), $"{path}, after a walk past {posts} posts their shadows are those of a camera that stood there ({differing} pixels differ)");
    }
}
