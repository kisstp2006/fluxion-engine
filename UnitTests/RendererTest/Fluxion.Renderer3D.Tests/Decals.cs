// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;
using ImportedModel = Fluxion.Import.ImportedModel;

/// <summary>Box decals on a grey Lambert wall a sun of pi lux lights face on, so that the light read is the albedo: the
/// colour laid on by its alpha and its picture's shape, the emission added, the occlusion taken from the light from
/// everywhere, a smooth metal's highlight, a normal map tilting the wall from the sun, nothing on a surface facing away,
/// overlapping decals laid in their sort order and then in the order they were first drawn, a decal fading over its
/// last second and despawned when its time is up, and thousands at once, each where it was put. Then mesh decals:
/// their material's colour by its alpha where their triangles lie on the wall, nothing where they are behind it, in
/// their sort order under the box decals, and a smooth metal's highlight. Then decals for characters, on a card hung from
/// a bone in front of the wall: stamped once and carried by the bone, faded and gone with their decal, while box decals
/// leave the card as it is; and on the avatar FLUXION_TEST_VRM names, kept on its chest as it runs.</summary>
static class Decals
{
    private const float Share = 0.05f, Least = 0.01f;
    private const int Block = 2;
    private const float WallGrey = 0.5f;
    private static readonly Quaternion FacingCamera = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
    private static readonly Vector3 Grey = new(WallGrey), Red = new(1, 0, 0), Blue = new(0, 0, 1);
    /// <summary>How far in front of the wall the hung card is, and how far its bone moves it.</summary>
    private const float CardZ = 0.5f, Moved = 1.5f;
    /// <summary>How far in front of the avatar's chest bone its decal's box is, and how far the camera looks from.</summary>
    private const float ChestToSkin = 0.12f, CameraAway = 1.2f;
    /// <summary>A run's strides, as a run clip leans the spine forward and swings the upper legs (radians): the chest
    /// bent away from the hips, the legs one way and the other.</summary>
    private static readonly (float Lean, float Swing)[] Strides = [(0.17f, 0.35f), (0.35f, -0.35f), (0.17f, 0.6f)];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts = [Colour, Shape, Emission, Occlusion, Metal, Normal, Facing, Order, Lifetime, Many,
            MeshColour, MeshBehind, MeshOrder, MeshMetal, Stamped, StampFaded, NotOnBent, OnAvatar];
        foreach (var part in parts)
        {
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>A grey wall facing the camera, lit face on by a sun of pi lux: a Lambert surface then sends its albedo
    /// in nits, read as it is (exposed at one, no curve, scRGB at 80 nits). Without the wall, the same light and
    /// exposure.</summary>
    private static Stage WallStage(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, float sun = MathF.PI, float ambient = 0,
                                   bool wall = true)
    {
        var stage = Lighting.Lit(graphics, files, path, out var environment, frameSeconds: 0.25f);
        environment.Get<Environment3D>().Value.AmbientIntensity = ambient;
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        stage.Renderer.Output = Output3D.ScRgb;
        stage.Renderer.PaperWhite = 80;
        stage.Renderer.Peak = 1_000_000;
        // No temporal gathering: each picture is the frame's own.
        stage.Renderer.TemporalAntialiasing = false;
        var grey = Lighting.Matte(stage, "grey", new Vector4(WallGrey, WallGrey, WallGrey, 1));
        if (wall) stage.Place(stage.Mesh("wall", Mesh3D.Plane(20, grey)), Vector3.Zero, FacingCamera);
        if (sun > 0) stage.World.Spawn(Transform3D.At(0, 0, 3), new DirectionalLight3D { Illuminance = sun });
        return stage;
    }

    /// <summary>A decal of <paramref name="decal"/> whose box's middle is on the wall at x, y, shone onto it.</summary>
    private static Entity Lay(Stage stage, Decal3D decal, float x = 0, float y = 0) => stage.World.Spawn(Transform3D.At(x, y, 0.05f), decal);

    /// <summary>A square mesh decal of <paramref name="material"/>, <paramref name="side"/> across, on the wall at x, y
    /// (or <paramref name="z"/> in front of it).</summary>
    private static Entity LayMesh(Stage stage, Handle<Material> material, float x = 0, float y = 0, float z = 0, float side = 1, int sortOrder = 0,
                                  float colorBlend = 1)
    {
        var mesh = stage.Mesh($"decal square {x} {y} {z} {sortOrder}", Mesh3D.Plane(side, material));
        return stage.World.Spawn(new Transform3D { Position = new Vector3(x, y, z), Rotation = FacingCamera, Scale = Vector3.One },
            new MeshDecal3D { Mesh = mesh, SortOrder = sortOrder, ColorBlend = colorBlend });
    }

    private static float[] Draw(Stage stage, int frames = 2)
    {
        var graphics = stage.Graphics;
        var target = graphics.Device.CreateTexture(new TextureDesc
        {
            Width = graphics.Width, Height = graphics.Height, Format = Format.Rgba16Float, Usage = Usage.RenderTarget | Usage.Sampled,
        }, label: "decal test");
        try
        {
            return stage.DrawInto(target, frames);
        }
        finally
        {
            graphics.Device.Destroy(target);
        }
    }

    private static Vector3 Around(Stage stage, float[] picture, Vector3 place, int half = Block)
    {
        var at = stage.PixelOf(place);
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

    private static Color Opaque(Vector3 colour, float alpha = 1) => new(colour.X, colour.Y, colour.Z, alpha);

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

    /// <summary>A red decal with no picture, a soft round dot: red at its middle, the wall past its box; at half its
    /// alpha, half way between.</summary>
    private static void Colour(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var decal = Lay(stage, new Decal3D { Tint = Opaque(Red) });
        var picture = Draw(stage);
        var middle = Around(stage, picture, Vector3.Zero);
        check(Close(middle, Red), $"{path}: a red decal makes the wall red under its middle ({Said(middle)})");
        var past = Around(stage, picture, new Vector3(1.5f, 0, 0));
        check(Close(past, Grey), $"{path}: and leaves the wall grey past its box ({Said(past)})");
        decal.Get<Decal3D>().Value.Tint = Opaque(Red, 0.5f);
        middle = Around(stage, Draw(stage), Vector3.Zero);
        var half = Vector3.Lerp(Grey, Red, 0.5f);
        check(Close(middle, half), $"{path}: at half its alpha, half way to red: {Said(half)} ({Said(middle)})");
    }

    /// <summary>A picture whose left half is blue and opaque and whose right half is see-through: blue on the left of
    /// the decal, the wall on its right.</summary>
    private static void Shape(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var halves = Picture(stage, "halves", 16, (x, _) => x < 8 ? ((byte)0, (byte)0, (byte)255, (byte)255) : ((byte)0, (byte)0, (byte)255, (byte)0));
        Lay(stage, new Decal3D { Texture = halves, Size = new Vector3(2, 2, 0.5f) });
        var picture = Draw(stage);
        var left = Around(stage, picture, new Vector3(-0.5f, 0, 0));
        var right = Around(stage, picture, new Vector3(0.5f, 0, 0));
        check(Close(left, Blue), $"{path}: a picture's opaque half lays its colour ({Said(left)})");
        check(Close(right, Grey), $"{path}: and its see-through half none ({Said(right)})");
    }

    /// <summary>A decal giving off two nits of white light where the wall gives none: two nits more.</summary>
    private static void Emission(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        Lay(stage, new Decal3D { Tint = Opaque(Red, 0), EmissionColor = Color.White, EmissionIntensity = 2, EmissionBlend = 1 });
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        var expected = Grey + new Vector3(2);
        check(Close(middle, expected), $"{path}: an emitting decal adds its light to the wall's: {Said(expected)} ({Said(middle)})");
    }

    /// <summary>The wall lit by light from everywhere alone, a decal's surface picture saying a quarter of it reaches:
    /// a quarter of the wall's light under it.</summary>
    private static void Occlusion(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path, sun: 0, ambient: 1);
        var quarter = Picture(stage, "quarter", 4, (_, _) => ((byte)64, (byte)255, (byte)255, (byte)255), linear: true);
        Lay(stage, new Decal3D { Tint = Opaque(Red, 0), SurfaceTexture = quarter, OcclusionBlend = 1 });
        var picture = Draw(stage);
        var wall = Around(stage, picture, new Vector3(1.5f, 0, 0));
        var middle = Around(stage, picture, Vector3.Zero);
        var expected = wall * (64 / 255f);
        check(Limit.Above(wall.Y, 0.05f) && Close(middle, expected, 0.1f), $"{path}: a decal's occlusion keeps out light from everywhere: {Said(expected)} ({Said(middle)})");
    }

    /// <summary>The sun behind the camera mirrored straight back into it: a decal of smooth metal shines far brighter than
    /// the matte wall, and one of rough metal, which scatters nothing, is darker than it.</summary>
    private static void Metal(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var decal = Lay(stage, new Decal3D { Tint = Opaque(Red, 0), Metallic = 1, MetallicBlend = 1, Roughness = 0.2f, RoughnessBlend = 1 });
        var smooth = Around(stage, Draw(stage), Vector3.Zero);
        check(Limit.Above(smooth.Y, WallGrey * 4), $"{path}: a smooth metal decal mirrors the sun ({Said(smooth)})");
        decal.Get<Decal3D>().Value.RoughnessBlend = 0;
        var rough = Around(stage, Draw(stage), Vector3.Zero);
        check(Limit.Below(rough.Y, WallGrey * 0.9f), $"{path}: a metal decal on a rough wall loses its diffuse light ({Said(rough)})");
    }

    /// <summary>A normal map tilting the wall sixty degrees from the sun: half the light under the decal.</summary>
    private static void Normal(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var across = (byte)MathF.Round((MathF.Sin(MathF.PI / 3) * 0.5f + 0.5f) * 255);
        var tilted = Picture(stage, "tilted", 4, (_, _) => (across, (byte)128, (byte)255, (byte)255), linear: true);
        Lay(stage, new Decal3D { Tint = Opaque(Red, 0), NormalTexture = tilted, NormalBlend = 1 });
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        var expected = Grey * 0.5f;
        check(Close(middle, expected, 0.08f), $"{path}: a decal's normal map tilts the wall from the sun: {Said(expected)} ({Said(middle)})");
    }

    /// <summary>A decal turned round, shone away from the wall: nothing laid on it.</summary>
    private static void Facing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        stage.World.Spawn(new Transform3D { Position = new Vector3(0, 0, 0.05f), Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI) },
            new Decal3D { Tint = Opaque(Red) });
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Grey), $"{path}: a decal facing away from a surface lays nothing on it ({Said(middle)})");
    }

    /// <summary>Red and blue decals over each other: the one of the higher sort order on top, whichever came first; of
    /// one order, the one drawn later.</summary>
    private static void Order(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var red = Lay(stage, new Decal3D { Tint = Opaque(Red), SortOrder = 1 });
        var blue = Lay(stage, new Decal3D { Tint = Opaque(Blue) });
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Red), $"{path}: the decal of the higher sort order is laid on top, though drawn first ({Said(middle)})");
        blue.Get<Decal3D>().Value.SortOrder = 2;
        middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Blue), $"{path}: and when the other's order is raised past it, the other is ({Said(middle)})");
        red.Get<Decal3D>().Value.SortOrder = 2;
        middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Blue), $"{path}: of one order, the one drawn later is on top ({Said(middle)})");
    }

    /// <summary>A decal of two seconds' life fading over its last: half faded half a second from its end, then despawned
    /// by AgeDecals once its time is up, the wall grey again.</summary>
    private static void Lifetime(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        stage.World.AddSystem<AgeDecals>();
        var decal = Lay(stage, new Decal3D { Tint = Opaque(Red), Lifetime = 2, Fade = 1, Age = 1.5f });
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        var half = Vector3.Lerp(Grey, Red, 0.5f);
        check(Close(middle, half), $"{path}: half a second from its end, a decal is half faded: {Said(half)} ({Said(middle)})");
        stage.World.Paused = true;
        for (var step = 0; step < 4; step++) stage.World.Step();
        check(decal.IsAlive && decal.Get<Decal3D>().Value.Age == 1.5f, $"{path}: a decal grows no older in a paused world");
        stage.World.Paused = false;
        // A step of a quarter second, twice: its time is up.
        stage.World.Step();
        stage.World.Step();
        check(!decal.IsAlive, $"{path}: AgeDecals despawns a decal whose time is up");
        middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Grey), $"{path}: and the wall is grey again ({Said(middle)})");
    }

    /// <summary>Two thousand small decals in a grid over the wall, red and blue in a checkerboard: each square the colour
    /// laid there.</summary>
    private static void Many(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Across = 64, Down = 32;
        const float Step = 0.09f;
        using var stage = WallStage(graphics, files, path);
        for (var row = 0; row < Down; row++)
            for (var column = 0; column < Across; column++)
                Lay(stage, new Decal3D { Tint = Opaque((row + column) % 2 == 0 ? Red : Blue), Size = new Vector3(Step, Step, 0.5f) * 1.6f },
                    (column - Across / 2 + 0.5f) * Step, (row - Down / 2 + 0.5f) * Step);
        var picture = Draw(stage);
        var (right, wrong) = (0, "");
        for (var row = 4; row < Down - 4; row += 5)
            for (var column = 10; column < Across - 10; column += 7)
            {
                var place = new Vector3((column - Across / 2 + 0.5f) * Step, (row - Down / 2 + 0.5f) * Step, 0);
                var measured = Around(stage, picture, place, 0);
                var expected = (row + column) % 2 == 0 ? Red : Blue;
                if (Limit.NotChecked(Close(measured, expected, 0.1f))) right++;
                else if (wrong.Length == 0) wrong = $" (row {row}, column {column}: {Said(measured)})";
            }
        var tested = ((Down - 8 + 4) / 5) * ((Across - 20 + 6) / 7);
        check(right == tested, $"{path}: {Across * Down} decals at once, each square its own colour: {right} of {tested}{wrong}");
    }

    /// <summary>A red square mesh decal on the wall and a half see-through one beside it: red under the first, half way
    /// to red under the second, the wall between them.</summary>
    private static void MeshColour(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        LayMesh(stage, Lighting.Matte(stage, "red", new Vector4(Red, 1)), x: -1.5f);
        LayMesh(stage, Lighting.Matte(stage, "half red", new Vector4(Red, 0.5f)), x: 1.5f);
        var picture = Draw(stage);
        var full = Around(stage, picture, new Vector3(-1.5f, 0, 0));
        check(Close(full, Red), $"{path}: a red mesh decal makes the wall red where it lies ({Said(full)})");
        var half = Around(stage, picture, new Vector3(1.5f, 0, 0));
        var between = Vector3.Lerp(Grey, Red, 0.5f);
        check(Close(half, between), $"{path}: one of half alpha half way to red: {Said(between)} ({Said(half)})");
        var wall = Around(stage, picture, Vector3.Zero);
        check(Close(wall, Grey), $"{path}: and the wall between them is grey ({Said(wall)})");
    }

    /// <summary>A mesh decal behind the wall: nothing laid on it.</summary>
    private static void MeshBehind(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        LayMesh(stage, Lighting.Matte(stage, "red", new Vector4(Red, 1)), z: -0.3f);
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Grey), $"{path}: a mesh decal behind a surface lays nothing on it ({Said(middle)})");
    }

    /// <summary>Red and blue mesh decals over each other, the red of the higher sort order: red; a blue box decal over
    /// them: blue.</summary>
    private static void MeshOrder(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        LayMesh(stage, Lighting.Matte(stage, "red", new Vector4(Red, 1)), sortOrder: 1);
        LayMesh(stage, Lighting.Matte(stage, "blue", new Vector4(Blue, 1)), side: 2);
        var picture = Draw(stage);
        var middle = Around(stage, picture, Vector3.Zero);
        check(Close(middle, Red), $"{path}: the mesh decal of the higher sort order is laid on top ({Said(middle)})");
        var edge = Around(stage, picture, new Vector3(0.8f, 0, 0));
        check(Close(edge, Blue), $"{path}: the other shows past it ({Said(edge)})");
        Lay(stage, new Decal3D { Tint = Opaque(Blue) });
        middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Close(middle, Blue), $"{path}: box decals are laid over the mesh decals ({Said(middle)})");
    }

    /// <summary>A mesh decal of smooth metal laying only its surface: it mirrors the sun, the wall's colour kept.</summary>
    private static void MeshMetal(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var metal = stage.Resources.Add("smooth metal", new Material { Name = "smooth metal", Color = new Vector4(Red, 1), Metallic = 1, Roughness = 0.2f });
        LayMesh(stage, metal, colorBlend: 0);
        var middle = Around(stage, Draw(stage), Vector3.Zero);
        check(Limit.Above(middle.Y, WallGrey * 4) && Limit.Below(MathF.Abs(middle.X - middle.Y), middle.Y * 0.05f),
            $"{path}: a smooth metal mesh decal mirrors the sun in the wall's grey ({Said(middle)})");
    }

    /// <summary>The rooms bench's decals: up to 48 as soft red dots a metre and a half across, three abreast along
    /// the walk; more, a grid on each floor of the walk's row of rooms, each laying its colour, its roughness and a
    /// normal map through one shared picture.</summary>
    public static void LayForBench(Stage stage, int count, int rooms, float room)
    {
        const int MostDots = 48, Abreast = 3, PictureSide = 64;
        const float DotSide = 1.5f, Apart = 1.5f, Depth = 0.5f, Covered = 0.8f;
        var down = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2);
        var row = MathF.Floor(rooms / 2f) * room + room / 2;
        var span = rooms * room;
        if (count <= MostDots)
        {
            var red = new Color(0xC0 / 255f, 0x30 / 255f, 0x20 / 255f);
            var places = (count + Abreast - 1) / Abreast;
            for (var at = 0; at < count; at++)
            {
                var along = (at / Abreast + 0.5f) / places * (span - 2) + 1;
                stage.World.Spawn(new Transform3D { Position = new Vector3(along, 0, row + (at % Abreast - 1) * Apart), Rotation = down, Scale = Vector3.One },
                    new Decal3D { Tint = red, Size = new Vector3(DotSide, DotSide, Depth) });
            }
            return;
        }
        var dot = Picture(stage, "bench decal", PictureSide, (x, y) =>
        {
            var (across, up) = ((x + 0.5f) / PictureSide * 2 - 1, (y + 0.5f) / PictureSide * 2 - 1);
            var alpha = Math.Clamp(1.5f - 1.5f * MathF.Sqrt(across * across + up * up), 0, 1);
            return ((byte)255, (byte)255, (byte)255, (byte)(alpha * 255));
        });
        var bumps = Picture(stage, "bench decal normal", PictureSide, (x, y) =>
        {
            var (across, up) = ((x + 0.5f) / PictureSide * 2 - 1, (y + 0.5f) / PictureSide * 2 - 1);
            return ((byte)((across * 0.4f + 1) * 127.5f), (byte)((up * 0.4f + 1) * 127.5f), (byte)255, (byte)255);
        }, linear: true);
        Color[] colours = [new(0.75f, 0.19f, 0.13f), new(0.2f, 0.35f, 0.7f), new(0.85f, 0.75f, 0.3f)];
        var perRoom = (count + rooms - 1) / rooms;
        var across = (int)MathF.Ceiling(MathF.Sqrt(perRoom));
        var step = room / across;
        var laid = 0;
        for (var roomX = 0; roomX < rooms && laid < count; roomX++)
            for (var at = 0; at < perRoom && laid < count; at++, laid++)
            {
                var place = new Vector3(roomX * room + (at % across + 0.5f) * step, 0, row - room / 2 + (at / across + 0.5f) * step);
                stage.World.Spawn(new Transform3D { Position = place, Rotation = down, Scale = Vector3.One },
                    new Decal3D
                    {
                        Texture = dot, Tint = colours[laid % colours.Length], Size = new Vector3(step * Covered, step * Covered, Depth),
                        NormalTexture = bumps, Roughness = 0.3f, RoughnessBlend = 1,
                    });
            }
    }

    /// <summary>A grey card a little in front of the wall, every vertex hung from its one bone, at rest.</summary>
    private static Entity Hung(Stage stage)
    {
        var grey = Lighting.Matte(stage, "card grey", new Vector4(WallGrey, WallGrey, WallGrey, 1));
        var plane = Mesh3D.Plane(2, grey);
        var weights = new Vector4[plane.VertexCount];
        Array.Fill(weights, Vector4.UnitX);
        var hung = new Mesh3D(plane.Positions, plane.Normals, plane.Uvs, plane.Indices, plane.Surfaces)
        {
            Joints = new ushort[plane.VertexCount * 4], Weights = weights,
        };
        var card = stage.Place(stage.Mesh("hung card", hung), new Vector3(0, 0, CardZ), FacingCamera);
        stage.Deformations.Bones(card.Id, 1)[0] = Matrix4x4.Identity;
        return card;
    }

    /// <summary>A red decal for characters on the hung card: red under its middle, carried with the card when its bone
    /// moves it, the wall it left grey, and the card grey again once the decal is despawned.</summary>
    private static void Stamped(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        var card = Hung(stage);
        var decal = stage.World.Spawn(Transform3D.At(0, 0, CardZ + 0.05f), new Decal3D { Tint = Opaque(Red), Targets = DecalTargets3D.Characters });
        var middle = Around(stage, Draw(stage), new Vector3(0, 0, CardZ));
        check(Close(middle, Red), $"{path}: a decal for characters is stamped red on a bent card ({Said(middle)})");
        stage.Deformations.Bones(card.Id, 1)[0] = Matrix4x4.CreateTranslation(Moved, 0, 0);
        var picture = Draw(stage);
        var carried = Around(stage, picture, new Vector3(Moved, 0, CardZ));
        var left = Around(stage, picture, Vector3.Zero);
        check(Close(carried, Red), $"{path}: the card carries it as its bone moves it ({Said(carried)})");
        check(Close(left, Grey), $"{path}: and the wall where the card was is grey ({Said(left)})");
        stage.World.Tree.Destroy(decal.Id);
        var gone = Around(stage, Draw(stage), new Vector3(Moved, 0, CardZ));
        check(Close(gone, Grey), $"{path}: the stamp goes with its decal ({Said(gone)})");
    }

    /// <summary>A decal for characters half a second from the end of its life is stamped half faded, and gone once
    /// AgeDecals despawns it.</summary>
    private static void StampFaded(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        stage.World.AddSystem<AgeDecals>();
        Hung(stage);
        var decal = stage.World.Spawn(Transform3D.At(0, 0, CardZ + 0.05f),
            new Decal3D { Tint = Opaque(Red), Targets = DecalTargets3D.Characters, Lifetime = 2, Fade = 1, Age = 1.5f });
        var middle = Around(stage, Draw(stage), new Vector3(0, 0, CardZ));
        var half = Vector3.Lerp(Grey, Red, 0.5f);
        check(Close(middle, half), $"{path}: a stamp fades as its decal does: {Said(half)} ({Said(middle)})");
        stage.World.Step();
        stage.World.Step();
        middle = Around(stage, Draw(stage), new Vector3(0, 0, CardZ));
        check(!decal.IsAlive && Close(middle, Grey), $"{path}: and is gone once its time is up ({Said(middle)})");
    }

    /// <summary>A box decal over the hung card and the wall: the bent card is left as it is, the wall beside it red.</summary>
    private static void NotOnBent(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = WallStage(graphics, files, path);
        Hung(stage);
        Lay(stage, new Decal3D { Tint = Opaque(Red), Size = new Vector3(12, 12, 2) });
        var picture = Draw(stage);
        var card = Around(stage, picture, new Vector3(0, 0, CardZ));
        var wall = Around(stage, picture, new Vector3(Moved, 0, 0));
        check(Close(card, Grey), $"{path}: a box decal leaves a bent card as it is ({Said(card)})");
        check(Close(wall, Red), $"{path}: and lays on the wall beside it ({Said(wall)})");
    }

    /// <summary>The avatar FLUXION_TEST_VRM names, its materials lit, a red decal for characters on its chest: red
    /// there, lit from in front and from behind, and red where the chest is bent to at each stride of a run, the spine
    /// leaning it away from the hips.</summary>
    private static void OnAvatar(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        if (Environment.GetEnvironmentVariable("FLUXION_TEST_VRM") is not { Length: > 0 } file || !File.Exists(file)) return;
        using var model = ImportedModel.Read(File.ReadAllBytes(file));
        if (model.Avatar is not { } avatar) return;
        var (chestBone, spine, leftLeg, rightLeg) = (ImportedModel.None, ImportedModel.None, ImportedModel.None, ImportedModel.None);
        for (var bone = 0; bone < ImportedModel.HumanBoneCount; bone++)
        {
            var node = avatar.HumanBones[bone];
            if (node == ImportedModel.None) continue;
            switch (ImportedModel.HumanBoneName(bone))
            {
                case "chest" or "upperChest": chestBone = node; break;
                case "spine": spine = node; break;
                case "leftUpperLeg": leftLeg = node; break;
                case "rightUpperLeg": rightLeg = node; break;
            }
        }
        check(chestBone != ImportedModel.None && spine != ImportedModel.None, $"{path}: the avatar has a chest and a spine");
        if (chestBone == ImportedModel.None || spine == ImportedModel.None) return;
        using var stage = WallStage(graphics, files, path, sun: 0, wall: false);
        var spawned = new Models.Spawned();
        Models.Spawn(stage, model, "avatar", spawned);
        foreach (var handle in spawned.Meshes)
            foreach (var surface in stage.Resources.Get(handle)!.Surfaces)
                if (stage.Resources.Get(surface.Material) is { Unlit: true } material)
                {
                    material.Unlit = false;
                    material.Changed();
                }
        foreach (var (entity, rest) in spawned.Skinned) rest.CopyTo(stage.Deformations.Bones(entity.Id, rest.Length));
        foreach (var (entity, count) in spawned.Morphed) stage.Deformations.MorphWeights(entity.Id, count).Clear();
        var front = Vector3.Normalize(avatar.Front);
        var chest = Models.Global(model, chestBone).Translation + front * ChestToSkin;
        var eye = chest + front * CameraAway;
        var looking = DarkAndBright.Facing(chest - eye);
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = looking };
        var sun = stage.World.Spawn(Transform3D.At(eye) with { Rotation = looking }, new DirectionalLight3D { Illuminance = MathF.PI });
        var plain = Around(stage, Draw(stage, 3), chest);
        var facing = Quaternion.CreateFromRotationMatrix(Matrix4x4.CreateWorld(Vector3.Zero, -front, Vector3.UnitY));
        stage.World.Spawn(new Transform3D { Position = chest, Rotation = facing, Scale = Vector3.One },
            new Decal3D { Tint = Opaque(Red), Size = new Vector3(0.12f, 0.12f, 0.3f), Targets = DecalTargets3D.Characters });
        var stamped = Around(stage, Draw(stage), chest);
        check(Limit.Above(stamped.X, stamped.Y * 2) && Limit.Above(stamped.X, stamped.Z * 2) && Limit.Above(Vector3.Distance(stamped, plain), 0.05f),
            $"{path}: a decal for characters is stamped red on the avatar's chest ({Said(plain)} to {Said(stamped)})");
        // Lit from behind, the chest takes a toon material's shade colour: the stamp is laid on that too.
        sun.Get<Transform3D>().Value.Rotation = DarkAndBright.Facing(front);
        var shaded = Around(stage, Draw(stage, 3), chest);
        sun.Get<Transform3D>().Value.Rotation = looking;
        check(Limit.Above(shaded.X, shaded.Y * 2) && Limit.Above(shaded.X, shaded.Z * 2),
            $"{path}: and stays red where the avatar is lit from behind, in its shade ({Said(shaded)})");
        // Each stride bends the joints under the spine about it, and those under each upper leg about that: the stamp
        // is where the chest is bent to.
        var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, front));
        var skins = SkinJoints(stage, model, spawned);
        foreach (var (lean, swing) in Strides)
        {
            var bend = About(model, spine, side, lean);
            var (left, right) = (About(model, leftLeg, side, -swing), About(model, rightLeg, side, swing));
            for (var at = 0; at < spawned.Skinned.Count; at++)
            {
                var (entity, rest) = spawned.Skinned[at];
                var bones = stage.Deformations.Bones(entity.Id, rest.Length);
                for (var joint = 0; joint < rest.Length; joint++)
                {
                    var node = skins[at][joint];
                    bones[joint] = rest[joint] * (Under(model, node, spine) ? bend : Under(model, node, leftLeg) ? left : Under(model, node, rightLeg) ? right : Matrix4x4.Identity);
                }
            }
            var bent = Vector3.Transform(chest, bend);
            var carried = Around(stage, Draw(stage), bent);
            check(Limit.Above(carried.X, carried.Y * 2) && Limit.Above(carried.X, carried.Z * 2),
                $"{path}: and stays on the chest as it runs, leaning {lean:0.00} rad ({Said(carried)})");
        }
    }

    /// <summary>The joints of each skinned instance <see cref="Models.Spawn"/> made, in the order it made them.</summary>
    private static List<uint[]> SkinJoints(Stage stage, ImportedModel model, Models.Spawned spawned)
    {
        var joints = new List<uint[]>();
        for (var node = 0; node < model.Nodes.Count; node++)
        {
            var part = model.Nodes[node];
            if (part.Mesh >= 0 && part.Skin >= 0 && stage.Resources.Get(spawned.Meshes[part.Mesh])!.Skinned) joints.Add(model.Skins[part.Skin].Joints.ToArray());
        }
        return joints;
    }

    /// <summary>A turn of <paramref name="angle"/> about <paramref name="axis"/> through where <paramref name="node"/>
    /// stands in the model; none where there is no such node.</summary>
    private static Matrix4x4 About(ImportedModel model, int node, Vector3 axis, float angle)
    {
        if (node == ImportedModel.None) return Matrix4x4.Identity;
        var pivot = Models.Global(model, node).Translation;
        return Matrix4x4.CreateTranslation(-pivot) * Matrix4x4.CreateFromAxisAngle(axis, angle) * Matrix4x4.CreateTranslation(pivot);
    }

    /// <summary>Whether <paramref name="node"/> is <paramref name="above"/> or hangs below it.</summary>
    private static bool Under(ImportedModel model, uint node, int above)
    {
        if (above == ImportedModel.None) return false;
        for (var at = (int)node; at >= 0; at = model.Nodes[at].Parent)
            if (at == above) return true;
        return false;
    }
}
