// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Csg;

public enum CsgForm3D : byte
{
    Box,
    /// <summary>Standing along y.</summary>
    Cylinder,
    Sphere,
    /// <summary>The closed mesh <see cref="CsgShape3D.Mesh"/>.</summary>
    Mesh,
    /// <summary>Nothing of its own: what is under it.</summary>
    Group,
    /// <summary>An outline seen from above, drawn out along y.</summary>
    Polygon,
}

/// <summary>A solid in the scene: a level's wall with its doors and windows cut out, an arch, a pillar. Each
/// <see cref="CsgShape3D"/> under it, in their order, is joined to it, cut from it or met with it, by its
/// <see cref="Operation"/>.
/// <para>The one at the top is what they all come to. The <see cref="MeshInstance3D"/> beside it draws it, a mesh or
/// convex collider beside it collides with it, and a navigation region walks on it, as they would a mesh of its own;
/// those under it draw nothing themselves. One that is switched off is left out.</para>
/// <para>Each face is drawn with the material of the shape it came from, so a hole's sides have the cutter's. A picture
/// lies flat on every face, a metre to its width.</para>
/// <code>
/// var wall = world.Spawn(Transform3D.At(0, 1.5f, 0), new MeshInstance3D(), new Collider3D { Shape = ColliderShape3D.Mesh }, CsgShape3D.Box(new(6, 3, 0.3f)));
/// var door = world.Spawn(Transform3D.At(0, -0.5f, 0), CsgShape3D.Box(new(1, 2, 1)).Cutting());
/// door.SetParent(wall);
/// </code></summary>
[Component(Name = "CSGShape3D", SnakeCaseFields = true)]
public struct CsgShape3D
{
    /// <summary>The most corners a <see cref="CsgForm3D.Polygon"/>'s outline has.</summary>
    public const int MostPoints = 32;
    public const int MostSides = 128, MostRings = 64;

    public CsgForm3D Shape;
    /// <summary>What it does to what its parent comes to; nothing at the top.</summary>
    public CsgOperation Operation;
    /// <summary>A box's width, height and depth.</summary>
    public Vector3 Size = Vector3.One;
    /// <summary>A cylinder's and a sphere's.</summary>
    public float Radius = 0.5f;
    /// <summary>A cylinder's and a polygon's, from end to end.</summary>
    public float Height = 1;
    /// <summary>How many flat faces go round a cylinder or a sphere.</summary>
    public uint Sides = 16;
    /// <summary>How many bands a sphere has from pole to pole.</summary>
    public uint Rings = 8;
    /// <summary>Whether a cylinder or a sphere is lit as if round, or face by face.</summary>
    public bool Smooth = true;
    /// <summary>A polygon's corners seen from above, in order round it either way.</summary>
    public CsgOutline Points = CsgOutline.Square;
    /// <summary>How many of <see cref="Points"/> the outline has.</summary>
    public uint PointCount = CsgOutline.SquareCorners;
    /// <summary>What its faces, and the sides of what it cuts, are drawn with; none takes its parent's.</summary>
    public Handle<Material> Material;
    /// <summary>The closed mesh a <see cref="CsgForm3D.Mesh"/> is.</summary>
    public Handle<Mesh3D> Mesh;
    /// <summary>At the top: how many texels a metre of lightmap its mesh is given UVs for; nought gives it none. Making
    /// them takes longer than the mesh, so a shape that changes as the game runs is better without.</summary>
    public float LightmapTexels;

    public CsgShape3D() { }

    public static CsgShape3D Box(Vector3 size) => new() { Size = size };
    public static CsgShape3D Cylinder(float radius, float height) => new() { Shape = CsgForm3D.Cylinder, Radius = radius, Height = height };
    public static CsgShape3D Sphere(float radius) => new() { Shape = CsgForm3D.Sphere, Radius = radius };
    public static CsgShape3D Of(Handle<Mesh3D> closedMesh) => new() { Shape = CsgForm3D.Mesh, Mesh = closedMesh };
    public static CsgShape3D Group() => new() { Shape = CsgForm3D.Group };

    public static CsgShape3D Polygon(ReadOnlySpan<Vector2> outline, float height)
    {
        if (outline.Length > MostPoints) throw new ArgumentException($"an outline has at most {MostPoints} corners, not {outline.Length}", nameof(outline));
        var shape = new CsgShape3D { Shape = CsgForm3D.Polygon, Height = height, PointCount = (uint)outline.Length };
        outline.CopyTo(shape.Points.Corners);
        return shape;
    }

    /// <summary>This shape, cut from its parent.</summary>
    public readonly CsgShape3D Cutting() => this with { Operation = CsgOperation.Subtract };

    /// <summary>This shape, keeping of its parent only what is in both.</summary>
    public readonly CsgShape3D Meeting() => this with { Operation = CsgOperation.Intersect };

    /// <summary>Whether <paramref name="other"/> makes the same solid.</summary>
    internal readonly bool IsLike(in CsgShape3D other) =>
        Shape == other.Shape && Operation == other.Operation && Size == other.Size && Radius == other.Radius && Height == other.Height
        && Sides == other.Sides && Rings == other.Rings && Smooth == other.Smooth && PointCount == other.PointCount
        && Material == other.Material && Mesh == other.Mesh && LightmapTexels == other.LightmapTexels
        && ((ReadOnlySpan<float>)Points).SequenceEqual(other.Points);
}

/// <summary>A polygon's corners: each one's x and then its z, as a scene holds them.</summary>
[InlineArray(CsgShape3D.MostPoints * 2)]
public struct CsgOutline
{
    public const uint SquareCorners = 4;
    private float _first;

    /// <summary>The corners as points: x is x, and y is z.</summary>
    [UnscopedRef]
    public Span<Vector2> Corners => MemoryMarshal.Cast<float, Vector2>((Span<float>)this);

    /// <summary>A metre square about the middle: what an outline starts as.</summary>
    internal static CsgOutline Square
    {
        get
        {
            var points = new CsgOutline();
            ReadOnlySpan<Vector2> square = [new(-0.5f, -0.5f), new(0.5f, -0.5f), new(0.5f, 0.5f), new(-0.5f, 0.5f)];
            square.CopyTo(points.Corners);
            return points;
        }
    }
}
