// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.TopDown;

/// <summary>What a solid thing is painted with.</summary>
/// <param name="Color">Its colour at each point, as the light of the day shows it.</param>
/// <param name="Gloss">From 0, chalk, to 1, polished brass.</param>
/// <param name="Shines">Whether it is a light itself: it is seen in the dark too.</param>
internal readonly record struct Coat(Func<Vector3, Vector3> Color, float Gloss, bool Shines);

/// <summary>A thing made of painted solids.</summary>
internal sealed class Model
{
    private readonly List<(Solid Solid, Coat Coat)> _parts = [];

    public Model Add(uint color, Solid solid, float gloss = 0.25f, bool shines = false)
    {
        var plain = ColorOf(color);
        return Add(_ => plain, solid, gloss, shines);
    }

    public Model Add(Func<Vector3, Vector3> color, Solid solid, float gloss = 0.25f, bool shines = false)
    {
        _parts.Add((solid, new(color, gloss, shines)));
        return this;
    }

    /// <summary>All of another model, each of its solids changed by the same call.</summary>
    public Model Add(Model other, Func<Solid, Solid> changed)
    {
        foreach (var (solid, coat) in other._parts) _parts.Add((changed(solid), coat));
        return this;
    }

    public float Distance(Vector3 point)
    {
        var nearest = float.MaxValue;
        foreach (var (solid, _) in _parts) nearest = MathF.Min(nearest, solid(point));
        return nearest;
    }

    public Coat CoatAt(Vector3 point)
    {
        var (nearest, found) = (float.MaxValue, default(Coat));
        foreach (var (solid, coat) in _parts)
            if (solid(point) is var distance && distance < nearest) (nearest, found) = (distance, coat);
        return found;
    }

    public static Vector3 ColorOf(uint color) => new(((color >> 16) & 0xFF) / 255f, ((color >> 8) & 0xFF) / 255f, (color & 0xFF) / 255f);
}
