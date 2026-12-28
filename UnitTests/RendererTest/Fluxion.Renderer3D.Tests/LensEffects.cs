// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using static PictureEffects;

/// <summary>What a camera's lens and film do to its picture, each alone: corners darker by the vignette's sum, a grain
/// that changes round the same mean, colours apart but not in the middle, a straight line bent as the pointer's ray is,
/// an edge sharper and what is flat left alone, a flare across the middle from a lamp or a sun that is seen; a lens of
/// noughts drawing the same picture as none to the last bit; and a camera with a picture of its own having its own
/// lens.</summary>
static class LensEffects
{
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private const float Nits = 500, MiddleGrey = 0.18f;
    /// <summary>The camera at z = 5 with sixty degrees from top to bottom: half the height it sees at z = 0, in metres.</summary>
    private static readonly float HalfHeight = 5 * MathF.Tan(MathF.PI / 6);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        Nothing(graphics, files, path, check);
        Vignette(graphics, files, path, check);
        Grain(graphics, files, path, check);
        Aberration(graphics, files, path, check);
        Distortion(graphics, files, path, check);
        Sharpening(graphics, files, path, check);
        LampFlare(graphics, files, path, check);
        SunFlare(graphics, files, path, check);
        OwnPicture(graphics, files, path, check);
        Smoothed(graphics, files, path, check);
        Save(graphics, files, path, folder);
    }

    private static void Set(Stage stage, Lens3D lens)
    {
        if (stage.Camera.Has<Lens3D>()) stage.Camera.Get<Lens3D>().Value = lens;
        else stage.Camera.Add(lens);
    }

    /// <summary>A linear stage handed to <paramref name="body"/> with its target, which is let go after.</summary>
    private static void With(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<Stage, Texture> body)
    {
        using var stage = Linear(graphics, files, path, out _, out var target);
        try
        {
            body(stage, target);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    private static void GreyWall(Stage stage, float aimed)
    {
        stage.Place(stage.Mesh("wall", Mesh3D.Plane(40, Glowing(stage, "wall", Nits))), Vector3.Zero, FacingCamera);
        Expose(stage, Nits, aimed);
    }

    /// <summary>A grid of coloured bars on grey, a bright ball with its lamp, up and to the left.</summary>
    private static void Furnish(Stage stage)
    {
        stage.Place(stage.Mesh("back", Mesh3D.Plane(40, Glowing(stage, "back", Nits * 0.2f))), new Vector3(0, 0, -0.5f), FacingCamera);
        for (var bar = -4; bar <= 4; bar++)
        {
            stage.Place(stage.Mesh($"upright {bar}", Mesh3D.Box(new Vector3(0.06f, 12, 0.02f), Glowing(stage, $"upright {bar}", Nits))), new Vector3(bar, 0, 0));
            stage.Place(stage.Mesh($"level {bar}", Mesh3D.Box(new Vector3(12, 0.06f, 0.02f), Glowing(stage, $"level {bar}", Nits))), new Vector3(0, bar, 0));
        }
        Lamp(stage, new Vector3(-1.8f, 1.4f, 1));
        Expose(stage, Nits, 0.8f);
    }

    private static void Lamp(Stage stage, Vector3 at)
    {
        stage.Place(stage.Mesh("bulb", Mesh3D.Sphere(0.12f, material: Glowing(stage, "bulb", Nits * 100))), at);
        stage.World.Spawn(Transform3D.At(at), new PointLight3D { Intensity = 1_000_000, Unit = LightUnit3D.Candela, Radius = 0.1f });
    }

    private static void Nothing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // A stage each, so that the frames' numbers and noise are the same.
        byte[] Drawn(Lens3D? lens)
        {
            using var stage = Lighting.Lit(graphics, files, path, out _);
            Furnish(stage);
            if (lens is { } given) Set(stage, given);
            return stage.Draw(4);
        }
        var none = Drawn(null);
        check(Drawn(new Lens3D()).AsSpan().SequenceEqual(none), $"{path}: a lens of noughts draws the picture none does, to the last bit");
        check(!Drawn(new Lens3D { Vignette = 0.5f }).AsSpan().SequenceEqual(none), $"{path}: and one with a vignette another");
    }

    private static void Vignette(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        GreyWall(stage, 0.5f);
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        var plain = stage.DrawInto(target, 2);
        Set(stage, new Lens3D { Vignette = 0.6f });
        var dark = stage.DrawInto(target, 2);
        float Share(int x, int y) => Around(dark, graphics.Width, x, y) / Around(plain, graphics.Width, x, y);
        // One less the distance from the middle squared, in pictures, times the vignette and 2.2.
        float Expected(int x, int y) => 1 - new Vector2((x + 0.5f) / width - 0.5f, (y + 0.5f) / height - 0.5f).LengthSquared() * 0.6f * 2.2f;
        foreach (var (x, y) in ((int, int)[])[(width / 2, height / 2), (width / 2, 4), (4, 4), (width - 5, height - 5)])
            check(Limit.AtMost(MathF.Abs(Share(x, y) - Expected(x, y)), 0.01f), $"{path}: a vignette of 0.6 leaves {Share(x, y):0.###} of the light at {x}, {y} ({Expected(x, y):0.###})");
        check(Limit.Below(Share(4, 4), 0.5f), $"{path}: the corners are darker");
    });

    private static void Grain(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        GreyWall(stage, MiddleGrey);
        const float Strength = 0.5f;
        // As the picture is encoded, where the grain is even.
        float[] Encoded() => stage.DrawInto(target).Where((_, at) => at % 4 == 1).Select(value => Lighting.Encoded(value / Shown)).ToArray();
        stage.DrawInto(target, 2);
        var plain = Encoded().Average();
        Set(stage, new Lens3D { FilmGrain = Strength });
        var (first, second) = (Encoded(), Encoded());
        check(Limit.AtMost(MathF.Abs(first.Average() - plain), 0.002f) && Limit.AtMost(MathF.Abs(second.Average() - plain), 0.002f),
            $"{path}: the grain keeps the mean ({first.Average():0.####} and {second.Average():0.####}, {plain:0.####} without)");
        var changed = first.Zip(second).Count(pair => MathF.Abs(pair.First - pair.Second) > 0.005f) / (float)first.Length;
        check(Limit.Above(changed, 0.7f), $"{path}: the grain is another the next frame ({changed:P0} of the pixels)");
        // Even noise a height wide spreads by that over the root of twelve.
        var expected = Strength * 0.2f * (0.35f + 1.3f * plain * (1 - plain)) / MathF.Sqrt(12);
        var spread = MathF.Sqrt(first.Average(value => (value - plain) * (value - plain)));
        check(Limit.AtMost(MathF.Abs(spread / expected - 1), 0.05f), $"{path}: a grain of {Strength} spreads grey by {spread:0.####} of white ({expected:0.####})");
        // What two pixels so far apart have in common, nought where the grain falls by chance: a pattern shows as rows of dots.
        const int Farthest = 8;
        var (width, height, strongest, where) = ((int)graphics.Width, (int)graphics.Height, 0f, (X: 0, Y: 0));
        for (var y = 0; y <= Farthest; y++)
            for (var x = y == 0 ? 1 : -Farthest; x <= Farthest; x++)
            {
                var (sum, pairs) = (0.0, 0);
                for (var row = 0; row < height - y; row++)
                    for (var column = Math.Max(0, -x); column < width - Math.Max(0, x); column++, pairs++)
                        sum += (first[row * width + column] - plain) * (first[(row + y) * width + column + x] - plain);
                var common = (float)(sum / pairs) / (spread * spread);
                if (MathF.Abs(common) > MathF.Abs(strongest)) (strongest, where) = (common, (x, y));
            }
        check(Limit.AtMost(MathF.Abs(strongest), 0.05f), $"{path}: the grain has no pattern (pixels {where.X}, {where.Y} apart have {strongest:0.###} in common)");
    });

    /// <summary>The middle of the light of a channel along a row, between two columns.</summary>
    private static float Middle(float[] picture, uint width, int y, int from, int to, int channel)
    {
        var (sum, weight) = (0f, 0f);
        for (var x = from; x < to; x++)
        {
            var light = At(picture, width, x, y, channel);
            (sum, weight) = (sum + light * (x + 0.5f), weight + light);
        }
        return sum / weight;
    }

    private static void Aberration(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        var bar = stage.Mesh("bar", Mesh3D.Box(new Vector3(0.1f, 12, 0.02f), Glowing(stage, "bar", Nits)));
        stage.Place(bar, Vector3.Zero);
        stage.Place(bar, new Vector3(2, 0, 0));
        Expose(stage, Nits, 1);
        float Apart(float[] picture, int from, int to) =>
            Middle(picture, graphics.Width, height / 2, from, to, 0) - Middle(picture, graphics.Width, height / 2, from, to, 2);
        var aside = (int)((1 + 2 / (HalfHeight * width / height)) / 2 * width);
        var plain = stage.DrawInto(target, 2);
        check(Limit.AtMost(MathF.Abs(Apart(plain, aside - 12, aside + 12)), 0.05f), $"{path}: without a lens the colours are together");
        Set(stage, new Lens3D { ChromaticAberration = 0.05f });
        var apart = stage.DrawInto(target, 2);
        var (middle, side) = (Apart(apart, width / 2 - 12, width / 2 + 12), Apart(apart, aside - 12, aside + 12));
        check(Limit.AtMost(MathF.Abs(middle), 0.1f), $"{path}: the colours stay together in the middle ({middle:0.##} pixels)");
        check(Limit.Above(side, 2), $"{path}: and fall apart to its side, red the farther out ({side:0.##} pixels)");
    });

    private static void Distortion(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        stage.Place(stage.Mesh("line", Mesh3D.Box(new Vector3(20, 0.08f, 0.02f), Glowing(stage, "line", Nits))), new Vector3(0, 1.5f, 0));
        Expose(stage, Nits, 1);
        // How high the line is in a column.
        float High(float[] picture, int x)
        {
            var (sum, weight) = (0f, 0f);
            for (var y = 0; y < height / 2; y++)
            {
                var light = At(picture, graphics.Width, x, y);
                (sum, weight) = (sum + light * (y + 0.5f), weight + light);
            }
            return sum / weight;
        }
        var straight = High(stage.DrawInto(target, 2), width / 2);
        foreach (var bend in (float[])[0.5f, -0.2f])
        {
            var lens = new Lens3D { Distortion = bend };
            Set(stage, lens);
            var picture = stage.DrawInto(target, 2);
            var (middle, side) = (High(picture, width / 2), High(picture, 8));
            check(bend > 0 ? Limit.Below(middle, side - 4) : Limit.Above(middle, side + 4),
                $"{path}: a distortion of {bend} bends a straight line {(bend > 0 ? "out" : "in")} ({middle:0.#} from the top in the middle, {side:0.#} at the side)");
            foreach (var x in (int[])[8, width / 4, width / 2, width - 9])
            {
                var shown = new Vector2(x + 0.5f, High(picture, x));
                var from = lens.Place(shown, new Vector2(width, height)).Y;
                check(Limit.AtMost(MathF.Abs(from - straight), 0.6f), $"{path}: at {shown} the lens shows the line, {from:0.#} from the top where it is {straight:0.#}");
                // The ray through the pointer meets the line where the picture shows it.
                var ray = stage.Scene.RayThrough(shown)!.Value;
                var met = ray.From + ray.Along * (-ray.From.Z / ray.Along.Z);
                check(Limit.AtMost(MathF.Abs(met.Y - 1.5f), 0.03f), $"{path}: and the pointer there meets it ({met.Y:0.###} m up)");
            }
        }
    });

    private static void Sharpening(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        GreyWall(stage, 0.4f);
        stage.Place(stage.Mesh("half", Mesh3D.Plane(20, Glowing(stage, "half", Nits / 2))), new Vector3(10, 0, 0.1f), FacingCamera);
        var (width, height) = ((int)graphics.Width, (int)graphics.Height);
        float[] Across()
        {
            var picture = stage.DrawInto(target, 2);
            return Enumerable.Range(0, width).Select(x => At(picture, graphics.Width, x, height / 2) / Shown).ToArray();
        }
        var plain = Across();
        Set(stage, new Lens3D { Sharpen = 1 });
        var sharp = Across();
        // A step's pixel has one neighbour of four across it: a quarter of the step is added on each side.
        var step = plain.Max() - plain.Min();
        var (over, under) = (sharp.Max() - plain.Max(), plain.Min() - sharp.Min());
        check(Limit.AtMost(MathF.Abs(over - step / 4), step * 0.05f) && Limit.AtMost(MathF.Abs(under - step / 4), step * 0.05f),
            $"{path}: sharpened, an edge steps {over:0.###} higher and {under:0.###} lower ({step / 4:0.###})");
        check(Limit.AtMost(MathF.Abs(sharp[width / 4] - plain[width / 4]), 0.002f) && Limit.AtMost(MathF.Abs(sharp[^20] - plain[^20]), 0.002f),
            $"{path}: and what is flat stays as it was");
    });

    /// <summary>Light the flare added at a ghost's place, <paramref name="along"/> the way from the lamp through the
    /// picture's middle.</summary>
    private static float Ghost(float[] flared, float[] plain, GraphicsDevice graphics, Vector2 lamp, float along)
    {
        var at = lamp + (new Vector2(graphics.Width, graphics.Height) / 2 - lamp) * along;
        return (Around(flared, graphics.Width, (int)at.X, (int)at.Y, 1) - Around(plain, graphics.Width, (int)at.X, (int)at.Y, 1)) / Shown;
    }

    private static void LampFlare(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        var place = new Vector3(-1.8f, 1.4f, 1);
        Lamp(stage, place);
        Expose(stage, Nits, 1);
        var (x, y) = stage.PixelOf(place);
        var lamp = new Vector2(x, y);
        var plain = stage.DrawInto(target, 2);
        Set(stage, new Lens3D { Flare = 1 });
        var flared = stage.DrawInto(target, 2);
        // The ghost 1.6 of the way to the middle, past it: six hundredths of a light of three, green six tenths of it,
        // with a little of the halo and streak.
        var opposite = Ghost(flared, plain, graphics, lamp, 1.6f);
        check(Limit.AtLeast(opposite, 0.1f) && Limit.AtMost(opposite, 0.13f), $"{path}: a bright lamp's flare has a ghost opposite it ({opposite:0.###})");
        var beside = Ghost(flared, plain, graphics, lamp with { X = graphics.Width - lamp.X }, 1.6f);
        check(Limit.Below(beside, opposite / 10), $"{path}: and none off the line through the middle ({beside:0.###})");
        stage.Place(stage.Mesh("screen", Mesh3D.Box(new Vector3(1, 1, 0.05f), Glowing(stage, "screen", 0))), Vector3.Lerp(place, new Vector3(0, 0, 5), 0.4f));
        Set(stage, default);
        var hidden = stage.DrawInto(target, 2);
        Set(stage, new Lens3D { Flare = 1 });
        var hiddenFlared = stage.DrawInto(target, 2);
        check(Limit.AtMost(MathF.Abs(Ghost(hiddenFlared, hidden, graphics, lamp, 1.6f)), 0.001f), $"{path}: a lamp behind a wall has no flare");
    });

    private static void SunFlare(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        // No sky: the background stands for it. The sun shines from up and to the right.
        var toward = Vector3.Normalize(new Vector3(0.3f, 0.25f, -1));
        stage.World.Spawn(new Transform3D { Rotation = DarkAndBright.Facing(-toward) }, DirectionalLight3D.Sun() with { Body = CelestialBody3D.Sun });
        Expose(stage, DirectionalLight3D.NoonIlluminance / MathF.PI, 1);
        var (x, y) = stage.PixelOf(stage.Camera.Get<Transform3D>().Value.Position + toward * 100);
        var plain = stage.DrawInto(target, 2);
        Set(stage, new Lens3D { Flare = 1 });
        var flared = stage.DrawInto(target, 2);
        var opposite = Ghost(flared, plain, graphics, new Vector2(x, y), 1.6f);
        // A white surface facing the sun shows as one, a third of the lamp's three.
        check(Limit.AtLeast(opposite, 0.033f) && Limit.AtMost(opposite, 0.045f), $"{path}: the sun's flare has a ghost opposite it, as bright as the sun is exposed ({opposite:0.###})");
        // Under a sky its disc must be seen, and the air has taken some of its light.
        var sky = stage.World.Spawn(new Sky3D());
        flared = stage.DrawInto(target, 4);
        Set(stage, default);
        plain = stage.DrawInto(target, 4);
        var throughAir = Ghost(flared, plain, graphics, new Vector2(x, y), 1.6f);
        check(Limit.AtLeast(throughAir, opposite * 0.3f) && Limit.AtMost(throughAir, opposite), $"{path}: and in a sky as much of it as the air lets through ({throughAir:0.###})");
        sky.Despawn();
        Set(stage, new Lens3D { Flare = 1 });
        stage.Camera.Get<Transform3D>().Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        var behind = stage.DrawInto(target, 2);
        check(Limit.AtMost(behind.Where((_, at) => at % 4 == 1).Max(), 0.001f), $"{path}: a sun behind the camera has no flare");
    });

    private static void OwnPicture(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const uint Side = 32;
        using var stage = Lighting.Lit(graphics, files, path, out _);
        GreyWall(stage, 0.5f);
        var own = stage.World.Spawn(Transform3D.At(0, 0, 5), stage.Camera.Get<Camera3D>().Value with { Priority = -1 }, stage.Camera.Get<Exposure3D>().Value,
            RenderView3D.Of(Side, Side), new Lens3D { Vignette = 1 });
        var main = stage.Draw(3);
        check(graphics.Views.TryGet(own, out var view), $"{path}: a camera with a picture of its own draws it");
        var seen = new byte[Side * Side * 4];
        graphics.Device.ReadTexture(view.Texture, seen);
        var middle = seen[(Side / 2 * Side + Side / 2) * 4 + 1];
        check(Limit.Below(seen[1], middle / 2f), $"{path}: its own lens darkens its corners ({seen[1]}, {middle} in the middle)");
        check(Limit.AtMost(Math.Abs(main[1] - middle), 2), $"{path}: and not the main camera's ({main[1]})");
    }

    /// <summary>Every effect at once over SMAA, temporal antialiasing and an upscaled world: every pixel a number, and
    /// the bent picture the same however its edges are smoothed.</summary>
    private static void Smoothed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) => With(graphics, files, path, (stage, target) =>
    {
        Furnish(stage);
        stage.Camera.Get<Camera3D>().Value.Jitter = true;
        Set(stage, new Lens3D { Vignette = 0.4f, ChromaticAberration = 0.02f, Distortion = 0.2f, Sharpen = 0.3f, Flare = 0.5f, FilmGrain = 0.2f });
        float[]? first = null;
        foreach (var (antialiasing, scale) in ((Antialiasing3D, float)[])[(Antialiasing3D.Smaa, 1), (Antialiasing3D.Temporal, 1), (Antialiasing3D.Temporal, 0.5f)])
        {
            stage.Renderer.Antialiasing = antialiasing;
            stage.Renderer.RenderScale = scale;
            var picture = stage.DrawInto(target, 32, averaged: 8);
            first ??= picture;
            var apart = picture.Zip(first).Average(pair => MathF.Abs(MathF.Min(pair.First, Shown) - MathF.Min(pair.Second, Shown))) / Shown;
            check(Lighting.Finite(picture) && Limit.Below(apart, 0.04f), $"{path}: {antialiasing} at a scale of {scale} shows the lens's picture ({apart:P1} apart from SMAA's on average)");
        }
    });

    /// <summary>The furnished stage through each effect, saved beside the tests' other pictures to be looked at.</summary>
    private static void Save(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        Furnish(stage);
        (string Name, Lens3D Lens)[] looks =
        [
            ("none", default), ("vignette", new Lens3D { Vignette = 0.7f }), ("grain", new Lens3D { FilmGrain = 1 }),
            ("aberration", new Lens3D { ChromaticAberration = 0.05f }), ("barrel", new Lens3D { Distortion = 0.6f }),
            ("pincushion", new Lens3D { Distortion = -0.2f }), ("sharpen", new Lens3D { Sharpen = 1 }), ("flare", new Lens3D { Flare = 1 }),
        ];
        foreach (var (name, lens) in looks)
        {
            Set(stage, lens);
            stage.Draw(2);
            graphics.SaveCapture(Path.Combine(folder, "lens", $"{graphics.Device.Backend}-{path}-{name}.png"));
        }
    }
}
