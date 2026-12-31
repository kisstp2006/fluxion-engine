// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Spatial;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>Things that have something otherwise than the material they share with others: its colour, the light it gives out, how much of it is seen, and the values of its shader; over
/// the materials of single surfaces; following the material as it changes; and nothing kept of those that are gone.</summary>
static class OwnValues
{
    private const int Lamps = 10;
    private static readonly Vector4 Red = new(1, 0, 0, 1), Green = new(0, 1, 0, 1), Blue = new(0, 0, 1, 1), White = Vector4.One, Black = new(0, 0, 0, 1);
    private static readonly Color RedOnly = new(1, 0, 0), GreenOnly = new(0, 1, 0);

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        OneLamp(graphics, files, path, check);
        Tinted(graphics, files, path, check);
        OnSurfaces(graphics, files, path, check);
        OfShaders(graphics, files, path, check);
        InTheBlend(graphics, files, path, check);
        GivenBack(graphics, files, path, check);
        if (path == GeometryPath3D.Compute) InScenes(check);
    }

    private static Entity[] Boxes(Stage stage, int count, Handle<Material> material)
    {
        var box = stage.Mesh("box", Mesh3D.Box(new Vector3(0.3f), material));
        return [.. Enumerable.Range(0, count).Select(at => stage.Place(box, PlaceOf(at, count)))];
    }

    private static Vector3 PlaceOf(int at, int count) => new((at - (count - 1) / 2f) * 0.4f, 0, 0);

    private static bool Shows(Stage stage, byte[] picture, ReadOnlySpan<Vector4> colours, out string said)
    {
        var texts = new List<string>();
        var isRight = true;
        for (var at = 0; at < colours.Length; at++)
        {
            var seen = Pictures.At(picture, stage.Graphics.Width, stage.PixelOf(PlaceOf(at, colours.Length) + new Vector3(0, 0, 0.15f)));
            isRight &= Pictures.Near(seen, (int)(colours[at].X * 255), (int)(colours[at].Y * 255), (int)(colours[at].Z * 255));
            texts.Add(seen.ToString());
        }
        said = string.Join(", ", texts);
        return isRight;
    }

    private static void OneLamp(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Lit = 6;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var lamps = Boxes(stage, Lamps, stage.Resources.Add("glass", new Material { Name = "glass", Color = Black, Roughness = 1 }));
        var colours = Enumerable.Repeat(Black, Lamps).ToArray();
        check(Shows(stage, stage.Draw(), colours, out var said), $"{path}: ten lamps of one material are dark ({said})");
        var rows = stage.Renderer.Materials.MaterialCount;
        lamps[Lit].Add(new MaterialValues3D { EmissionColor = GreenOnly, EmissionLuminance = 1 });
        colours[Lit] = Green;
        check(Shows(stage, stage.Draw(), colours, out said), $"{path}: one of them alone glows ({said})");
        check(stage.Renderer.Materials.MaterialCount == rows + 1, $"{path}: which takes one more row among the materials");
        lamps[Lit].Get<MaterialValues3D>().Value.EmissionLuminance = 0;
        colours[Lit] = Black;
        check(Shows(stage, stage.Draw(), colours, out said), $"{path}: and is put out ({said})");
    }

    private static void Tinted(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var shared = new Material { Name = "shared", Color = White, Unlit = true };
        var things = Boxes(stage, 3, stage.Resources.Add("shared", shared));
        void Expect(string what, params Vector4[] colours) => check(Shows(stage, stage.Draw(), colours, out var said), $"{path}: {what} ({said})");
        things[1].Add(new MaterialValues3D { Tint = RedOnly });
        Expect("one of three things has another colour", White, Red, White);
        things[1].Get<MaterialValues3D>().Value.Tint = GreenOnly;
        things[2].Add(new MaterialValues3D { Tint = RedOnly });
        Expect("the colour changed, and another's", White, Green, Red);
        shared.Color = new Vector4(1, 1, 0, 1);
        shared.Changed();
        Expect("the shared material changed goes on under them", new(1, 1, 0, 1), Green, Red);
        things[1].Remove<MaterialValues3D>();
        things[0].Add(new Material3D { Material = stage.Resources.Add("blue", new Material { Name = "blue", Color = Blue, Unlit = true }) });
        things[0].Add(new MaterialValues3D());
        Expect("the values taken off, and values that change nothing over a material that is worn over the mesh", Blue, new(1, 1, 0, 1), Red);
        things[0].Get<MaterialValues3D>().Value.Tint = RedOnly;
        Expect("times the colour of a worn material", Black, new(1, 1, 0, 1), Red);
    }

    /// <summary>A thing with three surfaces of two materials, one of them given to a single surface.</summary>
    private static void OnSurfaces(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        Handle<Material> Plain(string name, Vector4 colour) => stage.Resources.Add(name, new Material { Name = name, Color = colour, Unlit = true });
        var (own, given) = (Plain("own", White), Plain("given", new(1, 1, 0, 1)));
        var box = Mesh3D.Box(new Vector3(0.3f), own);
        var row = stage.Mesh("row", Mesh3D.Joined([.. Enumerable.Range(0, 3).Select(at => (box, Transform3D.At(PlaceOf(at, 3))))]));
        var thing = stage.Place(row, Vector3.Zero);
        thing.Add(SurfaceMaterials3D.Of(("2", given)));
        thing.Add(new MaterialValues3D { Tint = new Color(0, 1, 1) });
        check(Shows(stage, stage.Draw(), [new(0, 1, 1, 1), Green, new(0, 1, 1, 1)], out var said), $"{path}: over the materials of single surfaces each keeps its own ({said})");
        thing.Get<SurfaceMaterials3D>().Value.Set("2", default);
        check(Shows(stage, stage.Draw(), [new(0, 1, 1, 1), new(0, 1, 1, 1), new(0, 1, 1, 1)], out said), $"{path}: and the one given none is as the others ({said})");
        thing.Remove<MaterialValues3D>();
        check(Shows(stage, stage.Draw(), [White, White, White], out said), $"{path}: all as it was made ({said})");
    }

    private static void OfShaders(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const string Painted = "uniform Look : 3 {\n    vec4 paint = vec4(0.0, 0.0, 1.0, 1.0);\n}\n\nfragment {\n    ALBEDO = paint.rgb;\n}\n";
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var painted = new Material { Name = "painted", Unlit = true, Surface = stage.Resources.Add("painted", SurfaceShader3D.Read("painted", Painted)) };
        var things = Boxes(stage, 3, stage.Resources.Add("painted", painted));
        void Expect(string what, params Vector4[] colours) => check(Shows(stage, stage.Draw(), colours, out var said), $"{path}: {what} ({said})");
        Expect("the shader's own value", Blue, Blue, Blue);
        var values = new MaterialValues3D();
        check(values.Values.Set("paint", Red) && values.Values.Of("paint") == Red && values.Values.Of("other") is null, "a value is given by its name");
        things[1].Add(values);
        Expect("one thing alone has another value of the shader", Blue, Red, Blue);
        painted.SurfaceValues["paint"] = Green;
        painted.Changed();
        Expect("the material's value changed", Green, Red, Green);
        things[1].Get<MaterialValues3D>().Value.Values.Remove("paint");
        Expect("the thing's own taken off", Green, Green, Green);
        for (var at = 0; at < NamedValues.Most; at++) check(values.Values.Set($"value {at}", at) == at < NamedValues.Most - 1, $"as many values as can be are given, and no more ({at})");
    }

    private static void InTheBlend(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var things = Boxes(stage, 3, stage.Resources.Add("clear", new Material { Name = "clear", Color = White, Unlit = true, AlphaMode = AlphaMode3D.Blend }));
        things[1].Add(new MaterialValues3D { Tint = new Color(1, 1, 1, 0) });
        check(Shows(stage, stage.Draw(), [White, Black, White], out var said), $"{path}: one of three blended things is not seen ({said})");
    }

    /// <summary>However many come and go, no more rows are taken than there were at once.</summary>
    private static void GivenBack(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, Action<bool, string> check)
    {
        const int Rounds = 4, Things = 20;
        using var stage = SurfaceShaders.Dark(graphics, files, path);
        var shared = stage.Resources.Add("shared", new Material { Name = "shared", Color = White, Unlit = true });
        var box = stage.Mesh("box", Mesh3D.Box(new Vector3(0.3f), shared));
        var most = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var colour = round % 2 == 0 ? RedOnly : GreenOnly;
            var things = Enumerable.Range(0, Things).Select(at => stage.Place(box, PlaceOf(at % 3, 3))).ToArray();
            foreach (var thing in things) thing.Add(new MaterialValues3D { Tint = colour });
            var expected = round % 2 == 0 ? Red : Green;
            check(Shows(stage, stage.Draw(), [expected, expected, expected], out var said), $"{path}: things that came in round {round} have their own colour ({said})");
            foreach (var thing in things) thing.Despawn();
            stage.Draw(2);
            if (round == 0) most = stage.Renderer.Materials.MaterialCount;
        }
        check(stage.Renderer.Materials.MaterialCount == most, $"{path}: the rows of those that are gone are taken again ({most}, {stage.Renderer.Materials.MaterialCount})");
    }

    private static void InScenes(Action<bool, string> check)
    {
        using var world = new GameWorld(new FrameTime(1f / 60));
        var values = new MaterialValues3D { Tint = RedOnly, EmissionLuminance = 40 };
        values.Values.Set("how wet", 0.5f);
        world.Spawn(Transform3D.At(0, 0, 0), values).Name = "lamp";
        var saved = Scene.Save(world, new SceneSaveOptions());
        using var again = new GameWorld(new FrameTime(1f / 60));
        Scene.Load(again, saved, new SceneLoadOptions());
        var read = again.FindByName("lamp").Get<MaterialValues3D>().Value;
        check(read.Tint == RedOnly && read.EmissionLuminance == 40 && read.EmissionScale == 1 && read.Values.Of("how wet")?.X == 0.5f, $"a scene keeps the values of a thing by their names ({Encoding.UTF8.GetString(saved)})");
    }
}
