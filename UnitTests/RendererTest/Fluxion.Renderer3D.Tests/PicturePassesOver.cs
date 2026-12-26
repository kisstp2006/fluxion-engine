// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>The game's own passes over the picture of a 3D world's camera: at each place of the frame, one after another, as every output keeps colours,
/// with what they are told of the world, in both eyes of a headset, in a tool's window, and what they cost.</summary>
static class PicturePassesOver
{
    private const string Darker = "uniform Look {\n    float darkness = 0.5;\n}\nfragment {\n    target = vec4(0.0, 0.0, 0.0, darkness);\n}\n";
    private const string Same = "fragment {\n    target = vec4(sample(SCREEN_TEXTURE, UV).rgb, 1.0);\n}\n";
    private const string Inverted = "fragment {\n    target = vec4(vec3(1.0) - sample(SCREEN_TEXTURE, UV).rgb, 1.0);\n}\n";
    private const string Halved = "fragment {\n    target = vec4(sample(SCREEN_TEXTURE, UV).rgb * 0.5, 1.0);\n}\n";
    private const string Blinking = "fragment {\n    target = vec4(vec3(fract(TIME)), 0.5);\n}\n";
    private const string Broken = "fragment {\n    target = vec3(1.0);\n}\n";

    /// <summary>sRGB's curve, for a pass over the finished colours to write light.</summary>
    private const string Coded = "vec3 coded(vec3 light) {\n    vec3 at_least = max(light, vec3(0.0));\n    return mix(at_least * 12.92, 1.055 * pow(at_least, vec3(1.0 / 2.4)) - vec3(0.055), step(vec3(0.0031308), at_least));\n}\n";

    private static readonly PassPlace[] Places = Enum.GetValues<PassPlace>();
    private static readonly Vector3 Paint = new(0.5f, 0.25f, 0.1f), Behind = new(0.05f, 0.1f, 0.2f);
    /// <summary>A place on the quad, and one where nothing but the background is.</summary>
    private static readonly Vector3 OnQuad = Vector3.Zero, Beside = new(-2, 1, 0);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts =
            [OverColours, OverLight, UnderEveryOutput, LeavingAllAsItIs, WhatTheyAreTold, BesideOneRefused, InBothEyes, InATool, WhatTheyCost, FromFiles];
        foreach (var part in parts)
        {
            var started = Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    private static Handle<PicturePass> Pass(ResourceManager resources, string name, string shader, PassPlace at = PassPlace.AfterTone) =>
        resources.Add($"{name} {at}", new PicturePass { At = at, Shader = resources.Add(name, PassShader.Read(name, shader)) });

    /// <summary>One that reads the picture, at every place of the frame.</summary>
    internal static PicturePasses3D Inverting(ResourceManager resources) =>
        PicturePasses3D.Of([.. Places.Select(at => Pass(resources, "inverted", Inverted, at))]);

    private static void Wear(Stage stage, params ReadOnlySpan<Handle<PicturePass>> passes) => stage.Camera.Add(PicturePasses3D.Of(passes));

    /// <summary>An unlit quad before a plain background, seen as they are.</summary>
    private static Stage Painted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float size = 1.6f)
    {
        var stage = SurfaceShaders.Dark(graphics, files, path);
        foreach (var chunk in stage.World.Entities.Query<Background3D>()) chunk.Column<Background3D>(0)[0].Color = new Vector4(Behind, 1);
        SurfaceShaders.Quad(stage, "quad", stage.Resources.Add("paint", new Material { Name = "paint", Unlit = true, Color = new Vector4(Paint, 1) }), Vector3.Zero, size);
        return stage;
    }

    private static Vector3 Encoded(Vector3 light) => new(Lighting.Encoded(light.X), Lighting.Encoded(light.Y), Lighting.Encoded(light.Z));
    private static Vector3 Decoded(Vector3 colour) => new(Lighting.Decoded(colour.X), Lighting.Decoded(colour.Y), Lighting.Decoded(colour.Z));

