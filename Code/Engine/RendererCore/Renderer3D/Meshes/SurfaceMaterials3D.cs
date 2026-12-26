// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What a surface of a mesh is called, a number while the game runs; a scene has the name.</summary>
public readonly record struct SurfaceName(int Number) : ISceneNamed<SurfaceName>
{
    /// <summary>So many numbers are at hand without their texts being made: it is asked for things that move, every frame.</summary>
    private const int NumbersAtHand = 64;

    private static readonly KeptNames Kept = new();
    private static readonly SurfaceName[] Numbers = [.. Enumerable.Range(0, NumbersAtHand).Select(Named)];

    public static implicit operator SurfaceName(string name) => new(Kept.NumberOf(name));

    /// <summary>What a surface without a name of its own is called: its number, the first being 1.</summary>
    public static SurfaceName Numbered(int surface) => surface < NumbersAtHand ? Numbers[surface] : Named(surface);

    private static SurfaceName Named(int surface) => (surface + 1).ToString(CultureInfo.InvariantCulture);

    public bool IsNone => Number == 0;

    public override string ToString() => Kept.TextOf(Number);

    static SurfaceName ISceneNamed<SurfaceName>.Read(SceneReader reader, ref Utf8JsonReader json, string key) => reader.Text(ref json, key);

    static void ISceneNamed<SurfaceName>.Write(SceneWriter writer, SurfaceName surface) => writer.TextValue(surface.ToString());
}

/// <summary>A material for one surface of a mesh.</summary>
public struct SurfaceMaterial
{
    /// <summary>The surface, called as the model's file calls its material; one without a name by its number, the first being 1. Surfaces of one name
    /// are all given it.</summary>
    public SurfaceName Surface;
    public Handle<Material> Material;
}

/// <summary>The surfaces given materials. Of two for one surface the later counts.</summary>
[InlineArray(Most)]
public struct SurfaceMaterialList
{
    public const int Most = 32;

    private SurfaceMaterial _first;
}

/// <summary>Materials for single surfaces of the entity's mesh, a car's paint and not its windows: over the <see cref="Material3D"/> beside it, and over
/// the mesh's own. A surface no longer in the mesh, or whose material is not there, is drawn as if it were not named.</summary>
[Component(Name = "SurfaceMaterials3D", SnakeCaseFields = true)]
public struct SurfaceMaterials3D
{
    public SurfaceMaterialList Surfaces;

    public static SurfaceMaterials3D Of(params ReadOnlySpan<(string Surface, Handle<Material> Material)> materials)
    {
        var made = new SurfaceMaterials3D();
        foreach (var (surface, material) in materials) made.Set(surface, material);
        return made;
    }

    /// <summary>Gives <paramref name="surface"/> a material, in place of the one it was given; none has it drawn as it was before. False where as many are
    /// given as can be.</summary>
    public bool Set(SurfaceName surface, Handle<Material> material)
    {
        if (surface.IsNone) return false;
        var free = -1;
        for (var at = SurfaceMaterialList.Most - 1; at >= 0; at--)
        {
            if (Surfaces[at].Surface == surface) Surfaces[at] = default;
            if (Surfaces[at].Surface.IsNone && Surfaces[at].Material.IsNone) free = at;
        }
        if (material.IsNone) return true;
        if (free < 0) return false;
        Surfaces[free] = new SurfaceMaterial { Surface = surface, Material = material };
        return true;
    }

    /// <summary>What <paramref name="surface"/> is given; none where it is not named.</summary>
    public readonly Handle<Material> Of(SurfaceName surface)
    {
        for (var at = SurfaceMaterialList.Most - 1; at >= 0; at--)
            if (Surfaces[at].Surface == surface && !Surfaces[at].Material.IsNone) return Surfaces[at].Material;
        return default;
    }
}
