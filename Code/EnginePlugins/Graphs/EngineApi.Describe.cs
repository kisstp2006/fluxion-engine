// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Scripting;

public sealed unsafe partial class EngineApi
{
    /// <summary>
    /// The API as JSON: what the core says of it (<see cref="Fluxion.Scripting.ScriptApi.Describe"/>), and beside that what the core keeps
    /// nothing of. A function, a method, a class, a component, an event and a hook may have
    /// <code>
    /// "node": {"title": "Play a sound", "group": "Sound", "icon": "volumeHigh", "words": "audio noise", "common": true, "sockets": {"sound": "Which one"}},
    /// "former": ["PlaySound"]
    /// </code>
    /// a parameter <c>"own": true</c> where it is the thing the function is written on, which is the graph's own unless one is wired; a parameter, a
    /// component's field and a script's <c>"kind"</c>, what a handle is of where it is no entity's, and <c>"endings"</c>, of the files an
    /// asset may be; a function <c>"result_kind"</c>; a field <c>"read_only"</c>, <c>"default"</c>, what it is in a new one where that is not nought, <c>"hidden"</c> where the engine keeps it for itself, and <c>"former"</c>. A class whose handles are entities'
    /// says <c>"of_things": true</c>. A script is a class with <c>"script": true</c> and <c>"fields"</c>, each read by the method <c>get_</c> and set by
    /// the method <c>set_</c> with its name behind. An event's <c>"send"</c> names the function that sends it to one entity. <c>"lists"</c> has the sorts of lists,
    /// <c>{"type": "NumberList", "item": "float", "title": "list of numbers"}</c>, whose functions are named with the type before (<see cref="GraphLists"/>). What was taken out of the
    /// code by a reload is left out, though the core still has its name.
    /// </summary>
    public string Describe()
    {
        TakeScripts();
        var api = JsonNode.Parse(_api.Describe())!.AsObject();
        ScriptApiPart[] parts = [.. _registered.Values.Select(static registered => registered.Part)];
        Say(api["functions"], parts.SelectMany(FunctionsOf), static function => function.Name, SayFunction);
        Say(api["classes"], parts.SelectMany(static part => part.Classes), static owner => owner.Name, SayClass);
        Say(api["components"], parts.SelectMany(static part => part.Components), static component => component.Name, static (said, component) => SayLook(said, component.Node, component.Former));
        Say(api["events"], parts.SelectMany(static part => part.Events), static heard => heard.Name, static (said, heard) =>
        {
            if (heard.Sender is { } sender) said["send"] = sender.Name;
            SayLook(said, heard.Node, heard.Former);
        });
        Say(api["hooks"], parts.SelectMany(static part => part.Hooks), static hook => hook.Name, static (said, hook) => SayLook(said, hook.Node, [], hook.Parameters));
        var records = parts.SelectMany(static part => part.Types).Where(static type => type.Fields.Length > 0).DistinctBy(static type => type.Name).ToDictionary(static type => type.Name);
        foreach (var type in api["types"]!.AsArray())
            if (records.TryGetValue((string)type!["name"]!, out var record) && type["fields"] is JsonArray fields)
                foreach (var field in fields)
                    if (Array.Find(record.Fields, known => known.Name == (string)field!["name"]!) is { Name: not null } known) SayField(field!.AsObject(), known);
        SayNew(api, parts.SelectMany(static part => part.Components));
        api["lists"] = new JsonArray([.. GraphLists.All.Select(list => new JsonObject { ["type"] = list.Name, ["item"] = TypeNamed(list.Item).Name, ["title"] = list.Title })]);
        using var text = new MemoryStream();
        using (var json = new Utf8JsonWriter(text, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })) api.WriteTo(json);
        return Encoding.UTF8.GetString(text.GetBuffer(), 0, (int)text.Length);
    }

    /// <summary>What a new one of a record has in its fields, where that is not nought: nobody who gives a graph's node nothing means a size of nought.</summary>
    private static void SayNew(JsonObject api, IEnumerable<ApiComponent> components)
    {
        var types = api["types"]!.AsArray().ToDictionary(static type => (string)type!["name"]!, static type => type!.AsObject());
        // Its zeros are no turn at all.
        if (types.TryGetValue(nameof(Quaternion), out var turn)) turn["default"] = new JsonArray(0, 0, 0, 1);
        foreach (var component in components.DistinctBy(static component => component.Type))
        {
            if (!types.TryGetValue(component.Type, out var record) || record["fields"] is not JsonArray fields) continue;
            var fresh = component.New();
            foreach (var field in fields)
                if (field!["offset"] is { } offset && field["bit_size"] is null && types.TryGetValue((string)field["type"]!, out var type) && Written(fresh.AsSpan((int)offset), type, types) is { } start) field["default"] = start;
        }
    }

    /// <summary>A value as a graph's file writes it; null for nought, and for what no file has, as a list.</summary>
    private static JsonNode? Written(ReadOnlySpan<byte> value, JsonObject type, Dictionary<string, JsonObject> types)
    {
        value = value[..(int)type["size"]!];
        if (!value.ContainsAnyExcept((byte)0)) return null;
        switch ((string?)type["kind"])
        {
            case "bool": return true;
            case "float" when value.Length == sizeof(float): return MemoryMarshal.Read<float>(value) is var small && float.IsFinite(small) ? small : null;
            case "float" when value.Length == sizeof(double): return MemoryMarshal.Read<double>(value) is var large && double.IsFinite(large) ? large : null;
            case "int" or "enum" when value.Length <= sizeof(long):
                var isBelow = (type["signed"] is null || (bool)type["signed"]!) && value[^1] > sbyte.MaxValue;
                Span<byte> whole = stackalloc byte[sizeof(long)];
                whole.Fill(isBelow ? byte.MaxValue : byte.MinValue);
                value.CopyTo(whole);
                var number = MemoryMarshal.Read<long>(whole);
                return type["members"] is JsonArray members && members.FirstOrDefault(member => (long?)member!["value"] == number) is { } named ? (string)named["name"]! : number;
            case "record" when type["fields"] is JsonArray { Count: > 0 } fields:
                var parts = new JsonArray();
                foreach (var field in fields)
                    parts.Add(field!["offset"] is { } offset && types.TryGetValue((string)field["type"]!, out var of) ? Written(value[(int)offset..], of, types) ?? 0 : 0);
                return parts;
            default: return null;
        }
    }

    /// <summary>Has <paramref name="say"/> add to each thing of a list what the parts know of the one of its name, and takes out what they do not know any more.</summary>
    private static void Say<T>(JsonNode? list, IEnumerable<T> all, Func<T, string> nameOf, Action<JsonObject, T> say)
    {
        // Of two parts that give one name the first has it, as in the core.
        var known = new Dictionary<string, T>();
        foreach (var one in all) known.TryAdd(nameOf(one), one);
        for (var index = 0; list is JsonArray things && index < things.Count; index++)
        {
            var thing = things[index]!.AsObject();
            if (known.TryGetValue((string)thing["name"]!, out var its)) say(thing, its);
            else things.RemoveAt(index--);
        }
    }

    private static void SayFunction(JsonObject said, ApiFunction function)
    {
        for (var index = 0; index < function.Parameters.Length; index++)
        {
            var (parameter, one) = (function.Parameters[index], said["params"]![index]!.AsObject());
            SayValue(one, parameter.Kind, parameter.Endings);
            if (parameter.IsOwn) one["own"] = true;
            // The core keeps no texts to give where none is given.
            if (parameter.Default is string text) (one["optional"], one["default"]) = (true, text);
        }
        if (function.ResultKind is { } kind) said["result_kind"] = kind;
        SayLook(said, function.Node, function.Former, function.Parameters);
    }

    private void SayClass(JsonObject said, ApiClass owner)
    {
        Say(said["methods"], owner.Methods, static method => method.Name, SayFunction);
        SayLook(said, owner.Node, owner.Former);
        if (owner.IsScript || owner.Type is not null || owner.Name == nameof(Entity)) said["of_things"] = true;
        if (!owner.IsScript) return;
        said["script"] = true;
        said["fields"] = new JsonArray([.. owner.Fields.Select(field =>
        {
            var one = new JsonObject { ["name"] = field.Name, ["type"] = TypeNamed(field.Type).Name };
            if (field.Doc is { Length: > 0 } doc) one["doc"] = doc;
            SayField(one, field);
            return one;
        })]);
    }

    private static void SayField(JsonObject said, ApiField field)
    {
        SayValue(said, field.Kind, field.Endings);
        if (field.ReadOnly) said["read_only"] = true;
        if (field.Hidden) said["hidden"] = true;
        SayLook(said, field.Node, field.Former?.Split(',') ?? []);
    }

    private static void SayValue(JsonObject said, string? kind, string? endings)
    {
        if (kind is not null) said["kind"] = kind;
        if (endings is not null) said["endings"] = Texts([.. endings.Split(',').Select(static ending => ending.TrimStart('.'))]);
    }

    private static void SayLook(JsonObject said, GraphNodeAttribute? node, string[] former, ApiParameter[]? parameters = null)
    {
        if (former.Length > 0) said["former"] = Texts(former);
        var sockets = parameters is null ? [] : Array.FindAll(parameters, static parameter => parameter.Title is not null);
        if (node is null && sockets.Length == 0) return;
        var look = new JsonObject();
        void Add(string key, string text)
        {
            if (text.Length > 0) look[key] = text;
        }
        Add("title", node?.Title ?? "");
        Add("group", node?.Group ?? "");
        Add("icon", node?.Icon ?? "");
        Add("words", node?.Words ?? "");
        if (node is { IsCommon: true }) look["common"] = true;
        if (sockets.Length > 0) look["sockets"] = new JsonObject(sockets.Select(static socket => KeyValuePair.Create(socket.Name, (JsonNode?)socket.Title)));
        said["node"] = look;
    }

    private static JsonArray Texts(string[] texts) => [.. texts.Select(static text => (JsonNode?)text)];
}
