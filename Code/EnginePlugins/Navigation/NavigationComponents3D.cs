// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Messages;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Navigation;

/// <summary>What a navigation region is baked from: the meshes that are drawn (and what other geometry sources add), colliders,
/// or both.</summary>
public enum NavigationSource3D : byte
{
    MeshesAndColliders,
    Meshes,
    Colliders,
}

/// <summary>What hangs from the region, or everything in the scene.</summary>
public enum NavigationScope3D : byte
{
    Children,
    Scene,
}

/// <summary>Where agents may walk: a navigation mesh, baked from what hangs from the region (or the whole scene) and
/// kept as a <c>.navmesh</c>, in the region's own space so it moves with it.
/// <code>
/// var region = world.Spawn(new Transform3D(), new NavigationRegion3D());
/// // ... the floor, the walls and the furniture hanging from it ...
/// world.Module&lt;NavigationWorld3D&gt;().BakeInto(region.Id, "res://levels/office.navmesh");
/// </code>
/// A bake lays the solid of every collider it finds in columns of cells, keeps the tops an agent can stand on (no
/// steeper than <see cref="MaxFloorAngle"/>, with <see cref="AgentHeight"/> of air above), wears them back from walls
/// and drops by <see cref="AgentRadius"/>, and draws what is left as convex polygons. A box, a ball, a capsule, a
/// cylinder and a convex collider are solid; a mesh is only its surface. What moves (a rigid body, a character, an
/// area) is left out.</summary>
[Component(Name = "NavigationRegion3D", SnakeCaseFields = true)]
public struct NavigationRegion3D
{
    /// <summary>What was baked: a <c>.navmesh</c>.</summary>
    public Handle<NavigationMesh> NavigationMesh;
    /// <summary>What the floor and walls are made from.</summary>
    public NavigationSource3D Source;
    public NavigationScope3D Scope;
    /// <summary>A cell's side on the ground and its step up: smaller is truer, and slower to bake.</summary>
    [Range(0.05, 2)] public float CellSize = NavigationBakeSettings.DefaultCellSize;
    [Range(0.05, 2)] public float CellHeight = NavigationBakeSettings.DefaultCellHeight;
    /// <summary>The agents it is for. <see cref="MaxStepHeight"/> is the highest kerb a way goes up: no higher than what
    /// walks it steps up, a character's <c>MaxStepHeight</c>, or it is stopped there.</summary>
    [Range(0.1, 20)] public float AgentHeight = NavigationBakeSettings.DefaultAgentHeight;
    [Range(0, 10)] public float AgentRadius = NavigationBakeSettings.DefaultAgentRadius;
    [SavedAs("agent_max_climb")] [Range(0, 10)] public float MaxStepHeight = NavigationBakeSettings.DefaultAgentMaxClimb;
    /// <summary>The steepest slope an agent walks up, in radians.</summary>
    [Unit("°"), Range(0, MathF.PI / 2)] [SavedAs("agent_max_slope")] public float MaxFloorAngle = NavigationBakeSettings.DefaultAgentMaxSlope;
    /// <summary>Pieces of floor smaller than this, in square metres, are left out.</summary>
    public float MinRegionArea = NavigationBakeSettings.DefaultMinRegionArea;
    /// <summary>How long an edge along a wall may be (nought for any), and how far, in cells, it may stray from them.</summary>
    [SavedAs("edge_max_length")] public float MaxEdgeLength = NavigationBakeSettings.DefaultEdgeMaxLength;
    [SavedAs("edge_max_error")] public float MaxEdgeError = NavigationBakeSettings.DefaultEdgeMaxError;
    /// <summary>How far apart the heights sampled inside each polygon are; nought samples none.</summary>
    public float DetailSampleDistance = NavigationBakeSettings.DefaultDetailSampleDistance;
    /// <summary>A box on the ground, in the region's space, the mesh is cut to: none while its size is nought. What is
    /// round it is still looked at, so the mesh reaches its sides rather than being worn back from them, and two regions
    /// cut along one line meet there, with <see cref="Scope"/> the whole scene so each sees the other's floor.</summary>
    public Vector3 BakeBoundsCenter;
    public Vector3 BakeBoundsSize;

