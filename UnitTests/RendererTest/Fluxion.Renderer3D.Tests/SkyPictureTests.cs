// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>A picture as the sky: read from a <c>.hdr</c> as light, seen the right way round, lighting what stands under it as the integral of the
/// picture says, its sun left to a light of its own.</summary>
static class SkyPictureTests
{
    private const int Width = 256, Height = 128, Channels = 4;
    private const float Dark = 0.1f, Side = 0.5f, SunLight = 40_000;
    /// <summary>The sides of the test's picture: what is ahead, to the right, behind and to the left of its middle, and overhead.</summary>
    private static readonly Vector3 Ahead = new(Side, Dark, Dark), Right = new(Dark, Side, Dark), Behind = new(Dark, Dark, Side), Left = new(Side, Side, Dark);
    private static readonly Vector3 Overhead = new(2, 2, 2);
    private const float Luminance = 1000;
    /// <summary>Where the sun is in the picture: so many radians round to the right, and up.</summary>
    private const float SunRound = 0.6f, SunUp = 0.9f;

    public static void Run(GraphicsDevice graphics, GeometryPath3D path, string folder, Action<bool, string> check)
    {
        var what = $"{path} on {graphics.Device.Backend}";
        Directory.CreateDirectory(Path.Combine(folder, "sky"));
        var project = Directory.CreateTempSubdirectory("fluxion-sky-picture-");
        var target = graphics.Device.CreateTexture(new TextureDesc { Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled }, label: "sky picture test");
        try
        {
            File.WriteAllBytes(Path.Combine(project.FullName, "sides.hdr"), Radiance(Sides));
            File.WriteAllBytes(Path.Combine(project.FullName, "sunny.hdr"), Radiance(Sunny));
            File.WriteAllBytes(Path.Combine(project.FullName, "lamp.hdr"), Radiance(Lamp));
            File.WriteAllBytes(Path.Combine(project.FullName, "even.hdr"), Radiance((_, _) => Vector3.One));
            var files = new GameFiles(project.FullName, project.FullName);
            Reading(files, what, check);
            Shipped(files, what, check);
            Seen(graphics, files, path, target, folder, what, check);
            Lighting(graphics, files, path, target, what, check);
            Changes(graphics, files, path, target, what, check);
        }
        finally
        {
            graphics.Device.Destroy(target);
            project.Delete(recursive: true);
        }
    }

    /// <summary>What the test's picture shows so far round (from its middle, to the right) and so far up, in radians.</summary>
    private static Vector3 Sides(float round, float up)
    {
        if (up > MathF.PI / 4) return Overhead;
        if (up < -MathF.PI / 4) return new Vector3(Dark);
        return MathF.Abs(round) < MathF.PI / 4 ? Ahead : MathF.Abs(round) > MathF.PI * 3 / 4 ? Behind : round > 0 ? Right : Left;
    }

    /// <summary>An even sky with a sun of two texels a side.</summary>
    private static Vector3 Sunny(float round, float up)
    {
        const float Texel = 2 * MathF.PI / Width;
        return MathF.Abs(round - SunRound) < Texel && MathF.Abs(up - SunUp) < Texel ? new Vector3(SunLight, SunLight, SunLight / 2) : Vector3.One;
    }

    /// <summary>An even sky with a wide lamp overhead, no brighter than what lights a world can hold.</summary>
    private static Vector3 Lamp(float round, float up) => MathF.PI / 2 - up < 0.09f ? new Vector3(50) : Vector3.One;

