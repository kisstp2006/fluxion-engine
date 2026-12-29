// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Graph;
using Fluxion.Id;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

// What a graph's variables hold beyond its code: what a scene or an editor gives them, what a scene keeps of them, and what they held as the graph was
// taken off its thing.
public sealed unsafe partial class GraphScript
{
    private const string Nothing = "null";

    /// <summary>A value that a scene gave a variable: as it was read, and the things that its UUIDs name there, which a thing or a list of them takes and a
    /// text does not.</summary>
    private readonly record struct GivenValue(string Json, EntityId? Thing, List<EntityId>? Things);

    /// <summary>What a scene gave the variables, until there is code that has them.</summary>
    private Dictionary<string, GivenValue>? _given;

    /// <summary>What a variable held as its graph was taken off: its bytes, the JSON of one with text, or a copy of its list.</summary>
    private readonly record struct KeptValue(string Name, string Type, object Value);

    /// <summary>What the variables held as it was taken off its thing: put on one again it has them still, as a C# script its fields.</summary>
    private List<KeptValue>? _kept;

    private GraphVariable? Found(string name)
    {
        foreach (var variable in _graph!.Variables)
            if (variable.Name == name) return variable;
        return null;
    }

    bool IScriptVariables.ReadVariable(SceneReader scene, string name, ref Utf8JsonReader value)
    {
        var hasVariables = HasVariables;
        if (hasVariables && Found(name) is null) return false;
        // A UUID is an entity, found in the scene first, then the world; or text. Which, the graph says.
        EntityId? thing = value.TokenType == JsonTokenType.String && Uuid.TryParse(value.GetString(), out _) ? scene.Entity(ref value, name) : null;
        var things = value.TokenType == JsonTokenType.StartArray ? ThingsIn(scene, name, value) : null;
        var given = new GivenValue(scene.RawText(ref value), thing, things);
        // One that is given while it runs counts from now on, as a field of a C# script's does.
        if (hasVariables) Take(name, given);
        else (_given ??= [])[name] = given;
        return true;
    }

    /// <summary>Whether its variables are there, to be read and given values.</summary>
    private bool HasVariables => _instance is not null && _graph!.HasCode;

    void IScriptVariables.WriteVariables(SceneWriter scene)
    {
        // Where every one is asked for, as to compare a thing with the template it was made from, which never starts, that has them too.
        if (scene.WritesAll && _instance is null && IsAttached && World.TryGetModule<GraphWorld>(out var runs) && (_graph ??= runs.Graphs.Known(Asset)) is not null) Made();
        if (HasVariables) Write(scene, _instance!);
        else
            foreach (var (name, given) in _given ?? [])
            {
                scene.Json.WritePropertyName(name);
                Write(scene, given);
            }
    }

    void IScriptVariables.WriteStandards(SceneWriter scene)
    {
        if (_graph is not { HasCode: true }) return;
        using var blank = _graph.Graphs.Runtime.CreateInstance(_graph.Module);
        Write(scene, blank);
    }

    /// <summary>Those that the graph shows, each with what an instance holds in it: all of them, or those that are other than the graph has them.</summary>
    private void Write(SceneWriter scene, GraphInstance instance)
    {
        var (json, lists) = (scene.Json, scene.World.Lists);
        foreach (var variable in _graph!.Variables)
        {
            if (!variable.Exported) continue;
            var at = (byte*)instance.Memory + variable.Offset;
            if (variable.Type == _graph.Graphs.HandleType)
            {
                // An entity of this world by its UUID. Another object's handle means nothing in another run, and is not
                // kept; it is never an entity's, whose generation is never nought.
                var entity = new EntityId(*(ulong*)at);
                if (!scene.WritesAll && !scene.World.Entities.IsAlive(entity)) continue;
                json.WritePropertyName(variable.Name);
                scene.EntityValue(entity);
                continue;
            }
            if (variable.List is { } kind)
            {
                if (!scene.WritesAll && kind.CountOf(lists, *(ulong*)at) == 0) continue;
                json.WritePropertyName(variable.Name);
                kind.Write(scene, _graph.Graphs.TypeNamed(kind.Item), *(ulong*)at);
                continue;
            }
            if (!scene.WritesAll && (variable.HoldsText ? instance.AtInitial(variable.Name) : new ReadOnlySpan<byte>(at, variable.Size).SequenceEqual(variable.Initial))) continue;
            json.WritePropertyName(variable.Name);
            if (variable.Type == nameof(AssetId)) scene.AssetValue(*(AssetId*)at);
            else json.WriteRawValue(instance.Variable(variable.Name)!.Value.ToJsonUtf8(), skipInputValidation: true);
        }
    }

