// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;

namespace Fluxion.Renderer3D;

// What the GPU keeps of the 3D world, laid out as the shaders' types.fxs lays out the structs of the same names.

/// <summary>A thing drawn: the rows of its world matrix now and last frame, its sphere in the world, and what it draws
/// with.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuInstance
{
    public Vector4 WorldX, WorldY, WorldZ;
    public Vector4 PreviousX, PreviousY, PreviousZ;
    public Vector4 Sphere;
    public uint Mesh, Material, VertexBase, PreviousVertexBase, Flags, BoundsBase;
    /// <summary>How much longer a length of its mesh is in the world, at most: its matrix's largest scale, times its bones' where it is bent.</summary>
    public float Scale;
    public uint Layers;
    /// <summary>Where its lightmap UVs are on the lightmap: times xy, plus zw, where its flags say it is lightmapped.</summary>
    public Vector4 Lightmap;
    /// <summary>From how far to how far from the camera it is seen, nought for any distance.</summary>
    public Vector4 SeenWithin;

    /// <summary>Whether a camera sees it from where it is, as culling.fxs asks it.</summary>
    public readonly bool SeenSoFar(in CameraView3D camera)
    {
        var away = Vector3.Distance(camera.Eye, new Vector3(Sphere.X, Sphere.Y, Sphere.Z));
        return camera.Orthographic || away >= SeenWithin.X && (SeenWithin.Y <= 0 || away < SeenWithin.Y);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuMesh
{
    public Vector4 Sphere;
    public uint FirstMeshlet, SolidMeshlets, MaskedMeshlets, VertexBase, VertexCount, MorphBase, SkinBase, Flags;
    public uint FirstLevel, LevelCount;
    private readonly uint _unusedX, _unusedY;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuMeshlet
{
    public Vector4 Sphere;
    public Vector4 Cone;
    public Vector3 Apex;
    public uint VertexOffset, TriangleOffset, Counts, Material, Skin;
    public Vector4 LodSphere, ParentSphere;
    public float LodError, ParentError;
    public uint Level;
    /// <summary>The UV a unit of its surface spans, on average; nought without pictures.</summary>
    public float UvDensity;
}

/// <summary>A level of a mesh's meshlets: where its solid and its alpha-tested ones are, a sphere round every group
/// they were made from or are in, the least error of the first and the most of the second.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuLevel
{
    public Vector4 Sphere;
    public uint FirstSolid, SolidCount, FirstMasked, MaskedCount;
    public float LeastError, MostParentError;
    private readonly uint _unusedX, _unusedY;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuVertex
{
    public Vector3 Position;
    public uint Normal;
    public Vector2 Uv;
    public uint Tangent;
    /// <summary>The normal a toon outline's hull is pushed out along, folded as <see cref="Normal"/> is: smoothed across
    /// the seams where the mesh is cut, so the hull does not split there; nought for the normal itself.</summary>
    public uint Outline;
    /// <summary>Its lightmap UVs as two 16-bit fractions, u in the low half; nought where its mesh has none.</summary>
    public uint Lightmap;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuSkinJob
{
    public uint SourceBase, TargetBase, VertexCount, SkinBase, BoneBase, MorphBase, WeightBase, Flags;
}

/// <summary>So many vertices of a mesh that a custom surface shader moves in a frame.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuMoveJob
{
    public uint SourceBase, TargetBase, PreviousBase, VertexCount, Material, Instance;
    public float Strength, Reach;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuSkinVertex
{
    public uint JointsLow, JointsHigh, WeightsLow, WeightsHigh;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuMorphRange
{
    public uint First, Count;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuMorphDelta
{
    public uint Morph;
    public Vector3 Position, Normal;
}

/// <summary>A bone's skinning matrix as three rows.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GpuBone
{
    public Vector4 X, Y, Z;

    public static GpuBone From(in Matrix4x4 matrix) => new()
    {
        X = new(matrix.M11, matrix.M21, matrix.M31, matrix.M41),
        Y = new(matrix.M12, matrix.M22, matrix.M32, matrix.M42),
        Z = new(matrix.M13, matrix.M23, matrix.M33, matrix.M43),
    };
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuBoundsJob
{
    public uint BoundsBase, FirstMeshlet, MeshletCount, BoneBase;
    public float MorphWeight, Reach, Stretch;
    private readonly uint _unused;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GpuMeshletSkin
{
    public uint FirstBone, BoneCount;
    public float Reach;
    private readonly uint _unused;
}

/// <summary>View's uniform block: the cameras' matrices, the frustum, the picture, the pyramid and the lists' room.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ViewBlock
{
    public const int Size = 512;

    public Matrix4x4 ViewProjection, MotionViewProjection, PreviousViewProjection, CullingViewProjection, CullingPreviousViewProjection;
    public FrustumPlanes Frustum;
    public Vector4 Eye, Forward, Screen, Pyramid;
    public uint InstanceCount, ViewLayers, DebugView, FrameIndex;
    public uint ItemCapacity, ClusterCapacity, CornerCapacity, IndexCapacity;
}

[System.Runtime.CompilerServices.InlineArray(6)]
internal struct FrustumPlanes { private Vector4 _first; }

/// <summary>What a frame's light is, as lighting.fxs's uniform block at slot 2 lays it out.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct LightingBlock
{
    public const int Size = 368;

    public Matrix4x4 InverseViewProjection;
    public Vector4 ViewDepthRow, PreviousViewDepthRow, EyePlace, EyeForward, Ambient, TileGrid, DepthGrid;
    public Vector4 ExposureSettings, Adaptation, LocalExposure, LocalGrid, PictureSettings, Background, Temporal, Clock, Rest;
    /// <summary>The box decals: how many are binned, the lights texture's row their records begin at, texels a tile,
    /// and the row their order begins at (decals.fxs).</summary>
    public Vector4 DecalGrid;
    /// <summary>How many figures darken the light round them, and the first row of their block of the tiles (bodies.fxs).</summary>
    public Vector4 BodyGrid;
    public uint DirectionalCount, BinnedCount, LightFlags, LightingFrame;
}

/// <summary>Pass's uniform block, each in a slot of its own in one buffer.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PassBlock
{
    public uint Phase, Kind, Stage, FullCorners;
}

[Flags]
internal enum InstanceFlags : uint
{
    None = 0,
    Bent = 1,
    EvenScale = 2,
    Mirrored = 4,
    Masked = 8,
    /// <summary>The material it wears shows its triangles' backs, and below, hides their fronts.</summary>
    BackDrawn = 16,
    /// <summary>Its MeshInstance3D casts a shadow.</summary>
    CastsShadow = 32,
    /// <summary>Its light from everywhere is in the lightmap.</summary>
    Lightmapped = 64,
    /// <summary>Its MeshInstance3D is left out of the light from everywhere (<see cref="GiMode3D.Off"/>).</summary>
    NoGi = 128,
    /// <summary>It is not where it was last frame.</summary>
    Moves = 256,
    FrontHidden = 512,
    /// <summary>A custom surface shader moves its corners.</summary>
    Waves = 1024,
    /// <summary>What the compute path writes full corners for: where they were, and where they are on the lightmap.</summary>
    FullCorners = Bent | Waves | Lightmapped | Moves,
}

/// <summary>The counters' places, as types.fxs names them.</summary>
internal static class Counter
{
    public const int Retest = 4, Clusters = 5, ClustersFirstPhase = 6, Corners = 7, Indices = 8, FullCorners = 9;
    public const int InstancesTested = 12, InstancesSeen = 13, InstancesSeenLate = 14, MeshletsTested = 15, MeshletsSeen = 16;
    public const int MeshletsDropped = 16, Triangles = 21, Overflow = 22, Count = 64;
    /// <summary>After the counters, a word for each of the first materials: how finely the frame saw its pictures.</summary>
    public const int MaterialRates = 4096, Words = Count + MaterialRates, ResetGroup = 32;
}

/// <summary>The indirect arguments' places, eight words each, as types.fxs names them.</summary>
internal static class ArgumentSlot
{
    public const uint Stride = 8 * sizeof(uint);
    public const uint Retest = 0, Items = 1, Emit = 5, Draw = 7, Drawn = 31, Chosen = 32, Count = 33;

    public static uint Offset(uint slot) => slot * Stride;
}

internal static class GpuConstants
{
    public const uint NoMaterial = uint.MaxValue, NoMorphs = uint.MaxValue, NoSkin = uint.MaxValue, NoPrevious = uint.MaxValue;
    public const uint MeshletNoCone = 1u << 16, MeshletBackDrawn = 1u << 17, MeshletFrontHidden = 1u << 20;
    /// <summary>A streamed mesh's meshlet whose page is not on the GPU, and one whose finer meshlets' page is not.</summary>
    public const uint MeshletAway = 1u << 18, MeshletFinerAway = 1u << 19;
    public const int MeshletVertexLimit = 64, MeshletTriangleLimit = 124, MeshletLanes = 32;
    public const uint DispatchWidth = 1024;
    /// <summary>The most groups one draw of mesh shaders may ask for, as Direct3D 12 and Vulkan have it.</summary>
    public const uint MostMeshGroups = 1 << 22;
    public const uint FirstPhase = 0, SecondPhase = 1, SolidKind = 0, MaskedKind = 1;
    /// <summary>Which surfaces a shading draw takes: all, those whose materials have no extension, those OpenPBR draws with
    /// no more than its base, or the rest.</summary>
    public const uint ShadesAll = 0, ShadesPlain = 1, ShadesOpenBase = 2, ShadesExtended = 3;
    public const int ShadedKinds = 4;
    /// <summary>The compute path's indices lie in a region for each kind of meshlet and, in it, each shading but <see cref="ShadesAll"/>, those of
    /// materials with a custom surface shader after the rest.</summary>
    public const uint Shadings = 3, ShadingsWithCustom = 6, IndexRegions = 12;
    /// <summary>The emission's stage in a debug view, whose corners carry their cluster's number.</summary>
    public const uint EmitsNumbers = 1;
}
