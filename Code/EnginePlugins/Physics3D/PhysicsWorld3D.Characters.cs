// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using PhysicsTransform = Fluxion.Physics3D.Transform;

namespace Fluxion.Plugins.Physics3D;

/// <summary>Bodies the game moves: <see cref="CharacterBody3D"/>. Moved where the game says, stopping at what they
/// meet and sliding along it, and never pushed about. <c>MoveAndSlide</c> moves one by its velocity for the step in
/// as many as <see cref="CharacterBody3D.MaxSlides"/> pieces, each stopping <see cref="CharacterBody3D.SafeMargin"/>
/// short of what it meets; what it met is a floor, a wall or a ceiling by how it faces the up direction; it stays put
/// on a slope, keeps to the floor walking off the top of one or down a step, walks up kerbs and stairs, and is carried by
/// a floor that moves. Before it moves, a body something pushed into is put back out. It goes through what it has a
/// collision exception with.</summary>
public sealed partial class PhysicsWorld3D
{
    private const int MostOverlaps = 16;
    private const int MostRecoveries = 4;
    private const int FirstMoverRoom = 8;
    private const float LeastMotion = 1e-14f;
    private const float LeastStep = 1e-4f;
    private const float LeastForward = 1e-10f;
    /// <summary>How much less steep than the floor's angle a floor must be, so a floor at its very limit holds.</summary>
    private const float FloorTolerance = 0.01f;
    /// <summary>How little a lift may be, of the step height, before a step up is given up.</summary>
    private const float LeastLift = 0.25f;

    /// <summary>How finely a way past an excepted body is searched: of the character's thickness a piece, a hull's taken
    /// for the least, in metres, and how often the piece where it meets something is halved.</summary>
    private const float SearchedPiece = 0.5f, ThinHull = 0.1f;
    private const int SearchedHalvings = 10;
    /// <summary>How squarely a move must go into what it touches to be stopped by it, as the cosine of the angle.</summary>
    private const float LeastInto = 1e-3f;

    private enum Facing : byte { Floor, Wall, Ceiling }

    /// <summary>A character's body as a move sees it: how many shapes it has, read once into <see cref="_moverShapes"/>, and where it is now.</summary>
    private struct Mover
    {
        public EntityId Entity;
        public Body Body;
        public Vector3 Position;
        public Quaternion Rotation;
        public int ShapeCount;
        public float Margin;
    }

    /// <summary>The shapes of the character that moves: one at a time does.</summary>
    private (Geometry Geometry, PhysicsTransform Offset, uint Mask)[] _moverShapes = new (Geometry, PhysicsTransform, uint)[FirstMoverRoom];

    private readonly Dictionary<EntityId, List<Collision3D>> _slides = [];
    private readonly List<EntityId> _deadSlides = [];
    private ushort _slideSweep;

    /// <summary>What a character's last <c>MoveAndSlide</c> met, in order.</summary>
    public ReadOnlySpan<Collision3D> SlideCollisions(EntityId character) =>
        _slides.TryGetValue(character, out var met) ? CollectionsMarshal.AsSpan(met) : [];

    /// <summary>Moves <paramref name="character"/> by <paramref name="motion"/>, stopping its safe margin short of the
    /// first thing in the way. What stopped it, or none for nothing.</summary>
    public Collision3D? MoveAndCollide(EntityId character, Vector3 motion)
    {
        ref var state = ref CharacterOf(character);
        var mover = MoverOf(character, state.SafeMargin);
        Recover(ref mover);
        var hit = Advance(ref mover, motion, out _, out _);
        Finish(ref mover);
        return hit;
    }

    /// <summary>Moves <paramref name="character"/> by its velocity for this step, sliding along what it meets, and says
    /// what it stands on. Whether anything stopped it.</summary>
    public bool MoveAndSlide(EntityId character) => Slide(character, null);

    /// <summary>Moves <paramref name="character"/> by <paramref name="motion"/> as <see cref="MoveAndSlide"/> does, sliding,
    /// stepping up and keeping to the floor, beside its own velocity, which stays as it is: for a step an animation makes, or
    /// a player walking about their room. What it meets is added to its <see cref="SlideCollisions"/>. Whether anything
    /// stopped it.</summary>
    public bool SlideBy(EntityId character, Vector3 motion) => Slide(character, motion);

