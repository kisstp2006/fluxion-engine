// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.World;

namespace Fluxion.Core.Spatial;

/// <summary>What is seen where in the main picture of a world, for a tool that picks in it: what draws the world tells it
/// (<see cref="Viewpoint3D.Things"/>, <see cref="Viewpoint2D.Things"/>). Places are in pixels of that picture, as the game's own pointer is.</summary>
public interface IPictureThings
{
    /// <summary>Has all be there that <see cref="At"/> needs for this place, as the triangles of a large mesh, which are sorted beside the game the first time.</summary>
    Task Ready(Vector2 pointer);

    /// <summary>What is drawn at a place, what lies before the others first.</summary>
    void At(Vector2 pointer, List<SeenThing> seen);

    /// <summary>Adds the lines round a thing, or round all that hangs from one that has nothing to see itself; none for one that is out of sight.</summary>
    void EdgesOf(Entity thing, List<(Vector2 From, Vector2 To)> edges);
}

/// <summary>A thing that is seen at a place of the picture.</summary>
/// <param name="Distance">How far away it is there; nought in a world without depth.</param>
public readonly record struct SeenThing(Entity Thing, float Distance);

/// <summary>Finds what hangs from a thing.</summary>
public static class ThingsBelow
{
    /// <summary>Lays all that hangs from a thing into a list, that itself first and each before what hangs from it.</summary>
    /// <param name="most">No more than so many, those next to it before those farther down.</param>
    public static void Gather(Entity top, int most, List<Entity> into)
    {
        into.Clear();
        into.Add(top);
        for (var at = 0; at < into.Count && into.Count < most; at++)
            foreach (var child in into[at].Children)
                if (into.Count < most) into.Add(child);
    }
}
