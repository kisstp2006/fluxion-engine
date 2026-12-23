// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The fog, against what it should be in closed form, read off unlit walls through it and lit by the light from
/// everywhere alone, where a metre of fog throws back its colour times that light: even fog, fog past the grid, the sky
/// behind it, an orthographic camera; a layer seen from above, from inside and from below; a box of fog, its own glow, an
/// ellipsoid's shape and its clumps; a sun's dust beside the view and toward it, and its shaft where a roof shades it.
/// Then what must not go wrong: a lamp at the eye, many lamps, a glass pane in the fog, a toon wall. Then over frames: a still view
/// holding still, a moving camera, a moving lamp and a moving box leaving no trail, and a flashlight swung through dust
/// trailing less when it says it moves fast.</summary>
static class Fog
{
    private const float Share = 0.05f, Least = 0.01f;
    private const int Block = 2;
    /// <summary>The light from everywhere, in nits, and the unlit wall's colour.</summary>
    private const float Ambient = 1, WallLight = 0.25f;
    private const float FrameSeconds = 1f / 60;
    /// <summary>Frames for the fog's cells to gather, and how many of the last are averaged where noise would blur a
    /// reading.</summary>
    private const int Settling = 24, Averaged = 8;
    /// <summary>How much a metre of the tests' dust hides: mist, for what it gives and hides to stand out.</summary>
    private const float ThickDust = 0.02f;
    /// <summary>Dust thin enough for a shaft's shadow to stand out in it, sixty metres deep.</summary>
    private const float ThinDust = 0.004f;
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private static readonly Quaternion LookingDown = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);
    private static readonly Quaternion LookingUp = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string? only = null)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [Even, PastTheGrid, Sky, Orthographic, AboveLayer,
            InsideLayer, BelowLayer, Volume, Glow, Ellipsoid, Clumps, Dust, Phase, Shaft, LampAtTheEye, ManyLamps, Glass, Toon, Still, MovingCamera,
            MovingLamp, MovingBox, Flashlight];
        foreach (var part in parts)
        {
            if (only is not null && !part.Method.Name.Equals(only, StringComparison.OrdinalIgnoreCase)) continue;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    // --- The stage ------------------------------------------------------------------

    /// <summary>A stage lit by the light from everywhere alone, its light read as it is: exposed at one, no curve, scRGB at
    /// 80 nits, no temporal antialiasing.</summary>
    private static Stage Foggy(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, out Entity environment, float ambient = Ambient)
    {
        var stage = Lighting.Lit(graphics, files, path, out environment, frameSeconds: FrameSeconds);
        environment.Get<Environment3D>().Value.AmbientIntensity = ambient;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        stage.Renderer.TemporalAntialiasing = false;
        return stage;
    }

    private static void FogOn(Entity environment, float density, float height = 0, float heightDensity = 0, float distance = 96, float anisotropy = 0.35f)
    {
        ref var settings = ref environment.Get<Environment3D>().Value;
        settings.Fog = true;
        settings.FogColor = Color.White;
        settings.FogDensity = density;
        settings.FogHeight = height;
        settings.FogHeightDensity = heightDensity;
        settings.FogDistance = distance;
        settings.FogAnisotropy = anisotropy;
    }

    private static Handle<Material> Unlit(Stage stage, string name, float light) =>
        stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(light, light, light, 1), Unlit = true });

    private static Handle<Material> Matte(Stage stage, string name, float grey) => Lighting.Matte(stage, name, new Vector4(grey, grey, grey, 1));

    /// <summary>An unlit wall of <see cref="WallLight"/> facing the camera at z = 0.</summary>
    private static Entity Wall(Stage stage, float size = 40) => stage.Place(stage.Mesh("wall", Mesh3D.Plane(size, Unlit(stage, "wall", WallLight))), Vector3.Zero, FacingCamera);

    private static float[] Draw(Stage stage, int frames = Settling, int averaged = 1)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "fog test");
        try
        {
            return stage.DrawInto(target, frames, averaged);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    private static Vector3 At(Stage stage, float[] picture, (int X, int Y) pixel, int half = Block)
    {
        var width = (int)stage.Graphics.Width;
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = pixel.Y - half; y <= pixel.Y + half; y++)
            for (var x = pixel.X - half; x <= pixel.X + half; x++, count++)
            {
                var index = (y * width + x) * 4;
                sum += new Vector3(picture[index], picture[index + 1], picture[index + 2]);
            }
        return sum / count;
    }

    private static (int X, int Y) Middle(Stage stage) => ((int)stage.Graphics.Width / 2, (int)stage.Graphics.Height / 2);

    private static bool Close(Vector3 measured, Vector3 expected, float share = Share) =>
        Limit.AtMost(Vector3.Abs(measured - expected), Vector3.Max(Vector3.Abs(expected) * share, new Vector3(Least)));

    private static string Said(Vector3 colour) => $"({colour.X:0.###}, {colour.Y:0.###}, {colour.Z:0.###})";

    /// <summary>A surface of <paramref name="light"/> seen through fog that lets <paramref name="through"/> of it by, lit by
    /// the light from everywhere: what reaches the eye.</summary>
    private static Vector3 Seen(float light, float through, float ambient = Ambient) => new(light * through + ambient * (1 - through));

    /// <summary>How much of the way a ray hides, from <paramref name="from"/> for <paramref name="metres"/> along
    /// <paramref name="way"/>, through fog of the thickness given at each height: summed in small steps.</summary>
    private static float Through(Vector3 from, Vector3 way, float metres, Func<float, float> thickness)
    {
        const int Steps = 4000;
        var depth = 0.0;
        for (var step = 0; step < Steps; step++)
            depth += thickness((from + way * (metres * (step + 0.5f) / Steps)).Y) * metres / Steps;
        return (float)Math.Exp(-depth);
    }

    private static void Finite(float[] picture, string what, Action<bool, string> check) =>
        check(Lighting.Finite(picture), $"{what}: no NaN and nothing infinite");

    // --- In closed form ----------------------------------------------------------------

    /// <summary>Even fog between the camera and a wall 5 m off: the wall dimmed by e^(-5 density), the fog's light filling
    /// the rest.</summary>
    private static void Even(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out var environment);
        Wall(stage);
        var clear = At(stage, Draw(stage, 2), Middle(stage));
        check(Close(clear, new Vector3(WallLight)), $"{path}: the unlit wall shows its own light without fog {Said(clear)}");
        foreach (var density in (float[])[0.05f, 0.2f, 0.6f])
        {
            FogOn(environment, density);
            var picture = Draw(stage);
            Finite(picture, $"{path}, even fog of {density}", check);
            var seen = At(stage, picture, Middle(stage));
            var expected = Seen(WallLight, MathF.Exp(-density * 5));
            check(Close(seen, expected), $"{path}: even fog of {density} a metre over 5 m {Said(seen)}, {Said(expected)} wanted");
        }
    }

    /// <summary>The same wall with the grid ending before it: the rest reckoned whole joins the grid seamlessly.</summary>
    private static void PastTheGrid(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out var environment);
        Wall(stage);
        foreach (var distance in (float[])[1, 2.5f, 4.5f])
        {
            FogOn(environment, 0.2f, distance: distance);
            var seen = At(stage, Draw(stage), Middle(stage));
            var expected = Seen(WallLight, MathF.Exp(-0.2f * 5));
            check(Close(seen, expected), $"{path}: the grid ending {distance} m off, the rest reckoned whole {Said(seen)}, {Said(expected)} wanted");
        }
    }

    /// <summary>Where nothing is drawn, the fog runs on until it hides everything: its own light.</summary>
    private static void Sky(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out var environment);
        FogOn(environment, 0.05f);
        var seen = At(stage, Draw(stage), Middle(stage));
        check(Close(seen, new Vector3(Ambient)), $"{path}: fog over nothing drawn is its own light {Said(seen)}");
    }

    /// <summary>An orthographic camera's rays start on its near plane, side by side: the wall 4.9 m from it.</summary>
    private static void Orthographic(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out var environment);
        stage.Camera.Get<Camera3D>().Value = Camera3D.Orthographic(4, 0.1f, 50);
        Wall(stage);
        FogOn(environment, 0.2f);
        var picture = Draw(stage);
        var middle = At(stage, picture, Middle(stage));
        var corner = At(stage, picture, (12, 12));
        var expected = Seen(WallLight, MathF.Exp(-0.2f * 4.9f));
        check(Close(middle, expected) && Close(corner, expected), $"{path}: an orthographic camera's fog is even across {Said(middle)}, {Said(corner)}, {Said(expected)} wanted");
    }

    /// <summary>A floor 5 m below the camera under a layer 2 m deep, thickening by half a metre's worth a metre down.</summary>
    private static void AboveLayer(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) =>
        Layer(graphics, files, path, check, "from above", new Vector3(0, 5, 0), LookingDown, Vector3.Zero, Quaternion.Identity, -Vector3.UnitY, 5);

    /// <summary>A wall 5 m off seen from 1 m up inside the layer: as thick all the way.</summary>
    private static void InsideLayer(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) =>
        Layer(graphics, files, path, check, "from inside", new Vector3(0, 1, 5), Quaternion.Identity, new Vector3(0, 1, 0), FacingCamera, -Vector3.UnitZ, 5);

    /// <summary>A ceiling 6 m up seen from half a metre up, out through the layer's top.</summary>
    private static void BelowLayer(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) =>
        Layer(graphics, files, path, check, "from below", new Vector3(0, 0.5f, 0), LookingUp, new Vector3(0, 6, 0),
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI), Vector3.UnitY, 5.5f);

    private static void Layer(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string seenFrom, Vector3 eye,
                              Quaternion looking, Vector3 surface, Quaternion surfaceTurn, Vector3 way, float metres)
    {
        const float Top = 2, Thickening = 0.5f;
        using var stage = Foggy(graphics, files, path, out var environment);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = looking };
        stage.Place(stage.Mesh("surface", Mesh3D.Plane(60, Unlit(stage, "surface", WallLight))), surface, surfaceTurn);
        FogOn(environment, 0, Top, Thickening);
        var picture = Draw(stage, Settling * 2, Averaged);
        Finite(picture, $"{path}, a fog layer {seenFrom}", check);
        var seen = At(stage, picture, Middle(stage));
        var expected = Seen(WallLight, Through(eye, way, metres, y => Thickening * MathF.Max(Top - y, 0)));
        check(Close(seen, expected), $"{path}: a fog layer seen {seenFrom} {Said(seen)}, {Said(expected)} wanted");
    }

    /// <summary>A box of fog 2 m deep between the camera and the wall, its edges sharp: through it e^(-2 density) of the
    /// wall, beside it the wall as it is.</summary>
    private static void Volume(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out _);
        Wall(stage);
        stage.World.Spawn(Transform3D.At(0, 0, 2.5f), new FogVolume3D { Size = new Vector3(2), Density = 0.5f, Color = Color.White, EdgeFade = 0 });
        var picture = Draw(stage);
        Finite(picture, $"{path}, a fog volume", check);
        var inside = At(stage, picture, Middle(stage));
        var beside = At(stage, picture, stage.PixelOf(new Vector3(3.5f, 0, 0)));
        var expected = Seen(WallLight, MathF.Exp(-1));
        check(Close(inside, expected), $"{path}: through a box of fog {Said(inside)}, {Said(expected)} wanted");
        check(Close(beside, new Vector3(WallLight)), $"{path}: beside the box, the wall as it is {Said(beside)}");
    }

    /// <summary>A thick box of fog glowing of its own: its glow and its thrown-back light fill what it hides.</summary>
    private static void Glow(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Glowing = 2, Density = 3;
        using var stage = Foggy(graphics, files, path, out _);
        Wall(stage);
        stage.World.Spawn(Transform3D.At(0, 0, 2.5f),
            new FogVolume3D { Size = new Vector3(2), Density = Density, Color = Color.White, EdgeFade = 0, EmissionColor = Color.White, EmissionIntensity = Glowing });
        var seen = At(stage, Draw(stage), Middle(stage));
        var through = MathF.Exp(-2 * Density);
        var expected = new Vector3(WallLight * through + (Ambient + Glowing) * (1 - through));
        check(Close(seen, expected), $"{path}: a glowing box of fog {Said(seen)}, {Said(expected)} wanted");
    }

    /// <summary>A ray through the box's corner, outside an ellipsoid of the same size: the ellipsoid leaves it clearer.</summary>
    private static void Ellipsoid(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        float FogAt(FogShape3D shape)
        {
            using var stage = Foggy(graphics, files, path, out _);
            Wall(stage);
            stage.World.Spawn(Transform3D.At(0, 0, 2.5f), new FogVolume3D { Size = new Vector3(2), Density = 1, Color = Color.White, EdgeFade = 0, Shape = shape });
            return At(stage, Draw(stage), stage.PixelOf(new Vector3(1.8f, 1.8f, 0)), 1).Y - WallLight;
        }
        var (box, ellipsoid) = (FogAt(FogShape3D.Box), FogAt(FogShape3D.Ellipsoid));
        check(Limit.Above(box, 0.2f) && Limit.Below(ellipsoid, box * 0.2f), $"{path}: an ellipsoid of fog leaves its box's corners clear ({ellipsoid:0.###} against the box's {box:0.###})");
    }

    /// <summary>Clumped fog varies across its box and drifts with its wind.</summary>
    private static void Clumps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out _);
        Wall(stage);
        stage.World.Spawn(Transform3D.At(0, 0, 2.5f), new FogVolume3D
        {
            Size = new Vector3(4, 4, 2), Density = 1, Color = Color.White, EdgeFade = 0, NoiseStrength = 1, NoiseScale = 0.5f, Wind = new Vector3(3, 0, 0),
        });
        var first = Draw(stage);
        var later = Draw(stage, 30);
        var (sum, squares, apart, count) = (0.0, 0.0, 0.0, 0);
        var (middleX, middleY) = Middle(stage);
        for (var y = middleY - 20; y <= middleY + 20; y++)
            for (var x = middleX - 20; x <= middleX + 20; x++, count++)
            {
                var index = (y * (int)stage.Graphics.Width + x) * 4 + 1;
                sum += first[index];
                squares += first[index] * first[index];
                apart += Math.Abs(first[index] - later[index]);
            }
        var spread = Math.Sqrt(Math.Max(squares / count - sum * sum / count / count, 0)) / (sum / count);
        check(Limit.Above(spread, 0.05), $"{path}: clumped fog varies across its box ({spread:0.###} of its mean)");
        check(Limit.Above(apart / count, 0.01), $"{path}: its clumps drift with its wind ({apart / count:0.###} apart half a second on)");
    }

    /// <summary>A sun of pi lux overhead, its dust lit across the view: what a metre throws toward the eye is its
    /// density of the light times the phase at a right angle, over the 96 m of the grid, less what the dust before it
    /// hides.</summary>
    private static void Dust(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out var environment, ambient: 0);
        environment.Get<Environment3D>().Value.DustDensity = ThickDust;
        stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = LookingDown }, new DirectionalLight3D { Illuminance = MathF.PI, Volumetric = 1 });
        var picture = Draw(stage);
        Finite(picture, $"{path}, a sun's dust", check);
        var seen = At(stage, picture, Middle(stage));
        var expected = new Vector3(DustGives(0));
        check(Close(seen, expected), $"{path}: a sun's dust across the view {Said(seen)}, {Said(expected)} wanted");
        // A wall behind it is dimmed by as much as the dust throws aside, and only what that much dust gives is added.
        const float Thicker = 10, Metres = 5;
        environment.Get<Environment3D>().Value.DustDensity = ThickDust * Thicker;
        Wall(stage);
        seen = At(stage, Draw(stage), Middle(stage));
        expected = new Vector3(WallLight * MathF.Exp(-ThickDust * Thicker * Metres) + DustGives(0, ThickDust * Thicker * Metres));
        check(Close(seen, expected), $"{path}: a wall behind lit dust is hidden by it {Said(seen)}, {Said(expected)} wanted, the wall alone {WallLight}");
    }

    /// <summary>What a light of pi lux gives the eye through dust that hides so much of the way in all, as
    /// much as <see cref="ThickDust"/> does over the grid's length where it is not said.</summary>
    private static float DustGives(float cosine, float depth = ThickDust * 96) => MathF.PI * Phase(cosine, 0.35f) * (1 - MathF.Exp(-depth));

    private static float Phase(float cosine, float g) => (1 - g * g) / (4 * MathF.PI * MathF.Pow(1 + g * g - 2 * g * cosine, 1.5f));

    /// <summary>Looking along a sun's light and against it: the dust throws more of it on than back, as the anisotropy says.</summary>
    private static void Phase(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var toward in (bool[])[true, false])
        {
            using var stage = Foggy(graphics, files, path, out var environment, ambient: 0);
            environment.Get<Environment3D>().Value.DustDensity = ThickDust;
            // The sun shines along -z; the camera looks along -z, away from it, or turned round toward it.
            stage.World.Spawn(Transform3D.At(0, 0, 10), new DirectionalLight3D { Illuminance = MathF.PI, Volumetric = 1 });
            if (toward) stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 0, 5) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) };
            var seen = At(stage, Draw(stage), Middle(stage));
            var expected = new Vector3(DustGives(toward ? 1 : -1));
            check(Close(seen, expected, 0.08f), $"{path}: the dust {(toward ? "toward" : "away from")} the sun {Said(seen)}, {Said(expected)} wanted");
        }
    }

    /// <summary>A sun from above with its shadow, and a roof over the left of the view: the dust under it is dark, the
    /// dust beside it lit.</summary>
    private static void Shaft(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Foggy(graphics, files, path, out var environment, ambient: 0);
        environment.Get<Environment3D>().Value.DustDensity = ThinDust;
        var sun = stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = LookingDown }, new DirectionalLight3D { Illuminance = MathF.PI, Volumetric = 1 });
        sun.Add(new Shadow3D());
        var roof = Matte(stage, "roof", 0.5f);
        stage.Place(stage.Mesh("roof", Mesh3D.Box(new Vector3(60, 0.2f, 60), roof)), new Vector3(-30, 3, -25));
        var picture = Draw(stage, Settling, Averaged);
        Finite(picture, $"{path}, a shaft", check);
        var height = (int)stage.Graphics.Height;
        var under = At(stage, picture, ((int)stage.Graphics.Width / 4, height * 3 / 4)).Y;
        var beside = At(stage, picture, ((int)stage.Graphics.Width * 3 / 4, height * 3 / 4)).Y;
        check(Limit.Above(beside, 0.03f) && Limit.Below(under, beside * 0.5f), $"{path}: the roof's shadow darkens the dust under it ({under:0.###} under, {beside:0.###} beside)");
    }

    // --- What must not go wrong ----------------------------------------------------

    /// <summary>A lamp at the eye and one a hand in front of it, in fog: no number goes wrong, nothing is far brighter
    /// than what is around it.</summary>
    private static void LampAtTheEye(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var offset in (float[])[0, 0.05f, 0.3f])
        {
            using var stage = Foggy(graphics, files, path, out var environment, ambient: 0.01f);
            Wall(stage);
            FogOn(environment, 0.1f);
            stage.World.Spawn(Transform3D.At(0, 0, 5 - offset), new PointLight3D { Intensity = 200, Unit = LightUnit3D.Candela, Range = 20, Volumetric = 1 });
            var picture = Draw(stage);
            Finite(picture, $"{path}, a lamp {offset} m in front of the eye", check);
            var (brightest, sum) = (0f, 0f);
            for (var at = 0; at < picture.Length; at += 4)
            {
                brightest = MathF.Max(brightest, picture[at + 1]);
                sum += picture[at + 1];
            }
            var mean = sum / (picture.Length / 4);
            check(Limit.Below(brightest, 60000) && Limit.Below(brightest, mean * 64), $"{path}: a lamp {offset} m in front of the eye makes no firefly (brightest {brightest:0.##}, mean {mean:0.##})");
        }
    }

    /// <summary>Hundreds of lamps showing their dust in fog: no number goes wrong, and each adds light.</summary>
    private static void ManyLamps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        float Mean(int lamps)
        {
            using var stage = Foggy(graphics, files, path, out var environment, ambient: 0.01f);
            Wall(stage);
            FogOn(environment, 0.05f);
            var random = new Random(11);
            for (var lamp = 0; lamp < lamps; lamp++)
                stage.World.Spawn(Transform3D.At(random.NextSingle() * 16 - 8, random.NextSingle() * 10 - 5, random.NextSingle() * 4),
                    new PointLight3D { Intensity = 2, Unit = LightUnit3D.Candela, Range = 3, Volumetric = 1, Color = new Color(random.NextSingle(), random.NextSingle(), 1) });
            var picture = Draw(stage);
            Finite(picture, $"{path}, {lamps} lamps in fog", check);
            var sum = 0f;
            for (var at = 0; at < picture.Length; at += 4) sum += picture[at + 1];
            return sum / (picture.Length / 4);
        }
        var (none, few, many) = (Mean(0), Mean(10), Mean(600));
        check(Limit.Above(many - none, (few - none) * 20), $"{path}: 600 lamps add to the fog's light as many times as they are ({many - none:0.###} against 10's {few - none:0.###})");
    }

    /// <summary>A pane of half opacity halfway to the wall, darker than the fog's light: fogged on the way to it by even fog
    /// or by a box of fog only the grid holds, what is behind it seen through as the opaque frame has it fogged.</summary>
    private static void Glass(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Opacity = 0.5f, PaneLight = 0.1f, Density = 0.2f, PaneZ = 2.5f, BoxZ = 3.75f, BoxDensity = 0.5f;
        // Through even fog, or through a box of it between the eye and the pane, which only the grid holds.
        Vector3 Seen(bool box, bool pane)
        {
            using var stage = Foggy(graphics, files, path, out var environment);
            Wall(stage);
            if (box) stage.World.Spawn(Transform3D.At(0, 0, BoxZ), new FogVolume3D { Size = new Vector3(2), Density = BoxDensity, Color = Color.White, EdgeFade = 0 });
            else FogOn(environment, Density);
            if (pane)
            {
                var glass = stage.Resources.Add("pane", new Material
                {
                    Name = "pane", Color = new Vector4(PaneLight, PaneLight, PaneLight, Opacity), Unlit = true, AlphaMode = AlphaMode3D.Blend,
                });
                stage.Place(stage.Mesh("pane", Mesh3D.Plane(2, glass)), new Vector3(0, 0, PaneZ), FacingCamera);
            }
            return At(stage, Draw(stage), Middle(stage));
        }
        foreach (var box in (bool[])[false, true])
        {
            var fogged = Seen(box, false);
            var through = MathF.Exp(box ? -2 * BoxDensity : -Density * (5 - PaneZ));
            var expected = Opacity * (new Vector3(PaneLight) * through + new Vector3(Ambient * (1 - through))) + (1 - Opacity) * fogged;
            var seen = Seen(box, true);
            check(Close(seen, expected), $"{path}: a pane {(box ? "behind a box of fog" : "in fog")} {Said(seen)}, {Said(expected)} wanted");
        }
    }

    /// <summary>A toon wall, lit by the light from everywhere through the toon lighting with its own tone curve off: fogged as
    /// any surface is.</summary>
    private static void Toon(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Density = 0.2f, Grey = 0.5f;
        Vector3 Seen(bool fog)
        {
            using var stage = Foggy(graphics, files, path, out var environment);
            stage.World.Spawn(new ToonLighting3D { Bands = 0, Floor = 0, OwnTonemap = false, LineArt = false });
            var look = stage.Resources.Add("toon wall", new Material
            {
                Name = "toon wall", Color = new Vector4(Grey, Grey, Grey, 1), Toon = new ToonSurface { ShadeColor = new Vector3(Grey) },
            });
            stage.Place(stage.Mesh("toon wall", Mesh3D.Plane(40, look)), Vector3.Zero, FacingCamera);
            if (fog) FogOn(environment, Density);
            return At(stage, Draw(stage), Middle(stage));
        }
        var clear = Seen(false);
        var through = MathF.Exp(-Density * 5);
        var expected = clear * through + new Vector3(Ambient * (1 - through));
        var seen = Seen(true);
        check(Limit.Above(clear.Y, Least) && Close(seen, expected), $"{path}: a toon wall in fog {Said(seen)}, {Said(expected)} wanted (clear {Said(clear)})");
    }

    // --- Over frames ------------------------------------------------------------------

    /// <summary>A foggy night: a street of lamps with their shadows and dust, posts between them, a little light from
    /// everywhere, the camera at <paramref name="eye"/>.</summary>
    private static Stage Night(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Vector3 eye, Vector3? lampMoved = null, Vector3? boxAt = null)
    {
        var stage = Foggy(graphics, files, path, out var environment, ambient: 0.02f);
        FogOn(environment, 0.06f);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(4 / 1.2f));
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(80, Matte(stage, "ground", 0.3f))), new Vector3(0, -1.5f, 0));
        var post = stage.Mesh("post", Mesh3D.Box(new Vector3(0.3f, 4, 0.3f), Matte(stage, "post", 0.4f)));
        for (var at = 0; at < 4; at++)
        {
            stage.Place(post, new Vector3(-2.5f + at * 1.7f, 0.5f, -3 - at));
            var lamp = stage.World.Spawn(Transform3D.At(new Vector3(-1.6f + at * 1.7f, 2.4f, -3.5f - at) + (at == 1 ? lampMoved ?? Vector3.Zero : Vector3.Zero)),
                new PointLight3D { Intensity = 3, Unit = LightUnit3D.Candela, Range = 12, Radius = 0.05f, Volumetric = 1, Color = new Color(1, 0.8f, 0.6f) });
            lamp.Add(new Shadow3D());
        }
        if (boxAt is { } box) stage.Place(stage.Mesh("box", Mesh3D.Box(new Vector3(0.6f), Matte(stage, "box", 0.5f))), box);
        return stage;
    }

    /// <summary>How far one picture is from another, over all of it: the mean of their green's differences over the mean
    /// green of the second.</summary>
    private static float Apart(float[] picture, float[] settled)
    {
        var (apart, sum) = (0.0, 0.0);
        for (var at = 1; at < picture.Length; at += 4)
        {
            apart += Math.Abs(picture[at] - settled[at]);
            sum += settled[at];
        }
        return (float)(apart / Math.Max(sum, 1e-9));
    }

    /// <summary>The same view held still: after it settles, each frame is within half a percent of the one before.</summary>
    private static void Still(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Night(graphics, files, path, new Vector3(0, 0.5f, 4));
        var before = Draw(stage, Settling * 2);
        Finite(before, $"{path}, the foggy night", check);
        var most = 0f;
        for (var frame = 0; frame < 8; frame++)
        {
            var now = Draw(stage, 1);
            most = MathF.Max(most, Apart(now, before));
            before = now;
        }
        check(Limit.Below(most, 0.005f), $"{path}: the foggy night held still flickers by no more than half a percent a frame ({100 * most:0.###}%)");
    }

    /// <summary>A view moved into, a few frames on, against the same view settled: the frames gathered leave no trail.</summary>
    private static float Trail(Func<Stage> make, Action<Stage, int> move, int moving, int after)
    {
        float[] moved;
        using (var stage = make())
        {
            Draw(stage, Settling * 2);
            for (var frame = 0; frame < moving; frame++)
            {
                move(stage, frame);
                Draw(stage, 1);
            }
            moved = Draw(stage, after);
        }
        using var settledStage = make();
        move(settledStage, moving - 1);
        var settled = Draw(settledStage, Settling * 3, Averaged);
        return Apart(moved, settled);
    }

    private static void MovingCamera(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var start = new Vector3(-0.6f, 0.5f, 4);
        var trail = Trail(() => Night(graphics, files, path, start), (stage, frame) =>
            stage.Camera.Get<Transform3D>().Value.Position = start + new Vector3(0.06f * (frame + 1), 0, 0), 20, 1);
        check(Limit.Below(trail, 0.06f), $"{path}: a camera moving through the foggy night leaves no trail ({100 * trail:0.##}% from the settled view)");
    }

    private static void MovingLamp(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Stage Make() => Night(graphics, files, path, new Vector3(0, 0.5f, 4));
        var trail = Trail(Make, (stage, frame) =>
        {
            foreach (var chunk in stage.World.Entities.Query<Transform3D, PointLight3D>())
            {
                var places = chunk.Column<Transform3D>(0);
                places[1].Position = new Vector3(0.1f, 2.4f, -4.5f) + new Vector3(0.08f * (frame + 1), 0, 0);
            }
        }, 20, 1);
        check(Limit.Below(trail, 0.06f), $"{path}: a lamp moving through the foggy night leaves no trail ({100 * trail:0.##}% from the settled view)");
    }

    private static void MovingBox(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var start = new Vector3(-1.5f, 1.2f, -2.5f);
        Stage Make() => Night(graphics, files, path, new Vector3(0, 0.5f, 4), boxAt: start);
        var trail = Trail(Make, (stage, frame) =>
        {
            foreach (var chunk in stage.World.Entities.Query<Transform3D, MeshInstance3D>())
            {
                var places = chunk.Column<Transform3D>(0);
                for (var row = 0; row < places.Length; row++)
                    if (MathF.Abs(places[row].Position.Y - start.Y) < 0.01f) places[row].Position = start + new Vector3(0.08f * (frame + 1), 0, 0);
            }
        }, 20, 1);
        check(Limit.Below(trail, 0.06f), $"{path}: a box moving through the lamps' light in fog leaves no trail ({100 * trail:0.##}% from the settled view)");
    }

    /// <summary>A flashlight in the hand of a camera turning through a dusty room: its beam trails less behind it when it
    /// says it moves fast, and little even so.</summary>
    private static void Flashlight(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        float Swung(bool fast)
        {
            Stage Make()
            {
                var stage = Foggy(graphics, files, path, out _, ambient: 0.005f);
                stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(2 / 1.2f));
                stage.Place(stage.Mesh("wall", Mesh3D.Plane(40, Matte(stage, "wall", 0.5f))), new Vector3(0, 0, -6), FacingCamera);
                stage.World.Spawn(Transform3D.At(0.2f, -0.2f, 5), new SpotLight3D
                {
                    Intensity = 60, Unit = LightUnit3D.Candela, Angle = 0.25f, Blend = 0.3f, Range = 20, Radius = 0.02f, Volumetric = 3, FastMoving = fast,
                });
                return stage;
            }
            return Trail(Make, (stage, frame) =>
            {
                var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -0.03f * (frame + 1));
                stage.Camera.Get<Transform3D>().Value.Rotation = turn;
                foreach (var chunk in stage.World.Entities.Query<Transform3D, SpotLight3D>()) chunk.Column<Transform3D>(0)[0].Rotation = turn;
            }, 12, 1);
        }
        var (slow, fast) = (Swung(false), Swung(true));
        check(Limit.Below(fast, slow) && Limit.Below(fast, 0.08f), $"{path}: a flashlight swung through dust trails less as fast moving ({100 * fast:0.##}% against {100 * slow:0.##}%)");
    }
}
