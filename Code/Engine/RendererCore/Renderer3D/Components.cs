// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>The render layers with a meaning of their own, whatever a project calls them; the rest, the first thirty, are the game's.</summary>
public static class RenderLayers3D
{
    /// <summary>Drawn in a headset's eyes alone: what of the wearer's body they see of themselves.</summary>
    public const uint OwnEyes = 1u << LayerNames.OwnEyesLayer;
    /// <summary>Drawn everywhere but in a headset's eyes: the wearer's head, which would be in their way.</summary>
    public const uint OthersEyes = 1u << LayerNames.OthersEyesLayer;
}

/// <summary>A mesh drawn where the entity's <see cref="Core.Spatial.Transform3D"/> puts it, with its own materials
/// unless a <see cref="Material3D"/> beside it says otherwise.</summary>
[Component(Name = "MeshInstance3D", SnakeCaseFields = true)]
[GraphNode("Mesh shape", "Drawing", Icon = "cube", Words = "mesh model visible")]
public struct MeshInstance3D
{
    [UnusedBeside(typeof(PrimitiveMesh3D))] public Handle<Mesh3D> Mesh;
    /// <summary>The render layers it is on: a camera draws it where its cull mask has one of them.</summary>
    [SavedAs("layers"), LayersOf(Core.Project.LayerKind.Render3D)] public uint RenderLayers = 1;
    public bool CastShadow = true;
    public bool Visible = true;
    /// <summary>How it takes part in the light from everywhere.</summary>
    public GiMode3D GiMode;
    /// <summary>From how far from the camera to its middle it is seen, and up to how far, nought for any distance: a small thing that
    /// goes out of sight, or two shapes of which the plainer takes the other's place. Its shadow stays.</summary>
    [Unit("m"), Usual(0, 500)] public float VisibleFrom, VisibleTo;

    public MeshInstance3D() { }

    public static MeshInstance3D Of(Handle<Mesh3D> mesh) => new() { Mesh = mesh };
}

/// <summary>One material for every surface of the entity's mesh, in place of the mesh's own.</summary>
[Component(Name = "Material3D", SnakeCaseFields = true)]
[GraphNode("Material", "Drawing", Icon = "paper", Words = "colour surface shine")]
public struct Material3D
{
    public Handle<Material> Material;

    public static Material3D Of(Handle<Material> material) => new() { Material = material };
}

public enum Projection3D : byte { Perspective, Orthographic }

/// <summary>A <see cref="Camera3D"/> that draws into a picture of its own, this many pixels across and down, not on the
/// screen: shown by a <see cref="Sprite3D"/> with a <c>ViewTexture</c> naming its entity. Drawn after the frame that shows
/// it, so it shows what its camera saw a frame before.</summary>
[Component(Name = "RenderView3D", SnakeCaseFields = true)]
public struct RenderView3D
{
    public uint Width = 512, Height = 512;
    /// <summary>Whether it is drawn: one that is not keeps its last picture, at no cost to the frame.</summary>
    [SavedAs("active")] public bool Enabled = true;
    /// <summary>How many pictures a second it draws, or nought for one each frame: a security camera's five or ten. Several
    /// such views take turns, so that no frame draws them all.</summary>
    public float PicturesPerSecond;
    /// <summary>How much of its last picture stays in each one it draws, nought to <see cref="MaxPersistence"/>: what moves smears,
    /// as an old security camera's does.</summary>
    public float Persistence;
    /// <summary>More than this would hardly ever let go of what it saw.</summary>
    public const float MaxPersistence = 0.95f;

    public RenderView3D() { }

    public static RenderView3D Of(uint width, uint height) => new() { Width = width, Height = height };
}

