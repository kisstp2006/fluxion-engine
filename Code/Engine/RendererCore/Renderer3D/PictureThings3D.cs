// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

/// <summary>What of a 3D world is seen where in the main picture, as the last frame showed it.</summary>
internal sealed class PictureThings3D(Scene3D scene, Picker3D picker) : IPictureThings
{
    /// <summary>Of a thing with more below it no more than so many count for the box round it.</summary>
    private const int MostBelow = 1000;
    private const int Corners = 8, Axes = 3;

    private readonly List<Picked3D> _met = [];

    public Task Ready(Vector2 pointer) => scene.RayThrough(pointer) is var (from, along) ? picker.Ready(scene.World, from, along) : Task.CompletedTask;

    public void At(Vector2 pointer, List<SeenThing> seen)
    {
        if (scene.Seen is not { } camera || scene.RayThrough(pointer) is not var (from, along)) return;
        picker.PickAt(scene.World, camera, from, along, _met, scene.SeenLayers);
        foreach (var met in _met) seen.Add(new(met.Entity, met.Distance));
    }

    public void EdgesOf(Entity thing, List<(Vector2 From, Vector2 To)> edges)
    {
        if (scene.Seen is not { } camera || BoxOf(thing) is not { } box) return;
        // The two ends of an edge differ along one axis alone, which is a bit of the corner's number.
        for (var corner = 0; corner < Corners; corner++)
            for (var axis = 0; axis < Axes; axis++)
                if ((corner & 1 << axis) == 0 && Shown(camera, box.Corner(corner), box.Corner(corner | 1 << axis)) is { } edge) edges.Add(edge);
    }

    private Box3D? BoxOf(Entity thing)
    {
        if (picker.BoundsOf(thing) is { } own) return own;
        return picker.BoundsBelow(thing, MostBelow) is var (low, high) ? new(low, high, Transform3D.At(Vector3.Zero)) : null;
    }

    /// <summary>A line of the world in the picture, without what of it lies behind the camera.</summary>
    private (Vector2 From, Vector2 To)? Shown(in CameraView3D camera, Vector3 from, Vector3 to)
    {
        var (start, end) = (Vector4.Transform(from, camera.PlainViewProjection), Vector4.Transform(to, camera.PlainViewProjection));
        // Depth is reversed: it is all of w at the near plane, and less beyond it.
        var (before, after) = (start.W - start.Z, end.W - end.Z);
        if (before <= 0 && after <= 0) return null;
        if (before <= 0) start = Vector4.Lerp(end, start, after / (after - before));
        if (after <= 0) end = Vector4.Lerp(start, end, before / (before - after));
        return (Pixel(start), Pixel(end));
    }

    private Vector2 Pixel(Vector4 place) => new Vector2(1 + place.X / place.W, 1 - place.Y / place.W) / 2 * scene.SeenSize;
}
