// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Generic;

namespace Fluxion.Plugins.Scripting;

/// <summary>The sorts of lists that a graph may have: the one table of them, which the generators of code share with the plugin. One more has its line here and
/// its kind in <c>GraphLists</c>; a plugin or a game has no way to add one, as the generators run in the build and know no more than this.</summary>
internal static class ListSorts
{
    /// <summary>What a list is called in a graph, by the full name of the C# type of what is in it.</summary>
    public static readonly Dictionary<string, string> Names = new()
    {
        ["System.Single"] = "NumberList",
        ["System.Int32"] = "WholeList",
        ["System.Boolean"] = "YesNoList",
        ["System.String"] = "TextList",
        ["Fluxion.Core.World.Entity"] = "ThingList",
        ["System.Numerics.Vector2"] = "Vector2List",
        ["System.Numerics.Vector3"] = "Vector3List",
        ["Fluxion.Core.Graphics.Color"] = "ColorList",
        ["Fluxion.Core.Assets.AssetId"] = "AssetList",
    };
}
