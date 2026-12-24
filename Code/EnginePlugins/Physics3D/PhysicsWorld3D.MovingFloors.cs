// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Physics3D;
using PhysicsTransform = Fluxion.Physics3D.Transform;

namespace Fluxion.Plugins.Physics3D;

/// <summary>Characters carried by the floor they stand on: a lift, a train, a turning platform. Where the floor was is
/// kept when a character comes to stand on it, and the character goes wherever that place of the floor goes, turning with
/// it: before its own move, and once more after the physics moved the floors, so it makes no difference whether the floor
/// moves before the character or after it, by its transform or by a kinematic body's velocity.</summary>
public sealed partial class PhysicsWorld3D
{
    /// <summary>How small a turn of the floor is none.</summary>
    private const float LeastTurn = 1e-7f;

    /// <summary>What a character stands on.</summary>
    private struct Ride
    {
        /// <summary>The collider it stands on, and where that was when the character was last put on it.</summary>
        public EntityId Floor;
        public PhysicsTransform Placed;
        /// <summary>How far the floor took it since its last move of its own.</summary>
        public Vector3 Carried;
    }

    private readonly Dictionary<EntityId, Ride> _rides = [];
    private readonly List<EntityId> _rideEnds = [];

    /// <summary>Where a collider is, by the physics; none for one with no shape.</summary>
    private PhysicsTransform? PlaceOfFloor(EntityId collider)
    {
        if (collider.Index >= (uint)_shapes.Length) return null;
        ref readonly var link = ref _shapes[collider.Index];
        if (link.Entity != collider || !Physics.TryGet(link.Shape, out var definition, out _, out _)) return null;
        var body = Physics.Get(link.Body).Transform;
        return new PhysicsTransform(body.Position + Vector3.Transform(definition.Offset.Position, body.Rotation),
                                    Quaternion.Concatenate(definition.Offset.Rotation, body.Rotation));
    }

    /// <summary>Puts the body of a floor where its transform is now, before the next step's sync does.</summary>
    private void SyncFloor(EntityId collider)
    {
        if (collider.Index >= (uint)_shapes.Length || _shapes[collider.Index].Entity != collider) return;
        var owner = _shapes[collider.Index].Owner;
        ref var place = ref _entities.Find<Transform3D>(owner, _transformId);
        ref var link = ref _bodies[owner.Index];
        if (Unsafe.IsNullRef(ref place) || link.Entity != owner) return;
        if (link.Role == Role.Static) SyncStatic(owner, place, new Shared { Parent = _tree.ParentOf(owner) });
        else Update(ref link, place, link.Rigid, followsParent: link.Role == Role.Area);
    }

    /// <summary>Moves the character as far as its floor went since it was last put on it.</summary>
    private void Carry(ref Mover mover, ref Ride ride, Vector3 up)
    {
        if (PlaceOfFloor(ride.Floor) is not { } now)
        {
            ride.Floor = EntityId.None;
            return;
        }
        var turned = Quaternion.Concatenate(Quaternion.Inverse(ride.Placed.Rotation), now.Rotation);
        var to = now.Position + Vector3.Transform(mover.Position - ride.Placed.Position, turned);
        var motion = to - mover.Position;
        ride.Placed = now;
        // Only the turn about its up: one on a floor that tips stays upright.
        var about = Vector3.Dot(new Vector3(turned.X, turned.Y, turned.Z), up);
        if (MathF.Abs(about) > LeastTurn)
        {
            mover.Rotation = Quaternion.Normalize(Quaternion.Concatenate(mover.Rotation, Quaternion.Normalize(new Quaternion(up * about, turned.W))));
            Physics.SetTransform(mover.Body, mover.Position, mover.Rotation);
        }
        if (motion.LengthSquared() < LeastMotion) return;
        var from = mover.Position;
        Advance(ref mover, motion, out _, out _);
        ride.Carried += mover.Position - from;
    }

    /// <summary>Before a character's own move: with its floor, as far as that has gone. How fast that was.</summary>
    private Vector3 CarryBefore(ref Mover mover, in CharacterBody3D state, Vector3 up)
    {
        ref var ride = ref CollectionsMarshal.GetValueRefOrNullRef(_rides, mover.Entity);
        if (Unsafe.IsNullRef(ref ride)) return Vector3.Zero;
        if (state.FollowFloor && state.OnFloor)
        {
            SyncFloor(ride.Floor);
            Carry(ref mover, ref ride, up);
        }
        var seconds = World.Time.Delta;
        return seconds > 0 ? ride.Carried / seconds : Vector3.Zero;
    }

    /// <summary>Keeps what the character stands on after its move, or that it stands on nothing. How far the floor has
    /// carried it is counted from its last move of its own (<paramref name="moving"/>).</summary>
    private void Stand(EntityId character, EntityId floor, bool moving)
    {
        var carried = !moving && _rides.TryGetValue(character, out var ride) ? ride.Carried : Vector3.Zero;
        if (!floor.IsNone && PlaceOfFloor(floor) is { } placed) _rides[character] = new Ride { Floor = floor, Placed = placed, Carried = carried };
        else _rides.Remove(character);
    }

    /// <summary>After a step moved the floors: those who stand on them go too, whether they move themselves or not.</summary>
    private void CarryAfterStep()
    {
        _rideEnds.Clear();
        foreach (var character in _rides.Keys)
        {
            ref var ride = ref CollectionsMarshal.GetValueRefOrNullRef(_rides, character);
            ref var state = ref _entities.Find<CharacterBody3D>(character, _characterId);
            if (!_entities.IsAlive(character) || Unsafe.IsNullRef(ref state) || PlaceOfFloor(ride.Floor) is not { } now)
            {
                _rideEnds.Add(character);
                continue;
            }
            if (!state.FollowFloor || now.Position == ride.Placed.Position && now.Rotation == ride.Placed.Rotation || BodyOfObject(character).IsNone) continue;
            var mover = MoverOf(character, state.SafeMargin);
            Carry(ref mover, ref ride, UpOf(state));
            Finish(ref mover);
        }
        foreach (var gone in _rideEnds) _rides.Remove(gone);
    }

    private static Vector3 UpOf(in CharacterBody3D state) =>
        state.UpDirection.LengthSquared() > LeastMotion ? Vector3.Normalize(state.UpDirection) : Vector3.UnitY;
}