    /// <summary>What a scene gave a variable, as it was read, and each thing by its UUID in the scene written.</summary>
    private static void Write(SceneWriter scene, GivenValue given)
    {
        if (given.Thing is { } thing && scene.World.Entities.IsAlive(thing)) scene.EntityValue(thing);
        else if (given.Things is { } things)
        {
            scene.Json.WriteStartArray();
            foreach (var each in things)
                if (scene.World.Entities.IsAlive(each)) scene.EntityValue(each);
            scene.Json.WriteEndArray();
        }
        else scene.Json.WriteRawValue(given.Json, skipInputValidation: true);
    }

    /// <summary>The variables have lists of their own, what they held before, and what a scene gave them: once there is code that has them.</summary>
    private void TakeValues()
    {
        if (!HasVariables) return;
        MakeLists();
        foreach (var kept in _kept ?? []) Take(kept);
        _kept = null;
        var given = _given;
        _given = null;
        foreach (var (name, value) in given ?? []) Take(name, value);
    }

    /// <summary>What a scene gives a variable, into the instance: as the graph's type reads it.</summary>
    private void Take(string name, GivenValue given)
    {
        var graph = _graph!;
        if (Found(name) is not { } variable)
        {
            Log.Warning($"{graph.Path} has no variable \"{name}\", and the value a scene gave it is passed over");
            return;
        }
        var (isNothing, place) = (given.Json == Nothing, _instance!.Variable(name)!.Value);
        try
        {
            if (variable.Type == graph.Graphs.HandleType) *(EntityId*)place.Address = isNothing ? default : given.Thing ?? throw new FormatException("a thing goes by its UUID");
            else if (variable.List is { } kind) kind.Read(World.Lists, graph.Graphs.TypeNamed(kind.Item), *(ulong*)place.Address, isNothing ? "[]" : given.Json, given.Things);
            else if (variable.Type == nameof(AssetId) && (isNothing | TryReadAsset(given.Json, out var asset))) *(AssetId*)place.Address = asset;
            else if (variable.HoldsText) GiveText(variable, place.Type, given.Json);
            else place.FromJson(given.Json);
        }
        catch (Exception wrong) when (wrong is ReflectException or JsonException or InvalidOperationException or FormatException)
        {
            Log.Warning($"{graph.Path}: the value a scene gave \"{name}\" is no {variable.Type} ({wrong.Message}), and is passed over");
        }
    }

    /// <summary>A variable that holds text given its JSON: read over a copy of what it holds, the text into an arena, then
    /// given to the instance, which copies the text as its own.</summary>
    private void GiveText(GraphVariable variable, ReflectType type, string json)
    {
        var copy = (byte*)NativeMemory.Alloc((nuint)Math.Max(variable.Size, 1));
        try
        {
            new ReadOnlySpan<byte>((byte*)_instance!.Memory + variable.Offset, variable.Size).CopyTo(new Span<byte>(copy, variable.Size));
            using var arena = new Arena();
            new Value(type, copy).FromJson(json, arena);
            _instance.Set(variable.Name, copy);
        }
        finally
        {
            NativeMemory.Free(copy);
        }
    }

    /// <summary>Remembers what the variables hold, for when it is put on a thing again.</summary>
    private void KeepValues()
    {
        _kept = [];
        foreach (var variable in _graph!.Variables)
        {
            var at = (byte*)_instance!.Memory + variable.Offset;
            _kept.Add(new KeptValue(variable.Name, variable.Type,
                variable.List is { } kind ? kind.Copy(World.Lists, *(ulong*)at)
                : variable.HoldsText ? Encoding.UTF8.GetString(_instance.Variable(variable.Name)!.Value.ToJsonUtf8())
                : new ReadOnlySpan<byte>(at, variable.Size).ToArray()));
        }
    }

    /// <summary>What a variable held before, into the instance: nothing where the graph has no such one any more.</summary>
    private void Take(KeptValue kept)
    {
        if (Found(kept.Name) is not { } variable || variable.Type != kept.Type) return;
        var at = (byte*)_instance!.Memory + variable.Offset;
        if (variable.List is { } kind) kind.Fill(World.Lists, *(ulong*)at, kept.Value);
        else if (kept.Value is string json) GiveText(variable, _graph!.Graphs.TypeNamed(variable.Type), json);
        else if (kept.Value is byte[] bytes && bytes.Length == variable.Size) bytes.CopyTo(new Span<byte>(at, variable.Size));
    }

    /// <summary>A file's id as a scene keeps it, <c>uid://…</c>; false for anything else.</summary>
    private static bool TryReadAsset(string json, out AssetId asset)
    {
        asset = default;
        return json.StartsWith('"') && AssetId.TryParse(json.Trim('"'), out asset);
    }
}
