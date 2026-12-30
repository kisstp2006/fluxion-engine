// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Numerics;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Graphics;
using Fluxion.Core.Messages;
using Fluxion.Core.Time;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Import;
using Fluxion.Plugins.Scripting;

namespace Described
{
    public enum Mood { Calm, [FormerName("Cross")] VeryAngry }

    [Flags]
    public enum Sides { None = 0, Left = 1, FarRight = 4 }

    public struct Bounds
    {
        [Unit("m"), Range(0, 5)] public float NearEdge;
        public Mood Mood;
        public Vector2 Middle { get; set; }
    }

    public struct Wave
    {
        public int Enemies = 5;
        public List<Bounds>? Gates;
        public Color Tint = new(0, 1, 0);

        public Wave() { }
    }

    [Message] public readonly record struct Knocked(int Times);

    /// <summary>One field of each shape.</summary>
    [Category("Samples"), FormerName("Game.Everything")]
    public sealed class EveryShape : Script, IHears<Fluxion.Core.Time.Timer.Timeout>, IHears<Knocked>
    {
        /// <summary>Whether it is on.</summary>
        public bool On = true;
        [Range(1, 9, Step = 2), Category("Counts"), FormerName("Amount")] public int Count = 3;
        public byte Small;
        [Unit("s")] public double Seconds = 1.5;
        [Multiline] public string Words = "árvíz \"és\" tűr\n";
        public string? Unsaid;
        public Mood Mood = Mood.VeryAngry;
        public Sides Sides = Sides.Left | Sides.FarRight;
        public Vector3 Place = new(1, 2, 3);
        public Quaternion Turned = Quaternion.Identity;
        public Color Paint = new(1, 0.5f, 0);
        public Entity Target;
        [AssetFilter("png", "jpg")] public AssetId Picture;
        public Handle<TextResource> Notes;
        public AudioClipId Sound;
        public AudioBusId Bus;
        public Bounds Bounds = new() { NearEdge = 2, Middle = new(4, 5) };
        public List<Bounds> Several = [new() { NearEdge = 1 }];
        public float[]? Heights;
        public List<Wave> Waves = [];
        public float Farthest = float.PositiveInfinity;
        [NonSerialized] public int Hidden;

        public event Action? Opened;
        public event Action<int, List<string>>? Counted;

        public void OnMessage(in Fluxion.Core.Time.Timer.Timeout message) => Opened?.Invoke();
        public void OnMessage(in Knocked message) => Counted?.Invoke(message.Times, []);
    }

    public sealed class Throws : Script
    {
        public int Kept = 2;

        public Throws() => throw new InvalidOperationException("no luck");
    }

    public sealed class Asks(int number) : Script
    {
        public int Number = number;
    }

    [Message] public readonly record struct Rang(int Bell, EntityId Where);

    [Sends(typeof(Rang))]
    public sealed class Gate : Script
    {
        [Message] public readonly record struct Opened(float Speed, Mood Mood);

        public Component<Fluxion.Core.Time.Timer> Clock;
        [PointsAt(typeof(EveryShape))] public Entity Guard;

        /// <summary>Opens it.</summary>
        [Connectable] public void Open(int times, float speed = 1.5f, Mood mood = Mood.VeryAngry, string words = "é", Entity by = default, bool all = true) { }

        public void Hidden() { }
    }

    /// <summary>Names that ask the most of what makes a key of them: runs of capitals, numbers, one letter.</summary>
    public struct Spelt
    {
        public float HTTPPort2, Ev100Least, UVScale, MaxUV, X;
    }

    [Component(Name = "Spelling", SnakeCaseFields = true)]
    public struct Spelling
    {
        public float HTTPPort2, Ev100Least, UVScale, MaxUV, X;
        public Spelt Inside;
    }

    [Component(Name = "Plot", SnakeCaseFields = true)]
    public struct Plot
    {
        [SavedAs("left", "top"), Unit("m")] public Vector2 Corner = new(1, 2);
        public Bounds MostBounds = new() { Mood = Mood.VeryAngry };

        public Plot() { }
    }
}

