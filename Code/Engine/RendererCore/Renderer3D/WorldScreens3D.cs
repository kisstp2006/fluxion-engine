// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Renderer3D;

/// <summary>The 2D worlds shown on meshes: an entity with a <see cref="RenderView2D"/> and a <see cref="MeshInstance3D"/> is
/// drawn with a material made from the one its <see cref="Material3D"/> names, as it is now, its picture all the light
/// it gives off; with none named, a screen and nothing else, which mirrors no lamp. The material is the engine's while
/// it runs and written nowhere: the entity's own components stay as the scene says. Where the ray through the pointer
/// meets such a mesh, the point on its picture by the mesh's UVs goes to <see cref="World2DPointers"/>, for its
/// controls.</summary>
internal sealed class WorldScreens3D(ResourceManager resources, MaterialTable materials)
{
    /// <summary>The light a 2D world's white gives off on a mesh at an energy of one, in nits: a screen's.</summary>
    public const float WhiteNits = 200;
    /// <summary>A determinant this small is a triangle the ray runs along.</summary>
    private const float Edgewise = 1e-9f;

    private sealed class Screen
    {
        public Handle<Material> Look, Named;
        public Material? From;
        public int FromRevision;
        public float Energy;
        public Cull3D Cull;
        public long Frame;
    }

    private readonly Dictionary<EntityId, Screen> _screens = [];
    private readonly List<EntityId> _gone = [];
    private long _frame;
    private int _made;
    /// <summary>The world whose screens these are.</summary>
    private GameWorld? _world;

    /// <summary>Each screen's material made where it is new or what it is made from changed, and given to the scene;
    /// those gone given back.</summary>
    public void Update(GameWorld world, GpuScene scene)
    {
        _frame++;
        if (!ReferenceEquals(world, _world))
        {
            foreach (var (id, screen) in _screens)
            {
                scene.SetLook(id, default);
                resources.Release(screen.Look);
            }
            _screens.Clear();
            _world = world;
        }
        foreach (var chunk in world.Entities.Query<RenderView2D, MeshInstance3D>())
        {
            var worlds = chunk.Column<RenderView2D>(0);
            var looks = chunk.Optional<Material3D>();
            var entities = chunk.Entities;
            for (var row = 0; row < worlds.Length; row++)
            {
                var id = entities[row];
                if (!_screens.TryGetValue(id, out var screen)) _screens[id] = screen = new Screen();
                screen.Frame = _frame;
                var named = looks.IsEmpty ? default : looks[row].Material;
                var from = named.IsNone ? null : resources.Get(named);
                var energy = worlds[row].Intensity;
                if (!screen.Look.IsNone && named == screen.Named && ReferenceEquals(from, screen.From) && (from is null || from.Revision == screen.FromRevision)
                    && energy == screen.Energy)
                    continue;
                var look = from?.Copy() ?? new Material { Name = "2D world screen", Specular = 0, Roughness = 1 };
                look.Color = new Vector4(0, 0, 0, look.Color.W);
                look.Picture = default;
                look.Emission = new Vector3(WhiteNits * energy);
                look.EmissionPicture = materials.PictureOfView(id);
                look.Changed();
                if (!screen.Look.IsNone) resources.Release(screen.Look);
                screen.Look = resources.Add($"#2d-world-screen-{materials.Number}-{id.Value:x}-{++_made}", look);
                (screen.Named, screen.From, screen.FromRevision, screen.Energy, screen.Cull) = (named, from, from?.Revision ?? 0, energy, look.Cull);
                scene.SetLook(id, screen.Look);
            }
        }
        _gone.Clear();
        foreach (var (id, screen) in _screens)
            if (screen.Frame != _frame) _gone.Add(id);
        foreach (var id in _gone)
        {
            scene.SetLook(id, default);
            resources.Release(_screens[id].Look);
            _screens.Remove(id);
        }
    }

    /// <summary>Where the ray through <paramref name="pointer"/>, in pixels of a picture <paramref name="width"/> by
    /// <paramref name="height"/> seen through <paramref name="camera"/>, meets the nearest screen, for its 2D world's
    /// controls; nowhere where it meets none, or the 2D world takes no pointer. A hand that points
    /// (<see cref="World2DPointers.HandRay"/>) is asked instead.</summary>
    public void Point(GameWorld world, Transforms3D transforms, in CameraView3D camera, Vector2 pointer, uint width, uint height)
    {
        var pointers = world.ModuleOrAdd<World2DPointers>();
        pointers.Clear();
        if (_screens.Count == 0) return;
        if (pointers.HandRay is not var (near, direction))
        {
            if (camera.RayThrough(pointer, new Vector2(width, height)) is not var (from, along)) return;
            (near, direction) = (from, along);
        }
        foreach (var chunk in world.Entities.Query<Transform3D, RenderView2D, MeshInstance3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var worlds = chunk.Column<RenderView2D>(1);
            var meshes = chunk.Column<MeshInstance3D>(2);
            var entities = chunk.Entities;
            for (var row = 0; row < worlds.Length; row++)
            {
                ref readonly var shown = ref worlds[row];
                if (!shown.Interactive || !shown.Enabled || !meshes[row].Visible || !_screens.TryGetValue(entities[row], out var screen)) continue;
                if (meshes[row].Mesh.IsNone || resources.Get(meshes[row].Mesh) is not { } mesh) continue;
                if (!transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed) || !Matrix4x4.Invert(placed.Matrix, out var inside)) continue;
                var from = Vector3.Transform(near, inside);
                var along = Vector3.TransformNormal(direction, inside);
                if (!TryHit(mesh, from, along, screen.Cull, out var reach, out var uv)) continue;
                var met = Vector3.Transform(from + along * reach, placed.Matrix);
                pointers.Offer(entities[row], new Vector2(uv.X * shown.Width, uv.Y * shown.Height), Vector3.Distance(met, near));
            }
        }
    }

    /// <summary>The nearest of the mesh's triangles the ray meets ahead of its start, on a side that
    /// <paramref name="cull"/> leaves: how far along the ray, and the UV there.</summary>
    private static bool TryHit(Mesh3D mesh, Vector3 from, Vector3 along, Cull3D cull, out float reach, out Vector2 uv)
    {
        (reach, uv) = (float.PositiveInfinity, default);
        var (positions, uvs, indices) = (mesh.Positions, mesh.Uvs, mesh.Indices);
        for (var at = 0; at + 2 < indices.Length; at += 3)
        {
            var (first, second, third) = (indices[at], indices[at + 1], indices[at + 2]);
            var (corner, edge, other) = (positions[first], positions[second] - positions[first], positions[third] - positions[first]);
            var side = Vector3.Cross(along, other);
            var determinant = Vector3.Dot(edge, side);
            // Counter-clockwise triangles face the ray when it comes against their normal.
            if (MathF.Abs(determinant) < Edgewise || cull == (determinant < 0 ? Cull3D.Back : Cull3D.Front)) continue;
            var inverse = 1 / determinant;
            var offset = from - corner;
            var u = Vector3.Dot(offset, side) * inverse;
            if (u is < 0 or > 1) continue;
            var lifted = Vector3.Cross(offset, edge);
            var v = Vector3.Dot(along, lifted) * inverse;
            if (v < 0 || u + v > 1) continue;
            var distance = Vector3.Dot(other, lifted) * inverse;
            if (distance <= 0 || distance >= reach) continue;
            reach = distance;
            uv = uvs[first] * (1 - u - v) + uvs[second] * u + uvs[third] * v;
        }
        return float.IsFinite(reach);
    }
}
