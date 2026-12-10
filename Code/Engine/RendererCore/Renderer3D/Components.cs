// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Resources;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>A mesh drawn where the entity's <see cref="Core.Spatial.Transform3D"/> puts it, with its own materials
/// unless a <see cref="Material3D"/> beside it says otherwise.</summary>
[Component(Name = "MeshInstance3D", SnakeCaseFields = true)]
public struct MeshInstance3D
{
    public Handle<Mesh3D> Mesh;
    /// <summary>The render layers it is on: a camera draws it where its cull mask has one of them.</summary>
    public uint Layers = 1;
    public bool CastShadow = true;
    public bool Visible = true;

    public MeshInstance3D() { }

    public static MeshInstance3D Of(Handle<Mesh3D> mesh) => new() { Mesh = mesh };
}

/// <summary>One material for every surface of the entity's mesh, in place of the mesh's own.</summary>
[Component(Name = "Material3D", SnakeCaseFields = true)]
public struct Material3D
{
    public Handle<Material> Material;

    public static Material3D Of(Handle<Material> material) => new() { Material = material };
}

public enum Projection3D : byte { Perspective, Orthographic }

/// <summary>What the 3D world is seen through: the current one with the highest <see cref="Priority"/>, looking down
/// its transform's -z. A perspective camera sees <see cref="FieldOfView"/> from top to bottom; an orthographic one
/// sees <see cref="Size"/> metres from top to bottom.</summary>
[Component(Name = "Camera3D", SnakeCaseFields = true)]
public struct Camera3D
{
    public Projection3D Projection;
    /// <summary>Radians, top to bottom.</summary>
    public float FieldOfView = 75 * MathF.PI / 180;
    /// <summary>Metres, top to bottom, for an orthographic camera.</summary>
    public float Size = 1;
    public float Near = 0.05f;
    public float Far = 4000;
    public bool Current = true;
    public short Priority;
    /// <summary>The render layers it draws.</summary>
    public uint CullMask = uint.MaxValue;
    /// <summary>Moved by a part of a pixel each frame, a different part each, for temporal antialiasing to gather.</summary>
    public bool Jitter;

    public Camera3D() { }

    public static Camera3D Perspective(float fieldOfView = 75 * MathF.PI / 180, float near = 0.05f, float far = 4000) =>
        new() { FieldOfView = fieldOfView, Near = near, Far = far };

    public static Camera3D Orthographic(float size, float near = 0.05f, float far = 4000) =>
        new() { Projection = Projection3D.Orthographic, Size = size, Near = near, Far = far };
}

/// <summary>How the 3D world around everything looks, on one entity of the world: for now, the colour behind it.</summary>
[Component(Name = "World3D", SnakeCaseFields = true)]
public struct World3D
{
    /// <summary>Linear, before the picture's own encoding.</summary>
    public Vector4 Background = new(0.02f, 0.02f, 0.025f, 1);

    public World3D() { }
}
