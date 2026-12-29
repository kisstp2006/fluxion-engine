// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>What a script asks of an entity that was made as an instance of a scene or a model.
/// <code>
/// if (entity.InstancePath() is "res://enemies/slime.json") { … }
/// entity.MakeOwn();   // from now on a change of the prefab does not reach it, and it is saved whole
/// </code></summary>
[ScriptApi(Name = "Instance"), GraphNode("", "Scenes", Icon = "boxOpen")]
public static class SceneInstanceEntities
{
    /// <summary>The path of the file the entity is an instance of, <c>res://enemies/slime.json</c>; empty for one that is none, and for the
    /// parts inside an instance.</summary>
    [GraphNode("File it was made from", Words = "prefab instance path scene")]
    public static string InstancePath(this Entity entity) =>
        entity.World.TryGetModule<SceneKept>(out var kept) && kept.FileOf(entity.Id) is { } file && kept.InstanceAround(entity.Id).IsNone ? file.Path : "";

    /// <summary>Has an instance follow its file no longer: what it has from there is its own. Nothing for an entity that is no instance, or is
    /// a part of another.</summary>
    [GraphNode("Part it from its file", Words = "prefab instance unpack own")]
    public static void MakeOwn(this Entity entity)
    {
        if (entity.World.TryGetModule<SceneKept>(out var kept) && kept.InstanceOf(entity.Id) is not null && kept.InstanceAround(entity.Id).IsNone) kept.MakeOwn(entity.Id);
    }
}
