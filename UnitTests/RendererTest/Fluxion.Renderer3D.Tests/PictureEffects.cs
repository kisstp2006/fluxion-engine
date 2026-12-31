// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What is made of the frame's light after it is shaded: the glow keeping the light's sum while it spreads,
/// the grading as its settings reckon it, depth of field as wide as the lens's circle of confusion and sharp where it
/// focuses, motion blur as long as the shutter is open, SMAA smoothing a slanted edge and leaving a straight one, and
/// the world drawn at half the picture's size and upscaled as sharp as it is drawn whole, and each quality preset drawing the
/// world at its scale with every picture pass on.</summary>
static class PictureEffects
{
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    /// <summary>scRGB's one, in nits; the paper white's, as the renderer starts.</summary>
    private const float ScRgbWhite = 80, PaperWhite = 200;
    /// <summary>What one of exposed light shows as in scRGB.</summary>
    internal const float Shown = PaperWhite / ScRgbWhite;
    private const float MiddleGrey = 0.18f;
    /// <summary>How near a square out of focus keeps to its light, as a share.</summary>
    private const float FocusKept = 0.15f;
    /// <summary>How far apart, on average as a share of white, a preset's picture may be from High's.</summary>
    private const float PresetsApart = 0.05f;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [Glow, Grading, Focus, Blur, SlowBlur, LongBlur, TurningBlur, Smaa, Upscaling, ThinLines, Fsr, Presets];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A stage of black lit by nothing, its light shown in scRGB with no curve and far more headroom than it
    /// needs, so that what a pass does to the light can be read back as light.</summary>
    internal static Stage Linear(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, out Entity environment, out Texture target,
                                float? frameSeconds = null)
    {
        var stage = Lighting.Lit(graphics, files, path, out environment, frameSeconds);
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.Peak = 100_000;
        target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "picture effects");
        return stage;
    }

    internal static Handle<Material> Glowing(Stage stage, string name, float nits) =>
        stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(0, 0, 0, 1), Specular = 0, Emission = new Vector3(nits) });

    /// <summary>The camera set to show <paramref name="nits"/> as <paramref name="aimed"/> of the exposed light.</summary>
    internal static void Expose(Stage stage, float nits, float aimed) => stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(nits / (aimed * 1.2f)));

    private static float Sum(float[] picture, int channel = 1)
    {
        var sum = 0.0;
        for (var at = channel; at < picture.Length; at += 4) sum += picture[at];
        return (float)sum;
    }

    internal static float At(float[] picture, uint width, int x, int y, int channel = 1) => picture[(y * (int)width + x) * 4 + channel];

    /// <summary>One channel averaged over a block of pixels round a place.</summary>
    internal static float Around(float[] picture, uint width, int x, int y, int half = 2, int channel = 1)
    {
        var (sum, count) = (0f, 0);
        for (var dy = -half; dy <= half; dy++)
            for (var dx = -half; dx <= half; dx++, count++) sum += At(picture, width, x + dx, y + dy, channel);
        return sum / count;
    }

    /// <summary>A row of a picture's channel, averaged over a few rows round it.</summary>
    private static float[] Row(float[] picture, uint width, int y, int half = 2, int channel = 1)
    {
        var row = new float[width];
        for (var x = 0; x < width; x++)
        {
            var sum = 0f;
            for (var dy = -half; dy <= half; dy++) sum += At(picture, width, x, y + dy, channel);
            row[x] = sum / (2 * half + 1);
        }
        return row;
    }

    /// <summary>How many pixels a rising or falling edge in <paramref name="row"/> takes from a tenth of the way between
    /// its lowest and highest to nine tenths, crossings found between pixels.</summary>
    private static float EdgeWidth(float[] row)
    {
        var (low, high) = (row.Min(), row.Max());
        float Crossing(float share)
        {
            var level = low + (high - low) * share;
            for (var x = 1; x < row.Length; x++)
            {
                var (a, b) = (row[x - 1], row[x]);
                if ((a - level) * (b - level) <= 0 && a != b) return x - 1 + (level - a) / (b - a);
            }
            return float.NaN;
        }
        return MathF.Abs(Crossing(0.9f) - Crossing(0.1f));
    }

    // ---- Glow ----------------------------------------------------------------------------------------

    /// <summary>A small bright square on black: the glow spreads its light round it, the farther the less, takes from
    /// the square what it spreads, and keeps the picture's sum of light.</summary>
    private static void Glow(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Linear(graphics, files, path, out var environment, out var target);
        try
        {
            const float Nits = 1000, Aimed = 2;
            stage.Place(stage.Mesh("square", Mesh3D.Plane(0.4f, Glowing(stage, "glowing", Nits))), Vector3.Zero, FacingCamera);
            Expose(stage, Nits, Aimed);
            var (middleX, middleY) = ((int)graphics.Width / 2, (int)graphics.Height / 2);
            var plain = stage.DrawInto(target, 2);
            environment.Get<Environment3D>().Value.Glow = true;
            environment.Get<Environment3D>().Value.GlowIntensity = 0.2f;
            var glowing = stage.DrawInto(target, 2);
            var (before, after) = (Sum(plain), Sum(glowing));
            check(Limit.AtMost(MathF.Abs(after - before), before * 0.02f) && Lighting.Finite(glowing),
                $"{path}: the glow keeps the picture's sum of light ({after:0.#} against {before:0.#})");
            var (centreBefore, centreAfter) = (Around(plain, graphics.Width, middleX, middleY), Around(glowing, graphics.Width, middleX, middleY));
            check(Limit.Below(centreAfter, centreBefore * 0.95f) && Limit.Above(centreAfter, centreBefore * 0.7f),
                $"{path}: the glow takes what it spreads from the square ({centreAfter:0.###} of {centreBefore:0.###})");
            // The square is about seven pixels across; ten and forty pixels out from its middle.
            var near = Around(glowing, graphics.Width, middleX + 10, middleY);
            var far = Around(glowing, graphics.Width, middleX + 40, middleY);
            var plainNear = Around(plain, graphics.Width, middleX + 10, middleY);
            check(Limit.Above(near, plainNear + centreBefore * 0.002f) && Limit.Below(far, near) && Limit.Above(far, 0),
                $"{path}: the glow spreads round the square, the farther the less ({near:0.####} ten pixels out, {far:0.####} forty)");
            environment.Get<Environment3D>().Value.GlowSpread = 0.2f;
            var close = stage.DrawInto(target, 2);
            var closeFar = Around(close, graphics.Width, middleX + 40, middleY);
            check(Limit.Below(closeFar, far * 0.8f), $"{path}: a smaller spread keeps the glow closer ({closeFar:0.####} forty pixels out)");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    // ---- Grading -------------------------------------------------------------------------------------

    /// <summary>A grey wall exposed to middle grey and to two stops above and four below it and above, graded with
    /// each setting alone, against what the setting reckons; the settings as they start change nothing.</summary>
    private static void Grading(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Linear(graphics, files, path, out var environment, out var target);
        try
        {
            const float Nits = 500;
            stage.Place(stage.Mesh("wall", Mesh3D.Plane(20, Glowing(stage, "lit wall", Nits))), Vector3.Zero, FacingCamera);
            var (middleX, middleY) = ((int)graphics.Width / 2, (int)graphics.Height / 2);
            Vector3 Measured(float aimed, Func<Environment3D, Environment3D> grade)
            {
                environment.Get<Environment3D>().Value = grade(new Environment3D { AmbientIntensity = 0, Tonemap = Tonemap3D.Clip });
                Expose(stage, Nits, aimed);
                var picture = stage.DrawInto(target, 2);
                return new Vector3(Around(picture, graphics.Width, middleX, middleY, channel: 0), Around(picture, graphics.Width, middleX, middleY),
                    Around(picture, graphics.Width, middleX, middleY, channel: 2)) / Shown;
            }
            bool Near(Vector3 measured, Vector3 expected, float share = 0.03f) =>
                Limit.AtMost(Vector3.Abs(measured - expected), Vector3.Max(Vector3.Abs(expected) * share, new Vector3(1e-4f)));
            var plain = Measured(MiddleGrey, settings => settings);
            check(Near(plain, new Vector3(MiddleGrey)), $"{path}: ungraded, middle grey shows as itself ({plain})");
            var pivot = Measured(MiddleGrey, settings => settings with { Contrast = 2 });
            check(Near(pivot, new Vector3(MiddleGrey)), $"{path}: contrast turns about middle grey ({pivot})");
            var steeper = Measured(MiddleGrey * 4, settings => settings with { Contrast = 2 });
            check(Near(steeper, new Vector3(MiddleGrey * 16)), $"{path}: a contrast of two shows two stops up as four ({steeper})");
            var warm = Measured(MiddleGrey, settings => settings with { Temperature = 1 });
            var white = new Vector3(1.16f, 1.02f, 0.84f);
            white /= Vector3.Dot(white, new Vector3(0.2126f, 0.7152f, 0.0722f));
            check(Near(warm, white * MiddleGrey), $"{path}: a warm temperature multiplies white by {white} ({warm / MiddleGrey})");
            var dark = Measured(MiddleGrey / 16, settings => settings with { ShadowTint = new Color(1, 0.5f, 0.25f) });
            var darkTint = new Vector3(1, Lighting.Decoded(0.5f), Lighting.Decoded(0.25f));
            check(Near(dark, darkTint * (MiddleGrey / 16)), $"{path}: the dark takes the shadows' tint ({dark / (MiddleGrey / 16)})");
            var bright = Measured(MiddleGrey * 16, settings => settings with { HighlightTint = new Color(0.25f, 0.5f, 1) });
            check(Near(bright, new Vector3(darkTint.Z, darkTint.Y, darkTint.X) * (MiddleGrey * 16)),
                $"{path}: the bright takes the highlights' tint ({bright / (MiddleGrey * 16)})");
            // A red wall made grey: every channel its luminance.
            stage.Place(stage.Mesh("red", Mesh3D.Plane(20, stage.Resources.Add("red", new Material
            {
                Name = "red", Color = new Vector4(0, 0, 0, 1), Specular = 0, Emission = new Vector3(Nits, Nits * 0.25f, Nits * 0.25f),
            }))), new Vector3(0, 0, 0.5f), FacingCamera);
            var grey = Measured(MiddleGrey, settings => settings with { Saturation = 0 });
            var luminance = Vector3.Dot(new Vector3(1, 0.25f, 0.25f), new Vector3(0.2126f, 0.7152f, 0.0722f)) * MiddleGrey;
            check(Near(grey, new Vector3(luminance)), $"{path}: a saturation of nought shows red as its luminance ({grey}, {luminance})");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    // ---- Depth of field ------------------------------------------------------------------------------

    /// <summary>The thin lens's circle of confusion, as a radius in pixels of a picture <paramref name="height"/> high,
    /// for a point <paramref name="distance"/> from a lens focused at <paramref name="focus"/>.</summary>
    private static float CircleOf(Camera3D lens, DepthOfField3D settings, float distance, uint height)
    {
        var focal = settings.SensorHeight / 2 / MathF.Tan(lens.FieldOfView / 2);
        var across = focal * focal / (lens.Aperture * (settings.FocusDistance - focal)) * MathF.Abs(distance - settings.FocusDistance) / distance;
        return across / settings.SensorHeight * height / 2;
    }

    /// <summary>A long lens at f/1.4 focused five metres away: the edge of a bright plane in focus stays sharp, and
    /// behind the focus and in front of it blurs as wide as the lens's circle of confusion; a small square out of
    /// focus keeps its light.</summary>
    private static void Focus(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Linear(graphics, files, path, out _, out var target);
        try
        {
            const float Nits = 500, Aimed = 1, Distance = 5;
            var lens = stage.Camera.Get<Camera3D>().Value with { FieldOfView = 12 * MathF.PI / 180, Aperture = 1.4f, Jitter = true };
            stage.Camera.Get<Camera3D>().Value = lens;
            var settings = new DepthOfField3D { FocusDistance = Distance, MaxBlur = 0.1f };
            stage.Camera.Add(settings);
            Expose(stage, Nits, Aimed);
            // A plane whose left edge is on the picture's middle, at the distance given.
            var glowing = Glowing(stage, "edge", Nits);
            var plane = stage.Place(stage.Mesh("edge", Mesh3D.Plane(40, glowing)), Vector3.Zero, FacingCamera);
            var middleY = (int)graphics.Height / 2;
            float WidthAt(float distance)
            {
                // The camera at z = 5 looks down -z; the plane's left edge on the view's middle at that distance.
                plane.Get<Transform3D>().Value.Position = new Vector3(20, 0, Distance - distance);
                var picture = stage.DrawInto(target, 48, averaged: 8);
                return EdgeWidth(Row(picture, graphics.Width, middleY));
            }
            stage.Camera.Remove<DepthOfField3D>();
            var plain = WidthAt(Distance);
            stage.Camera.Add(settings);
            var sharp = WidthAt(Distance);
            check(Limit.AtMost(sharp, plain + 0.5f),
                $"{path}: an edge in focus stays as sharp as without depth of field ({sharp:0.##} pixels from a tenth to nine tenths, {plain:0.##} without)");
            foreach (var distance in (float[])[20, 2.5f])
            {
                var circle = CircleOf(lens, settings, distance, graphics.Height);
                // A disc's edge goes from a tenth to nine tenths over 1.38 of its radius.
                var expected = 1.38f * circle;
                var width = WidthAt(distance);
                check(Limit.AtLeast(width, expected * 0.65f) && Limit.AtMost(width, expected * 1.5f + 1),
                    $"{path}: an edge {distance} metres away blurs over {width:0.#} pixels, as a circle of {circle:0.#} does ({expected:0.#})");
            }
            plane.Despawn();
            var square = stage.Place(stage.Mesh("square", Mesh3D.Plane(0.1f, glowing)), new Vector3(0, 0, Distance - 20), FacingCamera);
            stage.Camera.Remove<DepthOfField3D>();
            var unblurred = stage.DrawInto(target, 48, averaged: 8);
            stage.Camera.Add(settings);
            var blurred = stage.DrawInto(target, 48, averaged: 8);
            var (before, after) = (Sum(unblurred), Sum(blurred));
            // What is behind reaches no further into what is nearer than its own circle, which keeps a wall's blurred edge
            // clean; a small square over black keeps a little more than its light by it (13 % measured).
            check(Limit.AtMost(MathF.Abs(after - before), before * FocusKept) && Lighting.Finite(blurred),
                $"{path}: a square out of focus keeps its light ({after:0.##} against {before:0.##})");
            square.Despawn();
            HighlightOutOfFocus(stage, target, lens, settings, glowing, path, check);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>A highlight of a few pixels far behind the focus: one picture shows it as an even disc, not as dots. Few of the
    /// samples meet so small a thing, so what each stands for has to be in what it reads.</summary>
    private static void HighlightOutOfFocus(Stage stage, Texture target, Camera3D lens, DepthOfField3D settings, Handle<Material> glowing, GeometryPath3D path,
                                            Action<bool, string> check)
    {
        const float Away = 60, Pixels = 2, MostUneven = 0.12f, WellWithin = 0.7f, WideOpen = 0.5f;
        const int FirstFrames = 48;
        var (width, height) = (stage.Graphics.Width, stage.Graphics.Height);
        var pixel = 2 * Away * MathF.Tan(lens.FieldOfView / 2) / height;
        lens.Aperture = stage.Camera.Get<Camera3D>().Value.Aperture = WideOpen;
        var highlight = stage.Place(stage.Mesh("highlight", Mesh3D.Plane(Pixels * pixel, glowing)), new Vector3(0, 0, settings.FocusDistance - Away), FacingCamera);
        var picture = stage.DrawInto(target, FirstFrames);
        highlight.Despawn();
        var circle = CircleOf(lens, settings, Away, height) * WellWithin;
        var (sum, uneven, count) = (0f, 0f, 0);
        float Light(int x, int y) => picture[(y * (int)width + x) * 4 + 1];
        for (var y = (int)-circle; y <= circle; y++)
            for (var x = (int)-circle; x <= circle; x++)
            {
                if (x * x + y * y > circle * circle) continue;
                var (atX, atY) = ((int)width / 2 + x, (int)height / 2 + y);
                var round = (Light(atX - 1, atY) + Light(atX + 1, atY) + Light(atX, atY - 1) + Light(atX, atY + 1)) / 4;
                (sum, uneven, count) = (sum + Light(atX, atY), uneven + MathF.Abs(Light(atX, atY) - round), count + 1);
            }
        Console.WriteLine($"  {path}: a highlight of {Pixels} pixels out of focus over {circle:0.#}: {uneven / sum:P1} from a pixel to those beside it, {sum / count:0.####} on average");
        check(sum > 0 && Limit.AtMost(uneven / sum, MostUneven), $"{path}: a small highlight out of focus is an even disc in a single picture ({uneven / sum:P1} from a pixel to those beside it)");
    }

    // ---- Motion blur ---------------------------------------------------------------------------------

    /// <summary>A bright bar moving across at twenty pixels a frame with the shutter open half of it: smeared ten pixels
    /// wider and keeping its light, and not smeared at all without motion blur or with the bar still.</summary>
    private static void Blur(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float FrameSeconds = 1f / 30;
        using var stage = Linear(graphics, files, path, out _, out var target, FrameSeconds);
        try
        {
            const float Nits = 500, Aimed = 1;
            stage.Renderer.Antialiasing = Antialiasing3D.None;
            stage.Camera.Get<Camera3D>().Value.Shutter = FrameSeconds / 2;
            Expose(stage, Nits, Aimed);
            // The camera at z = 5 with sixty degrees from top to bottom: a metre at z = 0 is this many pixels.
            var pixelsPerMetre = graphics.Height / (2 * 5 * MathF.Tan(MathF.PI / 6));
            const float PixelsPerFrame = 20;
            var step = PixelsPerFrame / pixelsPerMetre;
            var bar = stage.Place(stage.Mesh("bar", Mesh3D.Box(new Vector3(0.2f, 3, 0.1f), Glowing(stage, "bar", Nits))), Vector3.Zero);
            var middleY = (int)graphics.Height / 2;
            (float Width, float Sum) Smear(bool moving)
            {
                float[] picture = [];
                for (var frame = 0; frame < 4; frame++)
                {
                    bar.Get<Transform3D>().Value.Position = new Vector3(moving ? (frame - 3) * step : 0, 0, 0);
                    picture = stage.DrawInto(target);
                }
                var row = Row(picture, graphics.Width, middleY);
                var peak = row.Max();
                return (row.Count(value => value > peak * 0.05f), row.Sum());
            }
            var still = Smear(false);
            var unblurred = Smear(true);
            // Turned on straight after the bar stopped: the bar must be settled where it is through the change to the world.
            stage.Camera.Add(new MotionBlur3D { MaxBlur = 0.25f });
            var stillBlurred = Smear(false);
            var blurred = Smear(true);
            const float Expected = PixelsPerFrame / 2;
            check(Limit.AtMost(MathF.Abs(unblurred.Width - still.Width), 1) && Limit.AtMost(MathF.Abs(stillBlurred.Width - still.Width), 1),
                $"{path}: a bar is not smeared without motion blur or while still ({unblurred.Width}, {stillBlurred.Width} pixels against {still.Width})");
            var wider = blurred.Width - still.Width;
            check(Limit.AtLeast(wider, Expected * 0.6f) && Limit.AtMost(wider, Expected * 1.4f + 1),
                $"{path}: a bar moving {PixelsPerFrame} pixels a frame with the shutter open half of it is smeared {wider} pixels wider ({Expected})");
            check(Limit.AtMost(MathF.Abs(blurred.Sum - still.Sum), still.Sum * 0.1f),
                $"{path}: the smeared bar keeps its light ({blurred.Sum:0.#} against {still.Sum:0.#})");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>A glowing wall over the whole picture that slides aside slowly, a fast bar before a part of it: nothing of the wall is
    /// darker or brighter for its smear, however short it is and however long the longest smear round a place is.</summary>
    private static void SlowBlur(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float FrameSeconds = 1f / 30, Nits = 500, Aimed = 1, FastPixels = 40;
        using var stage = Linear(graphics, files, path, out _, out var target, FrameSeconds);
        try
        {
            stage.Renderer.Antialiasing = Antialiasing3D.None;
            stage.Camera.Get<Camera3D>().Value.Shutter = FrameSeconds / 2;
            stage.Camera.Add(new MotionBlur3D { MaxBlur = 0.25f });
            Expose(stage, Nits, Aimed);
            // The camera at z = 5 with sixty degrees from top to bottom: a metre at z = 0 is this many pixels, and a little more nearer.
            var pixelsPerMetre = graphics.Height / (2 * 5 * MathF.Tan(MathF.PI / 6));
            var wall = stage.Place(stage.Mesh("wall", Mesh3D.Plane(40, Glowing(stage, "wall", Nits))), Vector3.Zero, FacingCamera);
            var bar = stage.Place(stage.Mesh("bar", Mesh3D.Box(new Vector3(0.1f, 0.4f, 0.02f), Glowing(stage, "bar", Nits))), new Vector3(0, 0, 0.1f));
            foreach (var slow in (ReadOnlySpan<float>)[1.2f, 2, 4, 8])
            {
                float[] picture = [];
                for (var frame = 0; frame < 4; frame++)
                {
                    wall.Get<Transform3D>().Value.Position = new Vector3((frame - 3) * slow / pixelsPerMetre, 0, 0);
                    bar.Get<Transform3D>().Value.Position = new Vector3((frame - 3) * FastPixels / pixelsPerMetre, 0, 0.1f);
                    picture = stage.DrawInto(target);
                }
                var light = picture.Where((_, at) => at % 4 == 1).Select(value => value / Shown).ToArray();
                check(Limit.AtMost(MathF.Abs(light.Min() - Aimed), 0.02f) && Limit.AtMost(MathF.Abs(light.Max() - Aimed), 0.02f),
                    $"{path}: a wall that slides by {slow} pixels a frame keeps its light all over ({light.Min():0.###} to {light.Max():0.###} of it)");
            }
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>A bright bar that moves as far in a frame as five tiles of the longest motions are wide, with the shutter open all the while: smeared
    /// as far as it moved, its light kept, not cut off where the tiles round it end.</summary>
    private static void LongBlur(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float FrameSeconds = 1f / 30, Nits = 500, Aimed = 1, PixelsPerFrame = 80;
        const int Noises = 16;
        using var stage = Linear(graphics, files, path, out _, out var target, FrameSeconds);
        try
        {
            stage.Renderer.Antialiasing = Antialiasing3D.None;
            stage.Camera.Get<Camera3D>().Value.Shutter = FrameSeconds;
            Expose(stage, Nits, Aimed);
            var pixelsPerMetre = graphics.Height / (2 * 5 * MathF.Tan(MathF.PI / 6));
            var bar = stage.Place(stage.Mesh("bar", Mesh3D.Box(new Vector3(0.6f, 3, 0.1f), Glowing(stage, "bar", Nits))), Vector3.Zero);
            // A row through the bar's middle, as the mean of a few frames, whose samples are strewn otherwise each.
            float[] Smeared(float pixels)
            {
                var row = new float[graphics.Width];
                for (var number = 0; number < Noises; number++)
                {
                    for (var before = 2; before >= 0; before--)
                    {
                        bar.Get<Transform3D>().Value.Position = new Vector3(-before * pixels / pixelsPerMetre, 0, 0);
                        var picture = stage.DrawInto(target);
                        if (before > 0) continue;
                        var drawn = Row(picture, graphics.Width, (int)graphics.Height / 2);
                        for (var at = 0; at < row.Length; at++) row[at] += drawn[at] / Noises;
                    }
                }
                return row;
            }
            var still = Smeared(0);
            stage.Camera.Add(new MotionBlur3D { MaxBlur = 0.5f });
            var smeared = Smeared(PixelsPerFrame);
            const float Seen = 0.05f;
            var (wide, before) = (smeared.Count(value => value > smeared.Max() * Seen), still.Count(value => value > still.Max() * Seen));
            check(Limit.AtMost(MathF.Abs(wide - before - PixelsPerFrame), PixelsPerFrame * 0.1f),
                $"{path}: a bar that moves {PixelsPerFrame} pixels in a frame is smeared {wide - before} pixels wider");
            check(Limit.AtMost(MathF.Abs(smeared.Sum() - still.Sum()), still.Sum() * 0.1f),
                $"{path}: and its long smear keeps its light ({smeared.Sum():0.#} against {still.Sum():0.#})");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>Glowing arms that turn quickly before a dim wall, so that each place of the picture moves another way and the arms' ends go farther than a tile of the
    /// longest motions is wide: smeared nearly as the mean of many moments while the shutter is open, and no edge of a tile is seen in it.</summary>
    private static void TurningBlur(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float FrameSeconds = 1f / 30, Nits = 500, Dim = 60, Aimed = 1, Turn = 30 * MathF.PI / 180, ArmLength = 2.4f, ArmWidth = 0.3f;
        // Drawn at a few places, so that the hub and the arms lie each time otherwise to the tiles.
        const int Arms = 5, Moments = 32, Noises = 8, Tile = 16, Places = 4;
        using var stage = Linear(graphics, files, path, out _, out var target, FrameSeconds);
        try
        {
            stage.Renderer.Antialiasing = Antialiasing3D.None;
            stage.Camera.Get<Camera3D>().Value.Shutter = FrameSeconds;
            Expose(stage, Nits, Aimed);
            var pixelsPerMetre = graphics.Height / (2 * 5 * MathF.Tan(MathF.PI / 6));
            stage.Place(stage.Mesh("wall", Mesh3D.Plane(40, Glowing(stage, "wall", Dim))), new Vector3(0, 0, -0.5f), FacingCamera);
            var arm = stage.Mesh("arm", Mesh3D.Box(new Vector3(ArmLength, ArmWidth, 0.05f), Glowing(stage, "arm", Nits)));
            var arms = Enumerable.Range(0, Arms).Select(_ => stage.Place(arm, Vector3.Zero)).ToArray();
            var hub = Vector3.Zero;
            float[] Drawn(float turn)
            {
                for (var at = 0; at < Arms; at++)
                {
                    var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn + at * MathF.Tau / Arms);
                    ref var place = ref arms[at].Get<Transform3D>().Value;
                    (place.Rotation, place.Position) = (rotation, hub + Vector3.Transform(new Vector3(ArmLength / 2, 0, 0), rotation));
                }
                return stage.DrawInto(target);
            }
            // The light of a few pictures' mean, each drawn after the turns before it.
            float[] Mean(int pictures, Func<int, float[]> drawn)
            {
                var mean = new float[graphics.Width * graphics.Height];
                for (var number = 0; number < pictures; number++)
                {
                    var picture = drawn(number);
                    for (var at = 0; at < mean.Length; at++) mean[at] += picture[at * 4 + 1] / Shown / pictures;
                }
                return mean;
            }
            var width = (int)graphics.Width;
            var (off, atEnds, elsewhere) = (0f, 0f, 0f);
            for (var place = 0; place < Places; place++)
            {
                hub = new Vector3(place * Tile / Places + 1, place * Tile / Places + 2, 0) / pixelsPerMetre;
                var real = Mean(Moments, moment => Drawn(((moment + 0.5f) / Moments - 0.5f) * Turn));
                stage.Camera.Add(new MotionBlur3D { MaxBlur = 0.25f });
                // The samples are strewn otherwise each frame.
                var blurred = Mean(Noises, _ =>
                {
                    Drawn(-2 * Turn);
                    Drawn(-Turn);
                    return Drawn(0);
                });
                stage.Camera.Remove<MotionBlur3D>();
                var wrong = real.Zip(blurred, static (wanted, seen) => seen - wanted).ToArray();
                off += MathF.Sqrt(wrong.Average(static value => value * value)) / Places;
                // How much the fault changes from one pixel to the next: where a tile ends, and at all other places.
                var (atEndsHere, elsewhereHere) = (0f, 0f);
                for (var y = 1; y < graphics.Height; y++)
                {
                    for (var x = 1; x < width; x++)
                    {
                        var (across, down) = (MathF.Abs(wrong[y * width + x] - wrong[y * width + x - 1]), MathF.Abs(wrong[y * width + x] - wrong[(y - 1) * width + x]));
                        if (x % Tile == 0) atEndsHere += across; else elsewhereHere += across / (Tile - 1);
                        if (y % Tile == 0) atEndsHere += down; else elsewhereHere += down / (Tile - 1);
                    }
                }
                atEnds += atEndsHere;
                elsewhere += elsewhereHere;
            }
            check(Limit.AtMost(off, 0.05f), $"{path}: arms that turn are smeared as the mean of many moments is, within {off:0.0000}");
            check(Limit.AtMost(atEnds, elsewhere * 1.1f), $"{path}: and no edge of a tile is seen in it (its fault changes there {atEnds / elsewhere:0.00} times as much as elsewhere)");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    // ---- SMAA ----------------------------------------------------------------------------------------

    /// <summary>A slanted edge of white on black: SMAA puts pixels between the two along it where there were none,
    /// and leaves a straight edge and the picture's light as they were.</summary>
    private static void Smaa(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        const float Nits = 500, Aimed = 0.8f;
        Expose(stage, Nits, Aimed);
        var plane = stage.Place(stage.Mesh("edge", Mesh3D.Plane(40, Glowing(stage, "edge", Nits))), new Vector3(20, 0, 0), FacingCamera);
        (int Between, long Sum) Drawn(Antialiasing3D antialiasing, float turn)
        {
            stage.Renderer.Antialiasing = antialiasing;
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, turn);
            plane.Get<Transform3D>().Value.Rotation = rotation * FacingCamera;
            plane.Get<Transform3D>().Value.Position = Vector3.Transform(new Vector3(20, 0, 0), rotation);
            var picture = stage.Draw(2);
            var (between, sum) = (0, 0L);
            for (var at = 1; at < picture.Length; at += 4)
            {
                sum += picture[at];
                if (picture[at] is > 40 and < 215) between++;
            }
            return (between, sum);
        }
        const float Slant = 0.12f;
        var hard = Drawn(Antialiasing3D.None, Slant);
        var smoothed = Drawn(Antialiasing3D.Smaa, Slant);
        check(Limit.AtLeast(smoothed.Between, graphics.Height / 2) && Limit.Above(smoothed.Between, hard.Between * 4),
            $"{path}: SMAA puts {smoothed.Between} pixels between black and white along a slanted edge ({hard.Between} without)");
        check(Limit.AtMost(Math.Abs(smoothed.Sum - hard.Sum), hard.Sum / 100), $"{path}: SMAA keeps the picture's light ({smoothed.Sum} against {hard.Sum})");
        var straight = Drawn(Antialiasing3D.None, 0);
        var straightSmoothed = Drawn(Antialiasing3D.Smaa, 0);
        check(Limit.AtMost(straightSmoothed.Between, straight.Between + graphics.Height / 16),
            $"{path}: SMAA leaves a straight edge ({straightSmoothed.Between} pixels between, {straight.Between} without)");
    }

    // ---- Upscaling -----------------------------------------------------------------------------------

    private static void Upscaling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check) =>
        Upscaled(graphics, files, path, check, Antialiasing3D.Temporal, "upscaled");

    /// <summary>Bright wires half a pixel thick, drawn whole and drawn at half the picture's size and upscaled: they keep
    /// their light, whole along their length, still and while the camera moves; those taken away are gone after a round of the jitter, and one the
    /// camera passes before a far wall trails nothing behind it.</summary>
    private static void ThinLines(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Nits = 500, Behind = 50;
        const int Wires = 5, Settled = 96, Round = 32;
        using var stage = Linear(graphics, files, path, out _, out var target);
        try
        {
            stage.Camera.Get<Camera3D>().Value.Jitter = true;
            Expose(stage, Nits, 1);
            var behind = stage.Place(stage.Mesh("wall", Mesh3D.Plane(80, Glowing(stage, "wall", Behind))), new Vector3(0, 0, -1), FacingCamera);
            var pixel = 2 * 5 * MathF.Tan(MathF.PI / 6) / graphics.Height;
            var wire = stage.Mesh("wire", Mesh3D.Box(new Vector3(3, pixel / 2, pixel / 2), Glowing(stage, "wire", Nits)));
            var wires = new Entity[Wires];
            for (var at = 0; at < Wires; at++)
                wires[at] = stage.Place(wire, new Vector3(0, (at - Wires / 2) * 0.4f, 0), Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.02f + at * 0.03f));
            var wall = Behind / Nits * Shown;
            // The light the wires add to the wall, and the share of the picture's columns some wire is missing from.
            (float Light, float Missing) Drawn(float scale, bool moving)
            {
                stage.Renderer.RenderScale = scale;
                stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, 5);
                var picture = stage.DrawInto(target, Settled);
                for (var frame = 1; moving && frame <= Settled; frame++)
                {
                    stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, frame * pixel * 0.13f, 5);
                    picture = stage.DrawInto(target);
                }
                var light = 0f;
                var (missing, columns) = (0, 0);
                for (var x = graphics.Width * 2 / 5; x < graphics.Width * 3 / 5; x++)
                {
                    var column = 0f;
                    for (var y = 0u; y < graphics.Height; y++) column += MathF.Max(picture[(y * graphics.Width + x) * 4 + 1] - wall * 1.05f, 0);
                    light += column;
                    columns++;
                    if (column < Wires * 0.25f * (Shown - wall)) missing++;
                }
                return (light, (float)missing / columns);
            }
            foreach (var moving in (bool[])[false, true])
            {
                var how = moving ? "while the camera moves" : "still";
                var whole = Drawn(1, moving);
                var half = Drawn(0.5f, moving);
                check(Limit.Above(half.Light, whole.Light * 0.6f) && Limit.AtMost(half.Missing, 0.02f),
                    $"{path}: wires half a pixel thick, upscaled from half the size {how}, keep {half.Light / whole.Light:P0} of their light, broken in {half.Missing:P0} of the columns");
            }
            foreach (var entity in wires) entity.Despawn();
            stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, 5);
            var gone = stage.DrawInto(target, Round);
            check(Limit.AtMost(gone.Where((_, at) => at % 4 == 1).Max(), wall * 1.02f), $"{path}: taken away, the wires leave nothing behind after {Round} frames");
            // A post upright at the middle, the wall far behind it, the camera going right a quarter of a pixel of the post a frame.
            stage.Place(wire, Vector3.Zero, Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2));
            behind.Get<Transform3D>().Value.Position = new Vector3(0, 0, -20);
            stage.DrawInto(target, Settled);
            var passed = gone;
            for (var frame = 1; frame <= Round * 4; frame++)
            {
                stage.Camera.Get<Transform3D>().Value.Position = new Vector3(frame * pixel / 4, 0, 5);
                passed = stage.DrawInto(target);
            }
            var row = Row(passed, graphics.Width, (int)graphics.Height / 2, 0);
            var post = (int)graphics.Width / 2 - Round;
            var brightest = Enumerable.Range(post - 2, 5).Max(x => row[x]);
            var beside = Enumerable.Range(0, row.Length).Where(x => Math.Abs(x - post) > 3).Max(x => row[x]);
            check(Limit.Above(brightest, wall * 1.5f) && Limit.AtMost(beside, wall * 1.1f), $"{path}: a thin post the camera passes is seen ({brightest / wall:0.0} of the wall's light) and trails nothing ({beside / wall:0.00})");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>The same with AMD's FSR 3.1 where the device has it, and with temporal antialiasing where it does not.</summary>
    private static void Fsr(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var device = graphics.Device;
        var has = (device.Caps.Features & Features.Upscale) != 0;
        var library = device.Backend switch
        {
            Backend.D3D12 => "amd_fidelityfx_dx12.dll",
            Backend.Vulkan => "amd_fidelityfx_vk.dll",
            _ => null,
        };
        var beside = library is not null && File.Exists(Path.Combine(AppContext.BaseDirectory, library));
        check(has == beside, $"{path}: {device.Backend} {(has ? "has" : "has no")} upscaler, with AMD's library {(beside ? "beside it" : "not there")}");
        Upscaled(graphics, files, path, check, Antialiasing3D.Fsr, has ? "upscaled by FSR" : "upscaled for FSR, by temporal antialiasing");
        var (waited, ahead) = (Gathered(graphics, files, path, waiting: true), Gathered(graphics, files, path, waiting: false));
        check(waited.AsSpan().SequenceEqual(ahead), $"{path}: upscaled for FSR, the picture is the same whether or not the graphics card is waited for on the way");
    }

    private const float EdgeNits = 500, EdgeAimed = 1;

    /// <summary>A glowing plane whose slanted edge crosses the middle of the picture, and a bar beside it.</summary>
    private static void PlaceSlantedEdge(Stage stage)
    {
        stage.Camera.Get<Camera3D>().Value.Jitter = true;
        Expose(stage, EdgeNits, EdgeAimed);
        var rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, 0.3f);
        stage.Place(stage.Mesh("edge", Mesh3D.Plane(40, Glowing(stage, "edge", EdgeNits))), Vector3.Transform(new Vector3(20, 0, 0), rotation), rotation * FacingCamera);
        stage.Place(stage.Mesh("bar", Mesh3D.Box(new Vector3(0.05f, 2, 0.05f), Glowing(stage, "bar", EdgeNits * 0.5f))), new Vector3(-1.2f, 0, 0.2f));
    }

    /// <summary>The slanted edge upscaled over many frames, drawn one after another with nothing to hold the processor
    /// back, or with a picture read every few of them, which waits for the graphics card. The picture is large, so that
    /// a graphics card not waited for falls far behind.</summary>
    private static float[] Gathered(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, bool waiting)
    {
        const int Frames = 192, FramesBetweenWaits = 16;
        const uint Width = 1280, Height = 720;
        using var stage = Linear(graphics, files, path, out _, out var small);
        graphics.Device.Destroy(small);
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = Width, Height = Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "upscaled over many frames");
        try
        {
            PlaceSlantedEdge(stage);
            stage.Renderer.RenderScale = 0.5f;
            stage.Renderer.Antialiasing = Antialiasing3D.Fsr;
            if (!waiting) return stage.DrawInto(target, Frames);
            for (var frame = FramesBetweenWaits; frame < Frames; frame += FramesBetweenWaits) stage.DrawInto(target, FramesBetweenWaits);
            return stage.DrawInto(target, FramesBetweenWaits);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    /// <summary>A slanted bright edge drawn whole and gathered, then drawn at half the picture's size and upscaled: the
    /// two pictures alike, the edge as sharp, whether still or with the camera moving.</summary>
    private static void Upscaled(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, Antialiasing3D upscaling, string how)
    {
        using var stage = Linear(graphics, files, path, out _, out var target);
        try
        {
            PlaceSlantedEdge(stage);
            var middleY = (int)graphics.Height / 2;
            float[] Drawn(float scale, bool moving)
            {
                stage.Renderer.RenderScale = scale;
                stage.Renderer.Antialiasing = scale < 1 ? upscaling : Antialiasing3D.Temporal;
                stage.Camera.Get<Transform3D>().Value.Position = new Vector3(0, 0, 5);
                var picture = stage.DrawInto(target, 96, averaged: 4);
                if (!moving) return picture;
                for (var frame = 0; frame < 24; frame++)
                {
                    stage.Camera.Get<Transform3D>().Value.Position = new Vector3(frame * 0.01f, 0, 5);
                    picture = stage.DrawInto(target);
                }
                return picture;
            }
            var whole = Drawn(1, false);
            var half = Drawn(0.5f, false);
            check(stage.Renderer.DrawnSize == (graphics.Width / 2, graphics.Height / 2), $"{path}: at half scale the world is drawn {stage.Renderer.DrawnSize}");
            var white = EdgeAimed * Shown;
            // The mean difference of two pictures' greens, as a share of white.
            double Apart(float[] picture, float[] other)
            {
                var sum = 0.0;
                for (var at = 1; at < picture.Length; at += 4) sum += MathF.Abs(picture[at] - other[at]);
                return sum / (picture.Length / 4 * white);
            }
            if (upscaling == Antialiasing3D.Temporal)
            {
                stage.Renderer.RenderScale = 0.6f;
                var changed = Apart(half, stage.DrawInto(target));
                check(Limit.Below(changed, 0.002), $"{path}: drawn at another share of the picture, the frames gathered go on: the next frame is {changed:P2} apart");
            }
            var differing = Apart(whole, half);
            check(Limit.Below(differing, 0.02) && Lighting.Finite(half), $"{path}: {how} from half the size, still, the picture is as drawn whole ({differing:P1} apart on average)");
            // The slanted edge crosses the middle row at its middle; the bar is a third of the way in from the left.
            float[] EdgeRow(float[] picture) => Row(picture, graphics.Width, middleY, 0)[(int)(graphics.Width * 0.4f)..(int)(graphics.Width * 0.6f)];
            var (sharpWhole, sharpHalf) = (EdgeWidth(EdgeRow(whole)), EdgeWidth(EdgeRow(half)));
            check(Limit.AtMost(sharpHalf, sharpWhole + 1), $"{path}: {how}, the edge is as sharp ({sharpHalf:0.##} pixels against {sharpWhole:0.##})");
            var wholeMoving = Drawn(1, true);
            var halfMoving = Drawn(0.5f, true);
            var apart = Apart(wholeMoving, halfMoving);
            check(Limit.Below(apart, 0.04), $"{path}: {how} while the camera moves, the picture is as drawn whole ({apart:P1} apart on average)");
            stage.Renderer.RenderScale = 1;
            stage.Renderer.Antialiasing = Antialiasing3D.Temporal;
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    // ---- Presets -------------------------------------------------------------------------------------

    /// <summary>A lit room's floor and a glowing square under each quality preset, with glow, grading, depth of field
    /// and motion blur on: drawn at the preset's scale, whole, and the same picture within a little.</summary>
    private static void Presets(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float FrameSeconds = 1f / 60, Nits = 500;
        using var stage = Linear(graphics, files, path, out var environment, out var target, FrameSeconds);
        try
        {
            environment.Get<Environment3D>().Value = environment.Get<Environment3D>().Value with { Glow = true, Temperature = 0.2f, Contrast = 1.1f };
            stage.Camera.Get<Camera3D>().Value.Jitter = true;
            stage.Camera.Add(new DepthOfField3D { FocusDistance = 5 });
            stage.Camera.Add(new MotionBlur3D());
            Expose(stage, Nits, 1);
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(20, Glowing(stage, "floor", Nits / 4))), new Vector3(0, -1, 0));
            stage.Place(stage.Mesh("square", Mesh3D.Plane(0.5f, Glowing(stage, "square", Nits * 4))), Vector3.Zero, FacingCamera);
            float[]? high = null;
            foreach (var quality in (Quality3D[])[Quality3D.High, Quality3D.Low, Quality3D.Medium, Quality3D.Ultra])
            {
                stage.Renderer.Quality = quality;
                var picture = stage.DrawInto(target, 48, averaged: 4);
                var scale = QualityPreset3D.Of(quality).RenderScale;
                var drawn = ((uint)MathF.Round(graphics.Width * scale), (uint)MathF.Round(graphics.Height * scale));
                check(stage.Renderer.DrawnSize == drawn && Lighting.Finite(picture), $"{path}: {quality} draws the world at {drawn}, every pixel a number ({stage.Renderer.DrawnSize})");
                high ??= picture;
                var apart = 0.0;
                for (var at = 1; at < picture.Length; at += 4) apart += MathF.Abs(picture[at] - high[at]);
                apart /= picture.Length / 4 * Shown;
                check(Limit.Below(apart, PresetsApart), $"{path}: {quality} shows the picture High does ({apart:P1} apart on average)");
            }
            stage.Renderer.Quality = Quality3D.High;
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }
}
