// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Import;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The light from everywhere where the picture is hard on it, and in large scenes: no halo where the
/// half-sized screen light meets a near edge; still with temporal antialiasing; whole as the window is resized; no seam
/// where the probes' and the field's cascades meet along a long street; Sponza and Bistro seen in the sun; a figure
/// standing in the house; a decal laid on its lit floor.</summary>
static partial class GiScenarios
{
    /// <summary>Where Crytek Sponza's glTF is, unless FLUXION_SPONZA says, and where Lumberyard Bistro was unpacked,
    /// unless FLUXION_BISTRO says.</summary>
    private const string SponzaFile = @"D:\FluxionTestScenes\khronos-samples\Models\Sponza\glTF\Sponza.gltf";
    public const string BistroFolder = @"D:\FluxionTestScenes\Bistro_v5_2";
    /// <summary>How much a halo may brighten or darken a wall beside a near edge, against the probes' alone.</summary>
    private const float MostHalo = 0.05f;
    /// <summary>The most a long street's ground may step in light from one row of the picture to the next.</summary>
    private const float MostSeam = 0.04f;
    /// <summary>How far a decal's red against its floor's may be from what its colour says.</summary>
    private const float MostDecalChange = 0.15f;

    private static void Robust(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{graphics.Device.Backend} {path}";
        Edges(graphics, files, path, folder, check, what);
        Antialiased(graphics, files, path, folder, check, what);
        Resized(graphics, files, path, folder, check, what);
        Console.WriteLine($"  {what}: the renderer has no multisampled path, so the light from everywhere and its reflections are not tried with MSAA");
    }

    /// <summary>A thin pillar three metres before a sunlit wall: the wall beside its edges is as bright, against the
    /// wall further off, with the screen's half-sized light as with the probes' alone.</summary>
    private static void Edges(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        float Ratio(bool screen, string name)
        {
            const float Ev100 = 13;
            var stage = Lighting.Lit(graphics, files, path, out var environment);
            using var _ = stage;
            environment.Get<Environment3D>().Value.AmbientIntensity = SkyNits;
            stage.World.Spawn(new GlobalIllumination3D { ScreenSpace = screen, Reflections = false });
            var grey = Lighting.Matte(stage, "grey", new Vector4(0.5f, 0.5f, 0.5f, 1));
            var white = Lighting.Matte(stage, "white", new Vector4(0.9f, 0.9f, 0.9f, 1));
            stage.Place(stage.Mesh("ground", Mesh3D.Box(new Vector3(40, 0.2f, 40), grey)), new Vector3(0, -0.1f, 0));
            stage.Place(stage.Mesh("wall", Mesh3D.Box(new Vector3(12, 6, 0.3f), grey)), new Vector3(0, 3, -6));
            stage.Place(stage.Mesh("pillar", Mesh3D.Box(new Vector3(0.15f, 5, 0.15f), white)), new Vector3(0, 2.5f, -3));
            stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(new Vector3(0.2f, -0.5f, -1)) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
            stage.Renderer.Output = Output3D.ScRgb;
            Look(stage, new Vector3(0, 2, 3), new Vector3(0, 2.2f, -6));
            using var target = new Target(stage);
            GlobalIllumination.AwaitFields(stage);
            target.Draw(Settling);
            var picture = target.Draw(1);
            GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", name + ".png"));
            // The pillar's edges on the picture's middle row, and the wall a pixel or two beside them and further off.
            var (width, row) = ((int)graphics.Width, (int)graphics.Height / 2);
            var (left, right) = (stage.PixelOf(new Vector3(-0.075f, 2.2f, -3)).X, stage.PixelOf(new Vector3(0.075f, 2.2f, -3)).X);
            float Column(int x)
            {
                var sum = 0f;
                for (var y = row - 10; y <= row + 10; y++) sum += GlobalIllumination.Luminance(picture, (y * width + x) * 4);
                return sum;
            }
            var near = Column(left - 2) + Column(right + 2);
            var far = Column(left - 14) + Column(right + 14);
            return near / far;
        }
        var (withScreen, probesOnly) = (Ratio(true, "edges-screen"), Ratio(false, "edges-probes"));
        var halo = MathF.Abs(withScreen / probesOnly - 1);
        check(Limit.AtMost(halo, MostHalo), $"{what}, a thin pillar before a sunlit wall: no halo where the half-sized screen light meets its edges ({halo:P1} off the probes' alone)");
    }

