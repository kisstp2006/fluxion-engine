// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics3D;

/// <summary>What a script does to a 3D body, a character, an area or a ray through its entity: what graphs reach.
/// A C# script has the same as operations on the component's handle.</summary>
[ScriptApi(Name = "Physics3D"), GraphNode("", "Physics", Icon = "boxOpen")]
public static class PhysicsEntities3D
{
    private static PhysicsWorld3D PhysicsOf(Entity entity) => entity.World.ModuleOrAdd<PhysicsWorld3D>();

    /// <summary>A kick through the centre of mass: the velocity changed at once by the impulse over the mass.</summary>
    [GraphNode("Kick a body in 3D", Words = "impulse push hit jump throw", IsCommon = true)]
    public static void ApplyImpulse(this Entity body, Vector3 impulse) => PhysicsOf(body).ApplyImpulse(body.Id, impulse, Vector3.Zero);

    /// <summary>A kick at <paramref name="offset"/> from the centre of mass, in the world's directions: it turns too.</summary>
    [GraphNode("Kick a body in 3D at a place", Words = "impulse push hit")]
    public static void ApplyImpulseAt(this Entity body, Vector3 impulse, Vector3 offset) => PhysicsOf(body).ApplyImpulse(body.Id, impulse, offset);

    /// <summary>A push through the centre of mass for the next physics step.</summary>
    [GraphNode("Push a body in 3D", Words = "force wind pull")]
    public static void ApplyForce(this Entity body, Vector3 force) => PhysicsOf(body).ApplyForce(body.Id, force, Vector3.Zero);

    [GraphNode("Push a body in 3D at a place", Words = "force wind pull")]
    public static void ApplyForceAt(this Entity body, Vector3 force, Vector3 offset) => PhysicsOf(body).ApplyForce(body.Id, force, offset);

    /// <summary>A turning push for the next physics step, about the axis it points along, as hard as it is long.</summary>
    [GraphNode("Push a body in 3D round", Icon = "refresh", Words = "torque turn spin force")]
    public static void ApplyTorque(this Entity body, Vector3 torque) => PhysicsOf(body).ApplyTorque(body.Id, torque);

    /// <summary>A turning kick: the spin changed at once.</summary>
    [GraphNode("Kick a body in 3D round", Icon = "refresh", Words = "torque turn spin impulse")]
    public static void ApplyTorqueImpulse(this Entity body, Vector3 impulse) => PhysicsOf(body).ApplyTorqueImpulse(body.Id, impulse);

    /// <summary>Moves a character by its velocity for this step, sliding along what it meets; whether anything stopped
    /// it.</summary>
    [GraphNode("Walk with its speed", Icon = "user", Words = "move and slide character velocity", IsCommon = true)]
    public static bool MoveAndSlide(this Entity character) => PhysicsOf(character).MoveAndSlide(character.Id);

    /// <summary>Moves a character by <paramref name="motion"/> beside its own velocity, sliding as <c>MoveAndSlide</c>
    /// does.</summary>
    [GraphNode("Walk by", Icon = "user", Words = "slide move character")]
    public static bool SlideBy(this Entity character, Vector3 motion) => PhysicsOf(character).SlideBy(character.Id, motion);

    /// <summary>Moves a character by <paramref name="motion"/>, stopping short of the first thing in the way: what
    /// stopped it, or none.</summary>
    [GraphNode("Move until something is hit", Icon = "user", Words = "move and collide character stop")]
    public static Collision3D? MoveAndCollide(this Entity character, Vector3 motion) => PhysicsOf(character).MoveAndCollide(character.Id, motion);

    /// <summary>How many things a character's last slide met.</summary>
    [GraphNode("How many things it slid along", Icon = "user", Words = "slide collision count character")]
    public static int SlideCollisionCount(this Entity character) => PhysicsOf(character).SlideCollisions(character.Id).Length;

    /// <summary>The <paramref name="index"/>th thing a character's last slide met, in order.</summary>
    [GraphNode("Thing it slid along", Icon = "user", Words = "slide collision character")]
    public static Collision3D SlideCollision(this Entity character, int index) => PhysicsOf(character).SlideCollisions(character.Id)[index];

    /// <summary>Whether a body is in an area now.</summary>
    [Pure, GraphNode("Is a body in the area", Icon = "marquee", Words = "overlap inside trigger zone")]
    public static bool HasOverlappingBodies(this Entity area) => PhysicsOf(area).HasOverlapping(area.Id);

    /// <summary>Whether a monitorable area is in an area now.</summary>
    [Pure, GraphNode("Is another area in the area", Icon = "marquee", Words = "overlap inside trigger zone")]
    public static bool HasOverlappingAreas(this Entity area) => PhysicsOf(area).HasOverlapping(area.Id, areas: true);

