// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.Core.Scripting;

namespace Fluxion.Plugins.Navigation;

/// <summary>What every world's navigation starts with; a world changes its own on <see cref="NavigationWorld3D"/>.</summary>
[ProjectSettings("navigation", Label = "Navigation")]
public sealed class NavigationSettings
{
    private static readonly NavigationMapSettings UsualMap = new();

    /// <summary>How far apart the edges of two regions may be on the ground, and in height, for a way to go from one to the other.</summary>
    [Usual(0, 5), Unit("m")] public float EdgeMargin = UsualMap.EdgeMargin, EdgeHeightMargin = UsualMap.EdgeHeightMargin;
    /// <summary>How far from a region the ends of a jump may be.</summary>
    [Usual(0, 10), Unit("m")] public float JumpSearch = UsualMap.JumpSearch;

    /// <summary>How often an agent looks for a shorter way while obstacles that affect ways move. One that stands on its way is gone
    /// round at once.</summary>
    [Usual(0, 10), Unit("s")] public float RefindSeconds = NavigationWorld3D.UsualRefindSeconds;
    /// <summary>How far such an obstacle moves before the ways round it are found again.</summary>
    [Usual(0.01, 10), Unit("m")] public float ObstacleMoveDistance = NavigationWorld3D.UsualObstacleMoveDistance;
    /// <summary>How many sides balls, capsules and cylinders are baked with: more keeps ways closer round them, and takes longer to
    /// bake.</summary>
    [Range(NavigationBakeInput.LeastRoundSides, NavigationBakeInput.MostRoundSides)] public int RoundSides = NavigationBakeInput.UsualRoundSides;
}
