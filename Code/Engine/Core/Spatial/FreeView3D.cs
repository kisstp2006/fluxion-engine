// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Core.Spatial;

/// <summary>A look at the 3D world that a hand steers and that is no camera of the world, as the view of an editor is. Each act gives the look that
/// comes of it.
/// <code>
/// look = look.Turned(pointer.Delta);
/// look = look.Flown(Vector3.UnitZ * speed, seconds);
/// </code></summary>
/// <param name="Placed">Where it stands, facing its own -z.</param>
/// <param name="Distance">How far before it lies what it turns about.</param>
public readonly record struct FreeView3D(Transform3D Placed, float Distance = FreeView3D.FirstDistance)
{
    public const float FirstDistance = 8, LeastDistance = 0.05f, MostDistance = 5000;
    /// <summary>How high it sees in radians, where nothing says it otherwise.</summary>
    public const float UsualFieldOfView = 60 * MathF.PI / 180;
    /// <summary>In radians.</summary>
    private const float TurnByPixel = 0.0045f;
    private const float NearerStep = 0.85f;
    /// <summary>So near to what it looks at one still gets on as fast as from here, as through a door.</summary>
    private const float GoesOnFrom = 1;
    /// <summary>How near to straight up or down it may look, in radians.</summary>
    private const float MostPitch = MathF.PI / 2 - 0.01f;
    /// <summary>What lies aside of the look is not gone to faster than so many times.</summary>
    private const float LeastAhead = 0.1f;

    /// <summary>What it looks at and turns about.</summary>
    public Vector3 Pivot => Placed.Position + Placed.Forward * Distance;

    /// <summary>The look of a camera, without its size.</summary>
    public static FreeView3D From(in Transform3D camera, float distance = FirstDistance) =>
        new(Transform3D.At(camera.Position) with { Rotation = camera.Rotation }, Math.Max(distance, LeastDistance));

    /// <summary>For the look of a camera that sees without depth and shows so much of the world from the bottom to the top: as far away from the same place
    /// that one with depth shows as much there.</summary>
    public FreeView3D ShowingHeight(float height, float fieldOfView = UsualFieldOfView) => About(Pivot, height / 2 / MathF.Tan(fieldOfView / 2));

    private FreeView3D About(Vector3 pivot, float distance) => At(pivot - Placed.Forward * distance) with { Distance = distance };

    private FreeView3D At(Vector3 place) => this with { Placed = Placed with { Position = place } };

    /// <summary>The way to what is seen at a pixel of a picture of this size.</summary>
    public Vector3 Toward(Vector2 pixel, Vector2 size, float fieldOfView)
    {
        var aside = (pixel - size / 2) * PixelAtPivot(fieldOfView, size.Y);
        return Vector3.Normalize(Placed.Forward * Distance + Placed.Right * aside.X - Placed.Up * aside.Y);
    }

    /// <summary>How long a pixel is at what it looks at, in a picture of so many pixels from the top to the bottom.</summary>
    public float PixelAtPivot(float fieldOfView, float height) => Distance * 2 * MathF.Tan(fieldOfView / 2) / height;

    /// <summary>Looks another way from the same place, by what the pointer moved.</summary>
    public FreeView3D Turned(Vector2 byPixels)
    {
        var way = Placed.Forward;
        var (yaw, pitch) = (MathF.Atan2(-way.X, -way.Z) - byPixels.X * TurnByPixel, MathF.Asin(Math.Clamp(way.Y, -1, 1)) - byPixels.Y * TurnByPixel);
        return this with { Placed = Placed with { Rotation = Quaternion.CreateFromYawPitchRoll(yaw, Math.Clamp(pitch, -MostPitch, MostPitch), 0) } };
    }

    /// <summary>Goes round what it looks at.</summary>
    public FreeView3D TurnedAbout(Vector2 byPixels) => Turned(byPixels).About(Pivot, Distance);

    /// <summary>Stands on a side of what it looks at, as far from it as before and upright. Straight above and below it has the world's right to its own right.</summary>
    /// <param name="side">The way from there to it, of any length.</param>
    public FreeView3D SeenFrom(Vector3 side)
    {
        var way = Vector3.Normalize(side);
        return Facing(IsUpright(way) ? 0 : MathF.Atan2(way.X, way.Z), -PitchOf(way), Pivot, Distance);
    }

    /// <summary>On the way to another look, going round what is looked at: the shorter way, and never tilted.</summary>
    /// <param name="share">0 for this look, 1 for the other.</param>
    public FreeView3D PartWayTo(in FreeView3D other, float share)
    {
        var ((yaw, pitch), (lastYaw, lastPitch)) = (Angles, other.Angles);
        return Facing(yaw + MathF.IEEERemainder(lastYaw - yaw, MathF.Tau) * share, float.Lerp(pitch, lastPitch, share), Vector3.Lerp(Pivot, other.Pivot, share), float.Lerp(Distance, other.Distance, share));
    }

    private static bool IsUpright(Vector3 way) => MathF.Abs(way.Y) > 0.9999f;
    /// <summary>Of its two sides, and not of its height alone: near straight up that hardly changes, and the angle would be off by much.</summary>
    private static float PitchOf(Vector3 way) => MathF.Atan2(way.Y, new Vector2(way.X, way.Z).Length());

    /// <summary>How far it is turned to the left and up, in radians.</summary>
    private (float Yaw, float Pitch) Angles
    {
        get
        {
            var (way, right) = (Placed.Forward, Placed.Right);
            return (IsUpright(way) ? MathF.Atan2(-right.Z, right.X) : MathF.Atan2(-way.X, -way.Z), PitchOf(way));
        }
    }

    private FreeView3D Facing(float yaw, float pitch, Vector3 pivot, float distance) =>
        (this with { Placed = Placed with { Rotation = Quaternion.CreateFromYawPitchRoll(yaw, pitch, 0) } }).About(pivot, distance);

    /// <summary>Goes aside with the pointer, as if it held the world.</summary>
    /// <param name="pixel">How long a pixel is there: <see cref="PixelAtPivot"/>.</param>
    public FreeView3D Slid(Vector2 byPixels, float pixel) => At(Placed.Position + (Placed.Up * byPixels.Y - Placed.Right * byPixels.X) * pixel);

    /// <summary>What is left of a distance after so many steps nearer.</summary>
    public static float LeftAfter(float steps) => MathF.Pow(NearerStep, steps);

    /// <summary>Goes nearer, or away by less than nought steps, along the ray through the pointer: what is under it stays there.</summary>
    public FreeView3D Nearer(float steps, Vector3 toward)
    {
        var distance = Math.Clamp(Distance * LeftAfter(steps), LeastDistance, MostDistance);
        return At(Placed.Position + toward * ((Distance - distance) / Math.Max(Vector3.Dot(toward, Placed.Forward), LeastAhead))) with { Distance = Math.Max(distance, GoesOnFrom) };
    }

    /// <summary>Flies for a time.</summary>
    /// <param name="speed">In metres a second: to its right, up in the world, and ahead.</param>
    public FreeView3D Flown(Vector3 speed, float seconds) => At(Placed.Position + (Placed.Right * speed.X + Vector3.UnitY * speed.Y + Placed.Forward * speed.Z) * seconds);
}

/// <summary>How fast a <see cref="FreeView3D"/> flies, in metres a second.</summary>
public static class FlightSpeed
{
    public const double First = 4, Least = 0.05, Most = 500;
    /// <summary>How many times as fast one goes who is in a hurry.</summary>
    public const double FastTimes = 3;
    /// <summary>After a frame that took longer it is flown on for so many seconds only, and not through a wall.</summary>
    public const float LongestStep = 0.1f;
    private const double Step = 1.25;

    /// <summary>The speed after the wheel was turned by so many notches.</summary>
    public static double After(double speed, double notches) => Math.Clamp(speed * Math.Pow(Step, notches), Least, Most);
}
