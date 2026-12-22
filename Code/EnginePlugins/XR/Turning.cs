// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.XR;

/// <summary>Turns a headset's work asks for, of things that look along their -z.</summary>
public static class Turning
{
    /// <summary>The turn that takes x, y and z to these three axes.</summary>
    public static Quaternion FromAxes(Vector3 x, Vector3 y, Vector3 z) =>
        Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1));

    /// <summary>The turn that looks along <paramref name="way"/> with the head up.</summary>
    public static Quaternion Facing(Vector3 way) =>
        way.LengthSquared() < XrHeadset.LeastLevelFacing ? Quaternion.Identity
            : Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-way.X, -way.Z)) *
              Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.Atan2(way.Y, new Vector2(way.X, way.Z).Length()));

    /// <summary>How far to the left a head turned <paramref name="turn"/> faces along the floor, in radians. One that looks
    /// straight down or up faces where its top or its chin points.</summary>
    public static float Yaw(Quaternion turn)
    {
        var facing = Vector3.Transform(-Vector3.UnitZ, turn);
        var up = Vector3.Transform(Vector3.UnitY, turn);
        // Straight down the head faces no way along the floor but its top points ahead; straight up, its chin does.
        var way = facing - up * facing.Y;
        return way.X * way.X + way.Z * way.Z < XrHeadset.LeastLevelFacing ? 0 : MathF.Atan2(-way.X, -way.Z);
    }

    /// <summary>The same turn about the upright alone.</summary>
    public static Quaternion Level(Quaternion turn) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, Yaw(turn));
}