    public NavigationRegion3D() { }

    /// <summary>What the bake is told.</summary>
    public readonly NavigationBakeSettings BakeSettings => new()
    {
        CellSize = CellSize,
        CellHeight = CellHeight,
        AgentHeight = AgentHeight,
        AgentRadius = AgentRadius,
        AgentMaxClimb = MaxStepHeight,
        AgentMaxSlope = MaxFloorAngle,
        MinRegionArea = MinRegionArea,
        EdgeMaxLength = MaxEdgeLength,
        EdgeMaxError = MaxEdgeError,
        DetailSampleDistance = DetailSampleDistance,
        Bounds = BakeBoundsSize.X > 0 && BakeBoundsSize.Z > 0
            ? new NavigationBakeBounds(BakeBoundsCenter - BakeBoundsSize / 2, BakeBoundsCenter + BakeBoundsSize / 2)
            : null,
    };
}

/// <summary>Something that finds its way: given <see cref="TargetPosition"/>, it says where to head next
/// (<c>NextPathPosition</c>) across the navigation regions, round what is in the way, until it is there.
/// <code>
/// var agent = entity.Get&lt;NavigationAgent3D&gt;();
/// if (agent.IsNavigationFinished) return;
/// var toward = agent.NextPathPosition() - position;
/// toward.Y = 0; // the way is on the floor, the agent's middle above it
/// entity.Get&lt;CharacterBody3D&gt;().Value.Velocity = Vector3.Normalize(toward) * 4;
/// </code>
/// With <see cref="AvoidanceEnabled"/> it keeps out of other agents' way too: the velocity it wants goes to
/// <c>SetVelocity</c>, and the one that keeps clear comes back in <see cref="NavigationAgent3D.VelocityComputed"/> at the
/// end of the fixed step, before the physics.</summary>
[Component(Name = "NavigationAgent3D", SnakeCaseFields = true)]
[GraphNode("One who finds the way", "Finding the way", Icon = "gps", Words = "agent path enemy walk")]
public struct NavigationAgent3D
{
    public const float DefaultPathDesiredDistance = 0.5f;
    public const float DefaultTargetDesiredDistance = 0.5f;
    public const float DefaultPathMaxDistance = 3;
    public const float DefaultRadius = 0.5f;
    public const float DefaultMaxSpeed = 5;
    public const float DefaultNeighborDistance = 10;
    public const uint DefaultMaxNeighbors = 10;
    public const float DefaultTimeHorizon = 1;

    /// <summary>Where it is going, in the world.</summary>
    public Vector3 TargetPosition;
    /// <summary>How near a corner of the path counts as there, and how near the target counts as reached.</summary>
    public float PathDesiredDistance = DefaultPathDesiredDistance;
    public float TargetDesiredDistance = DefaultTargetDesiredDistance;
    /// <summary>Further than this from its path, the way is found again.</summary>
    [SavedAs("path_max_distance")] public float MaxPathDistance = DefaultPathMaxDistance;
    /// <summary>How wide it is and how fast it goes, for keeping out of the way.</summary>
    public float Radius = DefaultRadius;
    public float MaxSpeed = DefaultMaxSpeed;
    public bool AvoidanceEnabled;
    /// <summary>Others further than this are not looked at, nor more than <see cref="MaxNeighbors"/> of the nearest.</summary>
    public float NeighborDistance = DefaultNeighborDistance;
    public uint MaxNeighbors = DefaultMaxNeighbors;
    /// <summary>How far ahead, in seconds, it keeps clear of the others.</summary>
    public float TimeHorizon = DefaultTimeHorizon;
    /// <summary>Whether it got there, and whether it stopped looking (got there, or no way there), as of the last
    /// <c>NextPathPosition</c>: what the messages said last. A new target is not finished.</summary>
    [Result] public bool Reached;
    [Result] public bool Finished;

