// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Animation.Humanoid;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Import;
using Fluxion.Plugins.Import;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Toon surfaces, read as exposed light (exposed at one, no curve, scRGB at 80 nits), against what MToon 1.0
/// says a unit sphere sends: a sun of pi lux stepping it from its shade colour to its lit colour across its middle, the
/// shading shift moving the step, the light from everywhere, emission, a matcap and a parametric rim added; outlines a
/// world width and a share of the screen wide, lit as their mix says; line art where something nearer stands in front,
/// on toon pixels only; a face lit round its head's ellipsoid and by its shadow map; ramps and a control map's inner
/// lines; light stepped into bands and kept over a floor; a character's light rig; its own sharp shadow; the hair's
/// highlight and angel ring; and a scrolling picture.</summary>
static class Toon
{
    private const float Share = 0.06f, Least = 0.015f;
    private const int Block = 1;
    private const float FrameSeconds = 0.25f;
    private static readonly Vector3 LitColour = new(0.8f, 0.4f, 0.2f), ShadeColour = new(0.2f, 0.1f, 0.3f);
    private static readonly Vector3 Green = new(0, 1, 0), Red = new(1, 0, 0), Blue = new(0, 0, 1);
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);

    /// <summary>Every part, or those <paramref name="only"/> names, split by commas.</summary>
    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check, string? only = null)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts =
            [Steps, Shift, Everywhere, Emission, Matcap, Rim, Outlines, LineArt, Face, FaceMap, Ramp, InnerLines, Bands, Floor, Rig, OwnShadow, Hair, Scrolling, ScrollingHoles,
             Tone];
        foreach (var part in parts)
        {
            if (only is not null && !only.Split(',').Contains(part.Method.Name, StringComparer.OrdinalIgnoreCase)) continue;
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, toon {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A stage whose toon pixels are read as exposed light: no curve, no floor, no line art unless given.</summary>
    private static Stage ToonStage(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, ToonLighting3D? lighting = null, float ambient = 0)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: FrameSeconds);
        environment.Get<Environment3D>().Value.AmbientIntensity = ambient;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        stage.Renderer.TemporalAntialiasing = false;
        stage.World.Spawn(lighting ?? Plain());
        return stage;
    }

    private static ToonLighting3D Plain() => new() { Floor = 0, OwnTonemap = false, LineArt = false };

    private static Handle<Material> Look(Stage stage, string name, ToonSurface toon, Vector3? lit = null, Vector3 emission = default) =>
        stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(lit ?? LitColour, 1), Emission = emission, Toon = toon });

    private static ToonSurface Surface() => new() { ShadeColor = ShadeColour };

    private static Entity Ball(Stage stage, Handle<Material> look, Vector3 at = default, float radius = 1) =>
        stage.Place(stage.Mesh($"ball {look}", Mesh3D.Sphere(radius, 64, 32, look)), at);

    /// <summary>A sun of <paramref name="lux"/> shining from <paramref name="toward"/>.</summary>
    private static Entity Sun(Stage stage, Vector3 toward, float lux = MathF.PI)
    {
        toward = Vector3.Normalize(toward);
        return stage.World.Spawn(Transform3D.At(toward * 10) with { Rotation = DarkAndBright.Facing(-toward) }, new DirectionalLight3D { Illuminance = lux });
    }

    /// <summary>The point of the unit sphere at the origin seen at x, y.</summary>
    private static Vector3 OnBall(float x, float y = 0, float radius = 1) => new(x, y, MathF.Sqrt(radius * radius - x * x - y * y));

    private static float[] Draw(Stage stage, int frames = 2)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "toon test");
        try
        {
            return stage.DrawInto(target, frames);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    private static Vector3 Around(Stage stage, float[] picture, Vector3 place, int half = Block) => Around(stage, picture, stage.PixelOf(place), half);

    private static Vector3 Around(Stage stage, float[] picture, (int X, int Y) at, int half = Block)
    {
        var width = (int)stage.Graphics.Width;
        var (sum, count) = (Vector3.Zero, 0);
        for (var y = at.Y - half; y <= at.Y + half; y++)
            for (var x = at.X - half; x <= at.X + half; x++, count++)
            {
                var index = (y * width + x) * 4;
                sum += new Vector3(picture[index], picture[index + 1], picture[index + 2]);
            }
        return sum / count;
    }

    private static bool Close(Vector3 measured, Vector3 expected, float share = Share) =>
        Limit.AtMost(Vector3.Abs(measured - expected), Vector3.Max(Vector3.Abs(expected) * share, new Vector3(Least)));

    private static string Said(Vector3 colour) => $"({colour.X:0.###}, {colour.Y:0.###}, {colour.Z:0.###})";

    /// <summary>A picture <paramref name="side"/> texels square, each texel as <paramref name="texel"/> says.</summary>
    private static Handle<Picture> Picture(Stage stage, string name, int side, Func<int, int, (byte R, byte G, byte B, byte A)> texel, bool linear = false)
    {
        var texels = new byte[side * side * 4];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var (red, green, blue, alpha) = texel(x, y);
                var at = (y * side + x) * 4;
                (texels[at], texels[at + 1], texels[at + 2], texels[at + 3]) = (red, green, blue, alpha);
            }
        return stage.Resources.Add(name, Fluxion.Renderer3D.Picture.FromRgba(side, side, texels, PictureSampling.Smooth, linear));
    }

    /// <summary>A sun from the right: the lit colour where n.l is a half, the shade colour where it is minus a half, and
    /// half way between where the sun grazes, as the toony factor of 0.9 steps it.</summary>
    private static void Steps(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        Ball(stage, Look(stage, "steps", Surface()));
        Sun(stage, Vector3.UnitX);
        var picture = Draw(stage);
        var lit = Around(stage, picture, OnBall(0.5f));
        check(Close(lit, LitColour), $"{path}: toon, the side the sun faces takes the lit colour {Said(LitColour)} ({Said(lit)})");
        var shade = Around(stage, picture, OnBall(-0.5f));
        check(Close(shade, ShadeColour), $"{path}: toon, the side away takes the shade colour {Said(ShadeColour)} ({Said(shade)})");
        var half = Vector3.Lerp(ShadeColour, LitColour, 0.5f);
        var grazed = Around(stage, picture, OnBall(0), 0);
        check(Close(grazed, half, 0.15f), $"{path}: toon, where the sun grazes, half way {Said(half)} ({Said(grazed)})");
    }

    /// <summary>A shading shift of minus a half moves the step to where n.l is a half.</summary>
    private static void Shift(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        toon.ShadingShift = -0.5f;
        Ball(stage, Look(stage, "shifted", toon));
        Sun(stage, Vector3.UnitX);
        var picture = Draw(stage);
        var lit = Around(stage, picture, OnBall(0.8f));
        check(Close(lit, LitColour), $"{path}: toon, shifted, lit past the shift ({Said(lit)})");
        var shade = Around(stage, picture, OnBall(0.2f));
        check(Close(shade, ShadeColour), $"{path}: toon, shifted, shaded short of it ({Said(shade)})");
    }

    /// <summary>A nit of light from everywhere lights it as its lit colour, evened out or not.</summary>
    private static void Everywhere(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path, ambient: 1);
        var toon = Surface();
        toon.GiEqualization = 0.5f;
        Ball(stage, Look(stage, "everywhere", toon));
        var middle = Around(stage, Draw(stage), OnBall(0.3f, 0.2f));
        check(Close(middle, LitColour), $"{path}: toon, a nit from everywhere shows the lit colour ({Said(middle)})");
    }

    /// <summary>Emission adds its nits, exposed.</summary>
    private static void Emission(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var glow = new Vector3(0.5f, 0.25f, 0);
        Ball(stage, Look(stage, "glowing", Surface(), emission: glow));
        var middle = Around(stage, Draw(stage), OnBall(0));
        check(Close(middle, glow), $"{path}: toon, emission {Said(glow)} unlit ({Said(middle)})");
    }

    /// <summary>A blue matcap, not lit, is added all over.</summary>
    private static void Matcap(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        toon.MatcapPicture = Picture(stage, "blue matcap", 8, (_, _) => (0, 0, 255, 255));
        toon.RimLightingMix = 0;
        Ball(stage, Look(stage, "matcapped", toon));
        var middle = Around(stage, Draw(stage), OnBall(0.2f, 0.1f));
        check(Close(middle, Blue), $"{path}: toon, a blue matcap unlit ({Said(middle)})");
    }

    /// <summary>A white parametric rim of power one, not lit: one less n.v, nought facing the eye.</summary>
    private static void Rim(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        toon.ParametricRimColor = Vector3.One;
        toon.ParametricRimFresnelPower = 1;
        toon.RimLightingMix = 0;
        Ball(stage, Look(stage, "rimmed", toon));
        var picture = Draw(stage);
        var eye = new Vector3(0, 0, 5);
        foreach (var x in (ReadOnlySpan<float>)[0, 0.6f])
        {
            var place = OnBall(x);
            var expected = new Vector3(1 - Vector3.Dot(place, Vector3.Normalize(eye - place)));
            var measured = Around(stage, picture, place, 0);
            check(Close(measured, expected, 0.1f), $"{path}: toon, the rim at x {x}: {Said(expected)} ({Said(measured)})");
        }
    }

    /// <summary>An outline 0.15 m wide in the world, green past the ball's edge and not past its own; a share of the
    /// screen's height wide; black where its lighting mix lights it with nothing; and none round a cut-out
    /// surface.</summary>
    private static void Outlines(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        (toon.OutlineWidthMode, toon.OutlineWidth, toon.OutlineColor, toon.OutlineLightingMix) = (OutlineWidth3D.World, 0.15f, Green, 0);
        var look = Look(stage, "outlined", toon);
        var ball = Ball(stage, look);
        Sun(stage, Vector3.UnitZ);
        // From five metres, a ball's edge is seen where its radius times five over the tangent's length says.
        static float Edge(float radius) => radius * 5 / MathF.Sqrt(25 - radius * radius);
        var picture = Draw(stage);
        var outline = Around(stage, picture, new Vector3((Edge(1) + Edge(1.15f)) / 2, 0, 0), 0);
        check(Close(outline, Green), $"{path}: toon, a world outline green past the edge ({Said(outline)})");
        var past = Around(stage, picture, new Vector3(Edge(1.15f) + 0.1f, 0, 0), 0);
        check(Close(past, Vector3.Zero), $"{path}: toon, and nothing past its width ({Said(past)})");
        var inside = Around(stage, picture, OnBall(0.3f));
        check(Close(inside, LitColour), $"{path}: toon, the ball inside it as it was ({Said(inside)})");
        toon.OutlineWidthMode = OutlineWidth3D.Screen;
        toon.OutlineWidth = 0.08f;
        stage.Resources.Get(look)!.Changed();
        picture = Draw(stage);
        var edge = stage.PixelOf(new Vector3(Edge(1), 0, 0));
        // The edge is 4.8 m away, past the 1.73 m at which a 60-degree view is two metres tall, so the outline is as wide
        // as from there; its normal there turns a fifth toward the camera.
        var wide = 0.08f * graphics.Height * (1 / MathF.Tan(MathF.PI / 6)) / 4.8f * (1 - 0.2f * 0.2f);
        var screen = Around(stage, picture, (edge.X + (int)(wide / 2), edge.Y), 0);
        check(Close(screen, Green), $"{path}: toon, a screen outline {wide:0.0} pixels wide green past the edge ({Said(screen)})");
        var beyond = Around(stage, picture, (edge.X + (int)wide + 3, edge.Y), 0);
        check(Close(beyond, Vector3.Zero), $"{path}: toon, and nothing past it ({Said(beyond)})");
        toon.OutlineLightingMix = 1;
        stage.Resources.Get(look)!.Changed();
        foreach (var sun in stage.World.Entities.Query<DirectionalLight3D>())
            sun.Column<DirectionalLight3D>(0)[0].Illuminance = 0;
        picture = Draw(stage);
        var dark = Around(stage, picture, (edge.X + (int)(wide / 2), edge.Y), 0);
        check(Close(dark, Vector3.Zero), $"{path}: toon, an outline lit by its mix black without light ({Said(dark)})");
        // Cut out, lit again, the surface leaves no outline either, though the outline's colour shows unlit.
        toon.OutlineLightingMix = 0;
        foreach (var sun in stage.World.Entities.Query<DirectionalLight3D>())
            sun.Column<DirectionalLight3D>(0)[0].Illuminance = MathF.PI;
        ball.Despawn();
        var cutOut = stage.Resources.Add("cut out", new Material
        {
            Name = "cut out", Color = new Vector4(LitColour, 0), AlphaMode = AlphaMode3D.Mask, Toon = toon,
        });
        Ball(stage, cutOut);
        picture = Draw(stage);
        var cut = Around(stage, picture, (edge.X + (int)(wide / 2), edge.Y), 0);
        var middle = Around(stage, picture, Vector3.Zero, 0);
        check(Close(cut, Vector3.Zero) && Close(middle, Vector3.Zero),
              $"{path}: toon, a cut-out surface and its outline not drawn ({Said(cut)}, {Said(middle)})");
    }

    /// <summary>Line art on a toon wall round a ball in front of it, not on the wall away from it; none round the ball
    /// on a wall drawn by OpenPBR.</summary>
    private static void LineArt(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var lines = new ToonLighting3D
        {
            Floor = 0, OwnTonemap = false, LineArt = true, LineWidth = 60, MaxLineWidth = 20, LineDepth = 0.04f, LineCrease = 0, LineStrength = 1,
            LineColor = new Color(0, 0, 0),
        };
        var grey = new Vector3(0.6f);
        foreach (var toonWall in (ReadOnlySpan<bool>)[true, false])
        {
            using var stage = ToonStage(graphics, files, path, lines);
            var wall = toonWall ? Look(stage, "toon wall", new ToonSurface { ShadeColor = grey }, grey) : Lighting.Matte(stage, "wall", new Vector4(grey, 1));
            stage.Place(stage.Mesh("wall", Mesh3D.Plane(20, wall)), new Vector3(0, 0, -1), FacingCamera);
            Ball(stage, Look(stage, "ball", Surface()), radius: 0.5f);
            Sun(stage, Vector3.UnitZ);
            var picture = Draw(stage);
            // The ball's edge, seen from five metres against the wall six away.
            var edge = stage.PixelOf(new Vector3(0.5f * 5 / MathF.Sqrt(25 - 0.25f), 0, 0));
            var beside = Around(stage, picture, (edge.X + 1, edge.Y), 0);
            var away = Around(stage, picture, new Vector3(-2.5f, 1.5f, -1));
            if (toonWall)
            {
                check(Limit.Below(beside.X, grey.X * 0.5f), $"{path}: toon, a line on the toon wall beside the ball ({Said(beside)})");
                check(Close(away, grey), $"{path}: toon, none on the wall away from it ({Said(away)})");
            }
            else check(Close(beside, grey, 0.1f), $"{path}: toon, none on a wall OpenPBR draws ({Said(beside)})");
        }
    }

    /// <summary>A character whose head is a unit sphere round its root, and a toon surface under it.</summary>
    internal static (Entity Root, Entity Surface) Character(Stage stage, Handle<Mesh3D> mesh, Vector3 at, Quaternion? rotation = null, float height = 1.7f)
    {
        var head = stage.World.Spawn(new Transform3D());
        var root = stage.World.Spawn(new Transform3D(), new ToonCharacter3D { Head = head.Id, HeadRadii = Vector3.One, Height = height });
        var surface = stage.Place(mesh, at, rotation);
        surface.SetParent(root);
        return (root, surface);
    }

    /// <summary>A flat face facing the eye inside its head, a sun from its right: lit on its right half and shaded on its
    /// left, as the head's ellipsoid faces; a body's surface so placed is half lit all over.</summary>
    private static void Face(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var part in (ReadOnlySpan<ToonPart3D>)[ToonPart3D.Face, ToonPart3D.Body])
        {
            using var stage = ToonStage(graphics, files, path);
            var toon = Surface();
            toon.Part = part;
            Character(stage, stage.Mesh("face", Mesh3D.Plane(1.6f, Look(stage, "face", toon))), Vector3.Zero, FacingCamera);
            Sun(stage, Vector3.UnitX);
            var picture = Draw(stage);
            var right = Around(stage, picture, new Vector3(0.5f, 0, 0));
            var left = Around(stage, picture, new Vector3(-0.5f, 0, 0));
            var half = Vector3.Lerp(ShadeColour, LitColour, 0.5f);
            if (part == ToonPart3D.Face)
            {
                check(Close(right, LitColour), $"{path}: toon, a face lit round its head on the right ({Said(right)})");
                check(Close(left, ShadeColour), $"{path}: toon, and shaded on the left ({Said(left)})");
            }
            else check(Close(right, half, 0.15f) && Close(left, half, 0.15f), $"{path}: toon, a body's flat surface half lit ({Said(right)}, {Said(left)})");
        }
    }

    /// <summary>A face's shadow map of a half all over: lit by a sun thirty degrees round from its front, shaded by one
    /// seventy degrees round.</summary>
    private static void FaceMap(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var degrees in (ReadOnlySpan<float>)[30, 70])
        {
            using var stage = ToonStage(graphics, files, path);
            var toon = Surface();
            toon.Part = ToonPart3D.Face;
            toon.FaceShadowPicture = Picture(stage, "half", 8, (_, _) => (128, 128, 128, 255), linear: true);
            Character(stage, stage.Mesh("face", Mesh3D.Plane(1.6f, Look(stage, "mapped face", toon))), Vector3.Zero, FacingCamera);
            var angle = degrees * MathF.PI / 180;
            Sun(stage, new Vector3(MathF.Sin(angle), 0, MathF.Cos(angle)));
            var middle = Around(stage, Draw(stage), new Vector3(-0.2f, 0.1f, 0));
            var expected = degrees < 45 ? LitColour : ShadeColour;
            check(Close(middle, expected), $"{path}: toon, a face's map with a sun {degrees} degrees round: {Said(expected)} ({Said(middle)})");
        }
    }

    /// <summary>A ramp red in its shade half and green in its lit half: the lit colour times red where the sun is
    /// away, times green where it faces.</summary>
    private static void Ramp(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        toon.RampPicture = Picture(stage, "ramp", 16, (x, _) => x < 8 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)255, (byte)0, (byte)255));
        Ball(stage, Look(stage, "ramped", toon));
        Sun(stage, Vector3.UnitX);
        var picture = Draw(stage);
        var lit = Around(stage, picture, OnBall(0.5f));
        check(Close(lit, LitColour * Green), $"{path}: toon, a ramp's lit end ({Said(lit)})");
        var shade = Around(stage, picture, OnBall(-0.5f));
        check(Close(shade, LitColour * Red), $"{path}: toon, a ramp's shade end ({Said(shade)})");
    }

    /// <summary>A control map whose blue is nought: the inner line's colour all over.</summary>
    private static void InnerLines(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        toon.ControlPicture = Picture(stage, "control", 8, (_, _) => (255, 128, 0, 128), linear: true);
        Ball(stage, Look(stage, "lined", toon));
        Sun(stage, Vector3.UnitZ);
        var middle = Around(stage, Draw(stage), OnBall(0.2f));
        check(Close(middle, toon.InnerLineColor), $"{path}: toon, a control map's inner line {Said(toon.InnerLineColor)} ({Said(middle)})");
    }

    /// <summary>Bands of a stop: a sun of 1.3 lux over pi shows as one of 1, one of 1.6 as 2.</summary>
    private static void Bands(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        var shown = new Vector3[3];
        ReadOnlySpan<float> lights = [1, 1.3f, 1.6f];
        for (var at = 0; at < lights.Length; at++)
        {
            using var stage = ToonStage(graphics, files, path, Plain() with { Bands = 1 });
            Ball(stage, Look(stage, "banded", Surface()));
            Sun(stage, Vector3.UnitZ, MathF.PI * lights[at]);
            shown[at] = Around(stage, Draw(stage), OnBall(0));
        }
        check(Close(shown[1], shown[0]), $"{path}: toon, light within a band shows as the band ({Said(shown[1])} against {Said(shown[0])})");
        check(Close(shown[2], shown[0] * 2), $"{path}: toon, light past its middle as the next ({Said(shown[2])} against {Said(shown[0])})");
    }

    /// <summary>No light at all: the shade colour at the floor's share of white.</summary>
    private static void Floor(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path, Plain() with { Floor = 0.1f });
        Ball(stage, Look(stage, "floored", Surface()));
        var middle = Around(stage, Draw(stage), OnBall(0));
        check(Close(middle, ShadeColour * 0.1f, 0.1f), $"{path}: toon, in the dark the shade colour at the floor ({Said(middle)})");
    }

    /// <summary>A light rig's key from the camera's right, the scene unlit: lit on the right, shaded on the left.</summary>
    private static void Rig(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var (root, _) = Character(stage, stage.Mesh("ball", Mesh3D.Sphere(1, 64, 32, Look(stage, "rigged", Surface()))), Vector3.Zero);
        root.Add(new CharacterLightRig3D { KeyDirection = Vector3.UnitX, KeyIlluminance = MathF.PI, RimIlluminance = 0, FillIntensity = 0 });
        var picture = Draw(stage);
        var lit = Around(stage, picture, OnBall(0.5f));
        check(Close(lit, LitColour), $"{path}: toon, a rig's key lights its side ({Said(lit)})");
        var shade = Around(stage, picture, OnBall(-0.5f));
        check(Close(shade, ShadeColour), $"{path}: toon, and leaves the other shaded ({Said(shade)})");
    }

    /// <summary>A small ball of a character between the sun and its big ball: the big one's lit side, facing the eye,
    /// shaded where the small one's sharp shadow falls, as no scene shadow is cast.</summary>
    private static void OwnShadow(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        foreach (var casts in (ReadOnlySpan<bool>)[false, true])
        {
            using var stage = ToonStage(graphics, files, path);
            var look = Look(stage, "shadowed", Surface());
            var head = stage.World.Spawn(new Transform3D());
            var root = stage.World.Spawn(Transform3D.At(0, -2, 0), new ToonCharacter3D { Head = head.Id, Height = 4, OwnShadow = casts });
            stage.Place(stage.Mesh("big", Mesh3D.Sphere(1, 64, 32, look)), new Vector3(0, 2, 0)).SetParent(root);
            // The sun half way between the side and the eye, and the small ball on the way to it.
            var toward = Vector3.Normalize(new Vector3(1, 0, 1));
            stage.Place(stage.Mesh("small", Mesh3D.Sphere(0.3f, 32, 16, look)), new Vector3(0, 2, 0) + toward * 1.6f).SetParent(root);
            Sun(stage, toward);
            var under = Around(stage, Draw(stage), toward);
            var expected = casts ? ShadeColour : LitColour;
            check(Close(under, expected), $"{path}: toon, {(casts ? "a character's own shadow shades" : "without it, the sun lights")} its big ball ({Said(under)})");
        }
    }

    /// <summary>Hair: a white highlight along its strands somewhere brighter than its lit colour, and a blue angel ring.</summary>
    private static void Hair(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path);
        var toon = Surface();
        (toon.Part, toon.HighlightColor, toon.HighlightGloss, toon.AngelRingColor, toon.AngelRingGloss, toon.RimLightingMix) =
            (ToonPart3D.Hair, Vector3.One, 20, Blue, 20, 0);
        Ball(stage, Look(stage, "hair", toon, new Vector3(0.3f)));
        Sun(stage, Vector3.UnitZ);
        var picture = Draw(stage);
        var (brightest, bluest) = (0f, 0f);
        for (var at = 0; at < picture.Length; at += 4)
        {
            brightest = MathF.Max(brightest, picture[at]);
            bluest = MathF.Max(bluest, picture[at + 2] - picture[at]);
        }
        check(Limit.Above(brightest, 0.8f), $"{path}: toon, hair's highlight brighter than its lit colour ({brightest:0.00})");
        check(Limit.Above(bluest, 0.5f), $"{path}: toon, hair's angel ring ({bluest:0.00})");
    }

    /// <summary>The toon tone curve on an eight-bit screen: balls of an anime cast's paints (skin, dark hair, a red, a
    /// blue, white cloth and navy), lit to their lit colours, shown through PBR Neutral and through AgX; the default
    /// curve is whichever keeps the paints nearer as painted, in eight-bit levels; and a PBR ball beside them stays on
    /// the scene's curve, white clipped.</summary>
    private static void Tone(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        ReadOnlySpan<Vector3> paints = [new(250, 220, 200), new(90, 55, 40), new(200, 40, 50), new(70, 110, 200), new(240, 240, 235), new(30, 35, 70)];
        var grey = new Vector3(0.6f);
        ReadOnlySpan<Tonemap3D> curves = [Tonemap3D.Neutral, Tonemap3D.AgX];
        Span<float> apart = stackalloc float[curves.Length];
        for (var at = 0; at < curves.Length; at++)
        {
            using var stage = ToonStage(graphics, files, path, Plain() with { OwnTonemap = true, Tonemap = curves[at] });
            stage.Renderer.Output = Output3D.Sdr;
            for (var paint = 0; paint < paints.Length; paint++)
            {
                var linear = new Vector3(Lighting.Decoded(paints[paint].X / 255), Lighting.Decoded(paints[paint].Y / 255), Lighting.Decoded(paints[paint].Z / 255));
                Ball(stage, Look(stage, $"paint {paint}", new ToonSurface { ShadeColor = linear * 0.5f }, linear), PaintPlace(paint), PaintRadius);
            }
            Ball(stage, Lighting.Matte(stage, "matte", new Vector4(grey, 1)), MattePlace, PaintRadius);
            Sun(stage, Vector3.UnitZ);
            var picture = stage.Draw(2);
            var levels = 0f;
            for (var paint = 0; paint < paints.Length; paint++)
            {
                var shown = Shown(stage, picture, PaintPlace(paint) + new Vector3(0, 0, PaintRadius));
                var encoded = new Vector3(Lighting.Encoded(shown.X), Lighting.Encoded(shown.Y), Lighting.Encoded(shown.Z)) * 255;
                var off = Vector3.Abs(encoded - paints[paint]);
                levels += (off.X + off.Y + off.Z) / 3;
            }
            apart[at] = levels / paints.Length;
            Console.WriteLine($"  {path}, toon {curves[at]}: the paints shown {apart[at]:0.0} eight-bit levels from as painted, on average");
            var matte = Shown(stage, picture, MattePlace + new Vector3(0, 0, PaintRadius));
            check(Close(matte, grey, 0.08f), $"{path}: toon, under {curves[at]} a PBR ball keeps the scene's curve ({Said(matte)})");
        }
        var nearer = apart[0] <= apart[1] ? curves[0] : curves[1];
        check(new ToonLighting3D().Tonemap == nearer,
              $"{path}: toon, the default curve keeps paints nearest as painted (Neutral {apart[0]:0.0} levels, AgX {apart[1]:0.0})");
    }

    private const float PaintRadius = 0.4f;
    private static readonly Vector3 MattePlace = new(2.1f, -0.9f, 0);

    /// <summary>Where the paints' balls stand: three across, two down.</summary>
    private static Vector3 PaintPlace(int paint) => new((paint % 3 - 1) * 1.1f - 0.5f, paint < 3 ? 0.5f : -0.5f, 0);

    /// <summary>The linear light an eight-bit picture shows around a place.</summary>
    private static Vector3 Shown(Stage stage, byte[] picture, Vector3 place)
    {
        var at = stage.PixelOf(place);
        var width = stage.Graphics.Width;
        return new Vector3(Lighting.Around(picture, width, at, 2, 0), Lighting.Around(picture, width, at, 2, 1), Lighting.Around(picture, width, at, 2, 2));
    }

    /// <summary>A picture red on its left half and blue on its right, scrolled across by half its width a second: a
    /// second later, each place shows the other colour.</summary>
    private static void Scrolling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path, ambient: 1);
        var toon = new ToonSurface { ShadeColor = Vector3.One, UvAnimationScrollXSpeed = 0.5f };
        var halves = Picture(stage, "halves", 16, (x, _) => x < 8 ? ((byte)255, (byte)0, (byte)0, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)255));
        var look = stage.Resources.Add("scrolled", new Material { Name = "scrolled", Picture = halves, Toon = toon });
        stage.Place(stage.Mesh("plane", Mesh3D.Plane(4, look)), Vector3.Zero, FacingCamera);
        var place = new Vector3(-0.8f, -0.8f, 0);
        var before = Around(stage, Draw(stage, 4), place);
        var after = Around(stage, Draw(stage, 4), place);
        var swapped = Limit.NotChecked((Close(before, Red, 0.1f) && Close(after, Blue, 0.1f)) || (Close(before, Blue, 0.1f) && Close(after, Red, 0.1f)));
        check(swapped, $"{path}: toon, a picture scrolled half across in a second ({Said(before)} then {Said(after)})");
    }

    /// <summary>A card with one half cut out, its picture scrolled as above, before a wall, the sun beside the camera: a
    /// second later the other half is the hole, and the wall beside the card is in the shadow of what stood open.</summary>
    private static void ScrollingHoles(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = ToonStage(graphics, files, path, ambient: 0.1f);
        Sun(stage, new Vector3(-1, 0, 1)).Add(new Shadow3D());
        var halves = Picture(stage, "holed", 16, (x, _) => ((byte)255, (byte)0, (byte)0, x < 8 ? (byte)255 : (byte)0));
        var look = stage.Resources.Add("holed", new Material
        {
            Name = "holed", Picture = halves, AlphaMode = AlphaMode3D.Mask, DoubleSided = true, Toon = new ToonSurface { ShadeColor = Vector3.One, UvAnimationScrollXSpeed = 0.5f },
        });
        stage.Place(stage.Mesh("wall", Mesh3D.Plane(20, Lighting.Matte(stage, "wall", new Vector4(0.5f, 0.5f, 0.5f, 1)))), Vector3.Zero, FacingCamera);
        stage.Place(stage.Mesh("card", Mesh3D.Plane(2, look)), Vector3.UnitZ, FacingCamera);
        var (left, right, besides) = (new Vector3(-0.5f, 0, 1), new Vector3(0.5f, 0, 1), new Vector3(1.6f, 0, 0));
        (bool Left, bool Right, float Beside) Seen(float[] picture)
        {
            bool Red(Vector3 place) => Around(stage, picture, place) is var colour && colour.X > 4 * colour.Y;
            return (Red(left), Red(right), Around(stage, picture, besides).Y);
        }
        // The first frames stand for the still shadows to settle into their cache: two seconds bring the picture round.
        var before = Seen(Draw(stage, 12));
        var after = Seen(Draw(stage, 4));
        check(before.Left != before.Right && after.Left != after.Right && before.Left != after.Left,
            $"{path}: toon, a scrolled picture's holes scroll with it (left {before.Left} then {after.Left}, right {before.Right} then {after.Right})");
        // The wall beside the card is behind its right half, from the sun.
        var (open, shut) = before.Right ? (after.Beside, before.Beside) : (before.Beside, after.Beside);
        check(open > 3 * shut, $"{path}: toon, and so does the light through them ({open:0.000} where it falls, {shut:0.000} in the shadow)");
    }
}

