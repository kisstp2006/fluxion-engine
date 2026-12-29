// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.World;

/// <summary>What graphs do with the groups of things, a C# script through <see cref="Entity.Groups"/>.</summary>
[ScriptApi, GraphNode("", "Things", Icon = "tags")]
public static class Things
{
    [Pure, GraphNode("Is in a group", Words = "has tag kind enemy player", IsCommon = true)]
    public static bool IsInGroup(this Entity thing, ReadOnlySpan<char> group)
    {
        foreach (var name in thing.Groups)
            if (group.SequenceEqual(name)) return true;
        return false;
    }

    [GraphNode("Put into a group", Words = "add tag")]
    public static void AddToGroup(this Entity thing, string group) => thing.Groups.Add(group);

    [GraphNode("Take out of a group", Words = "remove tag")]
    public static void TakeFromGroup(this Entity thing, string group) => thing.Groups.Remove(group);

    /// <summary>The first thing of a group, as the player; none where nothing is in it.</summary>
    [Pure, GraphNode("Thing of a group", Icon = "search", Words = "find tag player enemy first", IsCommon = true)]
    public static Entity FirstInGroup(string group)
    {
        foreach (var thing in ApiCall.Current<GameWorld>().Groups[group]) return thing;
        return default;
    }
}