    /// <summary>Whether an eight-bit picture shows these encoded colours on the quad and beside it.</summary>
    private static bool Shows(Stage stage, byte[] picture, Vector3 onQuad, Vector3 beside, out string seen)
    {
        const int Apart = 2;
        bool Is(Vector3 place, Vector3 wanted, out (int R, int G, int B) at)
        {
            at = Pictures.At(picture, stage.Graphics.Width, stage.PixelOf(place));
            return Math.Abs(at.R - wanted.X * 255) <= Apart && Math.Abs(at.G - wanted.Y * 255) <= Apart && Math.Abs(at.B - wanted.Z * 255) <= Apart;
        }
        var both = Is(OnQuad, onQuad, out var quad) & Is(Beside, beside, out var background);
        seen = $"{quad} and {background}, wanted {onQuad * 255:0} and {beside * 255:0}";
        return both;
    }

    /// <summary>Over the finished colours, those of a plain background too: as over a 2D world, what a pass sees and draws is what the screen shows.</summary>
    private static void OverColours(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Painted(graphics, files, path);
        stage.Renderer.Output = Output3D.Sdr;
        var (darker, inverted, same) = (Pass(stage.Resources, "darker", Darker), Pass(stage.Resources, "inverted", Inverted), Pass(stage.Resources, "same", Same));
        var (quad, beside) = (Encoded(Paint), Encoded(Behind));
        foreach (var smooths in (bool[])[false, true])
        {
            stage.Renderer.Antialiasing = smooths ? Antialiasing3D.Smaa : Antialiasing3D.None;
            string[] own = smooths ? ["SMAA"] : [];
            foreach (var (name, passes, change, needsRoom) in ((string, Handle<PicturePass>[], Func<Vector3, Vector3>, bool)[])
                     [("none", [], colour => colour, false), ("one", [darker], colour => colour * 0.5f, false), ("two", [darker, darker], colour => colour * 0.25f, false),
                      ("one that reads the picture", [inverted], colour => Vector3.One - colour, true), ("one before it", [darker, inverted], colour => Vector3.One - colour * 0.5f, true),
                      ("one after it", [inverted, darker], colour => (Vector3.One - colour) * 0.5f, true),
                      ("two that read it", [inverted, darker, inverted, darker], colour => (Vector3.One - (Vector3.One - colour) * 0.5f) * 0.5f, true),
                      ("three that do", [inverted, same, inverted], colour => colour, true)])
            {
                Wear(stage, passes);
                var picture = stage.Draw(2);
                check(Shows(stage, picture, change(quad), change(beside), out var seen), $"{path}: over the colours{(smooths ? " before SMAA" : "")}, {name}: {seen}");
                check(stage.Renderer.EffectsHeld.SequenceEqual(needsRoom ? [.. own, "picture passes"] : own), $"{path}: and with {name} there is a texture only where one needs it: {string.Join(", ", stage.Renderer.EffectsHeld)}");
            }
        }
        stage.Renderer.Antialiasing = Antialiasing3D.None;
        Wear(stage, inverted);
        ref var worn = ref stage.Camera.Get<PicturePasses3D>().Value.Passes[0];
        worn.Strength = 0.25f;
        check(Shows(stage, stage.Draw(2), Vector3.Lerp(quad, Vector3.One - quad, 0.25f), Vector3.Lerp(beside, Vector3.One - beside, 0.25f), out var part), $"{path}: a pass is seen as much as the camera says: {part}");
        stage.Camera.Get<PicturePasses3D>().Value.Passes[0].Strength = 0;
        check(Shows(stage, stage.Draw(2), quad, beside, out part) && !stage.Renderer.PassesOn.Contains("passes over the picture") && stage.Renderer.EffectsHeld.Any(),
              $"{path}: down to not at all, when it takes no time and what it needs stays ready: {part}");
        stage.Camera.Remove<PicturePasses3D>();
        check(Shows(stage, stage.Draw(2), quad, beside, out part) && !stage.Renderer.EffectsHeld.Any(), $"{path}: and with the camera's passes gone nothing is left of them: {part}");
        stage.Renderer.PicturePasses.Add(new WornPass(inverted));
        Wear(stage, darker);
        check(Shows(stage, stage.Draw(2), Vector3.One - quad * 0.5f, Vector3.One - beside * 0.5f, out part), $"{path}: those of the game's code go over the camera's own: {part}");
        stage.Renderer.PicturePasses.Clear();
        stage.Scene.DebugView = DebugView3D.Unlit;
        var unlit = stage.Draw(2);
        stage.Camera.Remove<PicturePasses3D>();
        check(Pictures.Differing(unlit, stage.Draw(2)) == 0, $"{path}: a debug view has none");
    }

