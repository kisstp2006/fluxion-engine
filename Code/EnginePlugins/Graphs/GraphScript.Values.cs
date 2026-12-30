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
    /// <summary>What a scene gave the variables, until there is code that has them.</summary>
    private Dictionary<string, SceneValue>? _given;

    /// <summary>What a variable held as its graph was taken off: its bytes, the JSON of one with text, or a copy of its list.</summary>
    /// <param name="WasGiven">Whether a scene or a person had given it something: see <see cref="GraphInstance.Keep"/>.</param>
    private readonly record struct KeptValue(string Name, string Type, object Value, bool WasGiven);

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
        var given = SceneValue.Read(scene, name, ref value, hasVariables ? null : _given?.GetValueOrDefault(name));
        // One that is given while it runs counts from now on, as a field of a C# script's does.
        if (hasVariables) Take(name, given);
        else (_given ??= [])[name] = given;
        return true;
    }

    /// <summary>Whether its variables are there, to be read and given values.</summary>
    private bool HasVariables => _instance is not null && _graph!.HasCode;

    void IScriptVariables.TakeBack(string name)
    {
        if (!HasVariables) _given?.Remove(name);
        else if (Found(name) is not null) _instance!.Keep(name, false);
    }

    void IScriptVariables.WriteVariables(SceneWriter scene)
    {
        // Where every one is asked for, as to compare a thing with the template it was made from, which never starts, that has them too.
        if (scene.WritesAll && _instance is null && IsAttached && World.TryGetModule<GraphWorld>(out var runs) && (_graph ??= runs.Graphs.Known(Asset)) is not null) Made();
        if (HasVariables) Write(scene, _instance!);
        else
            foreach (var (name, given) in _given ?? [])
            {
                scene.Json.WritePropertyName(name);
                given.Write(scene);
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
                kind.Write(scene, *(ulong*)at);
                continue;
            }
            if (!scene.WritesAll && (variable.HoldsText ? instance.AtInitial(variable.Name) : new ReadOnlySpan<byte>(at, variable.Size).SequenceEqual(variable.Initial))) continue;
            json.WritePropertyName(variable.Name);
            if (variable.HoldsText || !IsAsDescribed(variable)) json.WriteRawValue(instance.Variable(variable.Name)!.Value.ToJsonUtf8(), skipInputValidation: true);
            else DescribedValues.Write(scene, variable.Type, new(at, variable.Size));
        }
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

    /// <summary>What a scene gives a variable, into the instance: whatever of it fits the variable's type.</summary>
    private void Take(string name, SceneValue given)
    {
        var graph = _graph!;
        if (Found(name) is not { } variable)
        {
            Log.Warning($"{graph.Path}: Variable '{name}' does not exist. The value from the scene is ignored.");
            return;
        }
        if (given.Before is { } before) Take(name, before);
        using var json = given.Parsed();
        var value = json.RootElement;
        var at = (byte*)_instance!.Memory + variable.Offset;
        var wrong = variable.List is { } kind ? kind.Read(World.Lists, *(ulong*)at, value, given)
            : variable.HoldsText ? TakeText(variable, value)
            : variable.Type == graph.Graphs.HandleType ? DescribedValues.Read(ApiTypeNames.Handle, value, new(at, variable.Size), given)
            : IsAsDescribed(variable) ? DescribedValues.Read(variable.Type, value, new(at, variable.Size), given)
            : $"a {variable.Type} as it was when its code was made";
        if (wrong is not null) Log.Warning($"{graph.Path}: Variable '{name}' requires {wrong}, but the scene sets {given.Json}. The value is ignored.");
        // Also where it is what the graph has: a newer version of the graph with another start value leaves it.
        else _instance.Keep(name);
    }

    /// <summary>Whether its type is as the code has it now: a graph with a mistake runs on with what it had.</summary>
    private static bool IsAsDescribed(GraphVariable variable) => DescribedValues.SizeOf(variable.Type) == variable.Size;

    private string? TakeText(GraphVariable variable, JsonElement given)
    {
        if (given.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)) return "a text";
        GiveText(variable, _graph!.Graphs.TypeNamed(variable.Type), given.ValueKind == JsonValueKind.Null ? "\"\"" : given.GetRawText());
        return null;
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
            var wasGiven = _instance.Keeps(variable.Name);
            // One that is as the graph has it is so again, whatever the graph has by then.
            if (!wasGiven && variable.List is null && _instance.AtInitial(variable.Name)) continue;
            _kept.Add(new KeptValue(variable.Name, variable.Type,
                variable.List is { } kind ? kind.Copy(World.Lists, *(ulong*)at)
                : variable.HoldsText ? Encoding.UTF8.GetString(_instance.Variable(variable.Name)!.Value.ToJsonUtf8())
                : new ReadOnlySpan<byte>(at, variable.Size).ToArray(), wasGiven));
        }
    }

    /// <summary>What a variable held before, into the instance: nothing where the graph has no such one any more.</summary>
    private void Take(KeptValue kept)
    {
        if (Found(kept.Name) is not { } variable || variable.Type != kept.Type) return;
        if (kept.WasGiven) _instance!.Keep(kept.Name);
        var at = (byte*)_instance!.Memory + variable.Offset;
        if (variable.List is { } kind) kind.Fill(World.Lists, *(ulong*)at, kept.Value);
        else if (kept.Value is string json) GiveText(variable, _graph!.Graphs.TypeNamed(variable.Type), json);
        else if (kept.Value is byte[] bytes && bytes.Length == variable.Size) bytes.CopyTo(new Span<byte>(at, variable.Size));
    }
}
