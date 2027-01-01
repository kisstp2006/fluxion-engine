// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What the 3D renderer draws instead of the lit picture: the meshlets each in a colour of its own, what each
/// culling phase kept, how many times each pixel was drawn over, the normals, the motion, the materials unlit, how many
/// lights reach each pixel, the roughness, the metal, the base colour, each pixel's exposure in stops from middle
/// grey, and how wide on the screen a texel is of the shadow of the light that gives a pixel the most: an eighth of a pixel
/// is blue, a pixel green, eight are red, and where that light has no shadow it is dark.</summary>
public enum DebugView3D : uint { None, Meshlets, Culling, Overdraw, Normals, Motion, Unlit, LightCount, Roughness, Metallic, Albedo, Exposure, ShadowDetail }

/// <summary>A world's 3D side: the camera it is seen through, the debug view, and a culling camera that can be frozen
/// where it is while the drawing one moves on, to see from outside what it kept.</summary>
public sealed class Scene3D : WorldModule
{
    private Transforms3D _transforms = null!;

    /// <summary>What the project says of words, for labels in a world with no 2D renderer.</summary>
    internal TextSettings Text { get; set; } = new();

    public DebugView3D DebugView { get; set; }
    /// <summary>Culling stays as the camera saw the world when it was set.</summary>
    public bool FreezeCulling { get; set; }
    /// <summary>How many pixels a coarser level of a mesh's meshlets may move its surface on the screen before a finer
    /// one is drawn: under one, no change of level shows.</summary>
    public float LodErrorPixels { get; set; } = 1;

    /// <summary>The least <see cref="LodErrorPixels"/> is taken to be.</summary>
    public const float LeastLodErrorPixels = 1e-3f;
    /// <summary>How the camera saw the world in the last frame drawn of it, for what is done by what is on screen: none
    /// before the first.</summary>
    public CameraView3D? Seen { get; internal set; }

    /// <summary>The picture's size in pixels when it was <see cref="Seen"/>.</summary>
    public Vector2 SeenSize { get; internal set; }

    /// <summary>The lens whose bend the picture had when it was <see cref="Seen"/>.</summary>
    internal Lens3D SeenThrough { get; set; }

    /// <summary>The render layers that the picture had when it was <see cref="Seen"/>.</summary>
    internal uint SeenLayers { get; set; }

    /// <summary>The paths each pixel of the last frame's picture was gathered from, where its camera has a
    /// <see cref="PathTracing3D"/>: done once they are its <see cref="PathTracing3D.Samples"/>.</summary>
    public int PathsTraced { get; internal set; }

    /// <summary>The ray into the world through <paramref name="pointer"/>, as the last frame showed it: what is under the
    /// mouse is what this ray meets first.
    /// <code>
    /// if (scene.RayThrough(Input.Mouse.Position) is var (from, along)) hit = physics.CastRay(from, from + along * 100);
    /// </code></summary>
    public (Vector3 From, Vector3 Along)? RayThrough(Vector2 pointer) => Seen?.RayThrough(SeenThrough.Place(pointer, SeenSize), SeenSize);

    protected override void Initialize()
    {
        _transforms = World.ModuleOrAdd<Transforms3D>();
        var viewpoint = World.ModuleOrAdd<Viewpoint3D>();
        viewpoint.Source = (out Transform3D placed) => TryFindCamera(out _, out _, out placed);
        viewpoint.Sight = () => TryFindCamera(out _, out var lens, out _) ? new(lens.FieldOfView, lens.Projection == Projection3D.Orthographic ? lens.Size : 0) : null;

    }

    /// <summary>Where the world's entities are, for the renderer to place its lights.</summary>
    internal Transforms3D Transforms => _transforms;

    /// <summary>The camera that a cut asked for (<see cref="CameraCuts"/>), or else the current one with the highest priority, placed where it is in the world; false for none.</summary>
    public bool TryFindCamera(out Entity camera, out Camera3D lens, out Transform3D placed)
    {
        if (World.TryGetModule<CameraCuts>(out var cuts) && TryCamera(cuts.Camera, out camera, out lens, out placed)) return true;
        (camera, lens, placed) = (default, default, default);
        var found = false;
        foreach (var chunk in World.Entities.Query<Transform3D, Camera3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var cameras = chunk.Column<Camera3D>(1);
            // A camera that draws into a picture of its own draws no screen.
            var views = chunk.Optional<RenderView3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < cameras.Length; row++)
            {
                ref readonly var candidate = ref cameras[row];
                if (!candidate.Current || (found && candidate.Priority <= lens.Priority) || !views.IsEmpty) continue;
                if (!_transforms.TryResolve(entities[row], places[row], World.Time.Alpha, out var at)) continue;
                (camera, lens, placed, found) = (World.EntityOf(entities[row]), candidate, at, true);
            }
        }
        return found;
    }

    /// <summary>The camera of <paramref name="entity"/>, where it is this frame.</summary>
    public bool TryCamera(EntityId entity, out Entity camera, out Camera3D lens, out Transform3D placed)
    {
        (camera, lens, placed) = (default, default, default);
        if (!World.Entities.IsAlive(entity)) return false;
        ref var found = ref World.Entities.Find<Camera3D>(entity);
        ref var local = ref World.Entities.Find<Transform3D>(entity);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref found) || System.Runtime.CompilerServices.Unsafe.IsNullRef(ref local)) return false;
        if (!_transforms.TryResolve(entity, local, World.Time.Alpha, out placed)) return false;
        (camera, lens) = (World.EntityOf(entity), found);
        return true;
    }

    /// <summary>The world's background, from its <see cref="Background3D"/>; null for none.</summary>
    public Vector4? Background
    {
        get
        {
            foreach (var chunk in World.Entities.Query<Background3D>())
                if (chunk.Length > 0) return chunk.Column<Background3D>(0)[0].Color;
            return null;
        }
    }
}
