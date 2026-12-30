// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.World;

/// <summary>What graphs do with the groups of things, a C# script through <see cref="Entity.Groups"/>.</summary>
[ScriptApi, GraphNode("", "Objects", Icon = "tags")]
public static class Things
{
    [Pure, GraphNode("Object is in group", Words = "has tag kind enemy player", IsCommon = true)]
    public static bool IsInGroup(this Entity thing, ReadOnlySpan<char> group)
    {
        foreach (var name in thing.Groups)
            if (group.SequenceEqual(name)) return true;
        return false;
    }

    [GraphNode("Add to group", Words = "add tag")]
    public static void AddToGroup(this Entity thing, string group) => thing.Groups.Add(group);

    [GraphNode("Remove from group", Words = "remove tag")]
    public static void TakeFromGroup(this Entity thing, string group) => thing.Groups.Remove(group);

    /// <summary>The first thing of a group, as the player; none where nothing is in it.</summary>
    [Pure, GraphNode("First object of group", Icon = "search", Words = "find tag player enemy first", IsCommon = true)]
    public static Entity FirstInGroup(ReadOnlySpan<char> group)
    {
        foreach (var thing in ApiCall.Current<GameWorld>().Groups[group]) return thing;
        return default;
    }

    /// <summary>All the things of a group, as they are now.</summary>
    [Pure, GraphNode("Objects of group", Icon = "list", Words = "all every each find tag enemies loop", IsCommon = true)]
    public static ScriptList<Entity> InGroup(ReadOnlySpan<char> group)
    {
        var world = ApiCall.Current<GameWorld>();
        var found = world.Lists.Pass<Entity>();
        foreach (var thing in world.Groups[group]) found.Add(thing);
        return found;
    }

    /// <summary>What hangs from the thing itself, as it is now, and not what hangs from that.</summary>
    [Pure, GraphNode("Children of object", Icon = "list", Words = "all every each parts inside loop")]
    public static ScriptList<Entity> ChildrenOf(this Entity thing)
    {
        var found = thing.World.Lists.Pass<Entity>();
        foreach (var child in thing.Children) found.Add(child);
        return found;
    }
}
