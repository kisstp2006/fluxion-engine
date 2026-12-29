// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Scripting;

/// <summary>
/// How a graph shows a function, a message or a component to people who write no code: on a member of the scripting API, a
/// <c>[Message]</c>, a <c>[Component]</c>, and on a game's own script, its fields and its <c>[Connectable]</c> methods. Without
/// it, or without a title, a node is called by the words of the name. On a type it says the group and the icon of all its
/// members that say none, and on a parameter only the title.
/// <code>
/// [GraphNode("Play a sound", "Sound", Icon = "volumeHigh", Words = "audio noise", IsCommon = true)]
/// public static void Play(Entity thing, [GraphNode("Which one")] AssetId sound) => ...;
/// </code></summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter, Inherited = false)]
public sealed class GraphNodeAttribute(string title = "", string group = "") : Attribute
{
    /// <summary>As a person would say it: "Play a sound". What sets a property says "Set" before it.</summary>
    public string Title { get; } = title;

    /// <summary>What it stands under where nodes are chosen.</summary>
    public string Group { get; } = group;

    /// <summary>By the name an editor has for it, as <c>volumeHigh</c>.</summary>
    public string Icon { get; init; } = "";

    /// <summary>What else it may be searched by, with blanks between.</summary>
    public string Words { get; init; } = "";

    /// <summary>Whether it is among the few that are offered first.</summary>
    public bool IsCommon { get; init; }

    /// <summary>The same, with the group and the icon of what it is in where it says none.</summary>
    public static GraphNodeAttribute? Within(GraphNodeAttribute? node, GraphNodeAttribute? owner) =>
        owner is null || owner.Group.Length == 0 && owner.Icon.Length == 0 || node is { Group.Length: > 0, Icon.Length: > 0 } ? node
        : new(node?.Title ?? "", node is { Group.Length: > 0 } ? node.Group : owner.Group)
        {
            Icon = node is { Icon.Length: > 0 } ? node.Icon : owner.Icon, Words = node?.Words ?? "", IsCommon = node?.IsCommon ?? false,
        };
}
