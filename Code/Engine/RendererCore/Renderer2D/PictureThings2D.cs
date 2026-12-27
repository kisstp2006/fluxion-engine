// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

namespace Fluxion.Renderer2D;

/// <summary>What of a 2D world is seen where in the main picture.</summary>
internal sealed class PictureThings2D(Scene2D scene, Picker2D picker) : IPictureThings
{
    /// <summary>Of a thing with more below it no more than so many count for the box round it.</summary>
    private const int MostBelow = 1000;

    private readonly List<Entity> _met = [], _below = [];

    private View2D Shown => scene.ShownOn(scene.Width, scene.Height);

    public Task Ready(Vector2 pointer) => Task.CompletedTask;

    public void At(Vector2 pointer, List<SeenThing> seen)
    {
        picker.PickAt(scene.World, Shown, pointer, _met);
        foreach (var met in _met) seen.Add(new(met, 0));
    }

    public void EdgesOf(Entity thing, List<(Vector2 From, Vector2 To)> edges)
    {
        if (BoxOf(thing) is not { } box) return;
        var shown = Shown;
        var (first, second, third, fourth) = box.Corners;
        ReadOnlySpan<Vector2> corners = [shown.ToScreen(first), shown.ToScreen(second), shown.ToScreen(third), shown.ToScreen(fourth)];
        for (var corner = 0; corner < corners.Length; corner++) edges.Add((corners[corner], corners[(corner + 1) % corners.Length]));
    }

    private Box2D? BoxOf(Entity thing)
    {
        if (picker.BoundsOf(thing) is { } own) return own;
        ThingsBelow.Gather(thing, MostBelow, _below);
        var (low, high) = (new Vector2(float.PositiveInfinity), new Vector2(float.NegativeInfinity));
        foreach (var below in _below)
            if (picker.BoundsOf(below) is { Upright: var (least, most) }) (low, high) = (Vector2.Min(low, least), Vector2.Max(high, most));
        return low.X <= high.X ? new(low, new(high.X - low.X, 0), new(0, high.Y - low.Y)) : null;
    }
}
