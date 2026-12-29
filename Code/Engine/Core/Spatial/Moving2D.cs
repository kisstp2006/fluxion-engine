// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Numerics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Renderer2D;

/// <summary>
/// A thing of the 2D world moved and turned in one call, by its <see cref="Transform2D"/>: what graphs do it by, and a C# script that has a
/// single step to make. Places are in the world, whatever the thing hangs from, and angles in degrees, clockwise on screen.
/// <code>
/// if (coin.MoveTowards(player.PlaceIn2D(), Speed * delta)) coin.Despawn();
/// </code></summary>
[ScriptApi, GraphNode("", "Moving", Icon = "move")]
public static class Moving2D
{
    /// <summary>Where it is in the world.</summary>
    [Pure, GraphNode("Place in 2D", Words = "position location where x y", IsCommon = true)]
    public static Vector2 PlaceIn2D(this Entity thing) => PlacedOf(thing).Position;

    /// <summary>Puts it at a place of the world at once, with nothing drawn on the way.</summary>
    [GraphNode("Put at a place in 2D", Words = "set position teleport location")]
    public static void PutAt(this Entity thing, Vector2 place)
    {
        ref var own = ref Own(thing);
        own.Position = InParent(thing, place);
        TransformsOf(thing).Jumped(thing.Id);
    }

    /// <summary>Moves it by so much, along the axes of what it hangs from.</summary>
    [GraphNode("Move in 2D", Words = "translate position walk go", IsCommon = true)]
    public static void Move(this Entity thing, Vector2 by) => Own(thing).Position += by;

    /// <summary>Moves it straight towards a place of the world by no more than <paramref name="distance"/>, and never past it: whether it
    /// is there.</summary>
    [GraphNode("Move towards a place in 2D", Words = "follow chase go position")]
    public static bool MoveTowards(this Entity thing, Vector2 place, float distance)
    {
        var from = PlacedOf(thing).Position;
        var (way, length) = (place - from, Vector2.Distance(place, from));
        distance = MathF.Max(distance, 0);
        var arrives = length <= distance;
        Own(thing).Position = InParent(thing, arrives ? place : from + way * (distance / length));
        return arrives;
    }

    /// <summary>Turns it by so many degrees, clockwise on screen.</summary>
    [GraphNode("Turn in 2D", Icon = "refresh", Words = "rotate spin angle", IsCommon = true)]
    public static void Turn(this Entity thing, float degrees) => Own(thing).Rotation += float.DegreesToRadians(degrees);

    /// <summary>How far it is turned in what it hangs from, in degrees.</summary>
    [Pure, GraphNode("Angle in 2D", Icon = "angle", Words = "rotation degrees")]
    public static float AngleIn2D(this Entity thing) => float.RadiansToDegrees(Own(thing).Rotation);

    /// <summary>Turns it to an angle, in degrees, in what it hangs from.</summary>
    [GraphNode("Turn to an angle in 2D", Icon = "angle", Words = "set rotation degrees")]
    public static void SetAngle(this Entity thing, float degrees) => Own(thing).Rotation = float.DegreesToRadians(degrees);

    /// <summary>Turns it so that its right side faces a place of the world. A place where it stands leaves it as it was.</summary>
    [GraphNode("Look at a place in 2D", Icon = "eye", Words = "face aim turn rotate towards")]
    public static void Face(this Entity thing, Vector2 place)
    {
        var way = InParent(thing, place) - Own(thing).Position;
        if (way != Vector2.Zero) Own(thing).Rotation = MathF.Atan2(way.Y, way.X);
    }

    /// <summary>How far another thing is from it.</summary>
    [Pure, GraphNode("Distance to a thing in 2D", Icon = "ruler", Words = "far near length")]
    public static float DistanceIn2D(this Entity thing, Entity other) => Vector2.Distance(PlacedOf(thing).Position, PlacedOf(other).Position);

    private static Transforms2D TransformsOf(Entity thing) => thing.World.ModuleOrAdd<Transforms2D>();

    private static ref Transform2D Own(Entity thing) => ref thing.Get<Transform2D>().Value;

    private static Transform2D PlacedOf(Entity thing) => TransformsOf(thing).TryWorldTransform(thing.Id, out var placed) ? placed
        : throw new InvalidOperationException($"{thing} has no place in the 2D world: no Transform2D, or a chain above it that is broken");

    /// <summary>A place of the world, in the space of what the thing hangs from.</summary>
    private static Vector2 InParent(Entity thing, Vector2 place) =>
        TransformsOf(thing).TryWorldTransform(thing.Parent.Id, out var parent) ? parent.Unapply(place.X, place.Y) : place;
}