    /// <summary>A character's move: by its velocity for this step, or by <paramref name="given"/> beside it.</summary>
    private bool Slide(EntityId character, Vector3? given)
    {
        ref var held = ref CharacterOf(character);
        var state = held;
        var mover = MoverOf(character, state.SafeMargin);
        var up = UpOf(state);
        var floorVelocity = CarryBefore(ref mover, state, up);
        var floor = EntityId.None;
        Recover(ref mover);
        var result = state;
        result.OnFloor = result.OnWall = result.OnCeiling = false;
        result.FloorNormal = result.WallNormal = Vector3.Zero;
        var motion = given ?? state.Velocity * World.Time.Delta;
        var collided = false;
        var slides = (int)Math.Max(state.MaxSlides, 1u);
        var met = SlidesOf(character, slides, keep: given is not null);
        for (var slide = 0; slide < slides; slide++)
        {
            if (motion.LengthSquared() < LeastMotion) break;
            if (Advance(ref mover, motion, out _, out var rest) is not { } hit) break;
            collided = true;
            met.Add(hit);
            var normal = hit.Normal;
            switch (FacingOf(state, up, normal))
            {
                case Facing.Floor:
                    result.OnFloor = true;
                    floor = hit.Collider;
                    result.FloorNormal = normal;
                    if (Vector3.Dot(result.Velocity, up) < 0) result.Velocity -= up * Vector3.Dot(result.Velocity, up);
                    if (state.FloorStopOnSlope) rest -= up * Vector3.Dot(rest, up);
                    break;
                case Facing.Ceiling:
                    result.OnCeiling = true;
                    if (Vector3.Dot(result.Velocity, normal) < 0) result.Velocity -= normal * Vector3.Dot(result.Velocity, normal);
                    break;
                default:
                    // A kerb, a stair: walked up onto from the floor.
                    if (state.MotionMode == MotionMode3D.Grounded && state.OnFloor && state.MaxStepHeight > 0 && StepUp(ref mover, rest, up, state) is { } left)
                    {
                        result.OnFloor = true;
                        motion = left;
                        continue;
                    }
                    result.OnWall = true;
                    result.WallNormal = normal;
                    // A wall stops what goes into it - but not the fall along it.
                    var flat = Flatten(normal, up, state.MotionMode);
                    if (Vector3.Dot(result.Velocity, flat) < 0) result.Velocity -= flat * Vector3.Dot(result.Velocity, flat);
                    // Nor does one that leans away lift who walks into it off the floor.
                    if (state.OnFloor && Vector3.Dot(normal, up) > 0) normal = flat;
                    break;
            }
            // What is left slides along what it met.
            motion = rest - normal * MathF.Min(Vector3.Dot(rest, normal), 0);
        }
        // Walked off the top of a slope, down a step, or on down a ramp: kept to the floor below every step, or a step
        // that stayed up would be followed by one that fell twice as far: a shake going down a ramp.
        if (state.MotionMode == MotionMode3D.Grounded && state.OnFloor && state.FloorSnapLength > 0 && Vector3.Dot(result.Velocity, up) <= 0
            && Cast(mover, -up * state.FloorSnapLength) is { } below && FacingOf(state, up, below.Normal) == Facing.Floor)
        {
            MoveBy(ref mover, -up * state.FloorSnapLength * below.Fraction);
            result.OnFloor = true;
            result.FloorNormal = below.Normal;
            floor = EntityOf(below.Shape);
            if (Vector3.Dot(result.Velocity, up) < 0) result.Velocity -= up * Vector3.Dot(result.Velocity, up);
        }
        // Standing on a floor it did not move into this step: resting on it.
        if (state.MotionMode == MotionMode3D.Grounded && !result.OnFloor && Vector3.Dot(result.Velocity, up) <= 0
            && Cast(mover, -up * (2 * state.SafeMargin)) is { } under && FacingOf(state, up, under.Normal) == Facing.Floor)
        {
            result.OnFloor = true;
            result.FloorNormal = under.Normal;
            floor = EntityOf(under.Shape);
        }
        // Up a step, it is on a floor it has not met yet.
        if (result.OnFloor && floor.IsNone && Cast(mover, -up * (2 * state.SafeMargin)) is { } stood) floor = EntityOf(stood.Shape);
        Stand(character, floor, moving: given is null);
        if (given is not null)
        {
            result.Velocity = state.Velocity;
            result.OnWall |= state.OnWall;
            floorVelocity = state.FloorVelocity;
        }
        result.Floor = floor;
        result.FloorVelocity = result.OnFloor ? floorVelocity : Vector3.Zero;
        // Jumped or walked off a floor that moves: on with its speed.
        if (!result.OnFloor && state.OnFloor && state.KeepFloorVelocity) result.Velocity += floorVelocity;
        Finish(ref mover);
        ref var written = ref _entities.Find<CharacterBody3D>(character, _characterId);
        if (!Unsafe.IsNullRef(ref written)) written = result;
        return collided;
    }

