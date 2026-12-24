// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Spatial;

/// <summary>Where the 2D world is seen from and where its entities are, for what needs to know it and not what draws it: the
/// renderer says. A world nothing draws in 2D has none.</summary>
public sealed class Viewpoint2D : WorldModule
{
    /// <summary>Finds what the current camera looks at; false for no camera.</summary>
    public delegate bool Finder(out Vector2 middle);

    /// <summary>Finds where an entity is in the world, its turn and its scale; false for one with no 2D place.</summary>
    public delegate bool Placer(EntityId entity, out Vector2 position, out float rotation, out Vector2 scale);

    /// <summary>What <see cref="TryFind"/> asks.</summary>
    public Finder? Source { get; set; }

    /// <summary>What <see cref="TryPlace"/> asks.</summary>
    public Placer? Places { get; set; }

    public bool TryFind(out Vector2 middle)
    {
        middle = default;
        return Source is { } source && source(out middle);
    }

    public bool TryPlace(EntityId entity, out Vector2 position, out float rotation, out Vector2 scale)
    {
        (position, rotation, scale) = (default, 0, Vector2.One);
        return Places is { } places && places(entity, out position, out rotation, out scale);
    }

    protected override void Initialize() { }
}
