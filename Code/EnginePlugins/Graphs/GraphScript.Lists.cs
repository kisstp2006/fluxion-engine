// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Scenes;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Plugins.Scripting;

public sealed unsafe partial class GraphScript
{
    /// <summary>The lists its variables were given, which go with it.</summary>
    private readonly List<ulong> _lists = [];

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

    /// <summary>The UUIDs in a list that a scene gives a variable, found as the things they may be; null for none.</summary>
    private static List<EntityId>? ThingsIn(SceneReader scene, string name, Utf8JsonReader list)
    {
        List<EntityId>? things = null;
        while (list.Read() && list.TokenType != JsonTokenType.EndArray)
            if (list.TokenType == JsonTokenType.String && Uuid.TryParse(list.GetString(), out _)) (things ??= []).Add(scene.Entity(ref list, name));
            else list.Skip();
        return things;
    }
}
