// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The lit picture: each kind of light in its physical units against what it should give a grey wall, many
/// lights binned as one would be and every one of a floor's found where it reaches, back faces and mirrored ones lit as
/// their fronts, the tone curves in order, HDR written in nits, the dither, the temporal gathering with no ghosts, and
/// exposure, automatic, at its limits, at its two speeds, and local.</summary>
static class Lighting
{
    /// <summary>The walls' grey: what a Lambert surface reflects of the light reaching it.</summary>
    private const float Grey = 0.8f;
    /// <summary>What the light a check measures is exposed to: half of white.</summary>
    private const float Aimed = 0.5f;
    private const float Tolerance = 0.05f;
    /// <summary>Half the side of the block of pixels a measure averages, the dither averaged out.</summary>
    private const int Block = 3;
    private const float FrameSeconds = 1f / 30;
    /// <summary>What automatic exposure brings a scene's average to: one over 1.2 times eight (EV100 is the scene's
    /// log average plus three).</summary>
    private const float MeteredAverage = 1 / (1.2f * 8);
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private static readonly Quaternion FacingAway = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [Units, Gloss, Bins, Faces, Curves, Outputs, Dither, Temporal, EmptyBehind, Exposure, Local, RoundTheSun, Wild];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A stage lit only by its lights: no light from everywhere, a black background, the light clipped at
    /// white and exposed as set.</summary>
    public static Stage Lit(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, out Entity environment, float? frameSeconds = null)
    {
        var stage = new Stage(graphics, files, path, frameSeconds);
        stage.Scene.DebugView = DebugView3D.None;
        environment = stage.World.Spawn(new Environment3D { AmbientIntensity = 0, Tonemap = Tonemap3D.Clip });
        stage.World.Spawn(new Background3D { Color = new Vector4(0, 0, 0, 1) });
        stage.Camera.Add(Exposure3D.At(10));
        return stage;
    }

    public static Handle<Material> Matte(Stage stage, string name, Vector4 colour, bool doubleSided = false) =>
        stage.Resources.Add(name, new Material { Name = name, Color = colour, Specular = 0, Roughness = 1, DoubleSided = doubleSided });

    private static Handle<Material> GreyMatte(Stage stage) => Matte(stage, "grey", new Vector4(Grey, Grey, Grey, 1));

    private static Entity Wall(Stage stage, float size = 20) => stage.Place(stage.Mesh("wall", Mesh3D.Plane(size, GreyMatte(stage))), Vector3.Zero, FacingCamera);

