// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Core.Spatial;

/// <summary>Rotations as pitch, yaw and roll in degrees, about x, y and z, the yaw applied last: what a person reads and types.</summary>
public static class RotationAngles
{
    /// <summary>The sine of a pitch from which on it looks straight up or down, where yaw and roll turn about one axis.</summary>
    private const float GimbalSine = 0.99999f;
    private const float Turn = 360, HalfTurn = Turn / 2;

    public static Quaternion ToRotation(Vector3 degrees) =>
        Quaternion.CreateFromYawPitchRoll(float.DegreesToRadians(degrees.Y), float.DegreesToRadians(degrees.X), float.DegreesToRadians(degrees.Z));

    /// <summary>The angles of a rotation: the pitch within a quarter turn, and yaw and roll within half of one.</summary>
    public static Vector3 ToDegrees(Quaternion rotation)
    {
        var (x, y, z, w) = (rotation.X, rotation.Y, rotation.Z, rotation.W);
        var sinePitch = Math.Clamp(-2 * (y * z - w * x), -1, 1);
        var pitch = MathF.Asin(sinePitch);
        float yaw, roll;
        if (MathF.Abs(sinePitch) > GimbalSine)
        {
            yaw = MathF.Atan2(-2 * (x * z - w * y), 1 - 2 * (y * y + z * z));
            roll = 0;
        }
        else
        {
            yaw = MathF.Atan2(2 * (x * z + w * y), 1 - 2 * (x * x + y * y));
            roll = MathF.Atan2(2 * (x * y + w * z), 1 - 2 * (x * x + z * z));
        }
        return new Vector3(float.RadiansToDegrees(pitch), float.RadiansToDegrees(yaw), float.RadiansToDegrees(roll));
    }

    /// <summary>The angles of a rotation that are the nearest to <paramref name="near"/>, of all those that say the same: so a thing that turns on and on has angles that grow, and
    /// none leaps from one end of a turn to the other.</summary>
    public static Vector3 ToDegrees(Quaternion rotation, Vector3 near)
    {
        var angles = ToDegrees(rotation);
        if (MathF.Abs(MathF.Sin(float.DegreesToRadians(angles.X))) > GimbalSine)
        {
            // Yaw and roll turn about one axis: what is asked of both is shared between them.
            var side = MathF.Sign(angles.X);
            var more = NearestTurn(angles.Y + side * near.Z, near.Y) - (angles.Y + side * near.Z);
            var roll = near.Z + side * (near.Y - (angles.Y + side * near.Z + more)) / 2;
            return new Vector3(NearestTurn(angles.X, near.X), angles.Y + side * roll + more, roll);
        }
        // Over the top and turned about is the same as straight on.
        var (one, other) = (Nearest(angles, near), Nearest(new Vector3(HalfTurn - angles.X, angles.Y + HalfTurn, angles.Z + HalfTurn), near));
        return Vector3.DistanceSquared(one, near) <= Vector3.DistanceSquared(other, near) ? one : other;
    }

    private static Vector3 Nearest(Vector3 angles, Vector3 near) => new(NearestTurn(angles.X, near.X), NearestTurn(angles.Y, near.Y), NearestTurn(angles.Z, near.Z));

    private static float NearestTurn(float angle, float near) => angle + MathF.Round((near - angle) / Turn) * Turn;
}