/// <summary>Components and scripts as a description says them, the fields of each shape among them.</summary>
internal static class DescribedCode
{
    public static void Run()
    {
        using var scripting = new ScriptingHost();
        var heard = new Heard();
        Log.AddWriter(heard);
        var code = CodeDescription.OfLoaded(scripting, [new("Game/Door.cs", 3, 9, "CS0103: no such name", true)]);
        Program.Check(heard.Lines.Count == 0, "nobody hears what was only tried to describe it: " + string.Join("; ", heard.Lines));
        ImportSettingsCatalog.Find(typeof(ModelImportSettings))!.Read(new ModelImportSettings(), JsonElement.Parse("""{ "materials": [{}] }"""), "res://one.glb");
        Program.Check(heard.Lines is [var line] && line.Contains("res://one.glb"), "but what a file has is told, with the file: " + string.Join("; ", heard.Lines));
        Log.RemoveWriter(heard);
        ReadBack(code, scripting);
        Scripts(code);
        Components(code);
        Connections(code);
        Imports(code);
        Assets(code);
        Settings(code);
        EngineAgrees(code);
        NoThingIsANumber(code);
    }

    /// <summary>Every place of the scripting API that takes or gives a whole number of 64 bits. None of them is a thing: that is told as a handle,
    /// and in a graph no thing can be wired to a number. Whoever adds one here has made sure of it.</summary>
    private static readonly string[] LargeNumbers =
        ["Randomness.Seed(seed)", "FrameTime.Frame gives", "Uuid.A", "Uuid.B", "AudioPlayer.Voice", "AnimationPlayer.PosedLook"];

    private static void NoThingIsANumber(CodeDescription code)
    {
        const string Number = "ulong", Handle = "fx_scripting_handle";
        using var json = JsonDocument.Parse(code.ToJson());
        var api = json.RootElement.GetProperty("api");
        var (numbers, things) = (new List<string>(), 0);
        void Look(string place, JsonElement of, string key = "type")
        {
            if (!of.TryGetProperty(key, out var type)) return;
            if (type.ValueEquals(Number)) numbers.Add(place);
            else if (type.ValueEquals(Handle)) things++;
        }
        void Function(string owner, JsonElement function)
        {
            var name = owner + function.GetProperty("name").GetString();
            foreach (var parameter in Items(function, "params")) Look($"{name}({parameter.GetProperty("name").GetString()})", parameter);
            Look($"{name} gives", function, "result");
        }
        foreach (var function in Items(api, "functions")) Function("", function);
        foreach (var kind in (string[])["classes", "components", "types"])
            foreach (var part in Items(api, kind))
            {
                var name = part.GetProperty("name").GetString();
                foreach (var method in Items(part, "methods")) Function(name + ".", method);
                foreach (var field in Items(part, "fields")) Look($"{name}.{field.GetProperty("name").GetString()}", field);
            }
        foreach (var message in Items(api, "events")) Look(message.GetProperty("name").GetString() + " holds", message, "payload");
        foreach (var list in Items(api, "lists")) Look(list.GetProperty("type").GetString() + " of", list, "item");
        Program.Check(things > 100, $"things are told as handles: {things}");
        Program.Check(numbers.Except(LargeNumbers).ToList() is [], "a new large number in the scripting API, which must be no thing: " + string.Join(", ", numbers.Except(LargeNumbers)));
        Program.Check(LargeNumbers.Except(numbers).ToList() is [], "one that is known is not there any more: " + string.Join(", ", LargeNumbers.Except(numbers)));
    }

