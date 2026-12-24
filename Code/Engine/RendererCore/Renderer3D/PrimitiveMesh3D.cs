// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

public enum PrimitiveShape3D : byte { Box, Sphere, Plane, Cylinder, Capsule, Cone, Torus }

/// <summary>A simple mesh made from a few numbers and drawn by the <see cref="MeshInstance3D"/> beside it, its middle at the
/// entity's place. Shapes of the same numbers share one mesh, so a thousand boxes are best one size and scaled by their
/// <see cref="Core.Spatial.Transform3D"/>.</summary>
[Component(Name = "PrimitiveMesh3D", SnakeCaseFields = true)]
public struct PrimitiveMesh3D
{
    private const int FewestSegments = 3, MostSegments = 256, FewestRings = 2, MostRings = 128;

    public PrimitiveShape3D Shape;
    /// <summary>A box's width, height and depth; a plane's width and depth, along x and z.</summary>
    [Handle(HandleShape.Size), Unit("m"), UsedWhen(nameof(Shape), nameof(PrimitiveShape3D.Box), nameof(PrimitiveShape3D.Plane))] public Vector3 Size = Vector3.One;
    /// <summary>A round shape's; a torus's from its middle to the middle of its tube.</summary>
    [Handle(HandleShape.Radius), Unit("m"), Range(0, 1000), UsedWhen(nameof(Shape), nameof(PrimitiveShape3D.Sphere), nameof(PrimitiveShape3D.Cylinder), nameof(PrimitiveShape3D.Capsule), nameof(PrimitiveShape3D.Cone), nameof(PrimitiveShape3D.Torus))] public float Radius = 0.5f;
    /// <summary>A cylinder's, a cone's and a capsule's from end to end.</summary>
    [Handle(HandleShape.Height), Unit("m"), Range(0, 1000), UsedWhen(nameof(Shape), nameof(PrimitiveShape3D.Cylinder), nameof(PrimitiveShape3D.Capsule), nameof(PrimitiveShape3D.Cone))] public float Height = 2;
    /// <summary>How thick a torus's tube is, from its middle.</summary>
    [Unit("m"), Range(0, 1000), UsedWhen(nameof(Shape), nameof(PrimitiveShape3D.Torus))] public float TubeRadius = 0.2f;
    /// <summary>How many flat pieces go round a round shape.</summary>
    [Range(FewestSegments, MostSegments, Step = 1), UsedWhen(nameof(Shape), nameof(PrimitiveShape3D.Sphere), nameof(PrimitiveShape3D.Cylinder), nameof(PrimitiveShape3D.Capsule), nameof(PrimitiveShape3D.Cone), nameof(PrimitiveShape3D.Torus))] public int Segments = 32;
    /// <summary>How many go from a sphere's top to its bottom, over each end of a capsule, and round a torus's tube.</summary>
    [Range(FewestRings, MostRings, Step = 1), UsedWhen(nameof(Shape), nameof(PrimitiveShape3D.Sphere), nameof(PrimitiveShape3D.Capsule), nameof(PrimitiveShape3D.Torus))] public int Rings = 16;

    public PrimitiveMesh3D() { }

    public static PrimitiveMesh3D Box(Vector3 size) => new() { Size = size };
    public static PrimitiveMesh3D Sphere(float radius) => new() { Shape = PrimitiveShape3D.Sphere, Radius = radius };
    /// <summary>Flat, facing up.</summary>
    public static PrimitiveMesh3D Plane(float width, float depth) => new() { Shape = PrimitiveShape3D.Plane, Size = new(width, 1, depth) };
    public static PrimitiveMesh3D Cylinder(float radius, float height) => new() { Shape = PrimitiveShape3D.Cylinder, Radius = radius, Height = height };
    public static PrimitiveMesh3D Capsule(float radius, float height) => new() { Shape = PrimitiveShape3D.Capsule, Radius = radius, Height = height };
    public static PrimitiveMesh3D Cone(float radius, float height) => new() { Shape = PrimitiveShape3D.Cone, Radius = radius, Height = height };
    /// <summary>A ring lying flat.</summary>
    public static PrimitiveMesh3D Torus(float radius, float tubeRadius) => new() { Shape = PrimitiveShape3D.Torus, Radius = radius, TubeRadius = tubeRadius };

    /// <summary>Thinner than this a shape has no faces to light.</summary>
    private const float Thinnest = 0.0001f;

    /// <summary>The numbers its shape has and no others, each in its bounds: the same for shapes that look the same.</summary>
    private readonly PrimitiveMesh3D Essence
    {
        get
        {
            var bare = new PrimitiveMesh3D { Shape = Shape };
            if (Shape == PrimitiveShape3D.Box) return bare with { Size = new(Thick(Size.X), Thick(Size.Y), Thick(Size.Z)) };
            if (Shape == PrimitiveShape3D.Plane) return bare with { Size = new(Thick(Size.X), 1, Thick(Size.Z)) };
            bare.Radius = Thick(Radius);
            bare.Segments = Math.Clamp(Segments, FewestSegments, MostSegments);
            if (Shape is PrimitiveShape3D.Cylinder or PrimitiveShape3D.Capsule or PrimitiveShape3D.Cone) bare.Height = Thick(Height);
            if (Shape is PrimitiveShape3D.Sphere or PrimitiveShape3D.Capsule or PrimitiveShape3D.Torus) bare.Rings = Math.Clamp(Rings, FewestRings, MostRings);
            if (Shape == PrimitiveShape3D.Torus) bare.TubeRadius = Thick(TubeRadius);
            return bare;
        }
    }

    private static float Thick(float length) => MathF.Max(MathF.Abs(length), Thinnest);

    /// <summary>What is the same for shapes that look the same.</summary>
    internal readonly (PrimitiveShape3D, Vector3, float, float, float, int, int) Key
    {
        get
        {
            var bare = Essence;
            return (bare.Shape, bare.Size, bare.Radius, bare.Height, bare.TubeRadius, bare.Segments, bare.Rings);
        }
    }

    /// <summary>The mesh these numbers make; its surface has no material, so a <see cref="Material3D"/> beside it gives one.</summary>
    public readonly Mesh3D ToMesh()
    {
        var shape = Essence;
        // A torus's tube that has as few pieces as a sphere may have rings would be flat.
        const int FewestTubePieces = 3;
        return shape.Shape switch
        {
            PrimitiveShape3D.Sphere => Mesh3D.Sphere(shape.Radius, shape.Segments, shape.Rings),
            PrimitiveShape3D.Plane => Mesh3D.Plane(new Vector2(shape.Size.X, shape.Size.Z)),
            PrimitiveShape3D.Cylinder => Mesh3D.Cylinder(shape.Radius, shape.Height, shape.Segments),
            PrimitiveShape3D.Capsule => Mesh3D.Capsule(shape.Radius, shape.Height, shape.Segments, shape.Rings),
            PrimitiveShape3D.Cone => Mesh3D.Cone(shape.Radius, shape.Height, shape.Segments),
            PrimitiveShape3D.Torus => Mesh3D.Torus(shape.Radius, shape.TubeRadius, shape.Segments, Math.Max(shape.Rings, FewestTubePieces)),
            _ => Mesh3D.Box(shape.Size),
        };
    }
}
