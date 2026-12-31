// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Renderer2D;
using Fluxion.Rhi;

/// <summary>Materials of the 2D world: what their files say, what a tint, a blend and a filter do, and shaders of the game's over sprites, letters and
/// tiles, with values and pictures of their own, reading the screen, moving corners, changed while they are drawn, and what is wrong in one.</summary>
static class Materials2D
{
    private const uint Width = 64, Height = 64;
    private const int Near = 2;

    private const string Waves = """
        uniform Look : 3 {
            [[range(0, 1), name("Strength")]] float strength = 0.5;
            // What it is mixed with.
            [[colour]] vec3 paint = vec3(0.0, 0.0, 1.0);
        }
        [[numbers]] texture2d pattern;

        fragment {
            vec4 own = sample(TEXTURE, UV) * COLOR;
            target = vec4(mix(own.rgb, paint, strength) * sample(pattern, BOX_UV).r, own.a);
        }
        """;
    private const string Places = "fragment {\n    target = vec4(BOX_UV, WORLD_POSITION.x / 64.0, 1.0);\n}\n";
    private const string Views = "fragment {\n    target = vec4(VIEW_UV, REGION.z * step(0.0, TIME) * step(SCREEN_PIXEL_SIZE.x, 0.016), 1.0);\n}\n";
    private const string Invert = "fragment {\n    target = vec4(vec3(1.0) - sample(SCREEN_TEXTURE, SCREEN_UV).rgb, 1.0);\n}\n";
    private const string Moved = "[[reach(40)]]\nvertex {\n    VERTEX.x += 40.0;\n}\nfragment {\n    target = COLOR;\n}\n";
    private const string Half = "fragment {\n    target = vec4(COLOR.rgb, 0.5);\n}\n";
    private const string Broken = "fragment {\n    target = vec3(1.0);\n}\n";

