// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Navigation;

/// <summary>What a script does with a navigation agent or region through its entity: what graphs reach. A C# script has
/// the same as operations on the component's handle.</summary>
[ScriptApi(Name = "Navigation3D")]
public static class NavigationEntities3D
{
    private static NavigationWorld3D NavigationOf(Entity entity) => entity.World.ModuleOrAdd<NavigationWorld3D>();

    /// <summary>Where the agent should head next: the next corner of its way, found when its target moved, or where it
    /// is once it has finished.</summary>
    public static Vector3 NextPathPosition(this Entity agent) => NavigationOf(agent).NextPathPosition(agent.Id);

    /// <summary>Whether the agent has stopped: there, or as near as its way goes.</summary>
    public static bool IsNavigationFinished(this Entity agent) => NavigationOf(agent).IsFinished(agent.Id);

    /// <summary>Whether the agent got to its target.</summary>
    public static bool IsTargetReached(this Entity agent) => NavigationOf(agent).IsTargetReached(agent.Id);

    /// <summary>How far the agent is from its target, straight.</summary>
    public static float DistanceToTarget(this Entity agent) => NavigationOf(agent).DistanceToTarget(agent.Id);

    /// <summary>The velocity the agent wants: the one that keeps out of the others' way comes back at the end of the fixed
    /// step.</summary>
    public static void SetVelocity(this Entity agent, Vector3 velocity) => NavigationOf(agent).SetVelocity(agent.Id, velocity);

    /// <summary>Bakes the region's navigation mesh from what it takes now, kept in memory.</summary>
    public static void BakeNavigationMesh(this Entity region) => NavigationOf(region).Bake(region.Id);

    /// <summary>Bakes the region's navigation mesh into a <c>.navmesh</c> in the project.</summary>
    public static void BakeNavigationMeshInto(this Entity region, string path) => NavigationOf(region).BakeInto(region.Id, path);
}

/// <summary>Navigation's operations on the components' handles, for C# scripts and systems.
/// <code>
/// var agent = world.Spawn(Transform3D.At(0, 0.9f, -7), new CharacterBody3D(), NavigationAgent3D.To(new(0, 0, 7))).Get&lt;NavigationAgent3D&gt;();
/// var next = agent.NextPathPosition();
/// </code></summary>
public static class NavigationComponents3D
{
    private static NavigationWorld3D NavigationOf(Entity entity) => entity.World.ModuleOrAdd<NavigationWorld3D>();

    extension(Component<NavigationAgent3D> agent)
    {
        public Vector3 NextPathPosition() => NavigationOf(agent.Entity).NextPathPosition(agent.Entity.Id);
        public bool IsNavigationFinished => NavigationOf(agent.Entity).IsFinished(agent.Entity.Id);
        public bool IsTargetReached => NavigationOf(agent.Entity).IsTargetReached(agent.Entity.Id);
        public float DistanceToTarget => NavigationOf(agent.Entity).DistanceToTarget(agent.Entity.Id);
        public void SetVelocity(Vector3 velocity) => NavigationOf(agent.Entity).SetVelocity(agent.Entity.Id, velocity);
        /// <summary>Its way as it was found, its corners from where it was then.</summary>
        public ReadOnlySpan<Vector3> Path => NavigationOf(agent.Entity).PathOf(agent.Entity.Id);
    }

    extension(Component<NavigationRegion3D> region)
    {
        public void Bake() => NavigationOf(region.Entity).Bake(region.Entity.Id);
        public void BakeInto(string path) => NavigationOf(region.Entity).BakeInto(region.Entity.Id, path);
        /// <summary>The mesh it has, if it has one with floor.</summary>
        public NavigationMesh? Mesh => NavigationOf(region.Entity).MeshOf(region.Value);
    }
}