    /// <summary>The camera set to show <paramref name="nits"/> as <paramref name="aimed"/>: an exposure is one over
    /// 1.2 times two to the EV100.</summary>
    private static void Expose(Stage stage, float nits, float aimed = Aimed) =>
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(nits / (aimed * 1.2f)));

    public static float Decoded(float encoded) => encoded <= 0.04045f ? encoded / 12.92f : MathF.Pow((encoded + 0.055f) / 1.055f, 2.4f);

    public static float Encoded(float linear) => linear <= 0.0031308f ? linear * 12.92f : 1.055f * MathF.Pow(linear, 1 / 2.4f) - 0.055f;

    /// <summary>The linear light around a pixel of an eight-bit picture, one channel averaged over a block.</summary>
    public static float Around(byte[] picture, uint width, (int X, int Y) at, int half = Block, int channel = 1)
    {
        var (sum, count) = (0f, 0);
        for (var y = at.Y - half; y <= at.Y + half; y++)
            for (var x = at.X - half; x <= at.X + half; x++, count++) sum += Decoded(picture[(y * (int)width + x) * 4 + channel] / 255f);
        return sum / count;
    }

    /// <summary>The eight-bit values around a pixel, averaged as they are.</summary>
    private static float MeanByte(byte[] picture, uint width, (int X, int Y) at, int half = Block, int channel = 1)
    {
        var (sum, count) = (0f, 0);
        for (var y = at.Y - half; y <= at.Y + half; y++)
            for (var x = at.X - half; x <= at.X + half; x++, count++) sum += picture[(y * (int)width + x) * 4 + channel];
        return sum / count;
    }

    /// <summary>One channel of a picture read as floats, averaged over a block.</summary>
    private static float AroundFloat(float[] picture, uint width, (int X, int Y) at, int half = Block, int channel = 1)
    {
        var (sum, count) = (0f, 0);
        for (var y = at.Y - half; y <= at.Y + half; y++)
            for (var x = at.X - half; x <= at.X + half; x++, count++) sum += picture[(y * (int)width + x) * 4 + channel];
        return sum / count;
    }

    private static bool Close(float measured, float expected, float tolerance = Tolerance) => Limit.AtMost(MathF.Abs(measured - expected), MathF.Abs(expected) * tolerance);

    /// <summary>Each kind of light, alone in front of a grey wall, against the illuminance it should give the wall's
    /// middle: the wall then sends Grey times that over pi nits toward the eye.</summary>
    private static void Units(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out _);
        Wall(stage);
        var middle = stage.PixelOf(Vector3.Zero);
        void Measure<T>(Vector3 place, T light, float illuminance, string what) where T : unmanaged
        {
            var lamp = stage.World.Spawn(Transform3D.At(place), light);
            var expected = Grey * illuminance / MathF.PI;
            Expose(stage, expected);
            var measured = Around(stage.Draw(2), graphics.Width, middle) / Aimed * expected;
            check(Close(measured, expected), $"{path}: {what} gives the wall {expected:0.###} nits ({measured:0.###})");
            lamp.Despawn();
        }
        const float Candela = 100, Nits = 100, FarAway = 1000;
        Measure(new Vector3(0, 0, 3), new DirectionalLight3D { Illuminance = 1000 }, 1000, "a sun of 1000 lux");
        Measure(Vector3.UnitZ, PointLight3D.Of(Candela * 4 * MathF.PI, FarAway), Candela, "a point light of 400 pi lumens a metre away");
        Measure(Vector3.UnitZ * 2, new PointLight3D { Intensity = Candela, Unit = LightUnit3D.Candela, Range = FarAway }, Candela / 4,
            "one of 100 candela two metres away");
        Measure(Vector3.UnitZ, SpotLight3D.Of(Candela * 4 * MathF.PI, MathF.PI / 4, FarAway), Candela,
            "a spot light of 400 pi lumens, in its middle as bright as a point light, as Blender has it,");
        // A disc of radius R, d away, sending L nits: pi L R^2 / (R^2 + d^2).
        const float Radius = 0.5f;
        var disc = MathF.PI * Nits * Radius * Radius / (Radius * Radius + 1);
        Measure(Vector3.UnitZ, new AreaLight3D { Shape = AreaShape3D.Disc, Width = Radius * 2, Height = Radius * 2, Intensity = Nits, Unit = LightUnit3D.Nits, Range = FarAway },
            disc, "a disc of 100 nits a metre away");
        Measure(Vector3.UnitZ, new AreaLight3D
        {
            Shape = AreaShape3D.Disc, Width = Radius * 2, Height = Radius * 2, Intensity = Nits * MathF.PI * MathF.PI * Radius * Radius, Range = FarAway,
        }, disc, "the same disc in lumens");
        Measure(Vector3.UnitZ, new AreaLight3D { Width = 1, Height = 2, Intensity = Nits, Unit = LightUnit3D.Nits, Range = FarAway },
            Rectangle(Nits, 1, 2, 1), "a rectangle of 100 nits, one by two, a metre away");

        // A lamp's own file, that changes while it shines.
        const string Lamp = "res://lamp.ies";
        const float Middle = 0.1f;
        byte[] Shining(float down, float aside) => System.Text.Encoding.ASCII.GetBytes(FormattableString.Invariant(
            $"IESNA:LM-63-2002\nTILT=NONE\n1 1000 1 4 1 1 2 0 0 0\n1 1 100\n0 45 90 180\n0\n{down} {down} {aside} {aside}\n"));
        stage.Resources.AddLoader(new IesLoader());
        files.Lay(Lamp, Shining(1000, 1000));
        var profile = stage.Resources.Load<IesProfile>(Lamp);
        var profiled = new PointLight3D { Intensity = Candela, Unit = LightUnit3D.Candela, Range = FarAway, Profile = profile };
        Measure(Vector3.UnitZ, profiled, Candela, "a lamp whose file says that it shines alike to all sides");
        files.Lay(Lamp, Shining(1000 * Middle, 1000));
        stage.Resources.Reload([Lamp]);
        stage.Resources.FinishAll();
        Measure(Vector3.UnitZ, profiled, Candela * Middle, "the same lamp once its file says that it shines mostly to its sides");
    }

    /// <summary>A white metal floor shows a panel of light in it as bright as the panel is, however smooth it is and from
    /// steep to shallow, and nothing beside it; and the table that gloss is read from holds no runaway number.</summary>
    private static void Gloss(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Nits = 100, Away = 10, PanelAway = 4, PanelSide = 1, FarAway = 1000, GlossTolerance = 0.1f;
        float[] roughnesses = [0, 0.045f, 0.07f, 0.095f, 0.12f];
        float[] steepnesses = [0.95f, 0.6f, 0.3f];
        using var stage = Lit(graphics, files, path, out _);
        var panel = stage.World.Spawn(Transform3D.At(0, 0, 0), new AreaLight3D { Width = PanelSide, Height = PanelSide, Intensity = Nits, Unit = LightUnit3D.Nits, Range = FarAway });
        Expose(stage, Nits);
        foreach (var steepness in steepnesses)
        {
            // The camera looks down at the floor's middle, and the panel stands where that look is mirrored to, facing it.
            var down = MathF.Asin(steepness);
            var level = MathF.Cos(down);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, steepness * Away, level * Away) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -down) };
            panel.Get<Transform3D>().Value = Transform3D.At(0, steepness * PanelAway, -level * PanelAway) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI + down) };
            foreach (var roughness in roughnesses)
            {
                var polished = stage.Resources.Add($"polished {steepness} {roughness}", new Material { Name = "polished", Color = Vector4.One, Metallic = 1, Roughness = roughness });
                var floor = stage.Place(stage.Mesh($"floor {steepness} {roughness}", Mesh3D.Plane(60, polished)), Vector3.Zero);
                var picture = stage.Draw(2);
                var mirrored = Around(picture, graphics.Width, stage.PixelOf(Vector3.Zero)) / Aimed;
                var beside = Around(picture, graphics.Width, stage.PixelOf(new Vector3(PanelSide * 2, 0, 0))) / Aimed;
                floor.Despawn();
                check(Close(mirrored, 1, GlossTolerance) && Limit.Below(beside, GlossTolerance),
                      $"{path}: a floor of roughness {roughness} seen {steepness} from along it mirrors a panel at its own brightness ({mirrored:0.###}, {beside:0.###} beside it)");
            }
        }

        const float MostOfTable = 10;
        var most = 0f;
        foreach (var number in AreaLobes3D.Table) most = MathF.Max(most, MathF.Abs(number));
        check(Limit.Below(most, MostOfTable), $"the table of area lights' gloss holds no number past {MostOfTable} ({most})");
    }

    /// <summary>The illuminance under the middle of a rectangle of <paramref name="nits"/>, <paramref name="width"/> by
    /// <paramref name="height"/>, <paramref name="distance"/> away and facing it: four times a corner's form factor.</summary>
    private static float Rectangle(float nits, float width, float height, float distance)
    {
        var (across, down) = (width / 2 / distance, height / 2 / distance);
        var (overAcross, overDown) = (MathF.Sqrt(1 + across * across), MathF.Sqrt(1 + down * down));
        var corner = (across / overAcross * MathF.Atan(down / overAcross) + down / overDown * MathF.Atan(across / overDown)) / (2 * MathF.PI);
        return MathF.PI * nits * 4 * corner;
    }

    /// <summary>A hundred lights in one place light the wall as one a hundred times as bright, past what one texel of a
    /// tile holds; and over a floor seen at a slant, a light above each square metre, reaching only its own, is found
    /// in its tiles and depth bins: each lights its own square as much as any other does, and none lights between.</summary>
    private static void Bins(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using (var stage = Lit(graphics, files, path, out _))
        {
            Wall(stage);
            var middle = stage.PixelOf(Vector3.Zero);
            const int Many = 100;
            const float Candela = 1, FarAway = 1000;
            Expose(stage, Grey * Many * Candela / MathF.PI);
            var one = stage.World.Spawn(Transform3D.At(0, 0, 1), new PointLight3D { Intensity = Many * Candela, Unit = LightUnit3D.Candela, Range = FarAway });
            var single = stage.Draw(2);
            one.Despawn();
            var lights = new List<Entity>();
            for (var at = 0; at < Many; at++)
                lights.Add(stage.World.Spawn(Transform3D.At(0, 0, 1), new PointLight3D { Intensity = Candela, Unit = LightUnit3D.Candela, Range = FarAway }));
            var many = stage.Draw(2);
            check(Close(Around(many, graphics.Width, middle), Around(single, graphics.Width, middle)) && Limit.Below(Pictures.Differing(single, many), graphics.Width * graphics.Height / 200),
                  $"{path}: a hundred lights in one place light the wall as one a hundred times as bright ({Around(many, graphics.Width, middle)}, {Around(single, graphics.Width, middle)})");
            foreach (var light in lights) light.Despawn();
        }
        using (var stage = Lit(graphics, files, path, out _))
        {
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(60, GreyMatte(stage))), Vector3.Zero);
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 6, 8) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.Atan2(6, 8)) };
            const float Height = 0.3f, Reach = 0.7f, Candela = 1;
            var places = new List<Vector3>();
            for (var z = -8; z <= 2; z++)
                for (var x = -5; x <= 5; x++)
                {
                    places.Add(new Vector3(x, 0, z));
                    stage.World.Spawn(Transform3D.At(x, Height, z), new PointLight3D { Intensity = Candela, Unit = LightUnit3D.Candela, Range = Reach, Radius = 0 });
                }
            Expose(stage, Grey * Candela / (Height * Height) / MathF.PI);
            var picture = stage.Draw(2);
            var under = places.Select(place => Around(picture, graphics.Width, stage.PixelOf(place), 0)).ToList();
            var between = places.Select(place => Around(picture, graphics.Width, stage.PixelOf(place + new Vector3(0.5f, 0, 0.5f)), 0)).ToList();
            var typical = under.Order().ElementAt(under.Count / 2);
            var lost = under.Count(value => !Limit.NotChecked(Close(value, typical, 0.1f)));
            var leaked = between.Count(value => value > typical * 0.02f);
            check(Limit.Above(typical, 0.1f) && lost == 0 && leaked == 0,
                  $"{path}: {places.Count} lights over a floor each light their own square alike and nothing between ({typical}, {lost} unlike, {leaked} between)");
        }
    }

    /// <summary>A double-sided wall seen from its back and a mirrored one-sided wall are lit as a wall facing the
    /// camera is.</summary>
    private static void Faces(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out _);
        var both = Matte(stage, "two-sided", new Vector4(Grey, Grey, Grey, 1), doubleSided: true);
        var card = stage.Mesh("card", Mesh3D.Plane(2, both));
        stage.Place(card, new Vector3(-1.5f, 0, 0), FacingCamera);
        stage.Place(card, new Vector3(1.5f, 0, 0), FacingAway);
        stage.Place(stage.Mesh("one-sided", Mesh3D.Plane(2, GreyMatte(stage))), new Vector3(0, -2, 0), FacingCamera, new Vector3(-1, 1, 1));
        stage.World.Spawn(Transform3D.At(0, 0, 3), new DirectionalLight3D { Illuminance = 1000 });
        var expected = Grey * 1000 / MathF.PI;
        Expose(stage, expected);
        var picture = stage.Draw(2);
        var front = Around(picture, graphics.Width, stage.PixelOf(new Vector3(-1.5f, 0, 0)));
        var back = Around(picture, graphics.Width, stage.PixelOf(new Vector3(1.5f, 0, 0)));
        var mirrored = Around(picture, graphics.Width, stage.PixelOf(new Vector3(0, -2, 0)));
        check(Close(front, Aimed) && Close(back, front) && Close(mirrored, front),
              $"{path}: a double-sided wall's back and a mirrored wall are lit as a wall's front ({front}, {back}, {mirrored})");
    }

    /// <summary>A coloured light on the wall, in red, green and blue of its linear light, and the bytes Blender 5.3 shows of
    /// it through AgX.</summary>
    private static readonly (string Name, Vector3 Light, Vector3 Shown)[] InBlender =
    [
        ("a dim violet", new(0.0171f, 0.0133f, 0.1f), new(25, 33, 85)), ("a violet", new(0.0855f, 0.0665f, 0.5f), new(79, 91, 176)),
        ("a sky blue", new(0.125f, 0.275f, 0.425f), new(107, 142, 164)), ("a dark grey", new(0.018f), new(29)), ("a grey", new(0.09f), new(82)),
    ];
    private const float BlenderTolerance = 9;

    /// <summary>Each tone curve, the wall exposed to a twentieth, middle grey, white and four times white: in order,
    /// middle grey in the middle, highlights brought under white but by the clipping curve, PBR Neutral keeping a
    /// colour under its knee as it is, less its toe's four hundredths, and Blender's AgX showing coloured lights as Blender does.</summary>
    private static void Curves(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out var environment);
        Wall(stage);
        var sun = stage.World.Spawn(Transform3D.At(0, 0, 3), new DirectionalLight3D { Illuminance = 1000 });
        var nits = Grey * 1000 / MathF.PI;
        var middle = stage.PixelOf(Vector3.Zero);
        float[] exposed = [0.05f, 0.18f, 1, 4];
        foreach (var curve in Enum.GetValues<Tonemap3D>())
        {
            environment.Get<Environment3D>().Value.Tonemap = curve;
            var shown = exposed.Select(value =>
            {
                Expose(stage, nits, value);
                return MeanByte(stage.Draw(2), graphics.Width, middle);
            }).ToArray();
            var rising = true;
            for (var at = 1; at < shown.Length; at++) rising &= shown[at] > shown[at - 1] || shown[at] >= 254.5f;
            var said = string.Join(", ", shown.Select(value => value.ToString("0.#")));
            check(rising && Limit.Above(shown[1], 60) && Limit.Below(shown[1], 160), $"{path}: {curve} rises, middle grey in the middle ({said})");
            if (curve == Tonemap3D.Clip) check(Limit.AtLeast(shown[2], 253) && Limit.AtLeast(shown[3], 254.5f), $"{path}: clipping makes white of white ({said})");
            else check(Limit.Below(shown[3], 254), $"{path}: {curve} brings four times white under white ({said})");
            if (curve == Tonemap3D.Neutral)
                check(Limit.Below(MathF.Abs(shown[1] - Encoded(0.18f - 0.04f) * 255), 4), $"{path}: PBR Neutral keeps middle grey, less its toe ({said})");
        }
        environment.Get<Environment3D>().Value.Tonemap = Tonemap3D.AgXBlender;
        foreach (var (name, light, wanted) in InBlender)
        {
            var most = MathF.Max(light.X, MathF.Max(light.Y, light.Z));
            sun.Get<DirectionalLight3D>().Value.Color = Color.FromLinear(light.X / most, light.Y / most, light.Z / most);
            Expose(stage, nits, most);
            var picture = stage.Draw(2);
            var shown = new Vector3(MeanByte(picture, graphics.Width, middle, channel: 0), MeanByte(picture, graphics.Width, middle), MeanByte(picture, graphics.Width, middle, channel: 2));
            var off = Vector3.Abs(shown - wanted);
            check(Limit.Below(MathF.Max(off.X, MathF.Max(off.Y, off.Z)), BlenderTolerance), $"{path}: {name} light is shown as Blender shows it ({shown:0} for {wanted:0})");
        }
    }

    /// <summary>The wall exposed to a half and to three, written as scRGB and as HDR10: scRGB's one is 80 nits and the
    /// paper white 200, HDR10's code is PQ's of the nits; three stays three under a peak five times the paper
    /// white.</summary>
    private static void Outputs(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out _);
        Wall(stage);
        stage.World.Spawn(Transform3D.At(0, 0, 3), new DirectionalLight3D { Illuminance = 1000 });
        var nits = Grey * 1000 / MathF.PI;
        var middle = stage.PixelOf(Vector3.Zero);
        const float ScRgbWhite = 80;
        var device = graphics.Device;
        var halves = device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "scRGB");
        var tens = device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgb10A2Unorm, Usage = Usage.RenderTarget | Usage.Sampled }, label: "HDR10");
        try
        {
            stage.Renderer.Output = Output3D.ScRgb;
            foreach (var aimed in (float[])[0.5f, 3])
            {
                Expose(stage, nits, aimed);
                var picture = stage.DrawInto(halves, 2);
                var expected = aimed * stage.Renderer.PaperWhite / ScRgbWhite;
                var measured = AroundFloat(picture, graphics.Width, middle);
                check(Close(measured, expected, 0.03f) && Finite(picture), $"{path}: scRGB shows {aimed} of paper white as {expected} ({measured})");
            }
            stage.Renderer.Output = Output3D.Hdr10;
            Expose(stage, nits, 0.5f);
            var codes = stage.DrawInto(tens, 2);
            var (sum, count) = (0f, 0);
            for (var y = middle.Y - Block; y <= middle.Y + Block; y++)
                for (var x = middle.X - Block; x <= middle.X + Block; x++, count++) sum += Pq(codes[(y * (int)graphics.Width + x) * 4 + 1]);
            var shownNits = sum / count;
            check(Close(shownNits, 0.5f * stage.Renderer.PaperWhite, 0.03f), $"{path}: HDR10 shows half of paper white as {0.5f * stage.Renderer.PaperWhite} nits ({shownNits})");
        }
        finally
        {
            device.Destroy(halves);
            device.Destroy(tens);
        }
    }

    /// <summary>The nits a PQ code stands for (SMPTE ST 2084).</summary>
    private static float Pq(float code)
    {
        const float M1 = 0.1593017578125f, M2 = 78.84375f, C1 = 0.8359375f, C2 = 18.8515625f, C3 = 18.6875f, Peak = 10000;
        var root = MathF.Pow(code, 1 / M2);
        return MathF.Pow(MathF.Max(root - C1, 0) / (C2 - C3 * root), 1 / M1) * Peak;
    }

    public static bool Finite(float[] picture)
    {
        foreach (var value in picture)
            if (!float.IsFinite(value)) return false;
        return true;
    }

    /// <summary>A flat wall exposed to fall between two eight-bit values: dithered, it takes more than one, and their
    /// average is where the light falls.</summary>
    private static void Dither(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out _);
        Wall(stage);
        stage.World.Spawn(Transform3D.At(0, 0, 3), new DirectionalLight3D { Illuminance = 1000 });
        const float Between = 10.3f;
        Expose(stage, Grey * 1000 / MathF.PI, Decoded(Between / 255));
        var picture = stage.Draw(2);
        var middle = stage.PixelOf(Vector3.Zero);
        const int Half = 8;
        var values = new HashSet<byte>();
        for (var y = middle.Y - Half; y < middle.Y + Half; y++)
            for (var x = middle.X - Half; x < middle.X + Half; x++) values.Add(picture[(y * (int)graphics.Width + x) * 4 + 1]);
        var mean = MeanByte(picture, graphics.Width, middle, Half);
        check(values.Count >= 2 && Limit.Below(MathF.Abs(mean - Between), 0.35f), $"{path}: the dither spreads {Between} over {values.Count} values, averaging {mean}");
    }

    /// <summary>With the camera jittered: a still picture settles and stays still; a box moving over a wall leaves no
    /// trail, and what a wall hid shows in the frame it goes, as the picture drawn without gathering does.</summary>
    private static void Temporal(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // The pictures drawn plain first: one renderer at a time keeps to one table of pictures.
        var end = new Vector3(-2 + 11 * 0.12f, 0, 1);
        byte[] without, uncovered;
        using (var plain = Scene(false, out var plainBox, out var plainCover))
        {
            plainBox.Get<Transform3D>().Value.Position = end;
            without = plain.Draw(2);
            plainCover.Get<MeshInstance3D>().Value.Visible = true;
            plain.Draw();
            plainCover.Get<MeshInstance3D>().Value.Visible = false;
            uncovered = plain.Draw();
        }
        using var gathered = Scene(true, out var gatheredBox, out var gatheredCover);
        gathered.Draw(24);
        var first = gathered.Draw();
        var second = gathered.Draw();
        var (moved, most) = (0, 0);
        for (var at = 0; at < first.Length; at++)
        {
            var difference = Math.Abs(first[at] - second[at]);
            most = Math.Max(most, difference);
            if (difference > 6) moved++;
        }
        check(Limit.Below(moved, first.Length / 200), $"{path}: a still picture gathered stays still ({moved} values moved, at most {most})");
        byte[] now = [];
        for (var frame = 0; frame < 12; frame++)
        {
            gatheredBox.Get<Transform3D>().Value.Position = new Vector3(-2 + frame * 0.12f, 0, 1);
            now = gathered.Draw();
        }
        var trail = Pictures.Differing(now, without);
        check(Limit.Below(trail, graphics.Width * graphics.Height * 3 / 200), $"{path}: a moving box leaves no trail ({trail} pixels unlike the picture drawn plain)");
        gatheredCover.Get<MeshInstance3D>().Value.Visible = true;
        gathered.Draw(16);
        gatheredCover.Get<MeshInstance3D>().Value.Visible = false;
        var revealed = Pictures.Differing(gathered.Draw(), uncovered);
        check(Limit.Below(revealed, graphics.Width * graphics.Height * 3 / 200), $"{path}: what a wall hid shows the frame it goes ({revealed} pixels unlike)");

        Stage Scene(bool jitter, out Entity box, out Entity cover)
        {
            var stage = Lit(graphics, files, path, out var environment);
            environment.Get<Environment3D>().Value.Tonemap = Tonemap3D.AgX;
            stage.Camera.Get<Camera3D>().Value.Jitter = jitter;
            Wall(stage);
            box = stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Matte(stage, "red", new Vector4(0.8f, 0.05f, 0.05f, 1)))), new Vector3(-2, 0, 1));
            cover = stage.Place(stage.Mesh("cover", Mesh3D.Plane(3, Matte(stage, "green", new Vector4(0.05f, 0.6f, 0.05f, 1)))), new Vector3(-0.5f, 0, 2.5f), FacingCamera);
            cover.Get<MeshInstance3D>().Value.Visible = false;
            stage.World.Spawn(Transform3D.At(0, 0, 3) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.4f) }, new DirectionalLight3D { Illuminance = 1000 });
            Expose(stage, Grey * 1000 / MathF.PI, 0.3f);
            return stage;
        }
    }

    /// <summary>A grey box moving over an empty background as grey, gathered over frames: where it was, the background is
    /// as it is elsewhere, with nothing of how the box covered it left.</summary>
    private static void EmptyBehind(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int frames = 24, mostOff = 1;
        const float step = 0.08f;
        using var stage = Lit(graphics, files, path, out _);
        foreach (var chunk in stage.World.Entities.Query<Background3D>()) chunk.Column<Background3D>(0)[0].Color = new Vector4(0.3f, 0.3f, 0.3f, 1);
        stage.Camera.Get<Camera3D>().Value.Jitter = true;
        var box = stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Matte(stage, "black", new Vector4(0, 0, 0, 1)))), default);
        byte[] picture = [];
        for (var frame = 0; frame < frames; frame++)
        {
            box.Get<Transform3D>().Value.Position = new Vector3(-1.5f + frame * step, 0, 0);
            picture = stage.Draw();
        }
        // The row through the box's middle, from the picture's left to just before where the box is now.
        var width = (int)graphics.Width;
        var row = (int)graphics.Height / 2 * width * 4;
        byte background = picture[row];
        var (at, unlike) = (0, 0);
        for (; at < width && picture[row + at * 4] > background / 2; at++)
            if (Math.Abs(picture[row + at * 4] - background) > mostOff) unlike++;
        // The box's own softened edge is a pixel or two.
        check(at > width / 4 && Limit.AtMost(unlike, 2), $"{path}: a box moving over an empty background leaves nothing behind it ({unlike} of {at} pixels unlike)");
    }

    /// <summary>A glowing wall filling the picture, metered: 50 nits and 5000 come to the same grey; one of a ten
    /// thousandth of a nit stops at the darkest exposure allowed; and the meter follows a brightening faster than a
    /// darkening, as it is told.</summary>
    private static void Exposure(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out _, FrameSeconds);
        var glow = new Material { Name = "glow", Color = new Vector4(0, 0, 0, 1), Specular = 0 };
        stage.Place(stage.Mesh("screen", Mesh3D.Plane(60, stage.Resources.Add("glow", glow))), Vector3.Zero, FacingCamera);
        var middle = stage.PixelOf(Vector3.Zero);
        var metered = new Exposure3D { Metering = Metering3D.Average, Local = false, AdaptToBright = 4, AdaptToDark = 4 };
        float Glowing(float nits, int frames)
        {
            glow.Emission = new Vector3(nits);
            glow.Changed();
            return Around(stage.Draw(frames), graphics.Width, middle);
        }
        Expose(stage, 50);
        var glowing = Glowing(50, 2);
        check(Close(glowing, Aimed), $"{path}: a wall glowing 50 nits shows 50 nits ({glowing / Aimed * 50})");
        stage.Camera.Get<Exposure3D>().Value = metered;
        foreach (var nits in (float[])[50, 5000])
        {
            var shown = Glowing(nits, 60);
            check(Close(shown, MeteredAverage, 0.08f), $"{path}: a wall of {nits} nits is metered to {MeteredAverage} ({shown})");
        }
        const float Faint = 0.0001f;
        var darkest = Glowing(Faint, 120);
        var floor = Faint / (1.2f * MathF.Pow(2, metered.MinEv100));
        check(Close(darkest, floor, 0.12f), $"{path}: a wall of {Faint} nits stops at EV100 {metered.MinEv100} ({darkest}, not {floor})");
        stage.Camera.Get<Exposure3D>().Value = metered with { AdaptToBright = 3, AdaptToDark = 1 };
        Glowing(500, 150);
        // A stop brighter, then a stop darker: what part of the stop each closes in ten frames.
        var brightened = 1 - MathF.Log2(Glowing(1000, 10) / MeteredAverage);
        Glowing(1000, 150);
        var darkened = 1 + MathF.Log2(Glowing(500, 10) / MeteredAverage);
        check(Limit.Above(brightened, 0.45f) && Limit.Below(brightened, 0.75f) && Limit.Above(darkened, 0.15f) && Limit.Below(darkened, 0.4f),
              $"{path}: the meter follows a brightening at three stops a second and a darkening at one ({brightened}, {darkened} of a stop in a third of a second)");
    }

    /// <summary>A dim wall of 5 nits beside a bright one of 5000, metered together and written as linear scRGB: local
    /// exposure lifts the dim one and brings the bright one down by what is left of their distance from middle grey,
    /// the dim one keeping four fifths of it and the bright one three fifths.</summary>
    private static void Local(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out _, FrameSeconds);
        var dim = new Material { Name = "dim", Color = new Vector4(0, 0, 0, 1), Specular = 0, Emission = new Vector3(5) };
        var bright = new Material { Name = "bright", Color = new Vector4(0, 0, 0, 1), Specular = 0, Emission = new Vector3(5000) };
        stage.Place(stage.Mesh("dim", Mesh3D.Plane(20, stage.Resources.Add("dim", dim))), new Vector3(-10, 0, 0), FacingCamera);
        stage.Place(stage.Mesh("bright", Mesh3D.Plane(20, stage.Resources.Add("bright", bright))), new Vector3(10, 0, 0), FacingCamera);
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.Peak = 100_000;
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "local");
        try
        {
            var (left, right) = (((int)graphics.Width / 8, (int)graphics.Height / 2), ((int)graphics.Width * 7 / 8, (int)graphics.Height / 2));
            (float Dim, float Bright) Shown(bool local)
            {
                stage.Camera.Get<Exposure3D>().Value = new Exposure3D { Metering = Metering3D.Average, Local = local, AdaptToBright = 4, AdaptToDark = 4 };
                var picture = stage.DrawInto(target, 60);
                return (AroundFloat(picture, graphics.Width, left), AroundFloat(picture, graphics.Width, right));
            }
            var global = Shown(false);
            var local = Shown(true);
            // Exposed by the scene's log average, the dim wall is that over a hundred times sqrt(10) times 0.104.
            const float MiddleGrey = 0.18f;
            var exposure = MeteredAverage / MathF.Sqrt(5 * 5000);
            float Lift(float nits, float kept) => MathF.Pow(2, (MathF.Log2(MiddleGrey) - MathF.Log2(nits * exposure)) * (1 - kept));
            var (wantedDim, wantedBright) = (Lift(5, 0.8f), 1 / Lift(5000, 0.6f));
            var (gotDim, gotBright) = (local.Dim / global.Dim, global.Bright / local.Bright);
            check(Close(gotDim, wantedDim, 0.25f) && Close(gotBright, wantedBright, 0.25f),
                  $"{path}: local exposure lifts the dim wall {wantedDim:0.##} times and brings the bright one down {wantedBright:0.##} times ({gotDim:0.##}, {gotBright:0.##})");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>The sun in a picture that glows and is exposed locally: outward from its middle the picture only darkens, in every
    /// frame. The glow there is brighter than all that local exposure's grid was filled with, and drew the grid's edge as a dark ball
    /// round the sun that changed its size from frame to frame.</summary>
    private static void RoundTheSun(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Elevation = 50, MostRise = 4;
        const int Settling = 30, Watched = 8, Ways = 64;
        using var stage = SkyTests.Sky(graphics, files, path, Elevation, frameSeconds: FrameSeconds);
        stage.World.Spawn(new Environment3D { Tonemap = Tonemap3D.Neutral, Glow = true, GlowIntensity = 0.05f });
        stage.Camera.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, Elevation * MathF.PI / 180);
        stage.Camera.Get<Exposure3D>().Value = new Exposure3D { Mode = ExposureMode3D.Fixed, Ev100 = 14 };
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        stage.Draw(Settling);
        var (highestRise, risesAt) = (0f, 0);
        for (var frame = 0; frame < Watched; frame++)
        {
            var picture = stage.Draw(1);
            float Light(float turn, int distance)
            {
                var (sine, cosine) = MathF.SinCos(turn);
                var at = ((height / 2 + (int)MathF.Round(sine * distance)) * width + width / 2 + (int)MathF.Round(cosine * distance)) * 4;
                return (picture[at] + picture[at + 1] + picture[at + 2]) / 3f;
            }
            for (var way = 0; way < Ways; way++)
                for (var distance = 1; distance < height / 3; distance++)
                {
                    var turn = way * MathF.Tau / Ways;
                    var rise = Light(turn, distance) - Light(turn, distance - 1);
                    if (rise > highestRise) (highestRise, risesAt) = (rise, distance);
                }
        }
        check(Limit.AtMost(highestRise, MostRise), $"{path}: round a sun that glows the picture only darkens ({highestRise:0.#} of 255 brighter at {risesAt} pixels from its middle)");
    }

    /// <summary>What lighting finds hardest, written as scRGB: a mirror and a rough metal ball, glass, a coat, sheen,
    /// a soap film and brushed metal, a wall at a grazing angle, a point of no size a hair from a ball, a tube lying on
    /// the floor and a spot shut in a box. No value is NaN or infinite, and nothing lit is a black hole.</summary>
    private static void Wild(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lit(graphics, files, path, out var environment);
        environment.Get<Environment3D>().Value.AmbientIntensity = 20;
        stage.Renderer.Output = Output3D.ScRgb;
        Material[] materials =
        [
            new() { Name = "mirror", Metallic = 1, Roughness = 0 },
            new() { Name = "metal", Metallic = 1, Roughness = 0.4f, Color = new Vector4(1, 0.78f, 0.34f, 1) },
            new() { Name = "glass", Roughness = 0, Transmission = 1, Thickness = 0.5f, AttenuationColor = new Vector3(0.6f, 0.9f, 0.7f), AttenuationDistance = 0.4f, Dispersion = 0.5f },
            new() { Name = "coat", Color = new Vector4(0.6f, 0.05f, 0.05f, 1), Clearcoat = 1, ClearcoatRoughness = 0.02f },
            new() { Name = "velvet", Color = new Vector4(0.1f, 0.02f, 0.2f, 1), SheenColor = new Vector3(0.8f, 0.6f, 1), SheenRoughness = 0.3f },
            new() { Name = "film", Metallic = 1, Roughness = 0.1f, Iridescence = 1, IridescenceThicknessMaximum = 600 },
            new() { Name = "brushed", Metallic = 1, Roughness = 0.3f, Anisotropy = 0.9f, AnisotropyRotation = 0.5f },
            new() { Name = "specular", Roughness = 0.2f, Specular = 0.5f, SpecularColor = new Vector3(1, 0.5f, 0.2f) },
        ];
        for (var at = 0; at < materials.Length; at++)
        {
            var ball = stage.Mesh(materials[at].Name, Mesh3D.Sphere(0.4f, 32, 16, stage.Resources.Add(materials[at].Name, materials[at])));
            stage.Place(ball, new Vector3(at % 4 * 1.1f - 1.65f, at / 4 * 1.1f - 0.2f, 0));
        }
        var floor = stage.Resources.Add("floor", new Material { Name = "floor", Color = new Vector4(0.5f, 0.5f, 0.5f, 1), Roughness = 0.05f });
        stage.Place(stage.Mesh("floor", Mesh3D.Plane(30, floor)), new Vector3(0, -0.7f, 0));
        stage.Place(stage.Mesh("grazing", Mesh3D.Plane(4, floor)), new Vector3(0, 1.8f, -2), Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2 - 0.02f));
        stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(0.6f), floor)), new Vector3(2.4f, -0.4f, 0.5f));
        stage.World.Spawn(Transform3D.At(-1.65f, -0.2f, 0.4011f), new PointLight3D { Intensity = 2000, Radius = 0 });
        stage.World.Spawn(Transform3D.At(0, -0.69f, 1) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2) },
            new AreaLight3D { Shape = AreaShape3D.Tube, Width = 2, Height = 0.02f, Intensity = 3000 });
        stage.World.Spawn(Transform3D.At(2.4f, -0.4f, 0.5f), new SpotLight3D { Intensity = 5000, Blend = 0, Angle = 0.3f });
        stage.World.Spawn(Transform3D.At(0, 0, 3) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -0.6f) }, new DirectionalLight3D { Illuminance = 20000 });
        Expose(stage, 20000 / MathF.PI * 0.5f, 0.5f);
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "wild");
        try
        {
            var picture = stage.DrawInto(target, 3);
            var holes = 0;
            var (width, height) = ((int)graphics.Width, (int)graphics.Height);
            float Light(int x, int y) => picture[(y * width + x) * 4 + 1];
            for (var y = 1; y < height - 1; y++)
                for (var x = 1; x < width - 1; x++)
                    if (Light(x, y) == 0 && Light(x - 1, y) > 0.02f && Light(x + 1, y) > 0.02f && Light(x, y - 1) > 0.02f && Light(x, y + 1) > 0.02f) holes++;
            check(Finite(picture) && holes == 0, $"{path}: the hardest materials and lights give no NaN, nothing infinite and no black holes ({holes} holes)");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }
}