    public NavigationAgent3D() { }

    public static NavigationAgent3D To(Vector3 target) => new() { TargetPosition = target };

    /// <summary>A way was found: to a new target, or again after straying.</summary>
    [GraphNode("It finds another way", "Finding the way", Icon = "gps", Words = "path changed")]
    [Message] public readonly record struct PathChanged;

    /// <summary>It got to the target: within its target desired distance of it.</summary>
    [GraphNode("It is where it was to go", "Finding the way", Icon = "gps", Words = "target reached arrived", IsCommon = true)]
    [Message] public readonly record struct TargetReached;

    /// <summary>It is there, or as near as the way goes.</summary>
    [GraphNode("Its way ends", "Finding the way", Icon = "gps", Words = "navigation finished stopped")]
    [Message] public readonly record struct NavigationFinished;

    /// <summary>The velocity that keeps out of the others' way.</summary>
    [GraphNode("How fast it may go is known", "Finding the way", Icon = "gps", Words = "velocity computed avoid")]
    [Message] public readonly record struct VelocityComputed(Vector3 SafeVelocity);

    /// <summary>At the start of a link: a jump to make, a drop, a ladder.</summary>
    [GraphNode("It comes to a jump on its way", "Finding the way", Icon = "gps", Words = "link reached ladder")]
    [Message] public readonly record struct LinkReached(Vector3 Start, Vector3 End);
}

/// <summary>A way between two places the mesh does not join: a jump across a gap, a drop off a ledge, a ladder. Its
/// ends are found on the nearest navigation mesh, within <see cref="SearchRadius"/>; an agent's way may go along it,
/// and the agent hears <see cref="NavigationAgent3D.LinkReached"/> at its start, to make the jump.</summary>
[Component(Name = "NavigationLink3D", SnakeCaseFields = true)]
public struct NavigationLink3D
{
    /// <summary>Both ways, or only from the start to the end: a drop.</summary>
    public bool Bidirectional = true;
    /// <summary>Its two ends, in the entity's own space.</summary>
    public Vector3 StartPosition = -Vector3.UnitX;
    public Vector3 EndPosition = Vector3.UnitX;
    /// <summary>Going along it costs its length times <see cref="TravelCost"/>, and <see cref="EnterCost"/> besides: what
    /// makes a way take it, or not.</summary>
    public float EnterCost;
    public float TravelCost = 1;
    /// <summary>How far from a mesh its ends may be.</summary>
    public float SearchRadius = 1;

    public NavigationLink3D() { }

    public static NavigationLink3D Between(Vector3 start, Vector3 end, bool bidirectional = true) =>
        new() { StartPosition = start, EndPosition = end, Bidirectional = bidirectional };
}

/// <summary>Something in the way that moves on its own (a cart, a rolling boulder, a guard who is not an agent): a disc
/// <see cref="Radius"/> wide, <see cref="Height"/> tall from the entity up. Agents with avoidance keep out of its way,
/// taking all of the turning away, as it does not turn for them. With <see cref="AffectPaths"/>, a way does not go
/// through a doorway of the mesh it stands in (one wide enough is narrowed to beside it), and agents find their way
/// again when it has moved.</summary>
[Component(Name = "NavigationObstacle3D", SnakeCaseFields = true)]
public struct NavigationObstacle3D
{
    [Range(0, 100)] public float Radius = 0.5f;
    [Range(0, 100)] public float Height = 1;
    public bool AvoidanceEnabled = true;
    public bool AffectPaths;
    /// <summary>How fast it is going, from where it was a step before.</summary>
    [Result] public Vector3 Velocity;

    public NavigationObstacle3D() { }
}

