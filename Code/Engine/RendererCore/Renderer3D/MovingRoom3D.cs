// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>A room that moves with everything in it, beside its transform: a lift, a wagon, a ship's cabin. While the
/// camera is inside its box the light from everywhere is kept as the room has it and goes along, so that the light on
/// its walls stays where it is on them; kept as the world has it, every probe the room sweeps over would have to find
/// its light anew.</summary>
[Component(Name = "MovingRoom3D", SnakeCaseFields = true)]
public struct MovingRoom3D
{
    /// <summary>The middle of its box from the entity, and half the box's size, in metres before its transform's scale.</summary>
    public Vector3 Middle;
    public Vector3 Extents = new(1.5f);

    public MovingRoom3D() { }

    /// <summary>Whether a place in the world is in the box of a room standing at <paramref name="room"/>.</summary>
    internal readonly bool Holds(in Transform3D room, Vector3 place)
    {
        var across = Vector3.Abs(Vector3.Transform(place - room.Position, Quaternion.Conjugate(room.Rotation)) - Middle * room.Scale);
        var half = Extents * Vector3.Abs(room.Scale);
        return across.X <= half.X && across.Y <= half.Y && across.Z <= half.Z;
    }
}

/// <summary>How far the light from everywhere has gone along with the moving rooms the camera was in, one after another.</summary>
internal sealed class MovingRoomRide
{
    private EntityId _in;
    private Vector3 _was;

    /// <summary>All the way gone so far: it stays as it is while the camera is in no room, so that stepping into one or
    /// out of it moves nothing.</summary>
    public Vector3 Gone { get; private set; }

    public void Update(GameWorld world, Vector3 eye)
    {
        var transforms = world.ModuleOrAdd<Transforms3D>();
        foreach (var chunk in world.Entities.Query<Transform3D, MovingRoom3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var rooms = chunk.Column<MovingRoom3D>(1);
            for (var row = 0; row < rooms.Length; row++)
            {
                if (!transforms.TryResolve(chunk.Entities[row], places[row], world.Time.Alpha, out var at) || !rooms[row].Holds(at, eye)) continue;
                if (_in == chunk.Entities[row]) Gone += at.Position - _was;
                (_in, _was) = (chunk.Entities[row], at.Position);
                return;
            }
        }
        _in = default;
    }
}