    private ref CharacterBody3D CharacterOf(EntityId character)
    {
        ref var state = ref _entities.Find<CharacterBody3D>(character, _characterId);
        if (Unsafe.IsNullRef(ref state)) throw new InvalidOperationException($"{character} has no CharacterBody3D");
        return ref state;
    }

    /// <summary>The character's list of what its slide met, emptied unless <paramref name="keep"/>, with room for every slide: the first thing it
    /// meets takes no memory.</summary>
    private List<Collision3D> SlidesOf(EntityId character, int slides, bool keep)
    {
        if (++_slideSweep == 0)
        {
            // Now and then, the lists of characters that are gone let go of.
            foreach (var kept in _slides.Keys)
                if (!_entities.IsAlive(kept)) _deadSlides.Add(kept);
            foreach (var dead in _deadSlides) _slides.Remove(dead);
            _deadSlides.Clear();
        }
        ref var met = ref CollectionsMarshal.GetValueRefOrAddDefault(_slides, character, out _);
        met ??= new List<Collision3D>(slides);
        if (!keep) met.Clear();
        met.EnsureCapacity(met.Count + slides);
        return met;
    }

    /// <summary>The character's body, made now if the physics has not seen it, and put where its transform is when
    /// that moved since: its shapes read once for the move.</summary>
    private Mover MoverOf(EntityId character, float margin)
    {
        var body = BodyOfObject(character);
        if (body.IsNone)
        {
            Sync();
            body = BodyOfObject(character);
            if (body.IsNone) throw new InvalidOperationException($"{character} has no body: no Transform3D, or a chain above it that cannot be placed");
        }
        else
        {
            ref var link = ref _bodies[character.Index];
            ref var place = ref _entities.Find<Transform3D>(character, _transformId);
            if (!Unsafe.IsNullRef(ref place)) Update(ref link, place, link.Rigid, followsParent: false);
        }
        var state = Physics.Get(body);
        var mover = new Mover { Entity = character, Body = body, Position = state.Transform.Position, Rotation = state.Transform.Rotation, Margin = margin };
        foreach (var shape in ShapesOnBody(body))
        {
            if (!Physics.TryGet(shape, out var definition, out _, out _) || definition.Sensor) continue;
            if (mover.ShapeCount == _moverShapes.Length) Array.Resize(ref _moverShapes, 2 * _moverShapes.Length);
            _moverShapes[mover.ShapeCount++] = (definition.Geometry, definition.Offset, definition.Filter.Mask);
        }
        return mover;
    }

    private static PhysicsTransform ShapePlaced(in Mover mover, in PhysicsTransform offset) =>
        new(mover.Position + Vector3.Transform(offset.Position, mover.Rotation), Quaternion.Concatenate(offset.Rotation, mover.Rotation));

    /// <summary>The nearest thing any of the body's shapes meets along <paramref name="motion"/>: one it started
    /// against stops it only when it moves into it.</summary>
    private ShapeHit? Cast(in Mover mover, Vector3 motion)
    {
        ShapeHit? best = null;
        for (var index = 0; index < mover.ShapeCount; index++)
        {
            var (geometry, offset, mask) = _moverShapes[index];
            var filter = new QueryFilter { Mask = mask, Ignore = mover.Body, Margin = mover.Margin };
            if (!Physics.CastShape(geometry, ShapePlaced(mover, offset), motion, out var hit, filter)) continue;
            if (IsExcepted(mover.Entity, hit.Shape))
            {
                // The one it goes through hides what is past it.
                if (SearchPast(mover, index, motion) is not { } past) continue;
                hit = past;
            }
            if (hit.InitiallyOverlapping) continue;
            if (best is not { } found || hit.Fraction < found.Fraction) best = hit;
        }
        return best;
    }

    /// <summary>Whether a shape is of something the character has a collision exception with.</summary>
    private bool IsExcepted(EntityId character, Shape shape) =>
        _exceptions.Count > 0 && ObjectOf(EntityOf(shape)) is { IsNone: false } other && _exceptions.ContainsKey(EntityPair.Of(character, other));

