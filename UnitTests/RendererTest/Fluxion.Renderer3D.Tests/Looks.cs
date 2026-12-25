// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>What a game sets of the sky, the lens, decals, a sun's shadow and the meter: each is seen where it is set, and nothing changes
/// where it is not. The pictures are kept in the tests' folder under looks.</summary>
static class Looks
{
    private const float SunLux = 100_000;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        folder = Path.Combine(folder, "looks");
        Directory.CreateDirectory(folder);
        var looks = new Shown(graphics, files, path, folder, check);
        looks.Skies();
        looks.Moon();
        looks.Lenses();
        looks.OnABarrel();
        looks.Metered();
        looks.Cascades();
        looks.Steps();
        looks.LampShadows();
        looks.Room("room");
    }

    private sealed class Shown(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        private static Lens3D Usual => new() { Vignette = 0.6f, Flare = 1 };
        private static Decal3D Red => new() { Tint = new Color(1, 0, 0), Size = new Vector3(1.4f, 1.4f, 1.6f) };
        /// <summary>Paint without edges of its own, shone on the barrel from the right.</summary>
        private static Decal3D Paint => new() { Size = new Vector3(1.8f, 1.8f, 2.4f) };
        private int Width => (int)graphics.Width;
        private int Height => (int)graphics.Height;

        /// <summary>The mean of each colour over a part of the picture, its corners shares of its width and height.</summary>
        private Vector3 Mean(byte[] picture, float left, float top, float right, float bottom)
        {
            var (sum, count) = (Vector3.Zero, 0);
            for (var y = (int)(top * Height); y < (int)(bottom * Height); y++)
                for (var x = (int)(left * Width); x < (int)(right * Width); x++, count++)
                    sum += new Vector3(picture[(y * Width + x) * 4], picture[(y * Width + x) * 4 + 1], picture[(y * Width + x) * 4 + 2]);
            return sum / count;
        }

        private static int Count(byte[] picture, Func<int, int, int, bool> which)
        {
            var count = 0;
            for (var at = 0; at < picture.Length; at += 4) count += which(picture[at], picture[at + 1], picture[at + 2]) ? 1 : 0;
            return count;
        }

        /// <summary>How many of the picture's values are clearly others.</summary>
        private static int Changed(byte[] first, byte[] second)
        {
            const int Clearly = 10;
            var count = 0;
            for (var at = 0; at < first.Length; at++) count += Math.Abs(first[at] - second[at]) > Clearly ? 1 : 0;
            return count;
        }

        /// <summary>Whether two pictures are the same but for a last step's rounding.</summary>
        private static bool Same(byte[] first, byte[] second)
        {
            for (var at = 0; at < first.Length; at++)
                if (Math.Abs(first[at] - second[at]) > 1) return false;
            return true;
        }

        private static string Said(Vector3 colour) => $"({colour.X:0}, {colour.Y:0}, {colour.Z:0})";

        public void Skies()
        {
            var day = Day("day");
            // Another planet's: little air of its own and much red dust, under brown clouds.
            var dusty = Day("day-dusty", new Sky3D { AirColor = new Color(1, 0.6f, 0.3f), HazeColor = new Color(1, 0.55f, 0.3f), HazeDensity = 6, CloudColor = new Color(1, 0.5f, 0.3f) });
            var (blue, red) = (Mean(day, 0, 0, 1, 0.4f), Mean(dusty, 0, 0, 1, 0.4f));
            check(blue.Z > blue.X && red.X > red.Z * 1.3f, $"{path}: a sky of red dust is red where the Earth's is blue ({Said(red)} against {Said(blue)})");
            var fine = Day("day-clouds-custom", new Sky3D { CloudQuality = CloudQuality3D.Custom });
            check(Same(fine, day), $"{path}: clouds told the middle quality's numbers are the middle quality's");
            Day("day-clouds-fine", new Sky3D { CloudQuality = CloudQuality3D.Custom, CloudResolution = 1, CloudSteps = 96, CloudLightSteps = 8 });

            const int Dim = 90;
            static bool IsStar(int r, int g, int b) => g > Dim + 40;
            var none = Sky3D.Clear with { MilkyWay = 0 };
            var night = Night("night");
            check(Same(Night("night-turned-whole", Sky3D.Clear with { StarTurn = 0, StarAxis = new Vector3(1, 2, 3) }), night), $"{path}: stars not turned are where they were");
            var stars = Night("night-stars", none, moonLux: 0);
            var few = Count(stars, IsStar);
            var many = Count(Night("night-stars-many", none with { StarAmount = 6 }, moonLux: 0), IsStar);
            var no = Count(Night("night-stars-none", none with { StarAmount = 0 }, moonLux: 0), IsStar);
            check(few > no && many > few * 3, $"{path}: six times the stars are more stars, and nought none ({many}, {few} and {no})");
            var seeded = Night("night-stars-seed", none with { StarSeed = 7 }, moonLux: 0);
            var turned = Night("night-stars-turned", none with { StarTurn = 0.6f }, moonLux: 0);
            check(Changed(seeded, stars) > 100 && Changed(turned, stars) > 100, $"{path}: another seed is another sky of stars, and so is one turned");
            var galaxy = Sky3D.Clear with { StarBrightness = 0, MilkyWay = 8, StarAxis = Vector3.UnitX, StarTurn = 1.2f };
            var white = Mean(Night("night-galaxy", galaxy, moonLux: 0), 0, 0, 1, 0.8f);
            var tinted = Mean(Night("night-galaxy-violet", galaxy with { MilkyWayColor = new Color(0.6f, 0.2f, 1), AirglowColor = new Color(0.5f, 0.5f, 1) }, moonLux: 0), 0, 0, 1, 0.8f);
            check(tinted.Z / tinted.Y > white.Z / white.Y * 1.2f, $"{path}: a violet Milky Way is violet ({Said(tinted)} against {Said(white)})");
        }

        /// <summary>A moon whose picture is red at its top, green at its left and blue at its right.</summary>
        public void Moon()
        {
            const int Side = 64;
            var picture = Night("night-moon-picture", new Sky3D { CloudCoverage = 0, MoonPhaseFromSun = false }, stage =>
            {
                var texels = new byte[Side * Side * 4];
                for (var at = 0; at < Side * Side; at++)
                {
                    var (x, y) = (at % Side, at / Side);
                    var channel = y < Side / 3 ? 0 : x < Side / 2 ? 1 : 2;
                    texels[at * 4 + channel] = 255;
                    texels[at * 4 + 3] = 255;
                }
                return stage.Resources.Add("moon", Fluxion.Renderer3D.Picture.FromRgba(Side, Side, texels));
            }, moonLux: 0.0004f);
            // The moon stands before the camera, a little higher than it looks.
            var (top, left, right) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
            for (var y = 0; y < Height; y++)
                for (var x = 0; x < Width; x++)
                {
                    var texel = Pictures.At(picture, graphics.Width, (x, y));
                    var place = new Vector3(x, y, 1);
                    if (texel.R > texel.G * 2 && texel.R > texel.B * 2) top += place;
                    if (texel.G > texel.R * 2 && texel.G > texel.B * 2) left += place;
                    if (texel.B > texel.R * 2 && texel.B > texel.G * 2) right += place;
                }
            check(top.Z > 20 && left.Z > 20 && right.Z > 20, $"{path}: the moon shows its picture ({top.Z}, {left.Z} and {right.Z} pixels of its colours)");
            check(top.Y / top.Z < left.Y / left.Z && left.X / left.Z < right.X / right.Z, $"{path}: with its top up and its left to the left");
        }

        public void Lenses()
        {
            var usual = Day("lens-usual");
            var red = Day("lens-red-corners", lens: Usual with { VignetteColor = new Color(0.8f, 0, 0) });
            var (black, reddened) = (Mean(usual, 0, 0.9f, 0.1f, 1), Mean(red, 0, 0.9f, 0.1f, 1));
            check(Limit.Above(reddened.X, black.X + 40) && MathF.Abs(reddened.Z - black.Z) < 4, $"{path}: a vignette's corners turn to its colour ({Said(reddened)} against {Said(black)})");
            var noReach = Day("lens-no-reach", lens: Usual with { VignetteReach = 0 });
            check(Same(noReach, Day("lens-no-vignette", lens: Usual with { Vignette = 0 })), $"{path}: one that reaches nowhere is none");
            var plain = Day("lens-no-flare", lens: Usual with { Flare = 0 });
            var streaked = Day("lens-streak", lens: Usual with { Flare = 3, FlareGhosts = 0, FlareHalo = 0, FlareRing = 0, FlareStreak = 2, FlareStreakLength = 8, FlareStreakColor = new Color(0.2f, 0.4f, 1) });
            var added = Mean(streaked, 0, 0, 0.2f, 0.1f) - Mean(plain, 0, 0, 0.2f, 0.1f);
            var below = Mean(streaked, 0, 0.5f, 1, 1) - Mean(plain, 0, 0.5f, 1, 1);
            check(Limit.Above(added.Z, 2) && added.Z > added.X && below.Length() < 0.5f, $"{path}: a flare may be one long blue streak alone ({Said(added * 10)} tenths at the picture's edge, {Said(below * 10)} below)");
            var nothing = Day("lens-no-parts", lens: Usual with { FlareGhosts = 0, FlareHalo = 0, FlareRing = 0, FlareStreak = 0 });
            check(Pictures.Differing(nothing, plain) == 0, $"{path}: and with no part of it there is none");
        }

        /// <summary>Paint round a barrel, which a decal's fades would leave off its sides.</summary>
        public void OnABarrel()
        {
            static bool IsRed(int r, int g, int b) => r > 60 && r > g * 5;
            var usual = Count(Day("decal", decal: Paint), IsRed);
            var round = Count(Day("decal-round", decal: Paint with { AngleFade = 0 }), IsRed);
            var shorter = Paint with { AngleFade = 0, Size = new Vector3(1.8f, 1.8f, 1.6f) };
            var (faded, deep) = (Count(Day("decal-short", decal: shorter), IsRed), Count(Day("decal-deep", decal: shorter with { DepthFade = 0 }), IsRed));
            check(Limit.Above(round, usual * 1.1f), $"{path}: without its fade by angle a decal goes round a barrel ({round} red pixels against {usual})");
            check(Limit.Above(deep, faded * 1.05f), $"{path}: and without that by depth to the end of its box ({deep} against {faded})");
        }

        public void Metered()
        {
            static float Light(Vector3 colour) => colour.X + colour.Y + colour.Z;
            var usual = Light(Mean(Day("metered"), 0, 0.6f, 1, 1));
            var said = Day("metered-as-usual", exposure: new Exposure3D { DarkestIgnored = 0.1f, BrightestIgnored = 0.1f });
            check(MathF.Abs(Light(Mean(said, 0, 0.6f, 1, 1)) - usual) < 0.01f, $"{path}: the meter leaves out a tenth at each end where nothing is said");
            var forTheDark = Light(Mean(Day("metered-dark", exposure: new Exposure3D { DarkestIgnored = 0, BrightestIgnored = 0.6f }), 0, 0.6f, 1, 1));
            check(Limit.Above(forTheDark, usual * 1.05f), $"{path}: and without the brightest of the picture the ground is brighter ({forTheDark:0} against {usual:0})");
        }

        public void Cascades()
        {
            var usual = Day("cascades");
            check(Same(Day("cascades-said", shadow: new Shadow3D { CascadeSplit = 0.75f }), usual), $"{path}: a sun's shadow is split as it was where nothing is said");
            var even = Day("cascades-even", shadow: new Shadow3D { CascadeSplit = 0 });
            var differing = 0;
            for (var at = 0; at < even.Length; at++) differing += even[at] != usual[at] ? 1 : 0;
            check(differing > 0 && Pictures.Differing(even, usual) < Width * Height / 50, $"{path}: and evenly where it is asked to, the shadows where they were ({differing} values another)");
        }

        /// <summary>What a preset has fewer or more steps of, against what it was with those said.</summary>
        public void Steps()
        {
            byte[] With(string name, Func<QualityPreset3D, QualityPreset3D> change)
            {
                _preset = change;
                var picture = Day(name, shadow: new Shadow3D { ContactLength = 0.5f, Blur = 12 });
                _preset = null;
                return picture;
            }
            var usual = With("steps", preset => preset);
            var said = With("steps-said", preset => preset with { ContactShadowSteps = 8, SoftShadowSamples = 64, SkySteps = 30 });
            check(Same(said, usual), $"{path}: a preset that says the usual numbers of steps draws as one that says none");
            check(Changed(With("steps-contact", preset => preset with { ContactShadowSteps = 2 }), usual) > 10, $"{path}: fewer steps of a contact shadow show");
            check(Changed(With("steps-soft", preset => preset with { SoftShadowSamples = 8 }), usual) > 10, $"{path}: and fewer readings of a soft one");
            check(!Same(With("steps-sky", preset => preset with { SkySteps = 5 }), usual), $"{path}: and fewer steps through the air");
        }
        private Func<QualityPreset3D, QualityPreset3D>? _preset;

        /// <summary>A lamp with no share of the shadows' texture beside the suns' keeps its smallest tile.</summary>
        public void LampShadows()
        {
            int SideWith(float share)
            {
                using var stage = new Stage(graphics, files, path);
                stage.Scene.DebugView = DebugView3D.None;
                stage.Renderer.LampShadowShare = share;
                stage.Place(stage.Mesh("wall", Mesh3D.Box(new Vector3(4, 4, 0.1f), stage.Colour("white", Vector4.One))), Vector3.Zero);
                stage.World.Spawn(Transform3D.At(0, 0, 3), new SpotLight3D(), new Shadow3D());
                stage.Draw(2);
                return stage.Renderer.ShadowViewSide(0);
            }
            var (none, usual) = (SideWith(0), SideWith(0.5f));
            check(Limit.Above(usual, none * 2), $"{path}: a lamp's shadow is finer the more of the texture lamps may have ({usual} texels across against {none})");
        }

        private byte[] Drawn(Stage stage, string name, int frames = 8)
        {
            var picture = stage.Draw(frames);
            check(picture.Length > 0, $"{path}: {name} is drawn");
            File.WriteAllBytes(Path.Combine(folder, $"{graphics.Device.Backend}-{path}-{name}.png"), Fluxion.Image.Image.EncodePng(picture, (int)graphics.Width, (int)graphics.Height));
            return picture;
        }

        private static Handle<Material> Surface(Stage stage, string name, Vector3 colour, float roughness, float metallic = 0) =>
            stage.Resources.Add(name, new Material { Name = name, Color = new Vector4(colour, 1), Roughness = roughness, Metallic = metallic });

        /// <summary>A sun, clouds, a row of posts and their shadows, decals, a lens with its vignette and flare, glow and grading, metered.</summary>
        public byte[] Day(string name, Sky3D? sky = null, Lens3D? lens = null, Decal3D? decal = null, Shadow3D? shadow = null, Exposure3D? exposure = null)
        {
            using var stage = new Stage(graphics, files, path);
            if (_preset is { } change) stage.Renderer.Use(change(stage.Renderer.Preset));
            stage.Scene.DebugView = DebugView3D.None;
            stage.World.Spawn(sky ?? new Sky3D());
            SkyTests.Body(stage, CelestialBody3D.Sun, SunLux, 28, 0.00935f).Add(shadow ?? new Shadow3D());
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 2);
            stage.Camera.Add(lens ?? Usual);
            if (exposure is { } metered) stage.Camera.Add(metered);
            stage.World.Spawn(new Environment3D { Glow = true, Contrast = 1.1f, Saturation = 1.2f });
            stage.Place(stage.Mesh("ground", Mesh3D.Plane(200, Surface(stage, "ground", new Vector3(0.3f, 0.28f, 0.25f), 0.85f))), Vector3.Zero);
            var post = stage.Mesh("post", Mesh3D.Box(new Vector3(0.6f, 3, 0.6f), Surface(stage, "post", new Vector3(0.7f), 0.6f)));
            for (var at = 0; at < 8; at++) stage.Place(post, new Vector3(at % 2 == 0 ? -2 : 2, 1.5f, -3 - at * 5));
            var barrel = stage.Mesh("barrel", Mesh3D.Sphere(0.8f, 32, 16, Surface(stage, "barrel", new Vector3(0.8f), 0.4f)));
            stage.Place(barrel, new Vector3(0, 0.8f, -3));
            if (decal is { } laid) stage.World.Spawn(Transform3D.At(0.8f, 0.8f, -3) with { Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2) }, laid with { Texture = stage.Resources.Add("paint", Fluxion.Renderer3D.Picture.Solid(255, 0, 0)) });
            else stage.World.Spawn(Transform3D.At(0, 0.9f, -2.2f), Red);
            return Drawn(stage, name);
        }

        /// <summary>The stars, the Milky Way and a moon in its phase.</summary>
        public byte[] Night(string name, Sky3D? sky = null, Func<Stage, Handle<Picture>>? moon = null, float moonLux = 0.27f)
        {
            using var stage = new Stage(graphics, files, path);
            stage.Scene.DebugView = DebugView3D.None;
            stage.World.Spawn((sky ?? Sky3D.Clear) with { MoonPicture = moon is null ? default : moon(stage) });
            SkyTests.Body(stage, CelestialBody3D.Sun, SunLux, -30, 0.00935f, azimuth: 100);
            SkyTests.Body(stage, CelestialBody3D.Moon, moonLux, 25, 0.2f);
            stage.Camera.Add(Exposure3D.At(-4));
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = Quaternion.CreateFromYawPitchRoll(0, 0.4f, 0) };
            return Drawn(stage, name);
        }

        /// <summary>A lit corner with a polished floor: light and reflections from the screen, contact shadows and a reflection probe.</summary>
        public byte[] Room(string name)
        {
            using var stage = new Stage(graphics, files, path);
            stage.Scene.DebugView = DebugView3D.None;
            stage.World.Spawn(new GlobalIllumination3D());
            stage.World.Spawn(new Environment3D { AmbientIntensity = 50 });
            var white = Surface(stage, "white", new Vector3(0.75f), 0.8f);
            stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(8, 0.2f, 8), Surface(stage, "floor", new Vector3(0.5f), 0.12f, 0.6f))), new Vector3(0, -0.1f, 0));
            stage.Place(stage.Mesh("back", Mesh3D.Box(new Vector3(8, 4, 0.2f), Surface(stage, "back", new Vector3(0.8f, 0.2f, 0.1f), 0.8f))), new Vector3(0, 2, -4));
            stage.Place(stage.Mesh("side", Mesh3D.Box(new Vector3(0.2f, 4, 8), white)), new Vector3(-4, 2, 0));
            for (var at = 0; at < 3; at++) stage.Place(stage.Mesh($"box {at}", Mesh3D.Box(new Vector3(0.8f, 0.8f + at * 0.6f, 0.8f), white)), new Vector3(at * 1.6f - 1.6f, 0.4f + at * 0.3f, -1.5f));
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(0.6f, 48, 24, Surface(stage, "ball", new Vector3(0.95f), 0.02f, 1))), new Vector3(2.4f, 0.6f, 0.4f));
            stage.World.Spawn(Transform3D.At(1, 3, 1), new PointLight3D { Intensity = 8000 }, new Shadow3D());
            stage.World.Spawn(Transform3D.At(0, 2, 0), new ReflectionProbe3D { Extents = new Vector3(4, 2, 4) });
            stage.Camera.Add(Exposure3D.At(7));
            stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 1.8f, 5.5f) with { Rotation = Quaternion.CreateFromYawPitchRoll(0, -0.15f, 0) };
            return Drawn(stage, name, 40);
        }
    }
}
