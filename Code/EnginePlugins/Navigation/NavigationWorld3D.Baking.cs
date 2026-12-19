// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Plugins.Navigation;

public sealed partial class NavigationWorld3D
{
    private readonly List<INavigationGeometrySource> _sources = [];
    private readonly NavigationBakeInput _input = new();

    /// <summary>What regions that bake from meshes are baked from besides the colliders: a renderer adds its meshes
    /// here.</summary>
    public void AddGeometrySource(INavigationGeometrySource source)
    {
        if (!_sources.Contains(source)) _sources.Add(source);
    }

    public void RemoveGeometrySource(INavigationGeometrySource source) => _sources.Remove(source);

    /// <summary>How many outlines the last bake could not cut into triangles whole, some floor left out: nought for a
    /// good bake.</summary>
    public int LastBadOutlines { get; private set; }

    private ref NavigationRegion3D RegionOf(EntityId region)
    {
        ref var settings = ref _entities.Find<NavigationRegion3D>(region, _regionId);
        if (Unsafe.IsNullRef(ref settings)) throw new ArgumentException($"{region} is no navigation region", nameof(region));
        return ref settings;
    }

    /// <summary>Every triangle <paramref name="region"/> is baked from, in its own space: good until the next
    /// call.</summary>
    public NavigationBakeInput Gather(EntityId region)
    {
        var settings = RegionOf(region);
        var placed = _transforms.TryWorldTransform(region, out var at) ? at : new Transform3D();
        if (!Matrix4x4.Invert(placed.Matrix, out var toRegion)) throw new InvalidOperationException($"{region} is scaled flat: it has no space of its own to bake in");
        _input.Clear();
        if (settings.Source != NavigationSource3D.Meshes) NavigationGeometry3D.GatherColliders(World, region, settings.Scope, toRegion, _input);
        if (settings.Source != NavigationSource3D.Colliders)
            foreach (var source in _sources) source.Gather(World, region, settings.Scope, toRegion, _input);
        return _input;
    }

    /// <summary>Bakes <paramref name="region"/>'s mesh from what it takes now, kept in memory: under the asset it had,
    /// which a scene then saves it by, or a new one. A scene saved with one only in memory finds none when loaded;
    /// <see cref="BakeInto"/> keeps it in a file.</summary>
    public void Bake(EntityId region)
    {
        var mesh = BakeMesh(region);
        var resources = ResourcesOrThrow();
        ref var settings = ref RegionOf(region);
        settings.NavigationMesh = resources.Add(resources.PathOf(settings.NavigationMesh) ?? new AssetId(Uuid.Random()).ToString(), mesh);
    }

    /// <summary>Bakes <paramref name="region"/>'s mesh and writes it to <paramref name="path"/>, a <c>.navmesh</c>, with an
    /// id beside it that a scene saves it by. A game's files take <c>user://</c> only; an editor gives
    /// <see cref="Files"/> that write the project.</summary>
    public void BakeInto(EntityId region, string path)
    {
        var mesh = BakeMesh(region);
        var resources = ResourcesOrThrow();
        if (Files is not { } files) throw new InvalidOperationException("navigation has no files to write to: the navigation plugin gives them");
        files.WriteBytes(path, mesh.Write());
        var id = files.Assets.EnsureId(path);
        // Kept by its id, which the resources find the file by however they were told of it.
        RegionOf(region).NavigationMesh = resources.Add(id.ToString(), mesh);
    }

    private NavigationMesh BakeMesh(EntityId region)
    {
        var input = Gather(region);
        var mesh = NavigationMeshBaker.Bake(input, RegionOf(region).BakeSettings, out var bad);
        LastBadOutlines = bad;
        return mesh;
    }

    private ResourceManager ResourcesOrThrow() =>
        Resources ?? throw new InvalidOperationException("navigation has no resources to keep meshes in: the navigation plugin gives them");
}
