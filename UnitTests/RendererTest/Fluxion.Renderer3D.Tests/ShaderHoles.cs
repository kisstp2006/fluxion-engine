// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Alpha-tested surfaces whose holes are where the ALPHA of their custom surface shader says: what is behind is seen through them in every way a
/// surface is drawn, light falls through them, an outline and a character's own shadow have them too; they move with the clock and the values; and a shader
/// that cannot be compiled takes no other's holes along.</summary>
static class ShaderHoles
{
    private const float Lux = 1000;
    private static readonly Vector3 Behind = new(0, 0, 0.5f), Front = new(0.5f, 0, 0);
    /// <summary>The middles of the halves of a quad at the origin, and how far behind it another stands.</summary>
    private static readonly Vector3 Left = new(-0.4f, 0, 0), Right = new(0.4f, 0, 0);
    private const float Size = 1.6f, Back = -0.5f;

    /// <summary>Its left half is a hole.</summary>
    private const string Half = """
        uniform Cut {
            float at = 0.5;
        }

        fragment {
            ALPHA = UV.x < at ? 0.0 : 1.0;
        }
        """;
    /// <summary>A hole to the left of the world's middle.</summary>
    private const string ByPlace = """
        fragment {
            ALPHA = WORLD_POSITION.x < 0.0 ? 0.0 : 1.0;
        }
        """;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        InEveryWay(graphics, files, path, check);
        ByEveryWord(graphics, files, path, check);
        ByTheCutoff(graphics, files, path, check);
        LightThroughThem(graphics, files, path, check);
        InMovingShadows(graphics, files, path, check);
        InToon(graphics, files, path, check);
        BesideOneRefused(graphics, files, path, check);
        WhileCompiling(graphics, files, path, check);
    }

    private static Material Cut(Stage stage, string name, string text) => new()
    {
        Name = name, Unlit = true, Color = new Vector4(Front, 1), AlphaMode = AlphaMode3D.Mask, Surface = stage.Resources.Add(name, SurfaceShader3D.Read(name, text)),
    };

    private static Handle<Material> Added(Stage stage, Material material) => stage.Resources.Add(material.Name, material);

    /// <summary>A quad of one light a little behind the others.</summary>
    private static void Backdrop(Stage stage) =>
        SurfaceShaders.Quad(stage, "behind", stage.Resources.Add("behind", new Material { Name = "behind", Unlit = true, Color = new Vector4(Behind, 1) }), new Vector3(0, 0, Back), 8);

    private static Vector3 Seen(Stage stage, float[] picture, Vector3 place) => SurfaceShaders.Around(stage, picture, place);

    /// <summary>One quad for each way an alpha-tested surface is drawn: its left half is a hole, and its right half gives off what it should.</summary>
    private static void InEveryWay(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        (string Name, string Text, Action<Material> Change)[] ways =
        [
            ("unlit", Half, _ => { }),
            ("lit", Half, material => material.Shading = Shading3D.Standard),
            ("OpenPBR", Half, material => material.Shading = Shading3D.Openpbr),
            ("toon", Half, material => material.Shading = Shading3D.Toon),
            ("two-sided", Half, material => material.DoubleSided = true),
            ("moved", Half.Replace("fragment", "[[reach(1)]] vertex {\n    VERTEX.y += 0.001;\n}\n\nfragment", StringComparison.Ordinal), _ => { }),
            ("coloured", Half.Replace("ALPHA =", "ALBEDO = ALBEDO;\n    ALPHA =", StringComparison.Ordinal), _ => { }),
        ];
        foreach (var (name, text, change) in ways)
        {
            using var stage = SurfaceShaders.Dark(graphics, files, path);
            var material = Cut(stage, name, text);
            change(material);
            if (!material.Unlit) (material.Color, material.Emission) = (new Vector4(0, 0, 0, 1), Front);
            Backdrop(stage);
            SurfaceShaders.Quad(stage, name, Added(stage, material), Vector3.Zero, Size);
            var picture = SurfaceShaders.Draw(stage);
            var (hole, rest) = (Seen(stage, picture, Left), Seen(stage, picture, Right));
            // A toon surface is shown through a curve of its own, which takes a little off.
            const float LeastSeen = 0.4f;
            check(SurfaceShaders.Close(hole, Behind) && rest.X > LeastSeen && rest.Z < 0.01f,
                $"{path}: through the hole of a {name} surface what is behind it is seen, and beside it the surface ({SurfaceShaders.Said(hole)}, {SurfaceShaders.Said(rest)})");
        }
    }

    /// <summary>Holes said by a picture of the shader's own, by the place, by the material's own alpha and against it.</summary>
    private static void ByEveryWord(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string ByPicture = """
            [[numbers, white]] texture2d holes;

            fragment {
                ALPHA = sample(holes, UV).r;
            }
            """;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Backdrop(stage);
        var pictured = Cut(stage, "pictured", ByPicture);
        // Black on the left, white on the right.
        const int Side = 2;
        byte[] halves = [.. Enumerable.Range(0, Side * Side).SelectMany(texel => Enumerable.Repeat(texel % Side == 0 ? byte.MinValue : byte.MaxValue, 4))];
        pictured.SurfacePictures["holes"] = stage.Resources.Add("halves", Picture.FromRgba(Side, Side, halves, linear: true));
        // Cut everywhere by its material alone.
        var kept = Cut(stage, "kept", Half);
        kept.Color = new Vector4(Front, 0);
        var times = Cut(stage, "times", "fragment {\n    ALPHA *= UV.x < 0.5 ? 0.2 : 1.0;\n}\n");
        var placed = Cut(stage, "placed", ByPlace);
        Material[] all = [pictured, kept, times, placed];
        const float Apart = 1.1f, Small = 0.9f, Quarter = Small / 4;
        Vector3 At(int index) => new(0, (index - (all.Length - 1) / 2f) * Apart, 0);
        for (var index = 0; index < all.Length; index++) SurfaceShaders.Quad(stage, all[index].Name, Added(stage, all[index]), At(index), Small);
        var picture = SurfaceShaders.Draw(stage);
        for (var index = 0; index < all.Length; index++)
        {
            var (hole, rest) = (Seen(stage, picture, At(index) - new Vector3(Quarter, 0, 0)), Seen(stage, picture, At(index) + new Vector3(Quarter, 0, 0)));
            check(SurfaceShaders.Close(hole, Behind) && SurfaceShaders.Close(rest, Front), $"{path}: holes that are {all[index].Name} ({SurfaceShaders.Said(hole)}, {SurfaceShaders.Said(rest)})");
        }
    }

    /// <summary>A hole is where ALPHA is less than the material's cutoff, as either changes; without its shader or its test the surface is whole.</summary>
    private static void ByTheCutoff(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Backdrop(stage);
        SurfaceShaders.Draw(stage);
        check(stage.Renderer.CutOuts.Runs.Count == 0, $"{path}: nothing is compiled for holes while no shader cuts any");
        var material = Cut(stage, "slowly", "uniform Cut {\n    float alpha = 0.4;\n}\n\nfragment {\n    ALPHA = alpha;\n}\n");
        SurfaceShaders.Quad(stage, "slowly", Added(stage, material), Vector3.Zero, Size);
        void Shows(bool isWhole, string when)
        {
            material.Changed();
            var seen = Seen(stage, SurfaceShaders.Draw(stage), Vector3.Zero);
            check(SurfaceShaders.Close(seen, isWhole ? Front : Behind), $"{path}: {when}, a surface is {(isWhole ? "whole" : "not there")} ({SurfaceShaders.Said(seen)})");
        }
        Shows(false, "with less than the cutoff");
        material.AlphaCutoff = 0.3f;
        Shows(true, "with more than a lower one");
        material.SurfaceValues["alpha"] = new Vector4(0.2f, 0, 0, 0);
        Shows(false, "with a lower value");
        material.AlphaMode = AlphaMode3D.Opaque;
        Shows(true, "without the test");
        check(stage.Renderer.CutOuts.Runs.Count == 0, $"{path}: what cut the holes is let go once nothing asks for it");
        material.AlphaMode = AlphaMode3D.Mask;
        Shows(false, "tested again");
        material.Surface = default;
        Shows(true, "without its shader");
    }

    /// <summary>The sun straight above a sheet: under its hole the ground is lit, and under the rest it is not.</summary>
    private static Stage UnderTheSun(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Handle<Material> sheet, Stage stage)
    {
        stage.World.Spawn(Transform3D.At(0, 0, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) }, new DirectionalLight3D { Illuminance = Lux }, new Shadow3D());
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 6, 6) with { Rotation = DarkAndBright.Facing(Vector3.Normalize(new Vector3(0, -1, -1))) };
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(Lux / MathF.PI / (0.5f * 1.2f)));
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(20, Lighting.Matte(stage, "ground", Vector4.One))), Vector3.Zero);
        stage.Place(stage.Mesh("sheet", Mesh3D.Plane(SheetSize, sheet)), new Vector3(0, SheetHeight, 0));
        return stage;
    }

    private const float SheetSize = 2, SheetHeight = 3;
    private const int StillFrames = 40;

    /// <summary>How green the ground is to the left and to the right under the sheet, and beside it.</summary>
    private static (int Left, int Right, int Open) Ground(Stage stage, byte[] picture)
    {
        int At(float x) => Pictures.At(picture, stage.Graphics.Width, stage.PixelOf(new Vector3(x, 0, 0))).G;
        return (At(-0.5f), At(0.5f), At(2.5f));
    }

    private static void LightThroughThem(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        (string Name, string Text, bool LeftIsLit, bool RightIsLit)[] ways =
        [
            ("half", Half, true, false),
            ("placed", ByPlace, true, false),
            // A sheet drawn into a shadow faces the light, whose way its corners bring no word of.
            ("facing", "fragment {\n    ALPHA = WORLD_NORMAL.y > 0.9 ? 1.0 : 0.0;\n}\n", false, false),
            ("facing away", "fragment {\n    ALPHA = WORLD_NORMAL.y < -0.9 ? 1.0 : 0.0;\n}\n", true, true),
        ];
        foreach (var (name, text, leftIsLit, rightIsLit) in ways)
        {
            using var stage = Lighting.Lit(graphics, files, path, out _);
            UnderTheSun(graphics, files, path, Added(stage, Cut(stage, name, text)), stage);
            var (left, right, open) = Ground(stage, stage.Draw(StillFrames));
            check(left > open / 2 == leftIsLit && right > open / 2 == rightIsLit, $"{path}: the light falls through a sheet's holes, {name} ({left}, {right}, {open})");
        }
    }

    /// <summary>The shadow kept of a sheet that stands is drawn again as its holes move, by a value and by the clock.</summary>
    private static void InMovingShadows(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using (var stage = Lighting.Lit(graphics, files, path, out _))
        {
            var material = Cut(stage, "valued", Half);
            UnderTheSun(graphics, files, path, Added(stage, material), stage);
            stage.Draw(StillFrames);
            material.SurfaceValues["at"] = Vector4.Zero;
            material.Changed();
            // The shadow's edge is laid over a few frames.
            const int FewFrames = 8;
            var (left, right, open) = Ground(stage, stage.Draw(FewFrames));
            check(left < open / 2 && right < open / 2, $"{path}: a hole that closes lets no light by ({left}, {right}, {open})");
        }
        using (var stage = Lighting.Lit(graphics, files, path, out _, frameSeconds: 0.25f))
        {
            // Whole for as long as the still frames take, and gone after.
            UnderTheSun(graphics, files, path, Added(stage, Cut(stage, "timed", "fragment {\n    ALPHA = TIME < 11.0 ? 1.0 : 0.0;\n}\n")), stage);
            var before = Ground(stage, stage.Draw(StillFrames));
            var after = Ground(stage, stage.Draw(StillFrames / 2));
            check(before.Left < before.Open / 2 && after.Left > after.Open / 2, $"{path}: a hole that opens as time goes lets the light by ({before.Left}, {after.Left}, {after.Open})");
        }
        using (var stage = Lighting.Lit(graphics, files, path, out _))
        {
            UnderTheSun(graphics, files, path, Added(stage, Cut(stage, "held", "fragment {\n    ALPHA = TIME + CAMERA_POSITION.x < 11.0 ? 1.0 : 0.0;\n}\n")), stage);
            stage.Draw(StillFrames);
            stage.Draw(stage.Renderer.FramesToSettle);
            check(stage.Renderer.Settled, $"{path}: while time and the camera stand still, holes that go by them do too, and the picture comes to rest");
        }
    }

    /// <summary>A toon ball whose left half is a hole has no outline there, and one that is not there casts no shadow of its character's own.</summary>
    private static void InToon(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using (var stage = SurfaceShaders.Dark(graphics, files, path))
        {
            var material = Cut(stage, "outlined", ByPlace);
            material.Toon = new ToonSurface { OutlineWidthMode = OutlineWidth3D.World, OutlineWidth = 0.15f, OutlineColor = new Vector3(0, 1, 0), OutlineLightingMix = 0 };
            stage.World.Spawn(new ToonLighting3D { Floor = 0, OwnTonemap = false, LineArt = false });
            stage.Place(stage.Mesh("ball", Mesh3D.Sphere(1, 64, 32, Added(stage, material))), Vector3.Zero);
            var picture = SurfaceShaders.Draw(stage);
            // Just past the ball's edge as it is seen from the camera, five metres off.
            const float Edge = 1.09f;
            var (hole, outline, within) = (Seen(stage, picture, new Vector3(-Edge, 0, 0)), Seen(stage, picture, new Vector3(Edge, 0, 0)), Seen(stage, picture, new Vector3(-0.5f, 0, 0)));
            check(outline.Y > 0.5f && hole.Y < 0.01f, $"{path}: a toon outline is there beside the surface and not beside its hole ({SurfaceShaders.Said(outline)}, {SurfaceShaders.Said(hole)})");
            check(within.X < 0.01f, $"{path}: and the ball's own half is not there ({SurfaceShaders.Said(within)})");
        }
        foreach (var isThere in (ReadOnlySpan<bool>)[true, false])
        {
            using var stage = SurfaceShaders.Dark(graphics, files, path);
            stage.World.Spawn(new ToonLighting3D { Floor = 0, OwnTonemap = false, LineArt = false });
            var toon = new ToonSurface { ShadeColor = Vector3.Zero };
            var body = stage.Resources.Add("body", new Material { Name = "body", Color = Vector4.One, Toon = toon });
            var small = Cut(stage, "small", isThere ? "fragment {\n    ALPHA = 1.0;\n}\n" : "fragment {\n    ALPHA = 0.0;\n}\n");
            small.Toon = toon;
            var head = stage.World.Spawn(new Transform3D());
            var root = stage.World.Spawn(Transform3D.At(0, -2, 0), new ToonCharacter3D { Head = head.Id, Height = 4, OwnShadow = true });
            stage.Place(stage.Mesh("big", Mesh3D.Sphere(1, 64, 32, body)), new Vector3(0, 2, 0)).SetParent(root);
            var toward = Vector3.Normalize(new Vector3(1, 0, 1));
            stage.Place(stage.Mesh("small", Mesh3D.Sphere(0.3f, 32, 16, Added(stage, small))), new Vector3(0, 2, 0) + toward * 1.6f).SetParent(root);
            stage.World.Spawn(Transform3D.At(toward * 10) with { Rotation = DarkAndBright.Facing(-toward) }, new DirectionalLight3D { Illuminance = MathF.PI });
            var under = Seen(stage, SurfaceShaders.Draw(stage), toward);
            check(under.X < 0.1f == isThere, $"{path}: a character's own shadow {(isThere ? "falls from what is there" : "does not fall from a hole")} ({SurfaceShaders.Said(under)})");
        }
    }

    /// <summary>Two shaders that cut, one of which Direct3D 11 refuses: the other's holes are there all the same.</summary>
    private static void BesideOneRefused(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // A reading that asks for the picture's own detail within a loop without a known end is an error to Direct3D 11's compiler alone.
        const string Endless = """
            [[numbers, white]] texture2d steps;

            fragment {
                float sum = 0.0;
                while (sum < UV.x) {
                    sum += sample(steps, UV * sum).r * 0.1 + 0.01;
                }
                ALPHA = sum;
            }
            """;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Backdrop(stage);
        SurfaceShaders.Quad(stage, "good", Added(stage, Cut(stage, "good", Half)), Vector3.Zero, Size);
        var endless = SurfaceShader3D.Read("endless", Endless);
        var other = new Material { Name = "other", Unlit = true, Color = new Vector4(Front, 1), AlphaMode = AlphaMode3D.Mask, Surface = stage.Resources.Add("endless", endless) };
        SurfaceShaders.Quad(stage, "other", stage.Resources.Add("other", other), new Vector3(0, 1.8f, 0), 0.8f);
        SurfaceShaders.Draw(stage);
        var picture = SurfaceShaders.Draw(stage);
        var (hole, rest) = (Seen(stage, picture, Left), Seen(stage, picture, Right));
        check(SurfaceShaders.Close(hole, Behind) && SurfaceShaders.Close(rest, Front), $"{path}: a surface has its holes beside one whose shader may be refused ({SurfaceShaders.Said(hole)}, {SurfaceShaders.Said(rest)}, {endless.Problem?.ReplaceLineEndings(" ")})");
    }

    /// <summary>A shader no run has seen, met in the middle of a game: the frame does not wait, the surface is whole meanwhile, and has its holes once they are compiled.</summary>
    private static void WhileCompiling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const double MostCompileSeconds = 120, MostSeconds = 6;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        SceneRenderer3D.Repeatable = false;
        try
        {
            Backdrop(stage);
            SurfaceShaders.Draw(stage);
            // Ever another place, so that no kept shader fits.
            var text = string.Create(CultureInfo.InvariantCulture, $"fragment {{\n    ALPHA = UV.x < {0.5 + Random.Shared.NextSingle() / 1000:0.0000000} ? 0.0 : 1.0;\n}}\n");
            SurfaceShaders.Quad(stage, "late", Added(stage, Cut(stage, "late", text)), Vector3.Zero, Size);
            var seen = Seen(stage, SurfaceShaders.Draw(stage), Left);
            check(SurfaceShaders.Close(seen, Front), $"{path}: a surface whose shader is still compiled is whole ({SurfaceShaders.Said(seen)})");
            var clock = Stopwatch.StartNew();
            while (!SurfaceShaders.Close(seen = Seen(stage, SurfaceShaders.Draw(stage), Left), Behind) && clock.Elapsed.TotalSeconds < MostCompileSeconds) Thread.Sleep(20);
            Console.WriteLine($"  {path}: a new shader cuts its holes after {clock.Elapsed.TotalSeconds:0.00} s");
            check(TestRun.IsInTime(graphics, clock.Elapsed, MostSeconds), $"{path}: and has its hole {clock.Elapsed.TotalSeconds:0.00} s later ({SurfaceShaders.Said(seen)})");
            // Better compiled ones take the place of the first with nothing seen of it.
            while (stage.Renderer.CutOuts.Improves && clock.Elapsed.TotalSeconds < MostCompileSeconds)
            {
                seen = Seen(stage, SurfaceShaders.Draw(stage), Left);
                if (!SurfaceShaders.Close(seen, Behind)) break;
            }
            check(SurfaceShaders.Close(seen, Behind), $"{path}: and keeps it as better compiled ones come ({SurfaceShaders.Said(seen)})");
        }
        finally
        {
            SceneRenderer3D.Repeatable = true;
        }
    }
}