    /// <summary>Over the light, as the world is drawn and once it is gathered: halves of light, not of colours, and what is brighter than one glows.</summary>
    private static void OverLight(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Painted(graphics, files, path);
        foreach (var at in (PassPlace[])[PassPlace.BeforeTone, PassPlace.Light])
        {
            var (darker, halved, bright) = (Pass(stage.Resources, "darker", Darker, at), Pass(stage.Resources, "halved", Halved, at), Pass(stage.Resources, "bright", "fragment {\n    target = vec4(vec3(4.0), 0.5);\n}\n", at));
            foreach (var (name, passes, quad, beside) in ((string, Handle<PicturePass>[], Vector3, Vector3)[])
                     [("one", [darker], Paint * 0.5f, Behind * 0.5f), ("two", [darker, darker], Paint * 0.25f, Behind * 0.25f),
                      // The background comes in after the light: one that reads finds none there, and leaves it to come.
                      ("one that reads the light", [halved], Paint * 0.5f, Behind), ("one before it", [darker, halved], Paint * 0.25f, Behind * 0.5f),
                      ("one after it", [halved, darker], Paint * 0.25f, Behind * 0.5f), ("three that read it", [halved, halved, halved], Paint * 0.125f, Behind),
                      ("a bright one", [bright], Paint * 0.5f + new Vector3(2), Behind * 0.5f + new Vector3(2))])
            {
                Wear(stage, passes);
                var picture = SurfaceShaders.Draw(stage);
                var (onQuad, onNothing) = (SurfaceShaders.Around(stage, picture, OnQuad), SurfaceShaders.Around(stage, picture, Beside));
                check(SurfaceShaders.Close(onQuad, quad) && SurfaceShaders.Close(onNothing, beside),
                      $"{path}: over the light, {at}, {name}: {SurfaceShaders.Said(onQuad)} and {SurfaceShaders.Said(onNothing)}, wanted {SurfaceShaders.Said(quad)} and {SurfaceShaders.Said(beside)}");
            }
        }

        // A spot of light of a pass's own glows as a lamp there would, but over the finished colours it does not.
        const string Spot = "fragment {\n    target = vec4(vec3(200.0), step(length((VIEW_UV - vec2(0.5)) / SCREEN_PIXEL_SIZE), 6.0));\n}\n";
        foreach (var chunk in stage.World.Entities.Query<Environment3D>()) chunk.Column<Environment3D>(0)[0].Glow = true;
        var near = stage.PixelOf(new Vector3(0.4f, 0, 0));
        float Lit(params ReadOnlySpan<Handle<PicturePass>> passes)
        {
            Wear(stage, passes);
            return PictureEffects.Around(SurfaceShaders.Draw(stage), graphics.Width, near.X, near.Y);
        }
        var (none, light, gathered, colours) = (Lit(), Lit(Pass(stage.Resources, "spot", Spot, PassPlace.Light)), Lit(Pass(stage.Resources, "spot", Spot, PassPlace.BeforeTone)), Lit(Pass(stage.Resources, "spot", Spot)));
        check(light > none * 1.2f && gathered > none * 1.2f && MathF.Abs(colours - none) < none * 0.02f, $"{path}: a pass's own light glows round it, and its colours do not: {none} {light} {gathered} {colours}");
    }