    /// <summary>The first thing one of the body's shapes meets along <paramref name="motion"/> that it has no exception with,
    /// found by asking what it is in at places along the way.</summary>
    private ShapeHit? SearchPast(in Mover mover, int index, Vector3 motion)
    {
        var length = motion.Length();
        if (length < LeastStep) return null;
        var placed = ShapePlaced(mover, _moverShapes[index].Offset);
        var pieces = (int)MathF.Ceiling(length / MathF.Max(ThicknessOf(_moverShapes[index].Geometry) * SearchedPiece, LeastStep));
        var free = 0f;
        for (var piece = 0; piece <= pieces; piece++)
        {
            var reached = (float)piece / pieces;
            if (InTheWay(mover, index, placed, motion, reached) is not { } found) { free = reached; continue; }
            for (var halving = 0; halving < SearchedHalvings && reached > free; halving++)
            {
                var middle = (free + reached) / 2;
                if (InTheWay(mover, index, placed, motion, middle) is { } nearer) (reached, found) = (middle, nearer);
                else free = middle;
            }
            return new ShapeHit { Shape = found.Shape, Body = found.Body, Point = found.Point, Normal = found.Normal, Fraction = free };
        }
        return null;
    }

    /// <summary>How thin a shape is, from its middle out: a hull is taken for a thin one.</summary>
    private static float ThicknessOf(in Geometry geometry) => geometry.Type switch
    {
        GeometryType.Sphere => geometry.Radius,
        GeometryType.Box => MathF.Min(geometry.Half.X, MathF.Min(geometry.Half.Y, geometry.Half.Z)),
        GeometryType.Capsule or GeometryType.Cylinder => geometry.RoundRadius,
        _ => ThinHull,
    };

    /// <summary>What a shape of the body goes into with <paramref name="fraction"/> of its motion made.</summary>
    private Penetration? InTheWay(in Mover mover, int index, in PhysicsTransform placed, Vector3 motion, float fraction)
    {
        var (geometry, _, mask) = _moverShapes[index];
        Span<Penetration> found = stackalloc Penetration[MostOverlaps];
        var filter = new QueryFilter { Mask = mask, Ignore = mover.Body, Margin = mover.Margin };
        foreach (var solid in Physics.Penetrations(geometry, placed with { Position = placed.Position + motion * fraction }, found, filter))
            if (Vector3.Dot(solid.Normal, motion) < -LeastInto * motion.Length() && !IsExcepted(mover.Entity, solid.Shape)) return solid;
        return null;
    }

    /// <summary>Pushes the body out of whatever it is nearer than its margin: the deepest first, a few times over.</summary>
    private void Recover(ref Mover mover)
    {
        var tolerance = 0.25f * Settings.LinearSlop;
        Span<Penetration> found = stackalloc Penetration[MostOverlaps];
        for (var attempt = 0; attempt < MostRecoveries; attempt++)
        {
            Penetration? deepest = null;
            for (var index = 0; index < mover.ShapeCount; index++)
            {
                var (geometry, offset, mask) = _moverShapes[index];
                var filter = new QueryFilter { Mask = mask, Ignore = mover.Body, Margin = mover.Margin };
                foreach (var pushed in Physics.Penetrations(geometry, ShapePlaced(mover, offset), found, filter))
                    if ((deepest is not { } held || pushed.Depth > held.Depth) && !IsExcepted(mover.Entity, pushed.Shape)) deepest = pushed;
            }
            if (deepest is not { } outward || outward.Depth <= tolerance + mover.Margin * 0.5f) return;
            MoveBy(ref mover, outward.Normal * (outward.Depth - mover.Margin * 0.5f));
        }
    }

    /// <summary>One piece of a move: as far along <paramref name="motion"/> as it goes, and what stopped it.</summary>
    private Collision3D? Advance(ref Mover mover, Vector3 motion, out Vector3 travel, out Vector3 remainder)
    {
        if (Cast(mover, motion) is not { } hit)
        {
            MoveBy(ref mover, motion);
            (travel, remainder) = (motion, Vector3.Zero);
            return null;
        }
        travel = motion * hit.Fraction;
        MoveBy(ref mover, travel);
        remainder = motion - travel;
        var shape = EntityOf(hit.Shape);
        var owner = shape.IsNone ? EntityId.None : ObjectOf(shape) is { IsNone: false } found ? found : shape;
        return new Collision3D(owner, shape, hit.Point, hit.Normal, travel.Length(), remainder.Length());
    }

