// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Plugins.Scripting;

public sealed unsafe partial class GraphScript
{
    /// <summary>The lists its variables were given, which go with it.</summary>
    private readonly List<ulong> _lists = [];
    /// <summary>The things in the lists that a scene gave its variables, kept until it starts.</summary>
    private Dictionary<string, List<EntityId>>? _givenThings;

    /// <summary>A list of its own for each variable that is to hold one and has none: when it starts, and when its graph was read again.</summary>
    private void MakeLists()
    {
        foreach (var variable in _graph!.Variables)
        {
            if (variable.List is not { } kind) continue;
            ref var held = ref *(ulong*)((byte*)_instance!.Memory + variable.Offset);
            if (held == 0) _lists.Add(held = kind.Keep(World.Lists));
        }
    }

    private void LetGoOfLists()
    {
        foreach (var list in _lists) World.Lists.LetGo(list);
        _lists.Clear();
    }

    /// <summary>The UUIDs in a list that a scene gives a variable, found as the things they may be.</summary>
    private void ReadThings(SceneReader scene, string name, Utf8JsonReader list)
    {
        List<EntityId>? things = null;
        while (list.Read() && list.TokenType != JsonTokenType.EndArray)
            if (list.TokenType == JsonTokenType.String && Uuid.TryParse(list.GetString(), out _)) (things ??= []).Add(scene.Entity(ref list, name));
            else list.Skip();
        if (things is not null) (_givenThings ??= [])[name] = things;
    }

    /// <summary>What a scene gave a variable, written as it was read, and each thing by its UUID in the scene written.</summary>
    private void WriteGiven(SceneWriter scene, string name, string value)
    {
        if (_givenEntities?.TryGetValue(name, out var entity) is true && scene.World.Entities.IsAlive(entity)) scene.EntityValue(entity);
        else if (_givenThings?.TryGetValue(name, out var things) is true)
        {
            scene.Json.WriteStartArray();
            foreach (var thing in things)
                if (scene.World.Entities.IsAlive(thing)) scene.EntityValue(thing);
            scene.Json.WriteEndArray();
        }
        else scene.Json.WriteRawValue(value, skipInputValidation: true);
    }

    /// <summary>A file's id as a scene keeps it, <c>uid://…</c>; false for anything else.</summary>
    private static bool TryReadAsset(string json, out AssetId asset)
    {
        asset = default;
        return json.StartsWith('"') && AssetId.TryParse(json.Trim('"'), out asset);
    }
}
