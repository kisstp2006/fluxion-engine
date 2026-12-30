// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Players;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Animation.Tweens;

/// <summary>
/// A thing taken to a place or turned to an angle over some seconds, by a <see cref="Tween"/> of its own: each gives a task that is done
/// when the thing is there, or when it is taken elsewhere meanwhile, as a door that is told to close while it opens. Places and angles
/// are in what the thing hangs from. It stands still where the thing does, as in a paused world.
/// <code>
/// await door.TurnTo(new Vector3(0, 90, 0), seconds: 1.5f, Ease.QuadInOut);
/// await Wait(3);
/// await door.TurnTo(Vector3.Zero, seconds: 1.5f, Ease.QuadInOut);
/// </code></summary>
[ScriptApi, GraphNode("", "Movement", Icon = "move")]
public static class Gliding2D
{
    private const string Place = "Transform2D.x, y", Angle = "Transform2D.rotation";

    [GraphNode("Move object over time (2D)", Words = "tween animate glide move over time seconds platform")]
    public static Task SlideTo(this Entity thing, Vector2 place, float seconds, Ease ease = Ease.Linear) => Gliding.Take<Transform2D>(thing, Place, TrackValue.Of(place), seconds, ease);

    /// <summary>Turns it to an angle in degrees, clockwise on screen: the way round that the number says, so 360 is once round.</summary>
    [GraphNode("Rotate object over time (2D)", Icon = "refresh", Words = "tween animate rotate turn over time seconds")]
    public static Task TurnTo(this Entity thing, float degrees, float seconds, Ease ease = Ease.Linear) =>
        Gliding.Take<Transform2D>(thing, Angle, TrackValue.Of(float.DegreesToRadians(degrees)), seconds, ease);
}

/// <summary>The same as <see cref="Gliding2D"/> in the 3D world.</summary>
[ScriptApi, GraphNode("", "Movement", Icon = "move")]
public static class Gliding3D
{
    private const string Place = "Transform3D.position", Rotation = "Transform3D.rotation";

    [GraphNode("Move object over time (3D)", Words = "tween animate glide move over time seconds platform")]
    public static Task SlideTo(this Entity thing, Vector3 place, float seconds, Ease ease = Ease.Linear) => Gliding.Take<Transform3D>(thing, Place, TrackValue.Of(place), seconds, ease);

    /// <summary>Turns it to pitch, yaw and roll in degrees, about x, y and z, the shortest way round.</summary>
    [GraphNode("Rotate object over time (3D)", Icon = "refresh", Words = "tween animate rotate turn door open close over time seconds", IsCommon = true)]
    public static Task TurnTo(this Entity thing, Vector3 degrees, float seconds, Ease ease = Ease.Linear) =>
        Gliding.Take<Transform3D>(thing, Rotation, TrackValue.Of(new Transform3D { RotationDegrees = degrees }.Rotation), seconds, ease);
}

internal static class Gliding
{
    public static Task Take<TPlace>(Entity thing, string path, TrackValue to, float seconds, Ease ease) where TPlace : unmanaged
    {
        // One with no place says so now, not by never being there.
        _ = thing.Get<TPlace>();
        if (!thing.World.TryGetModule<AnimationPlayers>(out _)) throw new InvalidOperationException("nothing slides or swings in this world: the Animation plugin is off");
        return thing.World.ModuleOrAdd<TweenWorld>().Take(thing.Id, path, to, seconds, ease);
    }
}