    internal sealed class Said : LogWriter
    {
        public readonly List<string> All = [];
        public override void Write(in LogEntry entry)
        {
            if (entry.Level is LogLevel.Warning or LogLevel.Error) All.Add(entry.Text);
        }
        public bool Has(string text) => All.Exists(one => one.Contains(text, StringComparison.Ordinal));
    }

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        Reading(check);
        var said = new Said();
        Log.AddWriter(said);
        try
        {
            using var stage = new Stage(application);
            Files(stage, said, check);
            Plain(stage, check);
            Shaded(stage, check);
            Screen(stage, check);
            Corners(stage, check);
            LettersAndTiles(stage, check);
            Alone(stage, check);
            Followed(stage, said, check);
            OfNodes(stage, said, check);
            Quiet(stage, check);
        }
        finally
        {
            Log.RemoveWriter(said);
        }
    }

    private static void Reading(Action<bool, string> check)
    {
        var waves = Shader2D.Read("waves", Waves);
        check(waves is { Problem: null, ReadsPicture: true, ReadsScreen: false, ReadsColor: true, ReadsTime: false, Reach: 0, Pictures: [{ Name: "pattern" }] }
              && waves.Values is [{ Name: "strength", Default.X: 0.5f }, { Name: "paint", Count: 3 }], $"a 2D shader has values and pictures of its own: {waves.Problem}");
        check(Shader2D.Read("template", Shader2D.Kind.Template).Problem is null, "a new one reads");
        check(Shader2D.Read("moved", Moved) is { Problem: null, Reach: 40 } && float.IsPositiveInfinity(Shader2D.Read("anywhere", Moved[Moved.IndexOf("vertex", StringComparison.Ordinal)..]).Reach),
              "one that moves corners says how far, or goes anywhere");
        check(Shader2D.Read("inverts", Invert) is { Problem: null, ReadsScreen: true }, "one that reads the screen says so");
        foreach (var (what, text, expected) in ((string, string, string)[])
                 [("a mistake", Broken, "2:14:"), ("no fragment stage", "float one() {\n    return 1.0;\n}\n", "1:1: there is no fragment stage"),
                  ("the surface of a 3D shader", "fragment {\n    ALBEDO = vec3(1.0);\n}\n", "2:5:")])
            check(Shader2D.Read(what, text).Problem?.StartsWith(expected, StringComparison.Ordinal) == true, $"{what} is said where it is: {Shader2D.Read(what, text).Problem}");
    }

    /// <summary>A world drawn into a small picture, a unit a pixel, and the project its files are in.</summary>
    internal sealed class Stage : IDisposable
    {
        private readonly GameApplication _application;
        private readonly GraphicsDevice _graphics;
        private readonly Texture _picture;
        private readonly byte[] _pixels = new byte[Width * Height * 4];

        public Stage(GameApplication application)
        {
            (_application, _graphics) = (application, application.Graphics!);
            Service = application.Plugins.Service<Graphics2D>();
            _picture = _graphics.CreatePicture(Width, Height, "2D materials");
            // Red on its left, green on its right; and a pattern, half of it as bright.
            Write("halves.png", Fluxion.Image.Image.EncodePng([255, 0, 0, 255, 255, 0, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255], 4, 1));
            Write("pattern.png", Fluxion.Image.Image.EncodePng([255, 255, 255, 255, 255, 255, 255, 255, 128, 128, 128, 255, 128, 128, 128, 255], 4, 1));
            World = Fresh();
        }

        public Graphics2D Service { get; }
        public GameWorld World { get; private set; }
        public SpriteRendererStats Stats => Service.Renderer!.Stats;

        public GameWorld Fresh()
        {
            World = new GameWorld(new Fluxion.Core.Time.FrameTime(1f / 60));
            Camera = default;
            World.ModuleOrAdd<Scene2D>().ClearColor = new Color(0.2f, 0.4f, 0.6f);
            return World;
        }

        public string Write(string name, byte[] bytes)
        {
            File.WriteAllBytes(Path.Combine(_application.Files.ProjectRoot, name), bytes);
            return IdOf(name);
        }

        public string IdOf(string name) => _application.Files.Assets.EnsureId($"res://{name}").ToString();

        public string Write(string name, string text) => Write(name, System.Text.Encoding.UTF8.GetBytes(text));

        /// <summary>Lays a text over a file, as a tool does with what is not saved.</summary>
        public void Lay(string name, string text) => LayBytes(name, System.Text.Encoding.UTF8.GetBytes(text));

        public void LayBytes(string name, byte[]? bytes) => _application.Files.Lay($"res://{name}", bytes);

        public bool IsSame(Handle<Shader2D> one, Handle<Shader2D> other) => ReferenceEquals(_application.Resources.Get(one), _application.Resources.Get(other));

        public Material2D MaterialOf(Handle<Material2D> handle) => _application.Resources.Get(handle)!;

        public Handle<Material2D> Load(string name)
        {
            var handle = Service.LoadMaterial($"res://{name}");
            _application.Resources.FinishAll();
            return handle;
        }

        public void FinishAll() => _application.Resources.FinishAll();

        public void Reload(string name)
        {
            _application.Resources.Reload([$"res://{name}"]);
            _application.Resources.FinishAll();
        }

        public Handle<Material2D> Of(string name, Material2D material, string? shader = null)
        {
            if (shader is not null) material.Shader = Service.AddShader(name, shader);
            return Service.AddMaterial(name, material);
        }

        public TextureId Picture(string name, TextureFilter filter) => Service.Textures.Load(_application.Files.Assets.EnsureId($"res://{name}"), filter, TextureWrap.Clamp);

        public Entity Sprite(float x, float y, float side, Sprite2D sprite) => World.Spawn(Transform2D.At(x, y), sprite with { Width = side, Height = side, PivotX = 0, PivotY = 0 });

        /// <summary>Whose passes are drawn over the world.</summary>
        public Entity Camera { get; set; }

        public void Draw() => Service.Renderer!.Render(World, View2D.Screen(Width, Height), new RenderTarget(default, _picture, Width, Height, Color4.Black), Camera);

        /// <summary>Draws and reads the picture.</summary>
        public void Show()
        {
            Draw();
            _graphics.Device.ReadTexture(_picture, _pixels);
        }

        public (int Red, int Green, int Blue) At(int x, int y)
        {
            var at = (y * (int)Width + x) * 4;
            return (_pixels[at], _pixels[at + 1], _pixels[at + 2]);
        }

        public bool Is(int x, int y, int red, int green, int blue) =>
            At(x, y) is var seen && Math.Abs(seen.Red - red) <= Near && Math.Abs(seen.Green - green) <= Near && Math.Abs(seen.Blue - blue) <= Near;

        public void Dispose() => _graphics.Device.Destroy(_picture);
    }

    private static void Files(Stage stage, Said said, Action<bool, string> check)
    {
        var shader = stage.Write("waves.shader2d", Waves);
        var pattern = stage.IdOf("pattern.png");
        var below = stage.Write("below.mat2d", $$"""{ "shader": "{{shader}}", "shader_values": { "strength": 0.25, "pattern": "{{pattern}}" }, "tint": [1, 0.5, 0.5, 1], "blend": "additive" }""");
        stage.Write("above.mat2d", $$"""{ "base": "{{below}}", "shader_values": { "strength": 0.75 }, "blend": "own", "texture_filter": "nearest", "glow": 1 }""");
        var above = stage.MaterialOf(stage.Load("above.mat2d"));
        check(above is { Blend: MaterialBlend2D.Own, TextureFilter: PictureFilter.Nearest, Tint.G: 0.5f, Name: "above" } && !above.Shader.IsNone && above.ShaderValues["strength"].X == 0.75f
              && !above.ShaderPictures["pattern"].IsNone, "a material goes on from another, its shader's values one by one");
        check(said.Has("above.mat2d") && said.Has("glow"), $"a key it has not is said: {string.Join(" | ", said.All)}");
        stage.Write("lost.mat2d", """{ "shader": "uid://00000000-0000-4000-8000-0000000000aa", "shader_values": { "pattern": "uid://00000000-0000-4000-8000-0000000000ab" }, "tint": [0, 1, 0, 1] }""");
        var lost = stage.Load("lost.mat2d");
        check(stage.MaterialOf(lost) is { Shader.IsNone: true, ShaderPictures.Count: 0 } && said.Has("0000000000aa") && said.Has("0000000000ab"), "a shader and a picture that are not there are said and left out");
        stage.Sprite(0, 0, 64, new Sprite2D { Material = lost });
        stage.Show();
        check(stage.Is(32, 32, 0, 255, 0), $"and the rest of it is drawn: {stage.At(32, 32)}");
    }

    private static void Plain(Stage stage, Action<bool, string> check)
    {
        stage.Fresh();
        var warm = stage.Of("warm", new Material2D { Tint = new Color(1, 0.5f, 0.5f) });
        var cold = stage.Of("cold", new Material2D { Tint = new Color(0.5f, 0.5f, 1) });
        for (var at = 0; at < 3; at++) stage.Sprite(at * 20, 0, 20, new Sprite2D { Tint = new Color(1, 1, 0.5f), Material = at switch { 0 => warm, 1 => cold, _ => default } });
        stage.Show();
        check(stage.Is(10, 10, 255, 128, 64) && stage.Is(30, 10, 128, 128, 128) && stage.Is(50, 10, 255, 255, 128), $"a material's tint times the sprite's: {stage.At(10, 10)} {stage.At(30, 10)} {stage.At(50, 10)}");
        check(stage.Stats.DrawCalls == 1, $"and all of them are one draw still: {stage.Stats.DrawCalls}");

        stage.Fresh();
        var added = stage.Of("added", new Material2D { Blend = MaterialBlend2D.Additive });
        var times = stage.Of("times", new Material2D { Blend = MaterialBlend2D.Multiply });
        stage.Sprite(0, 0, 20, new Sprite2D { Tint = new Color(0.2f, 0.2f, 0.2f), Material = added });
        stage.Sprite(20, 0, 20, new Sprite2D { Tint = new Color(0.5f, 0.5f, 0.5f), Material = times });
        stage.Sprite(40, 0, 20, new Sprite2D { Tint = new Color(0.2f, 0.2f, 0.2f), Blend = SpriteBlend.Additive, Material = stage.Of("none", new Material2D()) });
        stage.Show();
        check(stage.Is(10, 10, 102, 153, 204) && stage.Is(30, 10, 26, 51, 77) && stage.Is(50, 10, 102, 153, 204), $"it is laid over what is there as the material says, and else as the sprite does: {stage.At(10, 10)} {stage.At(30, 10)} {stage.At(50, 10)}");

        stage.Fresh();
        var halves = stage.Picture("halves.png", TextureFilter.Linear);
        stage.Sprite(0, 0, 32, new Sprite2D { Texture = halves });
        stage.Sprite(32, 0, 32, new Sprite2D { Texture = halves, Material = stage.Of("sharp", new Material2D { TextureFilter = PictureFilter.Nearest }) });
        stage.Show();
        check(stage.At(15, 10) is { Green: > 20 and < 235 } && stage.Is(47, 10, 255, 0, 0) && stage.Is(48, 10, 0, 255, 0), $"its pictures are read as the material says: {stage.At(15, 10)} {stage.At(47, 10)}");
    }

    private static void Shaded(Stage stage, Action<bool, string> check)
    {
        stage.Fresh();
        var halves = stage.Picture("halves.png", TextureFilter.Nearest);
        var pattern = stage.Picture("pattern.png", TextureFilter.Nearest);
        var waves = stage.Of("waves", new Material2D(), Waves);
        var strong = stage.Of("strong", new Material2D { Shader = stage.MaterialOf(waves).Shader, ShaderValues = { ["strength"] = new Vector4(1), ["paint"] = new Vector4(1, 1, 0, 0) }, ShaderPictures = { ["pattern"] = pattern } });
        stage.Sprite(0, 0, 32, new Sprite2D { Texture = halves, Material = waves });
        stage.Sprite(32, 0, 32, new Sprite2D { Texture = halves, Material = strong });
        stage.Sprite(0, 32, 32, new Sprite2D { Texture = halves, Region = new Region(0.5f, 0, 1, 1), Material = stage.Of("places", new Material2D(), Places) });
        stage.Sprite(32, 32, 32, new Sprite2D { Texture = halves, Region = new Region(0.5f, 0, 0.75f, 1), Material = stage.Of("views", new Material2D(), Views) });
        stage.Show();
        check(stage.Is(8, 8, 128, 0, 128) && stage.Is(24, 8, 0, 128, 128), $"a shader draws a sprite's picture with its values as its file has them: {stage.At(8, 8)} {stage.At(24, 8)}");
        check(stage.Is(40, 8, 255, 255, 0) && stage.Is(56, 8, 128, 128, 0), $"or as the material gives them, its own picture over the whole sprite: {stage.At(40, 8)} {stage.At(56, 8)}");
        check(stage.Is(16, 48, (int)(16.5f / 32 * 255), (int)(16.5f / 32 * 255), (int)(16.5f / 64 * 255)), $"it knows where in the sprite and in the world a pixel is: {stage.At(16, 48)}");
        check(stage.Is(48, 48, (int)(48.5f / 64 * 255), (int)(48.5f / 64 * 255), 191), $"and where on the screen, and what part of its picture is shown: {stage.At(48, 48)}");
        check(stage.Stats.DrawCalls == 4, $"each a draw of its own: {stage.Stats.DrawCalls}");

        stage.MaterialOf(strong).ShaderValues["paint"] = new Vector4(0, 1, 1, 0);
        stage.MaterialOf(strong).ShaderValues["nobody"] = Vector4.One;
        stage.Show();
        check(stage.Is(40, 8, 0, 255, 255), $"what a script gives a material is seen in the next frame: {stage.At(40, 8)}");

        // The same material on neighbours is one draw; each way of laying over is the shader's as well.
        stage.Fresh();
        var half = stage.Of("half", new Material2D(), Half);
        for (var at = 0; at < 3; at++) stage.Sprite(at * 20, 0, 20, new Sprite2D { Tint = Color.White, Material = half });
        stage.Sprite(0, 20, 20, new Sprite2D { Tint = Color.Black, Material = half, Blend = SpriteBlend.Multiply });
        stage.Sprite(20, 20, 20, new Sprite2D { Tint = Color.White, Material = half, Blend = SpriteBlend.Subtractive });
        stage.Show();
        check(stage.Stats.DrawCalls == 3 && stage.Is(10, 10, 153, 179, 204), $"neighbours of one material are one draw: {stage.Stats.DrawCalls} {stage.At(10, 10)}");
        check(stage.Is(10, 30, 26, 51, 77) && stage.Is(30, 30, 0, 0, 26), $"and lie over what is there in the sprite's own way: {stage.At(10, 30)} {stage.At(30, 30)}");
    }

    private static void Screen(Stage stage, Action<bool, string> check)
    {
        stage.Fresh();
        var inverts = stage.Of("inverts", new Material2D(), Invert);
        check(stage.Service.Renderer!.ReadsTarget, "that a shader reads the screen is known before the first thing is drawn");
        stage.Sprite(0, 0, 20, new Sprite2D { Tint = Color.Red });
        stage.Sprite(0, 0, 40, new Sprite2D { Material = inverts, SortOrder = 1 });
        stage.Sprite(20, 0, 10, new Sprite2D { Tint = Color.Green, SortOrder = 2 });
        stage.Sprite(10, 0, 20, new Sprite2D { Material = inverts, SortOrder = 3 });
        stage.Show();
        check(stage.Is(5, 5, 0, 255, 255) && stage.Is(35, 5, 204, 153, 102), $"a shader reads what is drawn under its sprite: {stage.At(5, 5)} {stage.At(35, 5)}");
        check(stage.Is(15, 5, 255, 0, 0) && stage.Is(25, 5, 255, 0, 255), $"and another over it what is drawn since: {stage.At(15, 5)} {stage.At(25, 5)}");
        check(stage.Is(50, 50, 51, 102, 153), $"the rest stays as it was: {stage.At(50, 50)}");
    }

    private static void Corners(Stage stage, Action<bool, string> check)
    {
        stage.Fresh();
        var moved = stage.Of("moved", new Material2D(), Moved);
        stage.Sprite(-30, 0, 20, new Sprite2D { Tint = Color.Red, Material = moved });
        stage.Sprite(-100, 20, 20, new Sprite2D { Tint = Color.Red, Material = moved });
        stage.World.Spawn(new Transform2D { X = 50, Y = 22, ScaleX = 1, ScaleY = 1, Rotation = MathF.PI / 2 }, new Sprite2D { Width = 10, Height = 10, PivotX = 0, PivotY = 0, Tint = Color.Green, Material = moved });
        stage.Show();
        check(stage.Is(20, 10, 255, 0, 0) && stage.Is(5, 10, 51, 102, 153), $"a shader moves a sprite's corners into sight from where it is not: {stage.At(20, 10)} {stage.At(5, 10)}");
        check(stage.Is(45, 63, 0, 255, 0), $"along the sprite as that is turned: {stage.At(45, 63)}");
        check(stage.Stats.Drawn == 2, $"one farther than it reaches is left out: {stage.Stats.Drawn}");
    }

    private static void LettersAndTiles(Stage stage, Action<bool, string> check)
    {
        stage.Fresh();
        var places = stage.Service.LoadMaterial("places");
        var words = stage.World.Spawn(Transform2D.At(0, 0), new Text2D { Size = 40, Material = stage.Of("words", new Material2D(), "fragment {\n    target = vec4(0.0, 1.0, 0.0, sample(TEXTURE, UV).a);\n}\n") });
        words.SetText("■■");
        var set = stage.Service.AddTileSet("plain.tileset", """{ "fluxion_tileset": 1, "tile_size": [16, 16], "sources": [{ "id": 0, "texture": "res://halves.png" }] }""");
        var map = stage.World.Spawn(Transform2D.At(0, 48), TileMap2D.Of(default) with { Material = places });
        map.SetTile(0, 0, TileCell.At(0, 0, 0));
        map.SetTile(1, 0, TileCell.At(0, 0, 0));
        var tinted = stage.World.Spawn(Transform2D.At(32, 48), TileMap2D.Of(default) with { Tint = new Color(1, 1, 0.5f), Material = stage.Of("half blue", new Material2D { Tint = new Color(1, 0, 1) }) });
        tinted.SetTile(0, 0, TileCell.At(0, 0, 0));
        check(!set.IsNone, "a set of tiles is there");
        stage.Show();
        var green = 0;
        for (var y = 0; y < 48; y++)
            for (var x = 0; x < (int)Width; x++)
                if (stage.Is(x, y, 0, 255, 0)) green++;
        check(green > 100, $"a shader draws letters: {green} pixels are as it says");
        check(stage.Is(8, 56, 135, 135, (int)(8.5f / 64 * 255)) && stage.Is(24, 56, 135, 135, (int)(24.5f / 64 * 255)), $"and tiles, each for itself: {stage.At(8, 56)} {stage.At(24, 56)}");
        check(stage.Is(40, 56, 255, 0, 128), $"whose tint is times the material's: {stage.At(40, 56)}");
    }

    /// <summary>What one thing has otherwise than the others of its material: a colour that covers it, with a shader of its own, with one of the game's and with none, and values of the
    /// shader.</summary>
    private static void Alone(Stage stage, Action<bool, string> check)
    {
        stage.Fresh();
        var halves = stage.Picture("halves.png", TextureFilter.Nearest);
        var enemies = Enumerable.Range(0, 3).Select(at => stage.Sprite(at * 20, 0, 20, new Sprite2D { Texture = halves })).ToArray();
        enemies[1].Add(new MaterialValues2D());
        stage.Show();
        check(stage.Is(25, 10, 255, 0, 0) && stage.Is(35, 10, 0, 255, 0) && stage.Stats.DrawCalls == 1, $"a thing with nothing otherwise is drawn with the others: {stage.At(25, 10)} {stage.Stats.DrawCalls}");
        enemies[1].Get<MaterialValues2D>().Value.Cover = Color.White;
        stage.Show();
        check(stage.Is(5, 10, 255, 0, 0) && stage.Is(25, 10, 255, 255, 255) && stage.Is(35, 10, 255, 255, 255) && stage.Is(45, 10, 255, 0, 0), $"one of three flashes white: {stage.At(5, 10)} {stage.At(25, 10)} {stage.At(45, 10)}");
        enemies[1].Get<MaterialValues2D>().Value.Cover = new Color(0, 0, 1, 0.5f);
        enemies[2].Add(new MaterialValues2D { Cover = new Color(0, 0, 1, 0.5f) });
        stage.Show();
        check(stage.Is(25, 10, 128, 0, 128) && stage.Is(35, 10, 0, 128, 128) && stage.Is(45, 10, 128, 0, 128), $"or is covered by half: {stage.At(25, 10)} {stage.At(35, 10)}");
        check(stage.Stats.DrawCalls == 2, $"and those that have the same are drawn together: {stage.Stats.DrawCalls}");

        // What is not there of a picture stays so, and the way it is laid over what is there.
        stage.Fresh();
        stage.Sprite(0, 0, 20, new Sprite2D { Tint = new Color(1, 0, 0, 0.5f) }).Add(new MaterialValues2D { Cover = Color.White });
        stage.Sprite(20, 0, 20, new Sprite2D { Tint = new Color(1, 0, 0), Blend = SpriteBlend.Multiply }).Add(new MaterialValues2D { Cover = new Color(0, 1, 0) });
        stage.Show();
        check(stage.Is(10, 10, 153, 179, 204) && stage.Is(30, 10, 0, 102, 0), $"it is as see-through as it was, and laid over what is there in its own way: {stage.At(10, 10)} {stage.At(30, 10)}");

        stage.Fresh();
        var paints = stage.Of("paints", new Material2D(), "uniform Look { vec3 paint = vec3(0.0, 0.0, 1.0); }\nfragment {\n    target = vec4(paint, 1.0);\n}\n");
        var painted = Enumerable.Range(0, 3).Select(at => stage.Sprite(at * 20, 0, 20, new Sprite2D { Material = paints })).ToArray();
        var green = new MaterialValues2D();
        green.Values.Set("paint", new Vector4(0, 1, 0, 0));
        painted[1].Add(green);
        painted[2].Add(new MaterialValues2D { Cover = Color.White });
        stage.Show();
        check(stage.Is(10, 10, 0, 0, 255) && stage.Is(30, 10, 0, 255, 0) && stage.Is(50, 10, 255, 255, 255), $"over a shader of the game's too, whose values one may have otherwise: {stage.At(10, 10)} {stage.At(30, 10)} {stage.At(50, 10)}");

        stage.Fresh();
        var words = stage.World.Spawn(Transform2D.At(0, 0), new Text2D { Size = 40, Color = Color.Red }, new MaterialValues2D { Cover = Color.Green });
        words.SetText("■■");
        var map = stage.World.Spawn(Transform2D.At(0, 48), TileMap2D.Of(default) with { Tint = Color.Red });
        map.SetTile(0, 0, TileCell.At(0, 0, 0));
        map.Add(new MaterialValues2D { Cover = new Color(0, 0, 1) });
        stage.Show();
        var covered = 0;
        for (var y = 0; y < 48; y++)
            for (var x = 0; x < (int)Width; x++)
                if (stage.Is(x, y, 0, 255, 0)) covered++;
        check(covered > 100 && stage.Is(8, 56, 0, 0, 255), $"letters and tiles are covered as sprites are: {covered}, {stage.At(8, 56)}");
    }

    /// <summary>Materials made of nodes: worn as those of files, their colours as an eye sees them, and a number that is dragged compiles nothing.</summary>
    private static void OfNodes(Stage stage, Said said, Action<bool, string> check)
    {
        stage.Fresh();
        stage.IdOf("halves.png");
        string Tinted(string green) => $"""
            <materialx version="1.39">
              <sprite_picture name="own" type="color3" />
              <image name="pattern" type="float"><input name="file" type="filename" value="pattern.png" /></image>
              <multiply name="both" type="color3"><input name="in1" type="color3" nodename="own" /><input name="in2" type="float" nodename="pattern" /></multiply>
              <add name="more" type="color3"><input name="in1" type="color3" nodename="both" /><input name="in2" type="color3" value="0, {green}, 0.5" /></add>
              <sprite_surface name="end" type="surfaceshader"><input name="color" type="color3" nodename="more" /></sprite_surface>
            </materialx>
            """;
        // Its bytes are laid over what is on the disk while somebody works on it.
        void Lay(string text) => stage.Lay("made.graph2d", text);
        // A half that a graph names without a colour space is half the light, 188 on the screen.
        Lay(Tinted("0"));
        var handle = stage.Load("made.graph2d");
        var material = stage.MaterialOf(handle);
        var sprite = new Sprite2D { Texture = stage.Picture("halves.png", TextureFilter.Nearest), Material = handle };
        stage.Sprite(0, 0, 32, sprite);
        stage.Show();
        check(stage.Is(4, 16, 255, 0, 188) && stage.Is(28, 16, 0, 128, 188), $"a sprite wears nodes, over its own picture: {stage.At(4, 16)} {stage.At(28, 16)}: {string.Join(" | ", said.All)}");
        var shader = material.Shader;
        Lay(Tinted("0.25"));
        stage.Reload("made.graph2d");
        stage.Show();
        check(stage.Is(4, 16, 255, 137, 188) && ReferenceEquals(stage.MaterialOf(handle), material) && stage.IsSame(material.Shader, shader), $"a number that is dragged is seen by the same shader: {stage.At(4, 16)}");

        // Its top is the top, and time is there.
        Lay("""
            <materialx version="1.39">
              <ramptb name="down" type="color3"><input name="valuet" type="color3" value="1, 0, 0" /><input name="valueb" type="color3" value="0, 0, 1" /></ramptb>
              <time name="clock" type="float" />
              <combine3 name="moved" type="vector3"><input name="in1" type="float" nodename="clock" /></combine3>
              <clamp name="none" type="float"><input name="in" type="float" nodename="clock" /><input name="low" type="float" value="1" /><input name="high" type="float" value="1" /></clamp>
              <multiply name="both" type="color3"><input name="in1" type="color3" nodename="down" /><input name="in2" type="float" nodename="none" /></multiply>
              <sprite_surface name="end" type="surfaceshader"><input name="color" type="color3" nodename="both" /></sprite_surface>
            </materialx>
            """);
        stage.Reload("made.graph2d");
        stage.Show();
        check(stage.Is(16, 4, (int)(255 * (1 - 4.5f / 32)), 0, (int)(255 * 4.5f / 32)) && stage.Is(16, 28, (int)(255 * (1 - 28.5f / 32)), 0, (int)(255 * 28.5f / 32)), $"a fade's top is the top: {stage.At(16, 4)} {stage.At(16, 28)}");

        // A picture without an id, and one that is not there.
        said.All.Clear();
        stage.Lay("bare.graph2d", """
            <materialx version="1.39">
              <image name="a" type="color3"><input name="file" type="filename" value="nameless.png" /></image><image name="b" type="color3"><input name="file" type="filename" value="gone.png" /></image>
              <add name="both" type="color3"><input name="in1" type="color3" nodename="a" /><input name="in2" type="color3" nodename="b" /></add>
              <sprite_surface name="end" type="surfaceshader"><input name="color" type="color3" nodename="both" /></sprite_surface>
            </materialx>
            """);
        stage.LayBytes("nameless.png", Fluxion.Image.Image.EncodePng([255, 0, 0, 255], 1, 1));
        stage.Load("bare.graph2d");
        check(said.Has("could not be loaded and is ignored: it has no id yet") && said.Has("could not be loaded and is ignored: no file is at"), $"a picture that cannot be had is told with its reason: {string.Join(" | ", said.All)}");
        foreach (var laid in (string[])["made.graph2d", "bare.graph2d", "nameless.png"]) stage.LayBytes(laid, null);
    }

    private static void Followed(Stage stage, Said said, Action<bool, string> check)
    {
        stage.Fresh();
        var shader = stage.Write("followed.shader2d", "fragment {\n    target = vec4(1.0, 0.0, 0.0, 1.0);\n}\n");
        stage.Write("followed.mat2d", $$"""{ "shader": "{{shader}}" }""");
        var followed = stage.Load("followed.mat2d");
        var held = stage.MaterialOf(followed);
        stage.Sprite(0, 0, 32, new Sprite2D { Material = followed });
        stage.Show();
        check(stage.Is(16, 16, 255, 0, 0), $"a material of the project's is drawn by its shader: {stage.At(16, 16)}");
        stage.Write("followed.shader2d", "fragment {\n    target = vec4(0.0, 1.0, 0.0, 1.0);\n}\n");
        stage.Reload("followed.shader2d");
        stage.Show();
        check(stage.Is(16, 16, 0, 255, 0), $"by what its file says now: {stage.At(16, 16)}");
        stage.Write("followed.shader2d", Broken);
        stage.Reload("followed.shader2d");
        stage.Show();
        check(stage.Is(16, 16, 0, 255, 0) && said.Has("followed.shader2d:2:14:"), $"a mistake there is said, and the last good one drawn: {stage.At(16, 16)}");
        stage.Write("followed.mat2d", """{ "tint": [0, 0, 1, 1] }""");
        stage.Reload("followed.mat2d");
        stage.Show();
        check(stage.Is(16, 16, 0, 0, 255) && ReferenceEquals(stage.MaterialOf(followed), held), $"a changed material is the same one with what its file says: {stage.At(16, 16)}");
        stage.Sprite(32, 0, 32, new Sprite2D { Tint = Color.Red, Material = stage.Of("broken", new Material2D(), Broken) });
        stage.Show();
        check(stage.Is(48, 16, 255, 0, 0) && said.Has("broken:2:14:"), $"one whose shader has a mistake from the start is drawn plain: {stage.At(48, 16)}");
    }

    /// <summary>Materials of every kind take no memory of a frame.</summary>
    private static void Quiet(Stage stage, Action<bool, string> check)
    {
        const int Settle = 400, Steady = 300;
        stage.Fresh();
        string[] names = ["waves", "strong", "inverts", "moved", "half", "warm", "sharp"];
        for (var at = 0; at < 200; at++) stage.Sprite(at % 8 * 8, at / 8 % 8 * 8, 8, new Sprite2D { Material = stage.Service.LoadMaterial(names[at % names.Length]), SortOrder = at % 3 });
        var strong = stage.MaterialOf(stage.Service.LoadMaterial("strong"));
        var before = 0L;
        for (var frame = 0; frame < Settle + Steady; frame++)
        {
            if (frame == Settle) before = GC.GetAllocatedBytesForCurrentThread();
            strong.ShaderValues["strength"] = new Vector4(frame % 100 / 100f);
            _ = stage.Service.Renderer!.ReadsTarget;
            stage.Draw();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        check(allocated == 0, $"frames of materials take no memory: {allocated} bytes in {Steady} frames");
    }
}