    /// <summary>The house and a mirror floor with temporal antialiasing: still pictures hold still, and their light
    /// is as without it.</summary>
    private static void Antialiased(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const int FillingFrames = 300, PicturesAveraged = 12, FramesApart = 20;
        float Mean(float[] picture)
        {
            var sum = 0.0;
            for (var at = 0; at < picture.Length; at += 4) sum += GlobalIllumination.Luminance(picture, at);
            return (float)(sum / (picture.Length / 4));
        }
        float Drawn(bool jitter)
        {
            var house = Build(graphics, files, path, 9);
            using var stage = house.Stage;
            stage.Camera.Get<Camera3D>().Value.Jitter = jitter;
            Look(stage, new Vector3(-1.5f, 1.6f, 3.5f), new Vector3(-Width / 2, 1, -Depth / 2));
            Inspect(stage, $"{what}, the house {(jitter ? "with" : "without")} temporal antialiasing", folder, $"house-taa-{jitter}", check);
            // The light goes on filling the rooms, bounce by bounce, and then wanders a little about what it comes to.
            using var target = new Target(stage);
            target.Draw(FillingFrames);
            var light = 0f;
            for (var picture = 0; picture < PicturesAveraged; picture++) light += Mean(target.Draw(FramesApart)) / PicturesAveraged;
            return light;
        }
        var (with, without) = (Drawn(true), Drawn(false));
        check(Limit.Below(MathF.Abs(with / without - 1), 0.05f), $"{what}, the house with temporal antialiasing: its light is as without ({with / without - 1:P1} off)");
        using var mirror = MirrorStage(graphics, files, path);
        mirror.Camera.Get<Camera3D>().Value.Jitter = true;
        mirror.Place(mirror.Mesh("mirror", Mesh3D.Plane(40, Metal(mirror, MirrorRoughness))), Vector3.Zero);
        var box = new Vector3(0, 1, -4);
        mirror.Place(mirror.Mesh("box", Mesh3D.Box(Vector3.One, Glow(mirror))), box);
        mirror.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1, 3) with { Rotation = DarkAndBright.Facing(new Vector3(0, -0.5f, -6)) };
        var picture = Inspect(mirror, $"{what}, a mirror floor with temporal antialiasing", folder, "mirror-taa", check);
        var shown = Around(mirror, picture, mirror.PixelOf(box with { Y = -box.Y }), 2);
        check(Limit.AtLeast(shown, LeastReflected * GlowNits), $"{what}, a mirror floor with temporal antialiasing: the box shows in it ({shown:F1} nits of {GlowNits})");
    }

    /// <summary>The house drawn at one size, then larger, smaller, odd and tiny, then the first again: each first frame
    /// at a new size is whole and near what it settles to, the probes kept across.</summary>
    private static void Resized(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        var house = Build(graphics, files, path, 9);
        using var stage = house.Stage;
        Look(stage, new Vector3(-1.5f, 1.6f, 3.5f), new Vector3(-Width / 2, 1, -Depth / 2));
        GlobalIllumination.AwaitFields(stage);
        using (var first = new Target(stage)) first.Draw(Settling);
        foreach (var (width, height) in (ReadOnlySpan<(uint, uint)>)[(384, 288), (160, 120), (257, 193), (32, 24), (graphics.Width, graphics.Height)])
        {
            using var target = new Target(stage, width, height);
            var at = target.Draw(1);
            var settled = target.Draw(60);
            var off = Change(at, settled);
            check(Lighting.Finite(at) && off < 0.1f, $"{what}, the house resized to {width}x{height}: its first frame is whole and near what it settles to ({off:P1} off)");
        }
    }

    private static void Scenes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{graphics.Device.Backend} {path}";
        if (!Skipped("a long street")) Street(graphics, files, path, folder, check, what);
        if (!Skipped("Sponza")) Sponza(graphics, files, path, folder, check, what);
        if (!Skipped("Bistro")) BistroLit(graphics, files, path, folder, check, what);
        if (!Skipped("a figure")) Figure(graphics, files, path, folder, check, what);
        if (!Skipped("a red decal")) DecalLit(graphics, files, path, folder, check, what);
    }

    /// <summary>A street three hundred metres long, houses down one side: walked along, every frame whole and the
    /// ground's light along the picture's middle without a step where the cascades meet.</summary>
    private static void Street(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float Ev100 = 14, Length = 300;
        var stage = Lighting.Lit(graphics, files, path, out var environment);
        using var _ = stage;
        environment.Get<Environment3D>().Value.AmbientIntensity = SkyNits;
        var chosen = Environment.GetEnvironmentVariable("FLUXION_GI_SCREEN");
        if (chosen != "none")
            stage.World.Spawn(new GlobalIllumination3D { ScreenSpace = chosen is null or "light", Reflections = chosen is null or "reflections" });
        var grey = Lighting.Matte(stage, "grey", new Vector4(0.4f, 0.4f, 0.4f, 1));
        var walls = Lighting.Matte(stage, "walls", new Vector4(0.6f, 0.55f, 0.5f, 1));
        stage.Place(stage.Mesh("ground", Mesh3D.Box(new Vector3(60, 0.2f, Length + 40), grey)), new Vector3(0, -0.1f, -Length / 2));
        for (var at = 0f; at < Length; at += 12)
            stage.Place(stage.Mesh("house", Mesh3D.Box(new Vector3(8, 6 + at % 5, 9), walls)), new Vector3(-10, 3 + at % 5 / 2, -at));
        stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(SunWay) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(Ev100);
        stage.Renderer.Output = Output3D.ScRgb;
        Look(stage, new Vector3(2, 1.7f, 10), new Vector3(2, 1.2f, -10));
        using var target = new Target(stage);
        GlobalIllumination.AwaitFields(stage);
        target.Draw(Settling);
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        var (finite, seam, flicker) = (true, 0f, 0f);
        float[]? before = null;
        for (var frame = 0; frame < 240; frame++)
        {
            var z = 10 - frame * 0.25f;
            Look(stage, new Vector3(2, 1.7f, z), new Vector3(2, 1.2f, z - 20));
            var picture = target.Draw(1);
            finite &= Lighting.Finite(picture);
            if (frame == 120) GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", "street.png"));
            // The ground straight ahead, from the picture's foot to near the horizon: each row against the next.
            var horizon = stage.PixelOf(new Vector3(2, 0, z - 400)).Y;
            var rows = new List<float>();
            for (var y = height - 2; y > horizon + 6; y--)
            {
                var sum = 0f;
                for (var x = width / 2 + 10; x < width / 2 + 40; x++) sum += GlobalIllumination.Luminance(picture, (y * width + x) * 4);
                rows.Add(sum);
            }
            for (var row = 2; row < rows.Count; row++)
            {
                var step = MathF.Abs(rows[row] - 2 * rows[row - 1] + rows[row - 2]) / MathF.Max(rows[row - 1], 1e-6f);
                if (step > seam && Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "street")
                {
                    Console.WriteLine($"    frame {frame}, picture row {height - 2 - row + 1}: {step:P1} ({rows[row - 2]:F1}, {rows[row - 1]:F1}, {rows[row]:F1})");
                    GlobalIllumination.Save(picture, graphics.Width, graphics.Height, Path.Combine(folder, "gi", "street-step.png"));
                }
                seam = MathF.Max(seam, step);
            }
            if (before is not null && frame > 5) flicker = MathF.Max(flicker, Change(picture, before));
            before = picture;
        }
        check(finite, $"{what}, a long street walked along: no NaN and nothing infinite");
        check(Limit.AtMost(seam, MostSeam), $"{what}, a long street walked along: the ground shows no step where the cascades meet ({seam:P1} at most from row to row, past the trend)");
        Console.WriteLine($"  {what}, a long street walked along: the picture changes by {flicker:P1} at most from frame to frame as the camera walks");
    }

    /// <summary>Crytek Sponza under a high sun, seen from round its court.</summary>
    private static void Sponza(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        using var model = ReadSponza(out var file);
        if (model is null)
        {
            Console.WriteLine($"  {what}: no Sponza at {file}, not walked");
            return;
        }
        SunlitPlaces(graphics, files, path, folder, check, $"{what}, Sponza", "sponza", model, new Vector3(0.25f, -1, 0.15f), _ =>
        [
            (new(-9, 1.7f, 0), new(9, 3, 0)),
            (new(8, 1.7f, 0), new(-8, 5, 2)),
            (new(0, 7, 4.5f), new(0, 2, -4)),
            (new(-11, 1.5f, 4), new(-11, 4, -4)),
        ]);
    }

    /// <summary>Lumberyard Bistro's exterior under a high sun, from where FLUXION_BISTRO says or its usual place: seen in
    /// its street, at a person's eye looking along it either way, and from above a lamp post's height looking down it.
    /// The line the Bistro walk takes runs through buildings' shells before it comes to the open street, three quarters
    /// along.</summary>
    private static void BistroLit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        const float EyeHeight = 1.7f, Raised = 6, StreetFarPlane = 1000;
        var unpacked = Environment.GetEnvironmentVariable("FLUXION_BISTRO") is { Length: > 0 } given ? given : BistroFolder;
        using var model = Bistro.ReadIfThere(unpacked);
        if (model is null)
        {
            Console.WriteLine($"  {what}: no Bistro in {unpacked}, not lit");
            return;
        }
        SunlitPlaces(graphics, files, path, folder, check, $"{what}, Bistro", "bistro", model, new Vector3(0.3f, -1, 0.5f), middles =>
        {
            // Along the longer side of where most of its instances are, through the middle, as the Bistro walk goes.
            var (low, high) = Bistro.Middling(middles);
            var middle = (low + high) / 2;
            var (start, end) = high.X - low.X >= high.Z - low.Z
                ? (new Vector3(low.X, low.Y + EyeHeight, middle.Z), new Vector3(high.X, low.Y + EyeHeight, middle.Z))
                : (new Vector3(middle.X, low.Y + EyeHeight, low.Z), new Vector3(middle.X, low.Y + EyeHeight, high.Z));
            var street = Vector3.Lerp(start, end, 0.8f);
            return
            [
                (street, end),
                (street, Vector3.Lerp(start, end, 0.6f)),
                (street + new Vector3(0, Raised, 0), end with { Y = start.Y - EyeHeight }),
            ];
        }, StreetFarPlane);
    }

    /// <summary>A model under a high sun, seen from each place <paramref name="placesOf"/> picks among its instances'
    /// middles: every frame whole, each place still, and no lone bright pixels in what the light from everywhere and its
    /// reflections add to the sun's own light. Counted in the whole picture, the sun's own glints on thin edges its
    /// shadows break into dots would count, standing alone against the dim light of the shade beside them; and parts
    /// thinner than a pixel (a chair's legs, a rail), which with no antialiasing are drawn as dots, stand alone in any
    /// light, so their lone pixels are set aside and said, found where the normals view faces apart from all round.</summary>
    private static void SunlitPlaces(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string named,
        string file, ImportedModel model, Vector3 sunWay, Func<List<Vector3>, (Vector3 From, Vector3 At)[]> placesOf, float farPlane = 0)
    {
        const float SceneEv100 = 12, SceneNearPlane = 0.05f;
        (Vector3 From, Vector3 At)[] places = [];
        Stage Lit(bool gi)
        {
            var stage = Lighting.Lit(graphics, files, path, out var environment);
            environment.Get<Environment3D>().Value.AmbientIntensity = gi ? SkyNits : 0;
            var chosen = Environment.GetEnvironmentVariable("FLUXION_GI_SCREEN");
            if (gi && chosen != "none")
                stage.World.Spawn(new GlobalIllumination3D { ScreenSpace = chosen is null or "light", Reflections = chosen is null or "reflections" });
            var spawned = new Models.Spawned();
            Models.Spawn(stage, model, file, spawned);
            if (places.Length == 0) places = placesOf(spawned.Middles);
            stage.World.Spawn(Transform3D.At(0, 30, 0) with { Rotation = DarkAndBright.Facing(sunWay) }, new DirectionalLight3D { Illuminance = SunLux }, new Shadow3D());
            stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(SceneEv100);
            if (farPlane > 0) stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(MathF.PI / 3, SceneNearPlane, farPlane);
            stage.Renderer.Output = Output3D.ScRgb;
            return stage;
        }
        string Named((Vector3 From, Vector3 At) place) =>
            $"{named} from ({place.From.X:0}, {place.From.Y:0}, {place.From.Z:0}) toward ({place.At.X:0}, {place.At.Y:0}, {place.At.Z:0})";
        var pictures = new List<float[]>();
        using (var lit = Lit(true))
        {
            for (var place = 0; place < places.Length; place++)
            {
                Look(lit, places[place].From, places[place].At);
                pictures.Add(Inspect(lit, Named(places[place]), folder, $"{file}-{place}", check, sparks: false));
            }
            if (lit.Renderer.Gi is { } gi)
                Console.WriteLine($"  {named}: {gi.Fields.MadeCount} meshes' fields in the atlas, halved {gi.Fields.HalvedCount} times to fit, {gi.Fields.LeftOutCount} left out; {gi.Fields.AskedVoxels / 1e6:F1} M voxels asked, {gi.Fields.PlacedVoxels / 1e6:F1} M placed of {gi.Fields.AtlasVoxels / 1e6:F1} M");
        }
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        using var sunlit = Lit(false);
        for (var place = 0; place < places.Length; place++)
        {
            Look(sunlit, places[place].From, places[place].At);
            using var target = new Target(sunlit);
            target.Draw(Settling);
            var sunOnly = target.Draw(1);
            sunlit.Scene.DebugView = DebugView3D.Normals;
            var apart = Apart(target.Draw(1), width, height);
            sunlit.Scene.DebugView = DebugView3D.None;
            var added = new float[sunOnly.Length];
            for (var index = 0; index < added.Length; index++) added[index] = MathF.Max(pictures[place][index] - sunOnly[index], 0);
            if (Environment.GetEnvironmentVariable("FLUXION_GI_DEBUG") == "sparks")
            {
                GlobalIllumination.Save(added, (uint)width, (uint)height, Path.Combine(folder, "gi", $"{file}-{place}-added.png"));
                GlobalIllumination.Save(sunOnly, (uint)width, (uint)height, Path.Combine(folder, "gi", $"{file}-{place}-sun.png"));
            }
            var (count, share) = Sparks(added, width, height, pictures[place], apart, out var geometry);
            check(Limit.AtMost(share, MostSparks),
                $"{Named(places[place])}: no lone bright pixels in the light from everywhere ({count}, {share:P3} of them; {geometry} more on parts thinner than a pixel)");
        }
    }

    /// <summary>Crytek Sponza with its pictures, from where FLUXION_SPONZA says or its usual place; null where it is not.</summary>
    public static ImportedModel? ReadSponza(out string file)
    {
        file = Environment.GetEnvironmentVariable("FLUXION_SPONZA") is { Length: > 0 } given ? given : SponzaFile;
        if (!File.Exists(file)) return null;
        var where = Path.GetDirectoryName(file)!;
        return ImportedModel.Read(File.ReadAllBytes(file), new ImportOptions
        {
            Flags = new ImportOptions().Flags | ImportFlags.FetchImages,
            Fetch = name => File.Exists(Path.Combine(where, name)) ? File.ReadAllBytes(Path.Combine(where, name)) : null,
        });
    }

    /// <summary>The figure FLUXION_TEST_VRM names standing in the sunlit house: whole, no lone bright pixels, still.</summary>
    private static void Figure(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is not { Length: > 0 } file || !File.Exists(file))
        {
            Console.WriteLine($"  {what}: no figure named by FLUXION_TEST_VRM, none stood in the house");
            return;
        }
        using var model = ImportedModel.Read(File.ReadAllBytes(file));
        foreach (var toon in (ReadOnlySpan<bool>)[true, false])
        {
            var house = Build(graphics, files, path, 9);
            using var stage = house.Stage;
            var spawned = new Models.Spawned();
            Models.Spawn(stage, model, "figure", spawned);
            foreach (var (entity, rest) in spawned.Skinned) rest.CopyTo(stage.Deformations.Bones(entity.Id, rest.Length));
            if (!toon)
                foreach (var handle in spawned.Meshes)
                    foreach (var surface in stage.Resources.Get(handle)!.Surfaces)
                        if (stage.Resources.Get(surface.Material) is { } material)
                        {
                            material.Unlit = false;
                            material.Toon = null;
                            material.Changed();
                        }
            Look(stage, new Vector3(0.6f, 1.3f, 2.6f), new Vector3(0, 1, 0));
            Inspect(stage, $"{what}, the figure in the sunlit house, {(toon ? "as its toon materials say" : "lit as plain materials")}", folder, $"figure-{(toon ? "toon" : "plain")}", check);
        }
    }

    /// <summary>A red decal on the house's floor, the house lit by the sky alone: the floor under it is as much redder
    /// with the light from everywhere as its colour says, against the same floor drawn without it.</summary>
    private static void DecalLit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check, string what)
    {
        var spot = new Vector3(-1.8f, 0, -3);
        var colour = new Vector3(0.8f, 0.12f, 0.1f);
        float Red(bool decal)
        {
            var house = Build(graphics, files, path, 9, sun: false);
            using var stage = house.Stage;
            if (decal)
                stage.World.Spawn(Transform3D.At(spot + new Vector3(0, 0.1f, 0)) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) },
                    new Decal3D { Tint = new Color(colour.X, colour.Y, colour.Z, 1), Size = new Vector3(0.8f, 0.8f, 0.4f) });
            Look(stage, new Vector3(-1.8f, 1.6f, -1), spot);
            var picture = Inspect(stage, $"{what}, the house's floor {(decal ? "with" : "without")} a red decal", folder, decal ? "decal-floor" : "decal-floor-bare", check);
            var (width, pixel) = ((int)graphics.Width, stage.PixelOf(spot));
            var red = 0f;
            for (var y = pixel.Y - 1; y <= pixel.Y + 1; y++)
                for (var x = pixel.X - 1; x <= pixel.X + 1; x++)
                    red += picture[(y * width + x) * 4];
            return red;
        }
        // A decal's colour is written in sRGB, as a light's is.
        var linearRed = Color.Decode(colour.X);
        var ratio = Red(true) / MathF.Max(Red(false), 1e-6f) / (linearRed / Reflectance);
        check(Limit.Below(MathF.Abs(ratio - 1), MostDecalChange),
            $"{what}, a red decal on the house's floor: the light from everywhere lights it as the floor, by its colour ({ratio:P0} of what its colour says)");
    }
}