/// <summary>The avatar FLUXION_TEST_VRM names, where it is set, through the Import plugin as a game has it: a toon
/// character with its head where import shaped one, drawn in a sunny day, a moonlit night and a dark room with a lamp; in each, toon
/// pixels on screen, its own shadow drawn where the sun is up, no NaN or infinity, and a picture saved to look at.</summary>
static class ToonAvatar
{
    private const string Uid = "uid://5b1e7c2a-3d4f-4a6b-8c9d-0e1f2a3b4c61";
    private const string Models = "models";
    private const float FrameSeconds = 1f / 30;
    /// <summary>Frames for exposure to settle.</summary>
    private const int Settling = 60;

    private sealed class Empty : GameState;

    private sealed record Scene(string Name, float Ambient, Vector4 Background, Action<GameWorld, Vector4> Light, bool Sunny = false);

    private static readonly Scene[] Scenes =
    [
        new("day", 8000, new Vector4(0.45f, 0.65f, 1, 1), (world, _) => Sun(world, 100_000, 50, CelestialBody3D.Sun), Sunny: true),
        new("night", 0.02f, new Vector4(0.005f, 0.007f, 0.015f, 1), (world, _) => Sun(world, 0.3f, 40, CelestialBody3D.Moon)),
        new("lamp in a dark room", 0, new Vector4(0, 0, 0, 1), (world, bounds) => world.Spawn(
            Transform3D.At(bounds.X + bounds.W * 0.6f, bounds.Y + bounds.W * 0.5f, bounds.Z + bounds.W), new PointLight3D { Intensity = 300 })),
    ];