    /// <summary>A Radiance file of what <paramref name="light"/> says of each way.</summary>
    private static byte[] Radiance(Func<float, float, Vector3> light)
    {
        const int MantissaBits = 8, ExponentBias = 128;
        var file = new List<byte>(System.Text.Encoding.ASCII.GetBytes($"#?RADIANCE\nFORMAT=32-bit_rle_rgbe\n\n-Y {Height} +X {Width}\n"));
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var texel = light(2 * MathF.PI * ((x + 0.5f) / Width - 0.5f), MathF.PI * (0.5f - (y + 0.5f) / Height));
                var exponent = MathF.ILogB(MathF.Max(texel.X, MathF.Max(texel.Y, texel.Z))) + 1;
                var scaled = texel * MathF.ScaleB(1, MantissaBits - exponent);
                file.AddRange([(byte)scaled.X, (byte)scaled.Y, (byte)scaled.Z, (byte)(exponent + ExponentBias)]);
            }
        return [.. file];
    }

    private static void Reading(GameFiles files, string what, Action<bool, string> check)
    {
        var picture = new PictureFiles(files).Read("res://sides.hdr", PictureUse.Colour);
        check(picture is { Width: Width, Height: Height, Format: Format.Bc6hRgbUfloat } && picture.Levels.Length == 9, $"{what}: a .hdr is kept as light, compressed, with its levels ({picture.Format}, {picture.Levels.Length})");
        var texels = new float[Width * Height * Channels];
        ImportedModel.Decompress<float>(TextureFormat.Bc6h, picture.Levels[0], Width, Height, texels);
        var most = 0f;
        for (var y = 0; y < Height; y++)
            for (var x = 0; x < Width; x++)
            {
                var asked = Sides(2 * MathF.PI * ((x + 0.5f) / Width - 0.5f), MathF.PI * (0.5f - (y + 0.5f) / Height));
                var at = (y * Width + x) * Channels;
                most = MathF.Max(most, Vector3.Distance(new Vector3(texels[at], texels[at + 1], texels[at + 2]), asked));
            }
        check(Limit.Below(most, 0.03f), $"{what}: its light is the file's, past white too (off by {most:0.###} at most)");
        var plain = new PictureFiles(files, new PictureLimits(MaxSize: 64, Uncompressed: true)).Read("res://sides.hdr", PictureUse.Colour);
        check(plain is { Width: 64, Height: 32, Format: Format.Rgba16Float }, $"{what}: as the project says, smaller and not compressed ({plain.Width}, {plain.Format})");
        var numbers = new PictureFiles(files).Read("res://sides.hdr", PictureUse.Data);
        check(numbers.Format == Format.Bc7RgbaUnorm, $"{what}: read as numbers it ends at one, as every picture of them ({numbers.Format})");

        var sunny = new PictureFiles(files).Read("res://sunny.hdr", PictureUse.Colour);
        var sky = new SkyPicture3D { Luminance = Luminance, Turn = 0.5f };
        var sun = SkyPictures.SunOf(sunny, sky);
        check(sun is not null, $"{what}: the picture's sun is found");
        var toward = -Vector3.Transform(-Vector3.UnitZ, sun!.Value.Rotation);
        var asked2 = SunWay(sky.Turn);
        var solid = MathF.Pow(2 * 2 * MathF.PI / Width, 2) * MathF.Cos(SunUp);
        var lux = SunLight * solid * Luminance;
        check(Limit.Above(Vector3.Dot(toward, asked2), 0.999f), $"{what}: it shines from where it is in the turned picture ({toward} for {asked2})");
        check(MathF.Abs(sun.Value.Light.Illuminance / lux - 1) < 0.05f, $"{what}: as brightly as the picture says ({sun.Value.Light.Illuminance:0} lux for {lux:0})");
        var colour = sun.Value.Light.Color.LinearRgb;
        check(MathF.Abs(colour.X - 1) < 0.03f && MathF.Abs(colour.Z - 0.5f) < 0.05f, $"{what}: in its colour ({colour})");
        check(SkyPictures.SunOf(picture, sky) is null, $"{what}: a picture without one has none");
        var even = SkyPictures.IlluminanceOf(sunny, sky);
        check(MathF.Abs(even / (MathF.PI * Luminance) - 1) < 0.02f, $"{what}: what falls on a thing from all sides is told, without the sun ({even:0} lux)");
    }

    /// <summary>The skies that come with the engine are read whole, and light a world as a day outside does.</summary>
    private static void Shipped(GameFiles files, string what, Action<bool, string> check)
    {
        var skies = Directory.GetFiles(Path.Combine(EngineFolder(), "Data", "Base", "Skies"), "*.hdr");
        check(skies.Length > 0, $"{what}: the engine brings skies");
        foreach (var path in skies)
        {
            var (name, sky) = (Path.GetFileName(path), new SkyPicture3D());
            var picture = new PictureFiles(files).Read(path, PictureUse.Colour);
            check(picture is { Format: Format.Bc6hRgbUfloat } && picture.Width == 2 * picture.Height, $"{what}: {name} is light from all round ({picture.Width} x {picture.Height}, {picture.Format})");
            var (around, sun) = (SkyPictures.IlluminanceOf(picture, sky), SkyPictures.SunOf(picture, sky));
            check(around is > 2_000 and < 40_000, $"{what}: {name} gives the light of a day's sky ({around:0} lux)");
            check(sun is { Light.Illuminance: > 20_000 and < 200_000 }, $"{what}: {name} has a sun ({sun?.Light.Illuminance:0} lux)");
            check(sun is { } found && Vector3.Transform(-Vector3.UnitZ, found.Rotation).Y < -0.2f, $"{what}: {name} has it well above the ground");
        }
    }

    private static string EngineFolder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(here, "../../../.."));

    private static Vector3 SunWay(float turn) =>
        Vector3.Transform(new Vector3(MathF.Cos(SunUp) * MathF.Sin(SunRound), MathF.Sin(SunUp), -MathF.Cos(SunUp) * MathF.Cos(SunRound)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));

    /// <summary>A stage under the picture at <paramref name="name"/>, whose light is read as it is: an exposure of one for the picture's one.</summary>
    private static Stage Under(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string name, SkyPicture3D? sky = null)
    {
        var stage = new Stage(graphics, files, path);
        stage.Scene.DebugView = DebugView3D.None;
        stage.Resources.AddLoader(new PictureLoader(new PictureFiles(files)));
        stage.World.Spawn((sky ?? new SkyPicture3D { Luminance = Luminance }) with { Picture = stage.Resources.Load<Picture>(name) });
        // What an EV of nought exposes to one is 1.2 nits.
        stage.Camera.Add(Exposure3D.At(MathF.Log2(Luminance / 1.2f)));
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0);
        stage.Camera.Get<Camera3D>().Value.Jitter = false;
        stage.Renderer.Output = Output3D.ScRgb;
        return stage;
    }

    private static Vector3 Middle(Stage stage, Texture target, float[] picture)
    {
        var info = stage.Graphics.Device.InfoOf(target);
        var at = (int)((info.Height / 2 * info.Width + info.Width / 2) * Channels);
        return new Vector3(picture[at], picture[at + 1], picture[at + 2]);
    }

    private static void Look(Stage stage, Vector3 forward) =>
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 2, 0) with { Rotation = Facing(forward) };

    private static Quaternion Facing(Vector3 forward) =>
        Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, Vector3.Normalize(forward), MathF.Abs(forward.Y) > 0.99f ? Vector3.UnitZ : Vector3.UnitY));

    /// <summary>The picture's ones per one of the target, whatever white the output has.</summary>
    private static float _scale = 1;

    private static void Seen(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Texture target, string folder, string what, Action<bool, string> check)
    {
        using (var even = Under(graphics, files, path, "res://even.hdr")) _scale = Middle(even, target, even.DrawInto(target, 4, 1)).Y;
        check(_scale > 0, $"{what}: an even picture is seen ({_scale})");
        using var stage = Under(graphics, files, path, "res://sides.hdr");
        foreach (var (name, forward, asked) in (ReadOnlySpan<(string, Vector3, Vector3)>)[("ahead", -Vector3.UnitZ, Ahead), ("right", Vector3.UnitX, Right), ("behind", Vector3.UnitZ, Behind),
                     ("left", -Vector3.UnitX, Left), ("overhead", Vector3.UnitY, Overhead), ("below", -Vector3.UnitY, new Vector3(Dark))])
        {
            Look(stage, forward);
            var picture = stage.DrawInto(target, 3, 1);
            var seen = Middle(stage, target, picture) / _scale;
            SkyCycles.Save(picture, graphics.Width, graphics.Height, 0.3f, Path.Combine(folder, "sky", $"{graphics.Device.Backend}-{path}-picture-{name}.png"));
            // Its ways apart, however the tone curve bends each of them.
            check(Order(seen) == Order(asked), $"{what}: what is {name} in the picture is seen there ({seen} for {asked})");
        }
        foreach (var chunk in stage.World.Entities.Query<SkyPicture3D>()) chunk.Column<SkyPicture3D>(0)[0].Turn = MathF.PI / 2;
        Look(stage, -Vector3.UnitZ);
        var turned = Middle(stage, target, stage.DrawInto(target, 3, 1)) / _scale;
        check(Order(turned) == Order(Right), $"{what}: turned to the left by a quarter, what was to the right is ahead ({turned})");
    }

    /// <summary>Which of a colour's parts are the strong ones.</summary>
    private static (bool, bool, bool) Order(Vector3 colour)
    {
        var most = MathF.Max(colour.X, MathF.Max(colour.Y, colour.Z)) * 0.7f;
        return (colour.X > most, colour.Y > most, colour.Z > most);
    }

    private static void Lighting(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Texture target, string what, Action<bool, string> check)
    {
        // How bright a white floor of so much albedo is, seen from above it, as a share of an even sky's one.
        const float Albedo = 0.5f;
        float Floor(string name, SkyPicture3D? sky = null, bool hasProbe = false, bool hasSun = false)
        {
            using var stage = Under(graphics, files, path, name, sky);
            stage.Place(stage.Mesh("floor", Mesh3D.Plane(40, stage.Resources.Add("floor", new Material { Color = new Vector4(Albedo, Albedo, Albedo, 1), Roughness = 1, Specular = 0 }))), Vector3.Zero);
            if (hasProbe) stage.World.Spawn(Transform3D.At(0, 2, 0), new ReflectionProbe3D { Extents = new Vector3(30, 10, 30), BoxProjection = false });
            if (hasSun)
            {
                var worn = (sky ?? new SkyPicture3D { Luminance = Luminance });
                var (rotation, light) = SkyPictures.SunOf(new PictureFiles(files).Read(name, PictureUse.Colour), worn)!.Value;
                stage.World.Spawn(new Transform3D { Rotation = rotation }, light);
            }
            Look(stage, -Vector3.UnitY);
            return Middle(stage, target, stage.DrawInto(target, 24, 1)).Y;
        }

        var even = Floor("res://even.hdr");
        var half = Floor("res://even.hdr", new SkyPicture3D { Luminance = Luminance / 2 });
        check(Limit.Above(even, 0.01f) && Limit.Below(half, even * 0.8f), $"{what}: a floor is lit by the picture, and by half as bright a one less ({even:0.###}, {half:0.###})");
        var sunny = Floor("res://sunny.hdr");
        check(MathF.Abs(sunny / even - 1) < 0.06f, $"{what}: the sun in a picture is left out of what it lights with ({sunny:0.###} for {even:0.###})");
        var probed = Floor("res://sunny.hdr", hasProbe: true);
        check(MathF.Abs(probed / sunny - 1) < 0.06f, $"{what}: and out of what a probe takes of it ({probed:0.###} for {sunny:0.###})");
        var (held, whole) = (Floor("res://lamp.hdr"), Floor("res://lamp.hdr", new SkyPicture3D { Luminance = Luminance, BrightestLight = 0 }));
        var lit = Floor("res://lamp.hdr", hasSun: true);
        check(Limit.Above(whole, held * 1.05f), $"{what}: held to nothing, all of a lamp in it lights ({whole:0.###} for {held:0.###})");
        check(MathF.Abs(lit / whole - 1) < 0.04f, $"{what}: as much as with the light that stands for the rest of it ({lit:0.###} for {whole:0.###})");
    }

    private static void Changes(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Texture target, string what, Action<bool, string> check)
    {
        using var stage = Under(graphics, files, path, "res://sides.hdr");
        var air = stage.World.Spawn(Sky3D.Clear);
        SkyTests.Body(stage, CelestialBody3D.Sun, SkyTests.SunLux, 50, 0.00935f);
        var both = Middle(stage, target, stage.DrawInto(target, 3, 1));
        check(Order(both) == Order(Ahead), $"{what}: where a world has a picture and the air, the picture is its sky ({both})");
        Entity pictured = default;
        foreach (var chunk in stage.World.Entities.Query<SkyPicture3D>()) pictured = stage.World.EntityOf(chunk.Entities[0]);
        pictured.Get<SkyPicture3D>().Value.Picture = default;
        var bare = Middle(stage, target, stage.DrawInto(target, 3, 1));
        check(Order(bare) != Order(Ahead), $"{what}: with no picture named the air is ({bare})");
        air.Despawn();
        pictured.Get<SkyPicture3D>().Value.Picture = stage.Resources.Load<Picture>("res://sides.hdr");
        var again = Middle(stage, target, stage.DrawInto(target, 3, 1));
        check(Order(again) == Order(Ahead), $"{what}: and named again it is back ({again})");
    }
}