/// <summary>What the 3D world is seen through: the current one with the highest <see cref="Priority"/>, looking down
/// its transform's -z. A perspective camera sees <see cref="FieldOfView"/> from top to bottom; an orthographic one
/// sees <see cref="Size"/> metres from top to bottom.</summary>
[Component(Name = "Camera3D", SnakeCaseFields = true)]
[GraphNode("Camera (3D)", "Camera", Icon = "camera", Words = "view zoom field")]
public struct Camera3D
{
    /// <summary>What a camera has unless told: how high it sees, in radians, and how near and far, in metres.</summary>
    public const float UsualFieldOfView = 75 * MathF.PI / 180, UsualNear = 0.05f, UsualFar = 4000;
    public Projection3D Projection;
    /// <summary>Radians, top to bottom.</summary>
    [Handle(HandleShape.FieldOfView), Unit("°")] public float FieldOfView = UsualFieldOfView;
    /// <summary>Metres, top to bottom, for an orthographic camera.</summary>
    [Handle(HandleShape.Height), Unit("m")] public float Size = 1;
    [Unit("m")] public float Near = UsualNear;
    [Handle(HandleShape.Range), Unit("m")] public float Far = UsualFar;
    public bool Current = true;
    public short Priority;
    /// <summary>The render layers it draws.</summary>
    [LayersOf(Core.Project.LayerKind.Render3D)] public uint CullMask = uint.MaxValue;
    /// <summary>Moved by a part of a pixel each frame, a different part each, for temporal antialiasing to gather; a
    /// headset's eyes always are.</summary>
    public bool Jitter;
    /// <summary>The f-number, the shutter's time in seconds and the film's ISO, which an <see cref="Exposure3D"/> of
    /// <see cref="ExposureMode3D.Camera"/> exposes with: the sunny sixteen rule by default.</summary>
    public float Aperture = 16;
    [Unit("s")] public float Shutter = 1f / 125;
    public float Iso = 100;

    public Camera3D() { }

    /// <summary>The exposure value its aperture, shutter and ISO make, at ISO 100.</summary>
    public readonly float Ev100 => MathF.Log2(Aperture * Aperture / MathF.Max(Shutter, Least.Length) * 100 / MathF.Max(Iso, 1));

    public static Camera3D Perspective(float fieldOfView = UsualFieldOfView, float near = UsualNear, float far = UsualFar) =>
        new() { FieldOfView = fieldOfView, Near = near, Far = far };

    public static Camera3D Orthographic(float size, float near = UsualNear, float far = UsualFar) =>
        new() { Projection = Projection3D.Orthographic, Size = size, Near = near, Far = far };
}

/// <summary>The colour behind the 3D world, on one entity of the world: as the screen shows it, past the tone curve.</summary>
[Component(Name = "World3D", SnakeCaseFields = true)]
public struct Background3D
{
    /// <summary>Linear, as the screen shows it: one is the paper white.</summary>
    [SavedAs("background")] public Vector4 Color = new(0.02f, 0.02f, 0.025f, 1);

    public Background3D() { }
}

/// <summary>Depth of field, on a camera's entity: what is nearer or farther than <see cref="FocusDistance"/> blurred
/// as the camera's lens blurs it, by its <see cref="Camera3D.Aperture"/> and its focal length, which its field of view
/// over <see cref="SensorHeight"/> gives, into the shape of an aperture of <see cref="Blades"/> blades.</summary>
[Component(Name = "DepthOfField3D", SnakeCaseFields = true)]
public struct DepthOfField3D
{
    /// <summary>Metres from the camera, along its view.</summary>
    [Unit("m")] public float FocusDistance = 10;
    /// <summary>What stays sharp wherever it or the camera goes, in place of <see cref="FocusDistance"/>: anything that has a place, as an entity that hangs from a bone.</summary>
    public EntityId Target;
    /// <summary>The place that does, as seen from the target.</summary>
    [Unit("m")] public Vector3 TargetPoint;
    /// <summary>The film's height in metres: a full frame's 24 millimetres by default.</summary>
    [Unit("m")] public float SensorHeight = 0.024f;
    /// <summary>The aperture's blades, three or more, or nought for a round one; and how far they are turned, in radians.</summary>
    public int Blades = 6;
    [Unit("°")] public float BladeRotation;
    /// <summary>The widest a point blurs, as a share of the picture's height.</summary>
    [Range(0, 1)] [SavedAs("most_blur")] public float MaxBlur = 0.02f;

    public DepthOfField3D() { }
}

/// <summary>Motion blur, on a camera's entity: each pixel smeared along the way what is on it moved, as far as it
/// moves while the camera's <see cref="Camera3D.Shutter"/> is open, times <see cref="Scale"/>.</summary>
[Component(Name = "MotionBlur3D", SnakeCaseFields = true)]
public struct MotionBlur3D
{
    public float Scale = 1;
    /// <summary>The longest blur, as a share of the picture's height.</summary>
    [SavedAs("most_blur")] public float MaxBlur = 0.04f;

    public MotionBlur3D() { }
}
