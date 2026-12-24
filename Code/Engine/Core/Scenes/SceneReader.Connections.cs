// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

// What a scene has called when an entity sends a message.
public sealed partial class SceneReader
{
    /// <summary>The entity's rows, in place of those it has. One that names what is not there is kept, and said.</summary>
    internal void ReadConnections(EntityId entity, ref Utf8JsonReader json)
    {
        if (json.TokenType != JsonTokenType.StartArray) throw Wrong("", "what an entity's messages have called, which is a list");
        var connections = World.ModuleOrAdd<SceneConnections>();
        connections.Clear(entity);
        for (_item = 0; NextItem(ref json); _item++)
        {
            var start = (int)json.TokenStartIndex;
            json.Skip();
            var row = new ConnectionRow(entity, Whole.Slice(_entityStart + start, (int)json.BytesConsumed - start), _scope, Where(""));
            connections.Add(row, isBound: !_options.WithoutCode);
            if (row.Fault is { } fault) SayOfConnection(fault.Key, fault.Message, fault.Kind);
            else if (ListsProblems && row.Says!.To is { } to && EntityOf(to).IsNone)
                AddProblem(PlaceOf(ConnectionRow.ToKey), to.IsNil ? "the entity it called was deleted" : $"no entity here has the UUID {to}", SceneProblemKind.MissingEntity);
        }
        _item = -1;
    }

    private void SayOfConnection(string key, string message, SceneProblemKind kind)
    {
        if (ListsProblems) AddProblem(PlaceOf(key), message, kind);
        else Log.Warning($"{Where(key)}: {message}, and the connection does nothing");
    }

    /// <summary>The one list of connections an older scene has beside its entities. What it calls are the scripts of that time, so
    /// it is not followed: it is said, and kept with the scene.</summary>
    private void KeepOldConnections(ref Utf8JsonReader json)
    {
        if (json.TokenType != JsonTokenType.StartArray)
        {
            json.Skip();
            return;
        }
        var kept = World.ModuleOrAdd<SceneKept>();
        var isOpenedItself = _instance is null && !_isInside && !_isLayerComing;
        var count = 0;
        for (; NextItem(ref json); count++)
        {
            var text = RawText(ref json);
            if (isOpenedItself) kept.KeepOldConnection(text);
        }
        if (count == 0 || !kept.IsNewToSay(_source)) return;
        var message = $"the {count} connections beside its entities call the scripts of an older engine: they are kept and do nothing, and each is made anew on the entity that sends the message";
        if (ListsProblems) AddProblem("/" + Scene.ConnectionsKey, message, SceneProblemKind.UnknownCall);
        else Log.Warning($"{_source}: /{Scene.ConnectionsKey}: {message}");
    }
}