    /// <summary>The bodies in an area now.</summary>
    [Pure, GraphNode("Bodies in the area", Icon = "list", Words = "all every each overlap inside trigger zone loop", IsCommon = true)]
    public static ScriptList<Entity> BodiesInside(this Entity area)
    {
        var inside = area.World.Lists.Pass<Entity>();
        PhysicsOf(area).AddOverlapping(area.Id, inside);
        return inside;
    }

    /// <summary>Whether <paramref name="other"/>, a body or an area, is in <paramref name="area"/> now.</summary>
    [Pure, GraphNode("Is a thing in the area", Icon = "marquee", Words = "overlap inside trigger zone player", IsCommon = true)]
    public static bool Overlaps(this Entity area, Entity other) => PhysicsOf(area).Overlaps(area.Id, other.Id);

    /// <summary>Asks a <see cref="RayCast3D"/> now rather than at the next physics step.</summary>
    [GraphNode("Ask the ray now", Icon = "arrowRight", Words = "raycast update force")]
    public static void ForceRaycastUpdate(this Entity ray) => PhysicsOf(ray).UpdateRayCast(ray.Id);

    /// <summary>Two bodies that never collide, counted: as many removes as adds let them collide again.</summary>
    [GraphNode("Never hit a thing", Words = "collision exception ignore pass through")]
    public static void AddCollisionExceptionWith(this Entity body, Entity other) => PhysicsOf(body).AddException(body.Id, other.Id);

    [GraphNode("Hit a thing again", Words = "collision exception ignore pass through")]
    public static void RemoveCollisionExceptionWith(this Entity body, Entity other) => PhysicsOf(body).RemoveException(body.Id, other.Id);
}

/// <summary>The physics' operations on the 3D components' handles, for C# scripts and systems.
/// <code>
/// var crate = world.Spawn(Transform3D.At(0, 4, 0), new RigidBody3D(), Collider3D.Box(new(0.5f))).Get&lt;RigidBody3D&gt;();
/// crate.ApplyImpulse(new Vector3(0, 5, 0));
/// </code></summary>
public static class PhysicsComponents3D
{
    private static PhysicsWorld3D PhysicsOf(Entity entity) => entity.World.ModuleOrAdd<PhysicsWorld3D>();

    extension(Component<RigidBody3D> body)
    {
        /// <summary>A kick: at <paramref name="offset"/> from the centre of mass, in the world's directions, it turns too.</summary>
        public void ApplyImpulse(Vector3 impulse, Vector3 offset = default) => PhysicsOf(body.Entity).ApplyImpulse(body.Entity.Id, impulse, offset);

        /// <summary>A push for the next physics step, at <paramref name="offset"/> from the centre of mass.</summary>
        public void ApplyForce(Vector3 force, Vector3 offset = default) => PhysicsOf(body.Entity).ApplyForce(body.Entity.Id, force, offset);

        public void ApplyTorque(Vector3 torque) => PhysicsOf(body.Entity).ApplyTorque(body.Entity.Id, torque);

        public void ApplyTorqueImpulse(Vector3 impulse) => PhysicsOf(body.Entity).ApplyTorqueImpulse(body.Entity.Id, impulse);
    }

    extension(Component<CharacterBody3D> character)
    {
        /// <summary>Moves it by its velocity for this step, sliding along what it meets; whether anything stopped it.</summary>
        public bool MoveAndSlide() => PhysicsOf(character.Entity).MoveAndSlide(character.Entity.Id);

        /// <summary>By a motion beside its velocity, sliding the same way.</summary>
        public bool SlideBy(Vector3 motion) => PhysicsOf(character.Entity).SlideBy(character.Entity.Id, motion);

        /// <summary>Moves it by <paramref name="motion"/>, stopping short of the first thing in the way.</summary>
        public Collision3D? MoveAndCollide(Vector3 motion) => PhysicsOf(character.Entity).MoveAndCollide(character.Entity.Id, motion);

        /// <summary>What its last slide met, in order: good until its next.</summary>
        public ReadOnlySpan<Collision3D> SlideCollisions => PhysicsOf(character.Entity).SlideCollisions(character.Entity.Id);
    }

    extension(Component<Area3D> area)
    {
        /// <summary>The bodies in it now, or with <paramref name="areas"/> the areas, as many as <paramref name="found"/>
        /// holds: how many.</summary>
        public int Overlapping(Span<EntityId> found, bool areas = false) => PhysicsOf(area.Entity).Overlapping(area.Entity.Id, found, areas);

        public bool Overlaps(Entity other) => PhysicsOf(area.Entity).Overlaps(area.Entity.Id, other.Id);
    }

    extension(Component<RayCast3D> ray)
    {
        /// <summary>Asks it now rather than at the next physics step.</summary>
        public void ForceUpdate() => PhysicsOf(ray.Entity).UpdateRayCast(ray.Entity.Id);
    }
}