    private static IEnumerable<JsonElement> Items(JsonElement of, string key) => of.TryGetProperty(key, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : [];

    private sealed class Heard : LogWriter
    {
        public readonly List<string> Lines = [];
        public override void Write(in LogEntry entry) => Lines.Add(entry.Said);
    }

    private static void ReadBack(CodeDescription code, ScriptingHost scripting)
    {
        var folder = Directory.CreateTempSubdirectory("Fluxion descriptions ");
        try
        {
            var file = Path.Combine(folder.FullName, "code", "description.json");
            code.Write(file);
            var first = File.ReadAllBytes(file);
            CodeDescription.OfLoaded(scripting, code.Problems).Write(file);
            Program.Check(File.ReadAllBytes(file).AsSpan().SequenceEqual(first), "the same code gives the same file");
            var read = CodeDescription.Read(file);
            Program.Check(read.ToJson() == code.ToJson() && read.Problems[0] == code.Problems[0], "and it is read back as it was");
            using var json = JsonDocument.Parse(first);
            Program.Check(json.RootElement.GetProperty("api").GetProperty("functions").GetArrayLength() > 0, "the scripting API is in it as it is");
            Program.Check(Directory.GetFiles(folder.FullName, "*", SearchOption.AllDirectories).Length == 1, "nothing is left beside it");
            File.WriteAllText(file, "{ \"version\": 0 }");
            Program.Check(Refused(file), "another version is refused");
            File.WriteAllText(file, "torn {");
            Program.Check(Refused(file), "and what is no description");
        }
        finally
        {
            folder.Delete(recursive: true);
        }

        static bool Refused(string file)
        {
            try
            {
                CodeDescription.Read(file);
                return false;
            }
            catch (InvalidDataException)
            {
                return true;
            }
        }
    }

    private static void Scripts(CodeDescription code)
    {
        var every = PartOf(code, "Described.EveryShape");
        Program.Check(every is { IsScript: true, OfTheGame: false, Doc: "One field of each shape.", Category: "Samples", Fault: null } && every.FormerNames.SequenceEqual(["Game.Everything"]), "a script's own doc and category");
        Program.Check(every.Hears.SequenceEqual(["Knocked", "Timer.Timeout"]), "what it hears, by the names the API has: " + string.Join(", ", every.Hears));
        Program.Check(every.Raises is [{ Name: "Counted" } counted, { Name: "Opened", Gives: [] }]
                      && counted.Gives.SequenceEqual(["Int32", "System.Collections.Generic.List<String>"]), "what it raises: " + string.Join(", ", every.Raises.SelectMany(raised => raised.Gives)));
        (string Key, FieldShape Shape, string? Of, string? Default)[] expected =
        [
            ("On", FieldShape.Switch, "Boolean", "true"), ("Count", FieldShape.Whole, "Int32", "3"), ("Small", FieldShape.Whole, "Byte", "0"),
            ("Seconds", FieldShape.Number, "Double", "1.5"), ("Words", FieldShape.Text, "String", """
                "árvíz \"és\" tűr\n"
                """), ("Unsaid", FieldShape.Text, "String", "null"),
            ("Mood", FieldShape.Choice, "Described.Mood", "\"very_angry\""), ("Sides", FieldShape.Flags, "Described.Sides", "5"),
            ("Place", FieldShape.Vector, "System.Numerics.Vector3", "[1,2,3]"), ("Turned", FieldShape.Turn, "System.Numerics.Quaternion", "[0,0,0,1]"),
            ("Paint", FieldShape.Colour, "Fluxion.Core.Graphics.Color", """{"R":1,"G":0.5,"B":0,"A":1}"""),
            ("Target", FieldShape.Entity, "Fluxion.Core.World.Entity", "null"), ("Picture", FieldShape.Asset, "Fluxion.Core.Assets.AssetId", "null"),
            ("Notes", FieldShape.Asset, "Fluxion.Core.Resources.TextResource", "null"), ("Sound", FieldShape.Asset, "Fluxion.Plugins.Audio.AudioClipId", "null"),
            ("Bus", FieldShape.Text, "Fluxion.Plugins.Audio.AudioBusId", "\"Master\""),
            ("Bounds", FieldShape.Group, "Described.Bounds", """{"NearEdge":2,"Mood":"calm","Middle":[4,5]}"""),
            ("Several", FieldShape.List, null, """[{"NearEdge":1,"Mood":"calm","Middle":[0,0]}]"""), ("Heights", FieldShape.List, null, "null"), ("Waves", FieldShape.List, null, "[]"),
            ("Farthest", FieldShape.Number, "Single", "null"),
        ];
        Program.Check(every.Fields.Count == expected.Length, "each field a scene holds and no other");
        foreach (var (field, (key, shape, of, value)) in every.Fields.Zip(expected))
            Program.Check(field.Key == key && field.Member == key && field.Shape == shape && field.Of == of && field.Default == value, $"{key} is {shape} of {of}, {value}: {field}");

        Program.Check(Field(every, "On").Doc == "Whether it is on.", "a field's doc");
        Program.Check(Field(every, "Count") is { FormerNames: ["Amount"] } count && Said(count) == "category=Counts range.maximum=9 range.minimum=1 range.step=2", "and its hints: " + Said(Field(every, "Count")));
        Program.Check(Said(Field(every, "Words")) == "multiline=true" && Said(Field(every, "Picture")) == "assetFilter=png,jpg" && Said(Field(every, "Seconds")) == "unit=s", "of each kind");
        Program.Check(Field(every, "Mood").Choices is [{ Name: "calm", Value: 0 }, { Name: "very_angry", Value: 1, FormerNames: ["Cross"] }], "an enum's members");
        Program.Check(Field(every, "Sides").Choices.Select(choice => $"{choice.Name} {choice.Value}").SequenceEqual(["none 0", "left 1", "far_right 4"]), "and a flags enum's, with their numbers");
        Program.Check(Field(every, "Bounds").Fields is [{ Key: "NearEdge", Default: "2", Shape: FieldShape.Number } edge, { Key: "Mood", Shape: FieldShape.Choice }, { Key: "Middle", Default: "[4,5]", Shape: FieldShape.Vector }]
                      && Said(edge) == "range.maximum=5 range.minimum=0 range.step=0 unit=m", "a struct's fields inside it");
        Program.Check(Field(every, "Several").Item is { Shape: FieldShape.Group, Default: """{"NearEdge":0,"Mood":"calm","Middle":[0,0]}""", Fields: [{ Key: "NearEdge", Default: "0" }, _, _] }
                      && Field(every, "Heights").Item is { Shape: FieldShape.Number, Default: "0" }, "what a list holds, as a new item starts: " + Field(every, "Several").Item);
        var wave = Field(every, "Waves").Item!;
        Program.Check(wave is { Default: """{"Enemies":5,"Gates":null,"Tint":{"R":0,"G":1,"B":0,"A":1}}""", Fields: [{ Default: "5" }, { Default: "null" }, { Shape: FieldShape.Colour, Default: """{"R":0,"G":1,"B":0,"A":1}""" }] },
                      "with what its constructor gives it, though the list is empty: " + wave.Default);
        Program.Check(wave.Fields[1].Item is { Default: """{"NearEdge":0,"Mood":"calm","Middle":[0,0]}""" }, "and so in a list of an item's");

        Program.Check(PartOf(code, "Described.Throws") is { Fault: "its constructor threw InvalidOperationException: no luck", Fields: [{ Key: "Kept", Default: null }] }, "one that cannot be made is described without defaults");
        Program.Check(PartOf(code, "Described.Asks") is { Fault: { } asks, Fields.Count: 1 } && asks.Contains("takes arguments") && !PartOf(code, "Described.Asks").CanCreate && PartOf(code, "Described.Throws").CanCreate, "and so one that asks for arguments");
    }

    private static void Components(CodeDescription code)
    {
        var plot = PartOf(code, "Plot");
        Program.Check(plot is { IsScript: false, Fields: [{ Key: "left, top", Default: """{"left":1,"top":2}""", Shape: FieldShape.Vector } corner, { Key: "most_bounds" }] } && Said(corner) == "unit=m",
                      "a vector saved under a key for each number");
        Program.Check(Field(plot, "most_bounds").Fields.Select(field => $"{field.Key} {field.Default}").SequenceEqual(["near_edge 0", "mood \"very_angry\"", """middle {"x":0,"y":0}"""]),
                      "a struct's inside a component, keyed as a scene keys them: " + Field(plot, "most_bounds").Default);
        // A scene's keys are made as the code is compiled, a saved world's too, and a tool's as the code is read: by one rule, though it is
        // written three times.
        var spelling = PartOf(code, "Spelling");
        using var written = JsonDocument.Parse(SceneParts.Defaults("Spelling"));
        Program.Check(spelling.Fields.Select(field => field.Key).SequenceEqual(["http_port2", "ev100_least", "uv_scale", "max_uv", "x", "inside"])
                      && spelling.Fields.Select(field => field.Key).SequenceEqual(written.RootElement.EnumerateObject().Select(field => field.Name))
                      && IsKeyedAs(Field(spelling, "inside"), written.RootElement.GetProperty("inside"))
                      && SceneComponents.Find("Spelling")!.Schema!.Fields.Select(field => field.Name).SequenceEqual(spelling.Fields.Select(field => field.Key)), "names hard to spell are keyed as a scene keys them: " + written.RootElement);
    }

    private static void Connections(CodeDescription code)
    {
        var gate = PartOf(code, "Described.Gate");
        Program.Check(gate.Sends is [{ Name: "Gate.Opened", Fields: [{ Key: "Speed", Shape: FieldShape.Number }, { Key: "Mood", Shape: FieldShape.Choice }] }, { Name: "Rang", Fields: [{ Key: "Bell" }, { Shape: FieldShape.Entity }] }],
                      "the messages declared in a script and those it says it sends: " + string.Join(", ", gate.Sends));
        Program.Check(gate.Answers is [{ Name: "Open", Doc: "Opens it.", Parameters: var taken }]
                      && taken.Select(parameter => $"{parameter.Key} {parameter.Shape} {parameter.Default ?? "to be given"}")
                          .SequenceEqual(["times Whole to be given", "speed Number 1.5", "mood Choice \"very_angry\"", "words Text \"é\"", "by Entity null", "all Switch true"]),
                      "what it may be called for, with the defaults: " + string.Join(", ", gate.Answers.SelectMany(answer => answer.Parameters)));
        Program.Check(Field(gate, "Clock") is { Shape: FieldShape.Entity } clock && Said(clock) == "pointsAt=Timer" && Said(Field(gate, "Guard")) == "pointsAt=Described.EveryShape", "what a field may point at, by the name a scene gives it: " + Field(gate, "Clock"));
        var timer = PartOf(code, "Timer");
        Program.Check(timer.Sends is [{ Name: "Timer.Timeout", Fields: [] }] && timer.Answers.Single(answer => answer.Name == "Start") is { Parameters: [{ Key: "seconds", Default: "-1" }] },
                      "and so of a component: " + string.Join(", ", timer.Answers));
        Program.Check(code.EntityAnswers.Single(answer => answer.Name == "TryRename").GivesBack && !code.EntityAnswers.Single(answer => answer.Name == "SetEnabled").GivesBack, "what says how it went is told apart from what is only done");
        Program.Check(code.EntityAnswers.All(answer => answer.Name != "FindByName"), "and what only looks something up is not called when something happens");
        Program.Check(code.EntityAnswers.Any(answer => answer.Name == "Despawn") && code.Parts.SelectMany(part => part.Answers).Concat(code.EntityAnswers).SelectMany(answer => answer.Parameters).All(parameter => parameter.Shape != FieldShape.Other),
                      "and of any entity, each with a shape: " + string.Join(", ", code.Parts.SelectMany(part => part.Answers).Concat(code.EntityAnswers).Where(answer => answer.Parameters.Any(parameter => parameter.Shape == FieldShape.Other)).Select(answer => answer.Name)));
    }

    private static void Imports(CodeDescription code)
    {
        var picture = code.Imports.Single(import => import.Kind == "picture");
        Program.Check(picture.Endings.Contains(".png") && picture.Fields.Single(field => field.Key == "filter") is { Shape: FieldShape.Choice, Default: "\"project\"", Choices: [_, { Name: "linear" }, _] }
                      && picture.Fields.Single(field => field.Key == "max_size") is { Shape: FieldShape.Whole, Default: "0" } most && Said(most).Contains("unit=px"), "the settings of a kind of files: " + picture);
    }

    /// <summary>The kinds of files classes describe: every key with a shape, its default and what the code says of it, groups inside groups.</summary>
    private static void Assets(CodeDescription code)
    {
        var material = code.Assets.Single(asset => asset.Kind == "material3d");
        FieldDescription Of(string key) => material.Fields.Single(field => field.Key == key);
        Program.Check(material.Endings.SequenceEqual([".mat3d"]) && material.Type == "Fluxion.Renderer3D.Material" && material.Doc is { Length: > 0 }, "a kind of files, its class and what it is: " + material);
        Program.Check(Of("roughness") is { Shape: FieldShape.Number, Default: "0.5" } roughness && Said(roughness).Contains("range.maximum=1"), "a number: " + Of("roughness"));
        Program.Check(Of("albedo_texture") is { Shape: FieldShape.Asset, Of: "Fluxion.Renderer3D.Picture", Default: "null" }, "a picture: " + Of("albedo_texture"));
        var toon = Of("toon");
        Program.Check(toon is { Shape: FieldShape.Group, Fields.Count: > 10 } && toon.Fields.All(field => field.Default is not null), "a group of keys with their defaults: " + toon);
        foreach (var (key, field) in code.Assets.SelectMany(asset => asset.Fields.SelectMany(field => Within(field, $"{asset.Kind}/{field.Key}"))))
            Program.Check((field.Shape != FieldShape.Other || key.EndsWith("/shader_values", StringComparison.Ordinal)) && field.Doc is { Length: > 0 }, $"{key} has a shape and a word on what it is: {field}");

        static IEnumerable<(string Key, FieldDescription Field)> Within(FieldDescription field, string key) =>
            field.Fields.SelectMany(inner => Within(inner, $"{key}/{inner.Key}")).Prepend((key, field));
    }

    /// <summary>The sections of a project's settings: each with its plugin, and its fields with what they are where no file says, or with nothing where
    /// that is the renderer's to say.</summary>
    private static void Settings(CodeDescription code)
    {
        SettingsDescription Of(string section) => code.Settings.Single(settings => settings.Section == section);
        FieldDescription FieldOf(string section, string key) => Of(section).Fields.Single(field => field.Key == key);
        Program.Check(Of("rendering_3d") is { Label: "3D rendering", Plugin: "Renderer3D", Doc.Length: > 0 } && Of("time").Plugin is null, "a section, and the plugin it is of: " + Of("rendering_3d").Plugin);
        Program.Check(FieldOf("rendering_3d", "occlusion_culling") is { Shape: FieldShape.Switch, Default: null, Doc.Length: > 0 }, "a setting that is left to the renderer: " + FieldOf("rendering_3d", "occlusion_culling"));
        Program.Check(FieldOf("time", "max_fixed_steps") is { Shape: FieldShape.Whole, Default.Length: > 0 }, "one with what it is where no file says: " + FieldOf("time", "max_fixed_steps"));
        Program.Check(FieldOf("input", "actions") is { Shape: FieldShape.Other, Item: null }, "and one that is written its own way: " + FieldOf("input", "actions"));
    }

    /// <summary>Of every engine component: each struct's fields are the keys a scene has, and each choice is read as its
    /// number.</summary>
    private static void EngineAgrees(CodeDescription code)
    {
        using var world = new GameWorld();
        foreach (var part in code.Parts.Where(part => !part.IsScript))
            foreach (var field in part.Fields)
            {
                var place = $"{part.Name}.{field.Key}";
                Program.Check(field.Default is not null && (field.Shape != FieldShape.Other || place == "ControlShader.values"), $"{place} has a default and a shape: {field.Shape}");
                using (var held = JsonDocument.Parse(field.Default!))
                    Program.Check(IsKeyedAs(field, held.RootElement), $"{place} is keyed as a scene keys it: {field.Default}");
                foreach (var choice in field.Choices)
                {
                    var entity = world.Spawn();
                    SceneParts.Set(entity, part.Name, $$"""{ "{{field.Key}}": "{{choice.Name}}" }""");
                    using var written = JsonDocument.Parse(SceneParts.Get(entity, part.Name)!);
                    var now = written.RootElement.TryGetProperty(field.Key, out var given) ? given.GetString() : JsonDocument.Parse(field.Default!).RootElement.GetString();
                    Program.Check(now == choice.Name, $"{place} may be {choice.Name}: {now}");
                }
            }
    }

    /// <summary>Whether the keys of the fields inside <paramref name="field"/>, however deep, are those <paramref name="written"/> has.</summary>
    private static bool IsKeyedAs(FieldDescription field, JsonElement written) => written.ValueKind switch
    {
        JsonValueKind.Object when field.Shape == FieldShape.Group => written.EnumerateObject().Select(inside => inside.Name).SequenceEqual(field.Fields.SelectMany(inside => inside.Key.Split(", ")))
            && field.Fields.Where(inside => written.TryGetProperty(inside.Key, out _)).All(inside => IsKeyedAs(inside, written.GetProperty(inside.Key))),
        JsonValueKind.Array when field.Item is { } item => written.EnumerateArray().All(each => IsKeyedAs(item, each)),
        _ => true,
    };

    private static PartDescription PartOf(CodeDescription code, string name) => code.Parts.Single(part => part.Name == name);

    private static FieldDescription Field(PartDescription part, string key) => part.Fields.Single(field => field.Key == key);

    private static string Said(FieldDescription field) => string.Join(" ", field.Hints.Select(hint => $"{hint.Key}={hint.Value}"));
}