    public static void Run(GraphicsDevice graphics, GeometryPath3D path, string folder, Action<bool, string> check) =>
        WithAvatar(folder, application =>
        {
            foreach (var scene in Scenes) Draw(application, graphics, path, folder, scene, check);
        });

    /// <summary>The avatar drawn as plain MToon draws it, for comparing with another MToon renderer: lit by a white sun
    /// of pi lux, exposed at one and clipped, with no light from everywhere, none of the extras and no line art, from a
    /// camera on its whole body and one on its head and shoulders, in front of it (+z for VRM 1.0, -z for 0.x). Each
    /// picture is written to the toon folder with its camera and sun in look.json beside it.</summary>
    public static void Look(GraphicsDevice graphics, string folder) => WithAvatar(folder, application =>
    {
        application.SetState(new Empty());
        var world = application.State!.World;
        world.ModuleOrAdd<Scene3D>().DebugView = DebugView3D.None;
        using var renderer = new SceneRenderer3D(graphics, application.Resources, GeometryPath3D.Compute) { World = world };
        var handle = application.Resources.Load<ModelResource>(AssetId.Parse(Uid));
        var model = application.Resources.Get(handle)!;
        var root = ModelScenes.Spawn(world, model, "avatar");
        if (root.Has<ToonCharacter3D>())
            root.Get<ToonCharacter3D>().Value = root.Get<ToonCharacter3D>().Value with { Head = EntityId.None, OwnShadow = false };
        var front = model.Model.Avatar is { } avatar && avatar.SpecVersion.StartsWith('0') ? -1 : 1;
        var bounds = model.Bounds;
        var height = MathF.Max(2 * bounds.Y, bounds.W);
        const float Background = 0.5f;
        world.Spawn(new Environment3D { AmbientIntensity = 0, Tonemap = Tonemap3D.Clip });
        world.Spawn(new Background3D { Color = new Vector4(Background, Background, Background, 1) });
        world.Spawn(new ToonLighting3D { Bands = 0, Floor = 0, OwnTonemap = false, LineArt = false });
        var toward = Vector3.Normalize(new Vector3(0.6f, 0.8f, front));
        world.Spawn(Transform3D.At(toward * 10) with { Rotation = DarkAndBright.Facing(-toward) }, new DirectionalLight3D { Illuminance = MathF.PI });
        var camera = world.Spawn(Transform3D.At(0, 0, 0), Camera3D.Perspective(), Exposure3D.At(MathF.Log2(1 / 1.2f)));
        var head = HeadNode(model) is var node and >= 0
            ? model.Rig.Nodes.Rests[node].Translation + new Vector3(0, 0.08f, 0)
            : new Vector3(bounds.X, height - 0.2f, bounds.Z);
        (string Name, Vector3 Target, float Distance, float Degrees)[] views =
        [
            ("body", new Vector3(bounds.X, height * 0.5f, bounds.Z), height * 1.6f, 40),
            ("head", head, 0.9f, 30),
        ];
        var said = new List<string>();
        foreach (var view in views)
        {
            var eye = view.Target + new Vector3(0, 0, front * view.Distance);
            var (near, far) = (view.Distance / 20, view.Distance * 10);
            camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(view.Target - eye) };
            camera.Get<Camera3D>().Value = Camera3D.Perspective(view.Degrees * MathF.PI / 180, near, far);
            for (var frame = 0; frame < 3; frame++)
            {
                world.Step();
                graphics.DrawOnly(renderer);
            }
            var picture = $"look-{graphics.Device.Backend}-{view.Name}.png";
            Directory.CreateDirectory(Path.Combine(folder, "toon"));
            graphics.SaveCapture(Path.Combine(folder, "toon", picture));
            said.Add(FormattableString.Invariant(
                $"{{\"name\":\"{view.Name}\",\"picture\":\"{picture}\",\"eye\":[{eye.X},{eye.Y},{eye.Z}],\"target\":[{view.Target.X},{view.Target.Y},{view.Target.Z}],\"fov\":{view.Degrees},\"near\":{near},\"far\":{far}}}"));
        }
        File.WriteAllText(Path.Combine(folder, "toon", "look.json"), FormattableString.Invariant(
            $"{{\"width\":{graphics.Width},\"height\":{graphics.Height},\"background\":{Background},\"front\":{front},\"sun\":[{toward.X},{toward.Y},{toward.Z}],\"lux\":{MathF.PI},\"views\":[{string.Join(",", said)}]}}"));
        Console.WriteLine($"toon look: {said.Count} pictures and look.json in {Path.Combine(folder, "toon")}");
        root.Despawn();
        world.Step();
        application.Resources.Release(handle);
    });

    /// <summary>The node of the avatar's head bone, or -1.</summary>
    private static int HeadNode(ModelResource model)
    {
        if (model.Model.Avatar is not { } avatar) return -1;
        var bones = avatar.HumanBones;
        for (var at = 0; at < bones.Length; at++)
            if (HumanBones.TryParse(ImportedModel.HumanBoneName(at), out var bone) && bone == HumanBone.Head)
                return bones[at] >= 0 && bones[at] < model.Rig.Nodes.Count ? bones[at] : -1;
        return -1;
    }

    /// <summary>Runs <paramref name="use"/> with the avatar FLUXION_TEST_VRM names copied into a project of its own, as
    /// <see cref="Uid"/>; nothing where it is not set.</summary>
    private static void WithAvatar(string folder, Action<GameApplication> use)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is not { Length: > 0 } source || !File.Exists(source)) return;
        var project = Path.Combine(folder, "toon project");
        Directory.CreateDirectory(Path.Combine(project, Models));
        try
        {
            File.Copy(source, Path.Combine(project, Models, "avatar.vrm"), overwrite: true);
            File.WriteAllText(Path.Combine(project, Models, "avatar.vrm.uid"), Uid);
            using var application = new GameApplication(new GameApplicationOptions
            {
                Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = project, UserRoot = Path.Combine(project, "user"),
                Plugins = ["Animation", "Renderer3D", "Import"], FixedFrameSeconds = FrameSeconds,
            });
            use(application);
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    private static void Draw(GameApplication application, GraphicsDevice graphics, GeometryPath3D path, string folder, Scene scene, Action<bool, string> check)
    {
        application.SetState(new Empty());
        var world = application.State!.World;
        world.ModuleOrAdd<Scene3D>().DebugView = DebugView3D.None;
        using var renderer = new SceneRenderer3D(graphics, application.Resources, path) { World = world };
        var handle = application.Resources.Load<ModelResource>(AssetId.Parse(Uid));
        var model = application.Resources.Get(handle)!;
        var root = ModelScenes.Spawn(world, model, "avatar");
        var what = $"{path}, toon avatar, {scene.Name}";
        // Its head is wanted only for its face's light, so only where import found a face to shape the head by.
        var shaped = model.Model.Avatar is { } avatar && avatar.Head.Found != 0;
        check(root.Has<ToonCharacter3D>() && root.Get<ToonCharacter3D>().Value.Head.IsNone != shaped,
              $"{what}: a toon character, its head {(shaped ? "found" : "left out, as import found no face to shape it by")}");
        var bounds = model.Bounds;
        var reach = MathF.Max(bounds.W, 0.01f);
        world.Spawn(new Environment3D { AmbientIntensity = scene.Ambient });
        world.Spawn(new Background3D { Color = scene.Background });
        var eye = new Vector3(bounds.X + reach * 0.3f, bounds.Y + reach * 0.2f, bounds.Z + reach * 2.2f);
        world.Spawn(Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(new Vector3(bounds.X, bounds.Y, bounds.Z) - eye) },
            Camera3D.Perspective(MathF.PI / 3, reach / 100, reach * 10), new Exposure3D { AdaptToBright = 6, AdaptToDark = 6 });
        scene.Light(world, bounds);
        for (var frame = 0; frame < Settling; frame++)
        {
            world.Step();
            graphics.DrawOnly(renderer);
        }
        check(renderer.Toon.InViewCount > 0, $"{what}: its toon surfaces drawn ({renderer.Toon.InViewCount} in view, {renderer.Toon.OutlineCount} outlined)");
        if (scene.Sunny) check(renderer.Toon.Shadows, $"{what}: its own shadow drawn");
        Directory.CreateDirectory(Path.Combine(folder, "toon"));
        graphics.SaveCapture(Path.Combine(folder, "toon", $"{graphics.Device.Backend}-{path}-{scene.Name}.png"));
        renderer.Output = Output3D.ScRgb;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "toon avatar");
        try
        {
            renderer.Render(graphics, new RenderTarget(default, target, graphics.Width, graphics.Height, Color4.Black));
            var light = new float[graphics.Width * graphics.Height * 4];
            renderer.ReadLinear(target, light);
            var broken = 0;
            foreach (var value in light) if (!float.IsFinite(value)) broken++;
            check(broken == 0, $"{what}: no NaN or infinity in scRGB ({broken} values)");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
        root.Despawn();
        world.Step();
        application.Resources.Release(handle);
    }

    private static void Sun(GameWorld world, float lux, float elevationDegrees, CelestialBody3D body)
    {
        var elevation = elevationDegrees * MathF.PI / 180;
        var toward = Vector3.Normalize(new Vector3(0.5f * MathF.Cos(elevation), MathF.Sin(elevation), MathF.Cos(elevation)));
        world.Spawn(Transform3D.At(toward * 10) with { Rotation = DarkAndBright.Facing(-toward) }, new DirectionalLight3D { Illuminance = lux, Body = body });
    }
}
