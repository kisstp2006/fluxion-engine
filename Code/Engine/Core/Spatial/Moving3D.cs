// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Numerics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Core.Spatial;

/// <summary>
/// A thing of the 3D world moved and turned in one call, by its <see cref="Transform3D"/>: what graphs do it by, and a C# script that has a
/// single step to make (<see cref="Places3D"/> has the places themselves). Places are in the world, whatever the thing hangs from, and
/// angles in degrees. A thing faces its own -z.
/// <code>
/// guard.Face(door.PlaceIn3D());
/// guard.MoveForward(Speed * delta);
/// </code></summary>
[ScriptApi, GraphNode("", "Movement", Icon = "move")]
public static class Moving3D
{
    /// <summary>Where it is in the world.</summary>
    [Pure, GraphNode("Position (3D)", Words = "position location where x y z", IsCommon = true)]
    public static Vector3 PlaceIn3D(this Entity thing) => thing.WorldPosition;

    /// <summary>Puts it at a place of the world at once, with nothing drawn on the way.</summary>
    [GraphNode("Set position (3D)", Words = "set position teleport location")]
    public static void PutAt(this Entity thing, Vector3 place)
    {
        thing.WorldPosition = place;
        thing.World.ModuleOrAdd<Transforms3D>().Jumped(thing.Id);
    }

    /// <summary>Moves it by so many metres, along the axes of what it hangs from.</summary>
    [GraphNode("Move object (3D)", Words = "translate position go", IsCommon = true)]
    public static void Move(this Entity thing, Vector3 by) => Own(thing).Translate(by);

    /// <summary>Moves it the way it faces, by so many metres; below nought backwards.</summary>
    [GraphNode("Move object forward", Icon = "forward", Words = "walk go ahead back")]
    public static void MoveForward(this Entity thing, float distance) => Own(thing).TranslateLocal(-Vector3.UnitZ * distance);

    /// <summary>Moves it straight towards a place of the world by no more than <paramref name="distance"/>, and never past it: whether it
    /// is there.</summary>
    [GraphNode("Move object towards target (3D)", Words = "follow chase go position")]
    public static bool MoveTowards(this Entity thing, Vector3 place, float distance)
    {
        var from = thing.WorldPosition;
        var (way, length) = (place - from, Vector3.Distance(place, from));
        distance = MathF.Max(distance, 0);
        var arrives = length <= distance;
        thing.WorldPosition = arrives ? place : from + way * (distance / length);
        return arrives;
    }

    /// <summary>Turns it to its left by so many degrees, about the up of what it hangs from; below nought to its right.</summary>
    [GraphNode("Rotate object left", Icon = "refresh", Words = "rotate spin yaw angle right", IsCommon = true)]
    public static void TurnLeft(this Entity thing, float degrees) => Own(thing).RotateY(float.DegreesToRadians(degrees));

    /// <summary>Turns it by so many degrees about an axis of what it hangs from.</summary>
    [GraphNode("Rotate object around axis", Icon = "refresh", Words = "rotate spin roll pitch angle")]
    public static void TurnAbout(this Entity thing, Vector3 axis, float degrees)
    {
        if (axis != Vector3.Zero) Own(thing).RotateAbout(axis, float.DegreesToRadians(degrees));
    }

    /// <summary>How it is turned in what it hangs from: pitch, yaw and roll in degrees, about x, y and z.</summary>
    [Pure, GraphNode("Rotation angles (3D)", Icon = "angle", Words = "rotation degrees pitch yaw roll")]
    public static Vector3 AnglesIn3D(this Entity thing) => Own(thing).RotationDegrees;

    /// <summary>Turns it to pitch, yaw and roll in degrees, about x, y and z, in what it hangs from.</summary>
    [GraphNode("Set rotation (3D)", Icon = "angle", Words = "set rotation degrees pitch yaw roll")]
    public static void SetAngles(this Entity thing, Vector3 degrees) => Own(thing).RotationDegrees = degrees;

    /// <summary>Turns it to face a place of the world. A place where it stands leaves it as it was.</summary>
    [GraphNode("Point object at target (3D)", Icon = "eye", Words = "face aim turn rotate towards")]
    public static void Face(this Entity thing, Vector3 place) => Places3D.LookAt(thing, place, Vector3.UnitY);

    /// <summary>The way it faces in the world, a metre long.</summary>
    [Pure, GraphNode("Forward direction (3D)", Icon = "compass", Words = "forward direction ahead")]
    public static Vector3 FacingIn3D(this Entity thing) => thing.WorldPlace.Forward;

    /// <summary>How many metres another thing is from it.</summary>
    [Pure, GraphNode("Distance between two objects (3D)", Icon = "ruler", Words = "far near length")]
    public static float DistanceIn3D(this Entity thing, Entity other) => Vector3.Distance(thing.WorldPosition, other.WorldPosition);

    private static ref Transform3D Own(Entity thing) => ref thing.Get<Transform3D>().Value;
}
