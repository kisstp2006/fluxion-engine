// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

/// <summary>A part of a figure's body in the world: every place at most <see cref="Radius"/> from the line between two.</summary>
public readonly record struct BodyPart3D(Vector3 From, Vector3 To, float Radius);

/// <summary>Where the bodies of a world's figures are this frame, each as a few capsules: the light from everywhere is darker round them
/// (bodies.fxs). A figure is bent, so the distance fields that keep that light from going through things do not know it. Whoever poses the
/// figures tells of them anew each frame; the Import plugin does of every model with a skeleton.
/// <code>
/// bodies.Begin();
/// foreach (…) bodies.Add(parts);
/// </code></summary>
public sealed class Bodies3D : WorldModule
{
    /// <summary>The most parts a body is told with: further ones are left out.</summary>
    public const int MostParts = 16;

    private readonly List<BodyPart3D> _parts = [];
    private readonly List<(int First, int Count)> _bodies = [];

    protected override void Initialize() { }

    /// <summary>Forgets where they were.</summary>
    public void Begin()
    {
        _parts.Clear();
        _bodies.Clear();
    }

    /// <summary>One more body, its largest parts first.</summary>
    public void Add(ReadOnlySpan<BodyPart3D> parts)
    {
        if (parts.IsEmpty) return;
        var count = Math.Min(parts.Length, MostParts);
        _bodies.Add((_parts.Count, count));
        foreach (ref readonly var part in parts[..count]) _parts.Add(part);
    }

    public int Count => _bodies.Count;

    /// <summary>The parts of one of them, by the order they were told in.</summary>
    public ReadOnlySpan<BodyPart3D> PartsOf(int body) => CollectionsMarshal.AsSpan(_parts).Slice(_bodies[body].First, _bodies[body].Count);
}
