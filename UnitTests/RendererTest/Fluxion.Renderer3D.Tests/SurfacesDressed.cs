// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Text;
using Fluxion.Core.Application;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>Single surfaces of a mesh given materials: by their names and their numbers, over a material worn over the whole and over the mesh's own, in
/// every way a surface is drawn; whatever else looks at a surface's material sees the same one; and a mesh dressed in many ways is there once.</summary>
static class SurfacesDressed
{
    private const string Left = "Left", Right = "Right", Middle = "2";
    private static readonly Vector4 Red = new(1, 0, 0, 1), Green = new(0, 1, 0, 1), Blue = new(0, 0, 1, 1), White = Vector4.One;
    private static readonly Vector3[] Places = [new(-1.4f, 0, 0), Vector3.Zero, new(1.4f, 0, 0)];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        Action<GraphicsDevice, GameFiles, GeometryPath3D, Action<bool, string>>[] parts =
            [ByName, InEveryWay, OnceLoaded, Bent, Streamed, ManyWays, Laid, Gathered, Glowing, Traced, Stamped, Met, FromScene];
        foreach (var part in parts)
        {
            var started = Stopwatch.GetTimestamp();
            part(graphics, files, path, check);
            Console.WriteLine($"  {path}, {part.Method.Name}: {Stopwatch.GetElapsedTime(started).TotalSeconds:0.0} s");
        }
    }

    /// <summary>Three boxes in a row, one mesh: the outer surfaces have names, the one between them has none.</summary>
    private static Mesh3D Row(Handle<Material> own)
    {
        var box = Mesh3D.Box(Vector3.One, own);
        var row = Mesh3D.Joined([.. Places.Select(place => (box, Transform3D.At(place)))]);
        row.Surfaces[0] = row.Surfaces[0] with { Name = Left };
        row.Surfaces[2] = row.Surfaces[2] with { Name = Right };
        return row;
    }

    private static Handle<Material> Plain(Stage stage, string name, Vector4 colour) => stage.Resources.Add(name, new Material { Name = name, Color = colour, Unlit = true });

    /// <summary>A stage in the dark, which shows see-through surfaces too.</summary>
    private static Stage Dark(GraphicsDevice graphics, GameFiles files, GeometryPath3D path)
    {
        var stage = Lighting.Lit(graphics, files, path, out _);
        stage.Camera.Get<Exposure3D>().Value = Exposure3D.At(MathF.Log2(1 / 1.2f));
        return stage;
    }

    private static (int R, int G, int B)[] Seen(Stage stage, byte[] picture) =>
        [.. Places.Select(place => Pictures.At(picture, stage.Graphics.Width, stage.PixelOf(place + new Vector3(0, 0, 0.5f))))];

    private static bool Shows((int R, int G, int B)[] seen, params ReadOnlySpan<Vector4> colours)
    {
        for (var at = 0; at < seen.Length; at++)
            if (!Pictures.Near(seen[at], (int)(colours[at].X * 255), (int)(colours[at].Y * 255), (int)(colours[at].Z * 255))) return false;
        return true;
    }

    private static string Said((int R, int G, int B)[] seen) => string.Join(", ", seen);

    private static void ByName(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var (red, green, blue, white) = (Plain(stage, "red", Red), Plain(stage, "green", Green), Plain(stage, "blue", Blue), Plain(stage, "white", White));
        var mesh = stage.Mesh("row", Row(red));
        var thing = stage.Place(mesh, Vector3.Zero);
        void Expect(string what, params ReadOnlySpan<Vector4> colours)
        {
            var seen = Seen(stage, stage.Draw());
            check(Shows(seen, colours), $"{path}: {what} ({Said(seen)})");
        }
        Expect("a mesh with its own material", Red, Red, Red);
        thing.Add(SurfaceMaterials3D.Of((Left, green), (Middle, blue)));
        Expect("one surface given a material by its name, one by its number, the first being 1", Green, Blue, Red);
        thing.Add(new Material3D { Material = white });
        Expect("a material over the whole is under those of single surfaces", Green, Blue, White);
        ref var given = ref thing.Get<SurfaceMaterials3D>().Value;
        check(given.Set(Left, blue) && given.Of(Left) == blue, "a surface is given another material in place of the one it had");
        Expect("one given another", Blue, Blue, White);
        given.Set(Middle, default);
        Expect("one given none is as it was before", Blue, White, White);
        given.Set("1", green);
        Expect("a surface that has a name does not go by its number", Blue, White, White);
        given.Set("Nobody", green);
        Expect("a surface the mesh has not", Blue, White, White);
        given.Surfaces[5] = new SurfaceMaterial { Surface = Left, Material = green };
        Expect("of two for one surface the later counts", Green, White, White);
        foreach (var name in (string[])[Left, Middle, Right]) given.Set(name, blue);
        Expect("the same given to all of them", Blue, Blue, Blue);
        check(stage.Renderer.Pool.Entries.Count(entry => entry is { Users: > 0, IsDressed: true }) == 0, $"{path}: which takes no meshlets of its own");
        thing.Remove<SurfaceMaterials3D>();
        Expect("the component taken off", White, White, White);
        thing.Remove<Material3D>();
        Expect("and all as it was made", Red, Red, Red);

        // Two things of one mesh, each its own way, and a third as it is.
        thing.Add(SurfaceMaterials3D.Of((Right, green)));
        var second = stage.Place(mesh, new Vector3(0, 1.5f, 0));
        second.Add(SurfaceMaterials3D.Of((Left, blue)));
        stage.Place(mesh, new Vector3(0, -1.5f, 0));
        var picture = stage.Draw();
        (int R, int G, int B) At(float x, float y) => Pictures.At(picture, graphics.Width, stage.PixelOf(new Vector3(x, y, 0.5f)));
        check(Shows([At(-1.4f, 0), At(1.4f, 0), At(-1.4f, 1.5f), At(1.4f, 1.5f), At(-1.4f, -1.5f), At(1.4f, -1.5f)], Red, Green, Blue, Red, Red, Red),
              $"{path}: each of three things of one mesh is drawn its own way");
        var full = new SurfaceMaterials3D();
        for (var at = 0; at < SurfaceMaterialList.Most; at++) check(full.Set($"part {at}", red), "as many surfaces as can be are given materials");
        check(!full.Set("one more", red) && full.Set("part 3", green) && full.Of("part 3") == green, "one more than can be is said, and one there is still changed");
    }

    /// <summary>The surface in the middle drawn in each way there is, the two beside it as they are.</summary>
    private static void InEveryWay(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Paint = "fragment {\n    ALBEDO = vec3(0.0, 0.0, 1.0);\n}\n", Raised = "[[reach(2)]] vertex {\n    VERTEX.y += 1.5;\n}\n";
        (string Name, string? Shader, Action<Material> Change)[] ways =
        [
            ("cut out", null, material => material.AlphaMode = AlphaMode3D.Mask),
            ("see-through", null, material => material.AlphaMode = AlphaMode3D.Blend),
            ("weighted", null, material => (material.AlphaMode, material.Transparency) = (AlphaMode3D.Blend, Transparency3D.WeightedBlended)),
            ("two-sided", null, material => material.DoubleSided = true),
            ("toon with an outline", null, material => material.Toon = new ToonSurface { OutlineWidthMode = OutlineWidth3D.World, OutlineWidth = 0.02f }),
            ("custom", Paint, _ => { }),
            ("custom and see-through", Paint, material => material.AlphaMode = AlphaMode3D.Blend),
            ("moved", Raised, _ => { }),
        ];
        foreach (var (name, shader, change) in ways)
        {
            using var stage = SurfaceShaders.Dark(graphics, files, path);
            var own = stage.Resources.Add("own", new Material { Name = "own", Unlit = true, Color = Red });
            var given = new Material { Name = name, Unlit = true, Color = Blue, Surface = shader is null ? default : stage.Resources.Add(name, SurfaceShader3D.Read(name, shader)) };
            change(given);
            // A toon surface is never unlit: it glows.
            if (given.Toon is not null) (given.Unlit, given.Emission) = (false, new Vector3(0, 0, 1));
            stage.Place(stage.Mesh("row", Row(own)), Vector3.Zero).Add(SurfaceMaterials3D.Of((Middle, stage.Resources.Add(name, given))));
            var picture = SurfaceShaders.Draw(stage);
            var up = shader == Raised ? new Vector3(0, 1.5f, 0) : Vector3.Zero;
            var seen = Places.Select((place, at) => SurfaceShaders.Around(stage, picture, place + new Vector3(0, 0, 0.5f) + (at == 1 ? up : Vector3.Zero))).ToArray();
            check(seen[0].X > 0.9f && seen[2].X > 0.9f && seen[1].Z > 0.9f && seen[1].X < 0.1f && seen[0].Z < 0.1f,
                  $"{path}: a surface {name} between two that are not ({string.Join(", ", seen.Select(SurfaceShaders.Said))})");
        }
    }

    /// <summary>While one of the materials is on its way the thing is drawn without them, and with all of them once it is there. One that cannot be read is
    /// as if it were not named.</summary>
    private static void OnceLoaded(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Good = "res://dressed.mat3d", Bad = "res://undressed.mat3d";
        using var stage = Dark(graphics, files, path);
        var materials = new MaterialFiles(files, new PictureFiles(files) { ForArray = !stage.Renderer.Materials.Bindless });
        stage.Resources.AddLoader(new SurfaceShaderLoader(materials.Shaders));
        stage.Resources.AddLoader(new MaterialLoader(materials, stage.Resources));
        files.Lay(Good, """{ "shading": "unlit", "albedo_color": [0, 1, 0, 1] }"""u8.ToArray());
        files.Lay(Bad, "{ nothing"u8.ToArray());
        try
        {
            var late = stage.Resources.LoadAsync<Material>(Good);
            var thing = stage.Place(stage.Mesh("row", Row(Plain(stage, "red", Red))), Vector3.Zero);
            thing.Add(SurfaceMaterials3D.Of((Left, late), (Right, Plain(stage, "blue", Blue))));
            var before = Seen(stage, stage.Draw());
            check(stage.Resources.StateOf(late) == ResourceState.Loading && Shows(before, Red, Red, Red), $"{path}: none is on while one is on its way ({stage.Resources.StateOf(late)}, {Said(before)})");
            stage.Resources.FinishAll();
            var after = Seen(stage, stage.Draw());
            check(Shows(after, Green, Red, Blue), $"{path}: and all are once it is there ({Said(after)})");
            files.Lay(Good, """{ "shading": "unlit", "albedo_color": [1, 1, 1, 1], "transparency": "alpha" }"""u8.ToArray());
            stage.Resources.Reload([Good]);
            stage.Resources.FinishAll();
            after = Seen(stage, stage.Draw(2));
            check(Shows(after, White, Red, Blue), $"{path}: its file changed, and it is laid out otherwise ({Said(after)})");
            thing.Get<SurfaceMaterials3D>().Value.Set(Left, stage.Resources.LoadAsync<Material>(Bad));
            stage.Resources.FinishAll();
            after = Seen(stage, stage.Draw());
            check(Shows(after, Red, Red, Blue), $"{path}: one that cannot be read is as if not named ({Said(after)})");
        }
        finally
        {
            files.Lay(Good, null);
            files.Lay(Bad, null);
        }
    }

    /// <summary>A bent row, its last surface given a material: it goes with its bone, and so does the one that is as it was.</summary>
    private static void Bent(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var row = Row(Plain(stage, "red", Red));
        var bent = new Mesh3D(row.Positions, row.Normals, row.Uvs, row.Indices, row.Surfaces)
        {
            Joints = new ushort[row.VertexCount * 4], Weights = [.. Enumerable.Repeat(Vector4.UnitX, row.VertexCount)],
        };
        var mesh = stage.Mesh("bent", bent);
        var things = new[] { stage.Place(mesh, new Vector3(0, -1.5f, 0)), stage.Place(mesh, new Vector3(0, -1.5f, -0.01f)) };
        things[0].Add(SurfaceMaterials3D.Of((Right, Plain(stage, "green", Green)), (Middle, stage.Resources.Add("glass", new Material { Unlit = true, Color = Blue, AlphaMode = AlphaMode3D.Blend }))));
        stage.Deformations.Bones(things[0].Id, 1)[0] = Matrix4x4.CreateTranslation(0, 1.5f, 0);
        stage.Deformations.Bones(things[1].Id, 1)[0] = Matrix4x4.Identity;
        var picture = stage.Draw(2);
        var (raised, still) = (Seen(stage, picture), Places.Select(place => Pictures.At(picture, graphics.Width, stage.PixelOf(place + new Vector3(0, -1.5f, 0.49f)))).ToArray());
        check(Shows(raised, Red, Blue, Green) && Shows(still, Red, Red, Red), $"{path}: a bent mesh's surfaces, one of them see-through, go with their bones ({Said(raised)}), and those of another of it stay ({Said(still)})");
    }

    /// <summary>A mesh of many levels under a budget, two of its surfaces given materials.</summary>
    private static void Streamed(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        stage.Renderer.GeometryBudget = 64 << 20;
        var ball = Mesh3D.Sphere(0.6f, 192, 96, Plain(stage, "red", Red));
        var balls = stage.Mesh("balls", Mesh3D.Joined([.. Places.Select(place => (ball, Transform3D.At(place)))]));
        var thing = stage.Place(balls, Vector3.Zero);
        stage.Draw(2);
        thing.Add(SurfaceMaterials3D.Of(("1", Plain(stage, "green", Green)), ("3", Plain(stage, "blue", Blue))));
        var seen = Seen(stage, stage.Draw(4));
        var streamed = stage.Renderer.Pool.Entries.Count(entry => entry is { PageCount: > 0 });
        check(streamed == 2 && Shows(seen, Green, Red, Blue), $"{path}: a streamed mesh is streamed dressed too ({streamed}, {Said(seen)})");
    }

    /// <summary>One mesh dressed in a hundred ways has its vertices once, and what nobody wears any more leaves.</summary>
    private static void ManyWays(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Ways = 100, FramesToForget = 620;
        using var stage = Dark(graphics, files, path);
        var mesh = stage.Mesh("balls", Mesh3D.Joined((Mesh3D.Sphere(0.4f, 32, 16), Transform3D.At(-0.5f, 0, 0)), (Mesh3D.Sphere(0.4f, 32, 16), Transform3D.At(0.5f, 0, 0))));
        var first = stage.Place(mesh, Vector3.Zero);
        stage.Draw();
        var pool = stage.Renderer.Pool;
        long Vertices() => pool.Vertices.Count;
        long Words() => pool.MeshletData.Count;
        var (vertices, words) = (Vertices(), Words());
        var things = new List<Entity>();
        for (var way = 0; way < Ways; way++)
        {
            things.Add(stage.Place(mesh, new Vector3(way % 10 - 5, way / 10 - 5, -8)));
            things[^1].Add(SurfaceMaterials3D.Of(("1", Plain(stage, $"way {way}", new Vector4(way / (float)Ways, 1, 0, 1)))));
        }
        stage.Draw();
        check(Vertices() == vertices && Words() == words, $"{path}: a mesh dressed in {Ways} ways has its vertices and triangles once ({vertices} and {words}, {Vertices()} and {Words()})");
        check(pool.Entries.Count(entry => entry is { IsDressed: true }) == Ways, $"{path}: and meshlets for each way");
        foreach (var thing in things) thing.Despawn();
        stage.Draw();
        check(pool.Entries.Count(entry => entry is { IsDressed: true }) == Ways, $"{path}: those are kept for a while, for what is put on again");
        stage.Draw(FramesToForget);
        check(pool.Entries.Count(entry => entry is not null) == 1 && Vertices() == vertices && first.IsAlive, $"{path}: and leave when nobody has worn them for long ({pool.Entries.Count(entry => entry is not null)})");
        stage.Resources.Release(mesh);
        stage.Draw();
        check(Vertices() == 0 && Words() == 0, $"{path}: with the mesh all of it goes ({Vertices()}, {Words()})");
    }

    /// <summary>A material changed so that it is laid out otherwise has only what wears it laid out again.</summary>
    private static void Laid(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var mesh = stage.Mesh("row", Row(Plain(stage, "red", Red)));
        var changing = new Material { Name = "changing", Color = Green, Unlit = true };
        var changed = stage.Resources.Add("changing", changing);
        stage.Place(mesh, Vector3.Zero).Add(SurfaceMaterials3D.Of((Left, changed)));
        stage.Place(mesh, new Vector3(0, 1.5f, 0)).Add(SurfaceMaterials3D.Of((Left, Plain(stage, "blue", Blue))));
        stage.Draw();
        var pool = stage.Renderer.Pool;
        var before = pool.Entries.Where(entry => entry is not null).ToArray();
        changing.AlphaMode = AlphaMode3D.Blend;
        changing.Changed();
        var seen = Seen(stage, stage.Draw(2));
        var stayed = before.Count(pool.Entries.Contains);
        check(Shows(seen, Green, Red, Red) && stayed == before.Length - 1, $"{path}: a surface's material made see-through has that thing alone laid out again ({Said(seen)}, {stayed} of {before.Length} stay)");
    }

    /// <summary>Light gathered from everywhere: a mesh dressed in many ways has one distance field, and each way throws back its own colours.</summary>
    private static void Gathered(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Ways = 12;
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.World.Spawn(new GlobalIllumination3D());
        var white = Lighting.Matte(stage, "white", White);
        var mesh = stage.Mesh("row", Row(white));
        stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(6, 0.2f, 6), white)), new Vector3(0, -1, 0));
        var first = stage.Place(mesh, Vector3.Zero);
        GlobalIllumination.AwaitFields(stage);
        var gi = stage.Renderer.Gi!;
        var voxels = gi.Fields.PackedVoxels;
        for (var way = 0; way < Ways; way++)
            stage.Place(mesh, new Vector3(0, way * 1.5f, -3)).Add(SurfaceMaterials3D.Of((Left, Lighting.Matte(stage, $"way {way}", new Vector4(way / (float)Ways, 0, 0, 1)))));
        GlobalIllumination.AwaitFields(stage);
        stage.Draw(2);
        var dressed = stage.Renderer.Pool.Entries.Where(entry => entry is { IsDressed: true }).Select(entry => entry!.Index).ToArray();
        check(voxels > 0 && gi.Fields.PackedVoxels == voxels, $"{path}: a mesh dressed in {Ways} ways has one field in the atlas ({voxels} voxels, {gi.Fields.PackedVoxels})");
        check(dressed.Length == Ways && dressed.Select(at => gi.Fields.MaterialOf(at, 0)).Distinct().Count() == Ways && dressed.All(at => gi.Fields.MaterialOf(at, 1) == gi.Fields.MaterialOf(dressed[0], 1)),
              $"{path}: in which each way has its own material on the surface given one, and the mesh's on the rest");
        first.Despawn();
        stage.Resources.Release(mesh);
        GlobalIllumination.AwaitFields(stage);
        stage.Draw(2);
        check(gi.Fields.PackedVoxels < voxels, $"{path}: and the field goes with the mesh ({gi.Fields.PackedVoxels} of {voxels})");
    }

    /// <summary>A surface given a material that glows lights what is beside it, and no longer once it is taken away.</summary>
    private static void Glowing(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Settling = 60;
        using var stage = Lighting.Lit(graphics, files, path, out _);
        stage.World.Spawn(new GlobalIllumination3D());
        var white = Lighting.Matte(stage, "white", White);
        stage.Place(stage.Mesh("floor", Mesh3D.Box(new Vector3(6, 0.2f, 6), white)), new Vector3(0, -0.8f, 0));
        var row = stage.Place(stage.Mesh("row", Row(white)), Vector3.Zero);
        GlobalIllumination.AwaitFields(stage);
        float Floor(byte[] picture, float across)
        {
            var (r, g, b) = Pictures.At(picture, graphics.Width, stage.PixelOf(new Vector3(across, -0.7f, 0.9f)));
            return (Lighting.Decoded(r / 255f) + Lighting.Decoded(g / 255f) + Lighting.Decoded(b / 255f)) / 3;
        }
        var glows = stage.Renderer.Gi!.Fields.Glows;
        var plain = stage.Draw(2);
        check(glows.Parts.Count == 0, $"{path}: nothing glows of a row that has only its own material ({glows.Parts.Count} parts)");
        row.Add(SurfaceMaterials3D.Of((Right, PictureEffects.Glowing(stage, "glowing", 400))));
        GlobalIllumination.AwaitFields(stage);
        var lit = stage.Draw(Settling);
        var (near, far, before) = (Floor(lit, Places[2].X), Floor(lit, Places[0].X), Floor(plain, Places[2].X));
        check(glows.Parts.Count > 0 && near > before + 0.02f && near > far * 1.5f,
              $"{path}: the surface made to glow lights the floor before it ({before:0.000}, then {near:0.000}, {far:0.000} at the other end, {glows.Parts.Count} parts)");
        row.Remove<SurfaceMaterials3D>();
        GlobalIllumination.AwaitFields(stage);
        stage.Draw(2);
        check(glows.Parts.Count == 0, $"{path}: and nothing glows once it is taken away ({glows.Parts.Count} parts)");
    }

    /// <summary>Paths meet the material a surface is given.</summary>
    private static void Traced(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const float Nits = 100;
        using var stage = PictureEffects.Linear(graphics, files, path, out _, out var target);
        var black = stage.Resources.Add("black", new Material { Color = new Vector4(0, 0, 0, 1), Specular = 0 });
        stage.Place(stage.Mesh("row", Row(black)), Vector3.Zero).Add(SurfaceMaterials3D.Of((Right, PictureEffects.Glowing(stage, "glowing", Nits))));
        stage.Camera.Add(new PathTracing3D { Samples = 16, Bounces = 1, PathsAFrame = int.MaxValue });
        var picture = PathTracing.Traced(stage, target, Nits);
        var seen = Places.Select(place => PathTracing.Around(picture, graphics.Width, stage.PixelOf(place + new Vector3(0, 0, 0.5f)))).ToArray();
        check(seen[2] > Nits * 0.9f && seen[0] < 1 && seen[1] < Nits * 0.1f, $"{path}: paths see the surface that was made to glow, and only it ({string.Join(", ", seen)})");
        graphics.Device.Destroy(target);
    }

    /// <summary>A decal for characters lies on a bent card's surface that was given a material.</summary>
    private static void Stamped(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        foreach (var chunk in stage.World.Entities.Query<Environment3D>()) chunk.Column<Environment3D>(0)[0].AmbientIntensity = 1;
        var row = Row(Lighting.Matte(stage, "dark", new Vector4(0, 0, 0, 1)));
        var bent = new Mesh3D(row.Positions, row.Normals, row.Uvs, row.Indices, row.Surfaces)
        {
            Joints = new ushort[row.VertexCount * 4], Weights = [.. Enumerable.Repeat(Vector4.UnitX, row.VertexCount)],
        };
        var thing = stage.Place(stage.Mesh("bent", bent), Vector3.Zero);
        stage.Deformations.Bones(thing.Id, 1)[0] = Matrix4x4.Identity;
        thing.Add(SurfaceMaterials3D.Of((Middle, Lighting.Matte(stage, "green", Green))));
        stage.World.Spawn(new Transform3D { Position = new Vector3(0, 0, 0.55f), Scale = new Vector3(0.5f) }, new Decal3D { Tint = new Color(1, 0, 0, 1), Targets = DecalTargets3D.Characters });
        stage.Draw(2);
        var picture = SurfaceShaders.Draw(stage);
        var (under, beside) = (SurfaceShaders.Around(stage, picture, new Vector3(0, 0, 0.5f)), SurfaceShaders.Around(stage, picture, new Vector3(0.4f, 0.4f, 0.5f)));
        check(under.X > 0.8f && under.Y < 0.2f && beside.Y > 0.8f, $"{path}: a decal lies on a bent surface given a material ({SurfaceShaders.Said(under)}, beside it {SurfaceShaders.Said(beside)})");
    }

    /// <summary>A ray says which surface it met, and goes by the sides its material shows.</summary>
    private static void Met(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = Dark(graphics, files, path);
        var thing = stage.Place(stage.Mesh("row", Row(Plain(stage, "red", Red))), Vector3.Zero);
        var picker = new Picker3D(stage.Resources);
        Picked3D? At(int place) => picker.PickAt(stage.World, Places[place] + new Vector3(0, 0, 5), -Vector3.UnitZ);
        check(At(0)?.Surface == Left && At(1)?.Surface == Middle && At(2)?.Surface.ToString() == Right, "a ray says which surface it met, by its name or its number");
        thing.Add(SurfaceMaterials3D.Of((Middle, stage.Resources.Add("inside", new Material { Cull = Cull3D.Front }))));
        check(At(1) is { } inner && MathF.Abs(inner.Point.Z + 0.5f) < 0.01f && At(0) is { } outer && MathF.Abs(outer.Point.Z - 0.5f) < 0.01f,
              $"a surface given a material that shows only the insides is met on them ({At(1)?.Point}, {At(0)?.Point})");
    }

    /// <summary>A scene has the surfaces by their names, and gives them back.</summary>
    private static void FromScene(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        // An application makes its device itself, and does so once for the path the others are drawn by.
        if (path != GeometryPath3D.Compute) return;
        var folder = Path.Combine(Path.GetTempPath(), $"fluxion-3d-surfaces-{graphics.Device.Backend}");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer3D"]}}""");
        File.WriteAllText(Path.Combine(folder, "paint.mat3d"), """{ "albedo_color": [0, 1, 0, 1] }""");
        try
        {
            using var application = new GameApplication(new GameApplicationOptions
            {
                // Vulkan has no device in software.
                Backend = Fluxion.Platform.Backend.None, GraphicsBackend = graphics.Device.Backend, SoftwareCapture = graphics.Device.Backend != Backend.Vulkan, CapturePath = Path.Combine(folder, "frame.png"),
                Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer3D"], ShowConsole = false,
            });
            application.Files.Assets.EnsureId("res://paint.mat3d");
            var paint = application.Resources.Load<Material>("res://paint.mat3d");
            using var world = new GameWorld(new FrameTime(1f / 60));
            application.Plugins.AddSystemsTo(world);
            var thing = world.Spawn(Transform3D.At(0, 0, 0), SurfaceMaterials3D.Of(("Ablak üveg", paint), ("2", paint)));
            thing.Name = "thing";
            var saved = Scene.Save(world, new SceneSaveOptions { Resources = application.Resources });
            var text = Encoding.UTF8.GetString(saved);
            using var again = new GameWorld(new FrameTime(1f / 60));
            application.Plugins.AddSystemsTo(again);
            Scene.Load(again, saved, new SceneLoadOptions { Files = application.Files, Resources = application.Resources });
            var read = again.FindByName("thing").Get<SurfaceMaterials3D>().Value;
            check(read.Of("Ablak üveg") == paint && read.Of("2") == paint && read.Of("1").IsNone && text.Contains("\"surfaces\"") && text.Contains("\"surface\""), $"a scene keeps which surface has which material: {text}");
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }
}