    /// <summary>Finished colours as each output keeps them come through the passes as they would without: brighter than white too.</summary>
    private static void UnderEveryOutput(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Painted(graphics, files, path);
        SurfaceShaders.Quad(stage, "bright", stage.Resources.Add("bright", new Material { Name = "bright", Color = new Vector4(0, 0, 0, 1), Specular = 0, Emission = new Vector3(3, 2, 1) }), new Vector3(1.5f, 0, 0));
        var (same, darker) = (Pass(stage.Resources, "same", Same), Pass(stage.Resources, "darker", Darker));
        var device = graphics.Device;
        foreach (var (output, format, apart) in ((Output3D, Format, float)[])
                 [(Output3D.ScRgb, Format.Rgba16Float, 0.01f), (Output3D.Hdr10, Format.Rgb10A2Unorm, 0.004f), (Output3D.Sdr, Format.Rgba8UnormSrgb, 0.016f), (Output3D.Sdr, Format.Rgba16Float, 0.012f)])
        {
            var target = device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = format, Usage = Usage.RenderTarget | Usage.Sampled }, label: "passes under an output");
            try
            {
                stage.Renderer.Output = output;
                Wear(stage);
                var plain = stage.DrawInto(target, 2);
                var most = 0f;
                foreach (var passes in (Handle<PicturePass>[][])[[same], [same, same, same]])
                {
                    Wear(stage, passes);
                    var through = stage.DrawInto(target, 2);
                    for (var pixel = 0; pixel < plain.Length; pixel++) most = MathF.Max(most, MathF.Abs(through[pixel] - plain[pixel]) / MathF.Max(MathF.Abs(plain[pixel]), 1));
                }
                check(Limit.AtMost(most, apart), $"{path}: {output} in {format} is kept through passes that change nothing: {most} apart at most");
                if (output != Output3D.ScRgb) continue;
                Wear(stage, darker);
                var dark = stage.DrawInto(target, 2);
                var (seen, wanted) = (SurfaceShaders.Around(stage, dark, OnQuad), Decoded(Encoded(Paint) * 0.5f));
                check(SurfaceShaders.Close(seen, wanted), $"{path}: and half as bright a colour is the same in {output} as in eight bits: {SurfaceShaders.Said(seen)}, wanted {SurfaceShaders.Said(wanted)}");
            }
            finally
            {
                device.Destroy(target);
            }
        }
    }

    /// <summary>A world with a lamp and its shadows, a toon ball, a hole in a wall, glass, a sky, glow and depth of field, seen through passes that change
    /// nothing at any place: it looks as without them, whatever smooths its edges.</summary>
    private static void LeavingAllAsItIs(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Frames = 12, MostApart = 60;
        foreach (var smoothing in (Antialiasing3D[])[Antialiasing3D.None, Antialiasing3D.Temporal, Antialiasing3D.Smaa])
        {
            byte[] Seen(PassPlace? at)
            {
                using var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: 1 / 60f);
                environment.Get<Environment3D>().Value = new Environment3D { AmbientIntensity = 1, Glow = true };
                stage.World.Spawn(new Sky3D());
                stage.Renderer.Antialiasing = smoothing;
                stage.Camera.Get<Camera3D>().Value.Jitter = smoothing == Antialiasing3D.Temporal;
                stage.Camera.Add(new DepthOfField3D { FocusDistance = 5 });
                stage.World.Spawn(new Transform3D { Rotation = DarkAndBright.Facing(new Vector3(-0.4f, -0.8f, -0.5f)) }, new DirectionalLight3D { Illuminance = 4000 });
                var grey = Lighting.Matte(stage, "grey", new Vector4(0.5f, 0.5f, 0.5f, 1));
                stage.Place(stage.Mesh("floor", Mesh3D.Plane(12, grey)), new Vector3(0, -1, 0));
                var toon = stage.Resources.Add("toon", new Material { Name = "toon", Color = new Vector4(0.9f, 0.4f, 0.2f, 1), Shading = Shading3D.Toon });
                stage.Place(stage.Mesh("toon ball", Mesh3D.Sphere(0.8f, 48, 24, toon)), new Vector3(-1.2f, 0, 0));
                stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.8f, 48, 24, grey)), new Vector3(1.2f, 0, -1));
                var glass = stage.Resources.Add("glass", new Material { Name = "glass", Color = new Vector4(0.2f, 0.5f, 0.9f, 0.4f), AlphaMode = AlphaMode3D.Blend });
                SurfaceShaders.Quad(stage, "glass", glass, new Vector3(0.4f, 0, 1.5f), 0.8f);
                if (at is { } place) Wear(stage, Pass(stage.Resources, "same", Same, place), Pass(stage.Resources, "same", Same, place));
                return stage.Draw(Frames);
            }
            var plain = Seen(null);
            Save(plain, graphics, $"passes none {smoothing}");
            foreach (var place in Places)
            {
                var through = Seen(place);
                Save(through, graphics, $"passes same {place} {smoothing}");
                check(Limit.AtMost(Pictures.Differing(through, plain), MostApart), $"{path}: a whole world with {smoothing} looks the same through passes at {place} that change nothing");
            }
        }
    }

    /// <summary>How far each pixel is, where, which way it faces and how it moved, wherever in the frame a pass is and whatever size the world is drawn at.</summary>
    private static void WhatTheyAreTold(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Away = 5, FarOff = 100_000, HalfAPixel = 0.03f;
        foreach (var scale in (float[])[1, 0.5f])
        {
            using var stage = Painted(graphics, files, path);
            stage.Renderer.RenderScale = scale;
            Vector3 quad = default, beside = default;
            void Read(string value, PassPlace at)
            {
                // Told as light, which the tone does not change here, or as colours, which are encoded.
                var written = at == PassPlace.AfterTone ? $"coded({value})" : value;
                Wear(stage, Pass(stage.Resources, value, Coded + $"fragment {{\n    target = vec4({written}, 1.0);\n}}\n", at));
                var picture = SurfaceShaders.Draw(stage);
                (quad, beside) = (SurfaceShaders.Around(stage, picture, OnQuad), SurfaceShaders.Around(stage, picture, Beside));
            }
            foreach (var at in Places)
            {
                var what = $"{path}: at {at}, drawn at {scale}";
                Read("vec3(DISTANCE / 10.0, distance_at(UV) / 10.0, DEPTH > 0.0 ? 1.0 : 0.0)", at);
                check(Near(quad, new Vector3(Away / 10, Away / 10, 1), 0.02f) && (at == PassPlace.AfterTone || beside.X > FarOff / 10) && beside.Z < 0.01f, $"{what}, how far: {SurfaceShaders.Said(quad)} and {SurfaceShaders.Said(beside)}");
                Read("NORMAL * 0.5 + normal_at(UV) * 0.25 + vec3(0.25)", at);
                check(Near(quad, new Vector3(0.25f, 0.25f, 1), 0.02f) && Near(beside, new Vector3(0.25f), 0.02f), $"{what}, which way: {SurfaceShaders.Said(quad)} and {SurfaceShaders.Said(beside)}");
                Read("abs(WORLD_POSITION - position_at(UV)) + abs(WORLD_POSITION) * 0.5", at);
                check(Near(quad, Vector3.Zero, HalfAPixel), $"{what}, where: {SurfaceShaders.Said(quad)}");
                Read("vec3(abs(MOTION) + abs(motion_at(UV)), 0.0) * 1000.0", at);
                check(Near(quad, Vector3.Zero, 0.01f) && Near(beside, Vector3.Zero, 0.01f), $"{what}, how a still world moves: {SurfaceShaders.Said(quad)} and {SurfaceShaders.Said(beside)}");
            }
        }

        // Moved a tenth of the picture to the left, everything goes as far to the right.
        using var moving = Painted(graphics, files, path);
        Wear(moving, Pass(moving.Resources, "moved", "fragment {\n    target = vec4(MOTION * 5.0, 0.0, 1.0);\n}\n", PassPlace.Light));
        SurfaceShaders.Draw(moving);
        var width = 2 * Away * MathF.Tan(MathF.PI / 6) * graphics.Width / graphics.Height;
        moving.Camera.Get<Transform3D>().Value.Position.X -= width / 10;
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "moved");
        try
        {
            var seen = SurfaceShaders.Around(moving, moving.DrawInto(target), OnQuad);
            check(Near(seen, new Vector3(0.5f, 0, 0), 0.02f), $"{path}: and how one moves over the picture: {SurfaceShaders.Said(seen)}");
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    private static bool Near(Vector3 measured, Vector3 expected, float apart) => Limit.AtMost(Vector3.Abs(measured - expected), new Vector3(apart));

    /// <summary>A shader with a mistake is left out, and those beside it are drawn.</summary>
    private static void BesideOneRefused(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Painted(graphics, files, path);
        foreach (var at in Places)
        {
            Wear(stage, Pass(stage.Resources, "broken", Broken, at), Pass(stage.Resources, "darker", Darker, at));
            var seen = SurfaceShaders.Around(stage, SurfaceShaders.Draw(stage), OnQuad);
            var wanted = at == PassPlace.AfterTone ? Decoded(Encoded(Paint) * 0.5f) : Paint * 0.5f;
            check(SurfaceShaders.Close(seen, wanted), $"{path}: at {at} one that cannot be drawn takes none along: {SurfaceShaders.Said(seen)}, wanted {SurfaceShaders.Said(wanted)}");
        }
    }

    /// <summary>Each eye has the passes over its own picture, and the window that mirrors one shows them.</summary>
    private static void InBothEyes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const uint Side = 128;
        const int Apart = 4;
        using var eyes = new Xr.Eyes(graphics.Device, Side);
        var window = graphics.Device.CreateTexture(new TextureDesc { Width = Side, Height = Side, Format = Format.Rgba8Unorm, Usage = Usage.RenderTarget | Usage.Sampled }, label: "mirroring window");
        try
        {
            using var stage = Painted(graphics, files, path, size: 20);
            stage.Renderer.Output = Output3D.Sdr;
            stage.Renderer.Mirroring = true;
            (int R, int G, int B)[] Middles(params ReadOnlySpan<Handle<PicturePass>> passes)
            {
                Wear(stage, passes);
                var target = new RenderTarget(default, window, Side, Side, Color4.Black);
                for (var frame = 0; frame < 3; frame++)
                {
                    stage.Renderer.Render(graphics, target);
                    stage.Renderer.RenderEyes(graphics, eyes.Left, eyes.Right, out _, out _);
                }
                stage.Renderer.Render(graphics, target);
                var mirrored = new byte[Side * Side * 4];
                graphics.Device.ReadTexture(window, mirrored);
                var middle = ((int)Side / 2, (int)Side / 2);
                return [Pictures.At(eyes.Read(eyes.Left), Side, middle), Pictures.At(eyes.Read(eyes.Right), Side, middle), Pictures.At(mirrored, Side, middle)];
            }
            bool Are((int R, int G, int B)[] seen, Vector3 wanted) =>
                seen.All(one => Math.Abs(one.R - wanted.X * 255) <= Apart && Math.Abs(one.G - wanted.Y * 255) <= Apart && Math.Abs(one.B - wanted.Z * 255) <= Apart);
            var quad = Encoded(Paint);
            var plain = Middles();
            check(Are(plain, quad), $"{path}: both eyes and the window see the quad: {string.Join(" ", plain)}, wanted {quad * 255:0}");
            foreach (var at in Places)
            {
                var wanted = at == PassPlace.AfterTone ? Vector3.One - quad * 0.5f : Encoded(Vector3.One - Paint * 0.5f);
                var seen = Middles(Pass(stage.Resources, "darker", Darker, at), Pass(stage.Resources, "inverted", Inverted, at));
                check(Are(seen, wanted), $"{path}: and the passes at {at} over it: {string.Join(" ", seen)}, wanted {wanted * 255:0}");
            }
            stage.Renderer.ReleaseEyes();
        }
        finally
        {
            graphics.Device.Destroy(window);
        }
    }

    /// <summary>A tool's own camera has the passes of the camera it is to look like, and none otherwise; a picture settles with passes that stand still.</summary>
    private static void InATool(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int MostFrames = 2000;
        using var stage = Painted(graphics, files, path);
        stage.Renderer.Output = Output3D.Sdr;
        var (inverted, blinking) = (Pass(stage.Resources, "inverted", Inverted), Pass(stage.Resources, "blinking", Blinking));
        Wear(stage, inverted);
        var picture = graphics.CreatePicture(graphics.Width, graphics.Height, "a tool's window");
        try
        {
            var view = new ViewCamera3D { Placed = Transform3D.At(0, 0, 5) };
            byte[] Drawn(int frames = 2)
            {
                for (var frame = 0; frame < frames; frame++) stage.Renderer.Render(stage.World, view, new RenderTarget(default, picture, graphics.Width, graphics.Height, Color4.Black));
                var pixels = new byte[graphics.Width * graphics.Height * 4];
                graphics.Device.ReadTexture(picture, pixels);
                return pixels;
            }
            bool Settles()
            {
                for (var frame = 0; frame < MostFrames && !stage.Renderer.Settled; frame++) Drawn(1);
                return stage.Renderer.Settled;
            }
            var middle = ((int)graphics.Width / 2, (int)graphics.Height / 2);
            var (plain, changed) = (Encoded(Paint), Vector3.One - Encoded(Paint));
            bool Is(Vector3 wanted, out (int R, int G, int B) seen)
            {
                seen = Pictures.At(Drawn(), graphics.Width, middle);
                return Math.Abs(seen.R - wanted.X * 255) < 3 && Math.Abs(seen.G - wanted.Y * 255) < 3 && Math.Abs(seen.B - wanted.Z * 255) < 3;
            }
            check(Is(changed, out var seen), $"{path}: a tool's view has the passes of the world's camera: {seen}");
            view.ShowsPasses = false;
            check(Is(plain, out seen), $"{path}: but where it is told to leave them out: {seen}");
            view.ShowsPasses = true;
            view.LooksLike = stage.World.Spawn(Transform3D.At(0, 0, 5), new Camera3D { Current = false }, stage.Camera.Get<Exposure3D>().Value);
            check(Is(plain, out seen), $"{path}: and has none looking like a camera that has none: {seen}");
            view.LooksLike = stage.Camera;
            check(Is(changed, out seen), $"{path}: and those of the one it looks like: {seen}");
            check(Settles(), $"{path}: a picture with a pass that stands still settles");
            stage.Camera.Get<PicturePasses3D>().Value.Passes[0].Strength = 0.5f;
            Drawn(1);
            check(!stage.Renderer.Settled && Settles(), $"{path}: and does again once it is seen less");
            Wear(stage, blinking);
            Drawn(1);
            stage.World.Time.Tick();
            Drawn(1);
            stage.World.Time.Tick();
            Drawn(1);
            check(!stage.Renderer.Settled, $"{path}: but not with one that goes by the clock");
        }
        finally
        {
            graphics.Device.Destroy(picture);
        }
    }

    /// <summary>Frames with passes take no memory of the program's, and a camera without any has none of their work or textures.</summary>
    private static void WhatTheyCost(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Settling = 400, Frames = 200;
        using var stage = Painted(graphics, files, path);
        stage.Renderer.Output = Output3D.Sdr;
        long Taken()
        {
            for (var frame = 0; frame < Settling; frame++) graphics.DrawOnly(stage.Renderer);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var frame = 0; frame < Frames; frame++) graphics.DrawOnly(stage.Renderer);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        var without = Taken();
        check(!stage.Renderer.PassesOn.Any(name => name.StartsWith("passes over", StringComparison.Ordinal)), $"{path}: a camera without passes runs none: {string.Join(", ", stage.Renderer.PassesOn)}");
        Wear(stage, [.. Places.SelectMany(at => new[] { Pass(stage.Resources, "darker", Darker, at), Pass(stage.Resources, "inverted", Inverted, at) })]);
        var with = Taken();
        check(with <= without, $"{path}: frames with passes take no more memory than without: {with} bytes in {Frames} frames, {without} without");
        check(stage.Renderer.PassesOn.Count(name => name.StartsWith("passes over", StringComparison.Ordinal)) == Places.Length, $"{path}: and each place runs one: {string.Join(", ", stage.Renderer.PassesOn)}");
    }

    /// <summary>A pass of a file, with its shader and its picture, over a game that has only the 3D renderer; its scene keeps it.</summary>
    private static void FromFiles(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // An application makes its device itself, and does so once for the path the others are drawn by.
        if (path != GeometryPath3D.Compute) return;
        var folder = Path.Combine(Path.GetTempPath(), $"fluxion-3d-passes-{graphics.Device.Backend}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer3D"]}}""");
        File.WriteAllText(Path.Combine(folder, "tinted.shaderpass"), "uniform Look {\n    float much = 0.5;\n}\ntexture2d pattern;\nfragment {\n    target = vec4(sample(pattern, VIEW_UV).rgb * much, 1.0);\n}\n");
        File.WriteAllBytes(Path.Combine(folder, "pattern.png"), Fluxion.Image.Image.EncodePng([255, 128, 0, 255], 1, 1));
        File.WriteAllText(Path.Combine(folder, "tinted.matpass"), """{ "shader": "res://tinted.shaderpass", "shader_values": { "much": 1, "pattern": "res://pattern.png" } }""");
        try
        {
            using var application = new GameApplication(new GameApplicationOptions
            {
                // Vulkan has no device in software.
                Backend = Fluxion.Platform.Backend.None, GraphicsBackend = graphics.Device.Backend, SoftwareCapture = graphics.Device.Backend != Backend.Vulkan, CapturePath = Path.Combine(folder, "frame.png"),
                Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer3D"], ShowConsole = false,
            });
            var service = application.Plugins.Service<Graphics3D>();
            foreach (var file in (string[])["tinted.matpass", "tinted.shaderpass", "pattern.png"]) application.Files.Assets.EnsureId($"res://{file}");
            var pass = service.LoadPass("res://tinted.matpass");
            application.Resources.FinishAll();
            using var world = new GameWorld(new FrameTime(1f / 60));
            application.Plugins.AddSystemsTo(world);
            world.Spawn(new Background3D { Color = new Vector4(0, 0, 1, 1) });
            var camera = world.Spawn(Transform3D.At(0, 0, 5), Camera3D.Perspective(MathF.PI / 3, 0.1f, 200), PicturePasses3D.Of(pass));
            camera.Name = "camera";
            var saved = Scene.Save(world, new SceneSaveOptions { Resources = application.Resources });
            using var again = new GameWorld(new FrameTime(1f / 60));
            application.Plugins.AddSystemsTo(again);
            Scene.Load(again, saved, new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
            check(again.FindByName("camera").Get<PicturePasses3D>().Value.Passes[0].Pass == pass, $"{path}: a scene keeps a camera's passes: {System.Text.Encoding.UTF8.GetString(saved)}");
            if (application.Graphics is not { } own || service.Renderer is not { } renderer) return;
            var picture = own.CreatePicture(64, 64, "a pass of a file");
            var pixels = new byte[64 * 64 * 4];
            for (var frame = 0; frame < 3; frame++) renderer.Render(again, new ViewCamera3D { Placed = Transform3D.At(0, 0, 5), LooksLike = again.FindByName("camera") }, new RenderTarget(default, picture, 64, 64, Color4.Black));
            own.Device.ReadTexture(picture, pixels);
            own.Device.Destroy(picture);
            var seen = Pictures.At(pixels, 64, (32, 32));
            check(Math.Abs(seen.R - 255) < 3 && Math.Abs(seen.G - 128) < 3 && seen.B < 3, $"{path}: and draws it with its values and its picture, in a game with no 2D renderer: {seen}");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Keeps a picture to be looked at, in the folder FLUXION_TEST_PICTURES names.</summary>
    private static void Save(byte[] pixels, GraphicsDevice graphics, string name)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_PICTURES") is { Length: > 0 } folder)
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), Fluxion.Image.Image.EncodePng(pixels, (int)graphics.Width, (int)graphics.Height));
    }
}
