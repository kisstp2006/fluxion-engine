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

/// <summary>Things whose corners the vertex stage of a custom surface shader moves: drawn where that says, into sight too, in every way a surface is drawn;
/// their shadow, motion and turned shading of the same shape; bent ones moved as well; one copy for things alike, one each where the shader asks where
/// they are; and nothing done while nothing changes.</summary>
static class MovedCorners
{
    private const float FrameSeconds = 0.25f;
    private const int Block = 3;
    private static readonly Vector4 Red = new(1, 0, 0, 1);

    /// <summary>Everything of the thing goes as far to the right as its material says.</summary>
    private const string Away = """
        uniform Move {
            vec3 away = vec3(2.0, 0.0, 0.0);
        }

        [[reach(9)]] vertex {
            VERTEX += away;
        }
        """;
    private const string AwayAndGreen = Away + """

        fragment {
            ALBEDO = vec3(0.0, 1.0, 0.0);
        }
        """;
    /// <summary>To the right as time goes, a unit each second.</summary>
    private const string Drifting = """
        [[reach(9)]] vertex {
            VERTEX.x += TIME;
        }
        """;
    /// <summary>Up by where in the world it is.</summary>
    private const string ByPlace = """
        [[reach(3)]] vertex {
            VERTEX.y += WORLD_POSITION.x > 0.0 ? 1.5 : -1.5;
        }
        """;

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        InEveryWay(graphics, files, path, check);
        IntoSight(graphics, files, path, check);
        OnlyAsFarAsSaid(graphics, files, path, check);
        SomeOfItsSurfaces(graphics, files, path, check);
        ByPicture(graphics, files, path, check);
        Following(graphics, files, path, check);
        Sharing(graphics, files, path, check);
        Resting(graphics, files, path, check);
        Bent(graphics, files, path, check);
        ShadowAndShading(graphics, files, path, check);
        Streamed(graphics, files, path, check);
        WhileCompiling(graphics, files, path, check);
    }

    private static Material Moved(Stage stage, string name, string text, Vector4? colour = null) =>
        new() { Name = name, Color = colour ?? Red, Surface = stage.Resources.Add(name, SurfaceShader3D.Read(name, text)) };

    private static Handle<Material> Added(Stage stage, Material material) => stage.Resources.Add(material.Name, material);

    private static (int R, int G, int B) Seen(Stage stage, byte[] picture, Vector3 place)
    {
        var (x, y) = stage.PixelOf(place);
        return x < 0 || y < 0 || x >= stage.Graphics.Width || y >= stage.Graphics.Height ? default : Pictures.At(picture, stage.Graphics.Width, (x, y));
    }

    private static bool Shows((int R, int G, int B) seen, int red, int green, int blue) => Pictures.Near(seen, red, green, blue);

    /// <summary>One box for each way a surface is drawn, each of them moved to the right by its shader.</summary>
    private static void InEveryWay(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        (string Name, string Text, Action<Material> Change)[] ways =
        [
            ("solid", Away, _ => { }),
            ("solid with a surface of its own", AwayAndGreen, _ => { }),
            ("cut out", Away, material => material.AlphaMode = AlphaMode3D.Mask),
            ("see-through", Away, material => material.AlphaMode = AlphaMode3D.Blend),
            ("see-through with a surface of its own", AwayAndGreen, material => material.AlphaMode = AlphaMode3D.Blend),
            ("weighted", Away, material => (material.AlphaMode, material.Transparency) = (AlphaMode3D.Blend, Transparency3D.WeightedBlended)),
            ("toon", Away, material => material.Shading = Shading3D.Toon),
            ("toon with a surface of its own", AwayAndGreen, material => material.Shading = Shading3D.Toon),
            ("two-sided", Away, material => material.DoubleSided = true),
        ];
        foreach (var (name, text, change) in ways)
        {
            using var stage = SurfaceShaders.Dark(graphics, files, path);
            var material = Moved(stage, name, text);
            material.Emission = new Vector3(0, 0, 0.5f);
            change(material);
            stage.Place(stage.Mesh("box", Mesh3D.Box(Vector3.One, Added(stage, material))), new Vector3(-1, 0, 0));
            var picture = SurfaceShaders.Draw(stage);
            var (there, before) = (SurfaceShaders.Around(stage, picture, new Vector3(1, 0, 0.5f)), SurfaceShaders.Around(stage, picture, new Vector3(-1, 0, 0.5f)));
            check(there.Z > 0.3f && before.Z < 0.01f, $"{path}: a {name} box is where its shader moves it, and not where it was ({SurfaceShaders.Said(there)}, {SurfaceShaders.Said(before)})");
        }
    }

    /// <summary>A box out of sight, which its shader brings back; and one its shader takes away, which is drawn no more.</summary>
    private static void IntoSight(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        const float FarOut = 8;
        var back = Moved(stage, "back", Away);
        back.SurfaceValues["away"] = new Vector4(-FarOut, 0, 0, 0);
        stage.Place(stage.Mesh("back", Mesh3D.Box(Vector3.One, Added(stage, back))), new Vector3(FarOut, 0, 0));
        var seen = Seen(stage, stage.Draw(3), Vector3.Zero);
        check(Shows(seen, 255, 0, 0), $"{path}: a box out of sight is seen where its shader brings it ({seen})");
        back.SurfaceValues["away"] = Vector4.Zero;
        back.Changed();
        seen = Seen(stage, stage.Draw(3), Vector3.Zero);
        check(!Shows(seen, 255, 0, 0), $"{path}: and not once it leaves it there ({seen})");
    }

    /// <summary>A shader that moves farther than it says is held back: what is in sight was decided by what it says.</summary>
    private static void OnlyAsFarAsSaid(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var far = Moved(stage, "far", "[[reach(1.5)]] vertex {\n    VERTEX.x += 100.0;\n}\n");
        stage.Place(stage.Mesh("far", Mesh3D.Box(Vector3.One, Added(stage, far))), new Vector3(-0.75f, 0, 0));
        var seen = Seen(stage, stage.Draw(2), new Vector3(0.75f, 0, 0.5f));
        check(Shows(seen, 255, 0, 0), $"{path}: a box goes no farther than its shader says ({seen})");
    }

    /// <summary>Of a mesh of two surfaces only the one whose material moves it does, and a material worn over both moves all.</summary>
    private static void SomeOfItsSurfaces(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var (moved, still) = (Added(stage, Moved(stage, "moved", Away)), stage.Colour("still", new Vector4(0, 0, 1, 1)));
        var both = stage.Mesh("both", Mesh3D.Joined((Mesh3D.Box(Vector3.One, moved), Transform3D.At(-1.5f, 1, 0)), (Mesh3D.Box(Vector3.One, still), Transform3D.At(-1.5f, -1, 0))));
        var thing = stage.Place(both, Vector3.Zero);
        var picture = stage.Draw(2);
        var (upper, lower) = (Seen(stage, picture, new Vector3(0.5f, 1, 0.5f)), Seen(stage, picture, new Vector3(-1.5f, -1, 0.5f)));
        check(Shows(upper, 255, 0, 0) && Shows(lower, 0, 0, 255), $"{path}: a surface is moved and the one beside it is not ({upper}, {lower})");
        thing.Add(new Material3D { Material = moved });
        picture = stage.Draw(2);
        (upper, lower) = (Seen(stage, picture, new Vector3(0.5f, 1, 0.5f)), Seen(stage, picture, new Vector3(0.5f, -1, 0.5f)));
        check(Shows(upper, 255, 0, 0) && Shows(lower, 255, 0, 0), $"{path}: a material worn over both moves both ({upper}, {lower})");
        thing.Remove<Material3D>();
        lower = Seen(stage, stage.Draw(2), new Vector3(-1.5f, -1, 0.5f));
        check(Shows(lower, 0, 0, 255) && stage.Renderer.Scene.Corners.Copies == 1, $"{path}: and leaves nothing behind once it is taken off ({lower}, {stage.Renderer.Scene.Corners.Copies} copies)");
    }

    /// <summary>A sheet lifted by a picture of its own: as far as the picture is white.</summary>
    private static void ByPicture(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var material = Moved(stage, "lifted", "[[numbers, black]] texture2d heights;\n[[reach(2)]] vertex {\n    VERTEX.y += sample_level(heights, UV, 0.0).r * 2.0;\n}\n");
        material.SurfacePictures["heights"] = stage.Resources.Add("heights", Picture.FromRgba(2, 1, [0, 0, 0, 255, 255, 255, 255, 255], PictureSampling.Nearest, linear: true));
        var lifted = Added(stage, material);
        // Two boxes whose pictures' places are of one half each.
        Mesh3D Half(float across)
        {
            var box = Mesh3D.Box(Vector3.One, lifted);
            return new Mesh3D(box.Positions, box.Normals, [.. box.Uvs.Select(_ => new Vector2(across, 0.5f))], box.Indices, box.Surfaces);
        }
        stage.Place(stage.Mesh("black half", Half(0.25f)), new Vector3(-1, -1, 0));
        stage.Place(stage.Mesh("white half", Half(0.75f)), new Vector3(1, -1, 0));
        var picture = stage.Draw(2);
        var (black, white) = (Seen(stage, picture, new Vector3(-1, -1, 0.5f)), Seen(stage, picture, new Vector3(1, 1, 0.5f)));
        check(Shows(black, 255, 0, 0) && Shows(white, 255, 0, 0), $"{path}: a box goes up as far as a picture of the shader's own is white where it is ({black}, {white})");
    }

    /// <summary>A box that drifts with the time, its motion told; one that stands as the clock does; and one moved by another value.</summary>
    private static void Following(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path, FrameSeconds);
        var corners = stage.Renderer.Scene.Corners;
        stage.Place(stage.Mesh("drifting", Mesh3D.Box(new Vector3(0.6f), Added(stage, Moved(stage, "drifting", Drifting)))), new Vector3(-2, 1, 0));
        var seconds = 0f;
        byte[] Next(int frames)
        {
            var picture = stage.Draw(frames);
            seconds += frames * FrameSeconds;
            return picture;
        }
        // The first frame meets the shader, and the next is drawn by it.
        Next(1);
        foreach (var frames in (ReadOnlySpan<int>)[1, 3, 3])
        {
            var picture = Next(frames);
            var (there, before) = (Seen(stage, picture, new Vector3(-2 + seconds, 1, 0.3f)), Seen(stage, picture, new Vector3(-2 + seconds - 0.75f, 1, 0.3f)));
            check(Shows(there, 255, 0, 0) && !Shows(before, 255, 0, 0) && corners.ChangedThisFrame, $"{path}: a box is as far as its clock is, {seconds} s ({there}, {before})");
        }
        stage.Scene.DebugView = DebugView3D.Motion;
        var still = stage.Place(stage.Mesh("still", Mesh3D.Box(new Vector3(0.6f), stage.Colour("still", Vector4.One))), new Vector3(0, -1, 0));
        Next(1);
        var moving = Next(1);
        var (its, others) = (Seen(stage, moving, new Vector3(-2 + seconds, 1, 0.3f)), Seen(stage, moving, new Vector3(0, -1, 0.3f)));
        check(its != others, $"{path}: its motion is told, and a still thing's is none ({its}, {others})");
        // The clock stands: so does the box, and once its motion is over there is nothing more to do.
        stage.World.Time.Scale = 0;
        var paused = stage.Draw(2);
        its = Seen(stage, paused, new Vector3(-2 + seconds, 1, 0.3f));
        check(its == others, $"{path}: a box whose clock stands has no motion ({its}, {others})");
        stage.Draw(1);
        check(!corners.HasJobs && !corners.ChangedThisFrame, $"{path}: and nothing is done for it");
        still.Despawn();

        stage.Scene.DebugView = DebugView3D.Unlit;
        var valued = Moved(stage, "valued", Away);
        stage.Place(stage.Mesh("valued", Mesh3D.Box(new Vector3(0.6f), Added(stage, valued))), new Vector3(-2, -1, 0));
        // Met, moved, and once more for what it was a frame before.
        stage.Draw(4);
        check(!corners.HasJobs, $"{path}: a box moved by its values alone is done once");
        valued.SurfaceValues["away"] = new Vector4(3, 0, 0, 0);
        valued.Changed();
        var seen = Seen(stage, stage.Draw(1), new Vector3(1, -1, 0.3f));
        check(Shows(seen, 255, 0, 0), $"{path}: and again as they change ({seen})");
        valued.Surface = default;
        seen = Seen(stage, stage.Draw(2), new Vector3(-2, -1, 0.3f));
        check(Shows(seen, 255, 0, 0) && corners.Copies == 1, $"{path}: without its shader it is where it was made ({seen}, {corners.Copies} copies)");
    }

    /// <summary>Things alike have one copy, and give it back as the last of them goes; those whose shader asks where they are have one each.</summary>
    private static void Sharing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var corners = stage.Renderer.Scene.Corners;
        var alike = stage.Mesh("alike", Mesh3D.Box(new Vector3(0.5f), Added(stage, Moved(stage, "alike", Away))));
        Entity[] things = [.. Enumerable.Range(-1, 3).Select(row => stage.Place(alike, new Vector3(-2, row, 0)))];
        var picture = stage.Draw(2);
        check(corners.Copies == 1 && Array.TrueForAll(things, thing => Shows(Seen(stage, picture, thing.Get<Transform3D>().Value.Position + new Vector3(2, 0, 0.25f)), 255, 0, 0)),
            $"{path}: three boxes alike are moved once ({corners.Copies} copies)");
        foreach (var thing in things) thing.Despawn();
        stage.Draw(2);
        check(corners.Copies == 0, $"{path}: and leave nothing behind ({corners.Copies} copies)");

        var placed = stage.Mesh("placed", Mesh3D.Box(new Vector3(0.5f), Added(stage, Moved(stage, "placed", ByPlace))));
        things = [.. Enumerable.Range(0, 2).Select(side => stage.Place(placed, new Vector3(side * 2 - 1, 0, 0)))];
        picture = stage.Draw(2);
        var (left, right) = (Seen(stage, picture, new Vector3(-1, -1.5f, 0.25f)), Seen(stage, picture, new Vector3(1, 1.5f, 0.25f)));
        check(corners.Copies == 2 && Shows(left, 255, 0, 0) && Shows(right, 255, 0, 0), $"{path}: two boxes whose shader asks where they are go two ways ({corners.Copies} copies, {left}, {right})");
        stage.Draw(2);
        check(!corners.HasJobs, $"{path}: which is not asked again while they stand");
        things[0].Get<Transform3D>().Value.Position.X = 0.5f;
        picture = stage.Draw(1);
        left = Seen(stage, picture, new Vector3(0.5f, 1.5f, 0.25f));
        check(Shows(left, 255, 0, 0), $"{path}: and is as one of them comes over to the other side ({left})");
        things[1].Get<MeshInstance3D>().Value.Visible = false;
        stage.Draw(1);
        things[1].Get<Transform3D>().Value.Position.X = -1;
        things[1].Get<MeshInstance3D>().Value.Visible = true;
        right = Seen(stage, stage.Draw(1), new Vector3(-1, -1.5f, 0.25f));
        check(Shows(right, 255, 0, 0), $"{path}: and of one that is hidden meanwhile as it is shown ({right})");
    }

    /// <summary>Past the distance the renderer is told, a thing with a copy of its own rests and gives it back.</summary>
    private static void Resting(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Renderer.MovementDistance = 20;
        var placed = stage.Mesh("placed", Mesh3D.Box(new Vector3(0.5f), Added(stage, Moved(stage, "placed", ByPlace))));
        var thing = stage.Place(placed, new Vector3(1, 0, 0));
        var near = Seen(stage, stage.Draw(2), new Vector3(1, 1.5f, 0.25f));
        thing.Get<Transform3D>().Value.Position.Z = -20;
        var picture = stage.Draw(2);
        var far = Seen(stage, picture, new Vector3(1, 0, -19.75f));
        check(Shows(near, 255, 0, 0) && Shows(far, 255, 0, 0) && stage.Renderer.Scene.Corners.Copies == 0,
            $"{path}: a box moves near the camera and rests far from it ({near}, {far}, {stage.Renderer.Scene.Corners.Copies} copies)");
        stage.Camera.Get<Transform3D>().Value.Position.Z = -15;
        near = Seen(stage, stage.Draw(2), new Vector3(1, 1.5f, -19.75f));
        check(Shows(near, 255, 0, 0), $"{path}: and moves again as the camera comes to it ({near})");
    }

    /// <summary>A box bent by a bone is moved by its shader after that, and follows both.</summary>
    private static void Bent(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        var material = Moved(stage, "bent", Away);
        var plain = Mesh3D.Box(new Vector3(0.6f), Added(stage, material));
        var skinned = new Mesh3D(plain.Positions, plain.Normals, plain.Uvs, plain.Indices, plain.Surfaces)
        {
            Joints = new ushort[plain.VertexCount * 4], Weights = [.. Enumerable.Repeat(Vector4.UnitX, plain.VertexCount)],
        };
        var thing = stage.Place(stage.Mesh("skinned", skinned), new Vector3(-1, -1, 0));
        stage.Deformations.Bones(thing.Id, 1)[0] = Matrix4x4.CreateTranslation(0, 2, 0);
        var seen = Seen(stage, stage.Draw(2), new Vector3(1, 1, 0.3f));
        check(Shows(seen, 255, 0, 0), $"{path}: a box is moved from where its bone has it ({seen})");
        material.SurfaceValues["away"] = new Vector4(1, 0, 0, 0);
        material.Changed();
        seen = Seen(stage, stage.Draw(1), new Vector3(0, 1, 0.3f));
        check(Shows(seen, 255, 0, 0), $"{path}: and as its shader changes while the bone rests ({seen})");
        stage.Deformations.Remove(thing.Id);
        seen = Seen(stage, stage.Draw(2), new Vector3(0, -1, 0.3f));
        check(Shows(seen, 255, 0, 0), $"{path}: and without its bone ({seen})");
    }

    /// <summary>In the sun a thing's shadow lies where its shader has it and goes on with it, and a sheet is lit as its shader turns it.</summary>
    private static void ShadowAndShading(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Lighting.Lit(graphics, files, path, out _);
        const float Lux = 1000;
        stage.World.Spawn(Transform3D.At(0, 0, 0) with { Rotation = DarkAndBright.Facing(-Vector3.UnitY) }, new DirectionalLight3D { Illuminance = Lux }, new Shadow3D());
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(0, 6, 6) with { Rotation = DarkAndBright.Facing(Vector3.Normalize(new Vector3(0, -1, -1))) };
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(Lux / MathF.PI / (0.5f * 1.2f)));
        stage.Place(stage.Mesh("ground", Mesh3D.Plane(20, Lighting.Matte(stage, "ground", Vector4.One))), Vector3.Zero);
        var material = Moved(stage, "caster", Away, Vector4.One);
        stage.Place(stage.Mesh("caster", Mesh3D.Box(new Vector3(1, 0.2f, 1), Added(stage, material))), new Vector3(-1, 2, 0));
        const int StillFrames = 40;
        var picture = stage.Draw(StillFrames);
        var (under, open) = (Seen(stage, picture, new Vector3(1, 0, 0)), Seen(stage, picture, new Vector3(-1, 0, 0)));
        check(under.G < open.G / 2, $"{path}: a thing's shadow lies under where its shader has it ({under}, {open})");
        // The shadow kept of a thing that stands is drawn again as only its shader moves it.
        material.SurfaceValues["away"] = Vector4.Zero;
        material.Changed();
        picture = stage.Draw(1);
        (under, open) = (Seen(stage, picture, new Vector3(-1, 0, 0)), Seen(stage, picture, new Vector3(1, 0, 0)));
        check(under.G < open.G / 2, $"{path}: and goes with it at once ({under}, {open})");

        var turned = Moved(stage, "turned", "[[reach(0.1)]] vertex {\n    NORMAL = vec3(0.0, -0.8, 0.6);\n}\n", Vector4.One);
        (turned.Specular, turned.Roughness) = (0, 1);
        stage.Place(stage.Mesh("turned", Mesh3D.Plane(1, Added(stage, turned))), new Vector3(0, 0.1f, 2));
        var dark = Seen(stage, stage.Draw(2), new Vector3(0, 0.1f, 2));
        check(dark.G < open.G / 4, $"{path}: a sheet turned away from the sun by its shader is dark ({dark}, {open})");
    }

    /// <summary>A mesh fine enough to be streamed is whole while its corners are moved.</summary>
    private static void Streamed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path);
        stage.Renderer.GeometryBudget = 64 << 20;
        var plain = stage.Colour("plain", Red);
        var moved = Moved(stage, "ball", Away);
        var mesh = stage.Mesh("ball", Mesh3D.Sphere(0.8f, 192, 96, plain));
        var thing = stage.Place(mesh, new Vector3(-1, 0, 0));
        stage.Draw(2);
        var streamed = stage.Renderer.Pool.Entries.Any(entry => entry is { PageCount: > 0 });
        thing.Add(new Material3D { Material = Added(stage, moved) });
        var seen = Seen(stage, stage.Draw(3), new Vector3(1, 0, 0.8f));
        check(streamed && Shows(seen, 255, 0, 0), $"{path}: a mesh of many levels is moved whole though it is streamed where nothing moves it ({streamed}, {seen})");
    }

    /// <summary>A shader no run has seen, met in the middle of a game: the frame does not wait, the thing stands as it was made, and goes once it can.</summary>
    private static void WhileCompiling(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const double MostCompileSeconds = 120, MostSeconds = 4;
        using var stage = new Stage(graphics, files, path);
        // Ever another way, so that no kept shader fits.
        var away = string.Create(CultureInfo.InvariantCulture, $"[[reach(3)]] vertex {{\n    VERTEX.x += {2 + Random.Shared.NextSingle() / 100:0.0000000};\n}}\n");
        SceneRenderer3D.Repeatable = false;
        try
        {
            stage.Draw();
            stage.Place(stage.Mesh("late", Mesh3D.Box(Vector3.One, Added(stage, Moved(stage, "late", away)))), new Vector3(-1, 0, 0));
            var (made, moved) = (new Vector3(-1, 0, 0.5f), new Vector3(1, 0, 0.5f));
            var seen = Seen(stage, stage.Draw(), made);
            check(Shows(seen, 255, 0, 0), $"{path}: a thing whose shader is still compiled stands as it was made ({seen})");
            var clock = Stopwatch.StartNew();
            while (!Shows(seen = Seen(stage, stage.Draw(), moved), 255, 0, 0) && clock.Elapsed.TotalSeconds < MostCompileSeconds) Thread.Sleep(20);
            Console.WriteLine($"  {path}: a new shader moves a thing after {clock.Elapsed.TotalSeconds:0.00} s");
            check(Shows(seen, 255, 0, 0) && TestRun.IsInTime(graphics, clock.Elapsed, MostSeconds), $"{path}: and is moved {clock.Elapsed.TotalSeconds:0.00} s later ({seen})");
        }
        finally
        {
            SceneRenderer3D.Repeatable = true;
        }
    }
}
