// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;
using Fluxion.Id;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

public sealed unsafe partial class GraphScript
{
    /// <summary>The values a scene gave its variables, as JSON, kept until it starts; a UUID also as the entity it names,
    /// which a handle variable takes and text does not.</summary>
    private Dictionary<string, string>? _given;
    private Dictionary<string, EntityId>? _givenEntities;

    bool IScriptVariables.ReadVariable(SceneReader scene, string name, ref Utf8JsonReader value)
    {
        // A UUID is an entity a handle names, found in the scene first, then the world; or text. Which, the graph says when it
        // starts.
        if (value.TokenType == JsonTokenType.String && Uuid.TryParse(value.GetString(), out _)) (_givenEntities ??= [])[name] = scene.Entity(ref value, name);
        else if (value.TokenType == JsonTokenType.StartArray) ReadThings(scene, name, value);
        (_given ??= [])[name] = scene.RawText(ref value);
        return true;
    }

    void IScriptVariables.WriteVariables(SceneWriter scene)
    {
        var json = scene.Json;
        if (_instance is null || _graph is null)
        {
            // An entity by its UUID in the scene written; anything else as it was read.
            foreach (var (name, value) in _given ?? [])
            {
                json.WritePropertyName(name);
                WriteGiven(scene, name, value);
            }
            return;
        }
        var memory = (byte*)_instance.Memory;
        foreach (var variable in _graph.Variables)
        {
            if (!variable.Exported) continue;
            var at = memory + variable.Offset;
            if (variable.Type == _graph.Graphs.HandleType)
            {
                // An entity of this world by its UUID. Another object's handle means nothing in another run, and is not
                // kept; it is never an entity's, whose generation is never nought.
                var entity = new EntityId(*(ulong*)at);
                if (!scene.World.Entities.IsAlive(entity)) continue;
                json.WritePropertyName(variable.Name);
                scene.EntityValue(entity);
                continue;
            }
            if (variable.List is { } kind)
            {
                if (kind.CountOf(scene.World.Lists, *(ulong*)at) == 0) continue;
                json.WritePropertyName(variable.Name);
                kind.Write(scene, _graph.Graphs.TypeNamed(kind.Item), *(ulong*)at);
                continue;
            }
            if (variable.HoldsText ? _instance.AtInitial(variable.Name) : new ReadOnlySpan<byte>(at, variable.Size).SequenceEqual(variable.Initial)) continue;
            json.WritePropertyName(variable.Name);
            if (variable.Type == nameof(AssetId)) scene.AssetValue(*(AssetId*)at);
            else json.WriteRawValue(_instance.Variable(variable.Name)!.Value.ToJsonUtf8(), skipInputValidation: true);
        }
    }

    /// <summary>What the scene gave its variables, into its instance: each by its name, as the graph's type reads it.</summary>
    private void TakeGiven()
    {
        var graph = _graph!;
        foreach (var (name, value) in _given ?? [])
        {
            if (graph.Variables.FirstOrDefault(variable => variable.Name == name) is not { } variable)
            {
                Log.Warning($"{graph.Path} has no variable \"{name}\", and the value a scene gave it is passed over");
                continue;
            }
            if (variable.Type == graph.Graphs.HandleType && _givenEntities is not null && _givenEntities.TryGetValue(name, out var entity))
            {
                *(ulong*)((byte*)_instance!.Memory + variable.Offset) = entity.Value;
                continue;
            }
            var place = _instance!.Variable(name)!.Value;
            try
            {
                if (variable.List is { } kind)
                    kind.Read(World.Lists, graph.Graphs.TypeNamed(kind.Item), *(ulong*)place.Address, value, _givenThings?.GetValueOrDefault(name));
                else if (variable.Type == nameof(AssetId) && TryReadAsset(value, out var asset)) *(AssetId*)place.Address = asset;
                else if (variable.HoldsText) GiveText(variable, place.Type, value);
                else place.FromJson(value);
            }
            catch (Exception wrong) when (wrong is ReflectException or JsonException or InvalidOperationException or FormatException)
            {
                Log.Warning($"{graph.Path}: the value a scene gave \"{name}\" is no {variable.Type} ({wrong.Message}), and is passed over");
            }
        }
        _given = null;
        _givenEntities = null;
        _givenThings = null;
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
}