    /// <summary>Up by the step height, on along the ground, and down onto a floor: what is left of the motion when that
    /// worked, undone when there is no room above, the edge is higher than the step, or there is no floor past it.</summary>
    private Vector3? StepUp(ref Mover mover, Vector3 motion, Vector3 up, in CharacterBody3D state)
    {
        var forward = motion - up * Vector3.Dot(motion, up);
        if (forward.LengthSquared() < LeastForward) return null;
        var lift = up * state.MaxStepHeight;
        var raised = Cast(mover, lift) is { } above ? lift * above.Fraction : lift;
        if (raised.Length() < state.MaxStepHeight * LeastLift) return null;
        MoveBy(ref mover, raised);
        var went = Cast(mover, forward) is { } ahead ? forward * ahead.Fraction : forward;
        if (went.Length() < LeastStep)
        {
            MoveBy(ref mover, -raised);
            return null;
        }
        MoveBy(ref mover, went);
        var drop = -raised - up * (state.SafeMargin * 2);
        if (Cast(mover, drop) is { } below && !RollsAway(below) && (FacingOf(state, up, below.Normal) == Facing.Floor || FloorAhead(ref mover, forward, drop, up, state)))
        {
            MoveBy(ref mover, drop * below.Fraction);
            return forward - went;
        }
        MoveBy(ref mover, -(went + raised));
        return null;
    }

    /// <summary>Whether what was met is a loose ball, which is no step: it is gone from under a foot.</summary>
    private bool RollsAway(in ShapeHit met) =>
        Physics.TryGet(met.Shape, out var shape, out var body, out _) && shape.Geometry.Type == GeometryType.Sphere && Physics.Get(body).Type == BodyType.Dynamic;

    /// <summary>Whether there is a floor to come down onto further on than the raised body has got, looked for as far
    /// on as it may step up; the body is left where it was.</summary>
    private bool FloorAhead(ref Mover mover, Vector3 forward, Vector3 drop, Vector3 up, in CharacterBody3D state)
    {
        var reach = Vector3.Normalize(forward) * state.MaxStepHeight;
        var on = Cast(mover, reach) is { } hit ? reach * hit.Fraction : reach;
        if (on.Length() < LeastStep) return false;
        MoveBy(ref mover, on);
        var below = Cast(mover, drop);
        MoveBy(ref mover, -on);
        return below is { } floor && FacingOf(state, up, floor.Normal) == Facing.Floor;
    }

    /// <summary>A wall's normal with its up part taken out, so stopping at a wall that leans does not stop a fall.</summary>
    private static Vector3 Flatten(Vector3 normal, Vector3 up, MotionMode3D mode)
    {
        if (mode == MotionMode3D.Floating) return normal;
        var flat = normal - up * Vector3.Dot(normal, up);
        return flat.LengthSquared() > LeastMotion ? Vector3.Normalize(flat) : normal;
    }

    private static Facing FacingOf(in CharacterBody3D state, Vector3 up, Vector3 normal)
    {
        if (state.MotionMode == MotionMode3D.Floating) return Facing.Wall;
        var steep = MathF.Cos(state.MaxFloorAngle) - FloorTolerance;
        if (Vector3.Dot(normal, up) >= steep) return Facing.Floor;
        if (Vector3.Dot(normal, -up) >= steep) return Facing.Ceiling;
        return Facing.Wall;
    }

    /// <summary>The body moved by <paramref name="delta"/> in the world, at once.</summary>
    private void MoveBy(ref Mover mover, Vector3 delta)
    {
        if (delta == Vector3.Zero) return;
        mover.Position += delta;
        Physics.SetTransform(mover.Body, mover.Position, mover.Rotation);
    }

    /// <summary>Where the move left the body written into its entity, and kept as where the body was put, so the next
    /// sync takes it for no move.</summary>
    private void Finish(ref Mover mover)
    {
        ref var place = ref _entities.Find<Transform3D>(mover.Entity, _transformId);
        if (Unsafe.IsNullRef(ref place)) return;
        if (!TryLocal(mover.Entity, ref place, mover.Position, mover.Rotation)) return;
        ref var link = ref _bodies[mover.Entity.Index];
        if (link.Entity != mover.Entity) return;
        link.Placed = link.Placed with { Position = mover.Position, Rotation = mover.Rotation };
        link.Transform = place;
        link.Parent = _tree.ParentOf(mover.Entity);
    }
}
