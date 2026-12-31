// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Numbers = (Fluxion.Renderer3D.PrimitiveShape3D, System.Numerics.Vector3, float, float, float, int, int);

namespace Fluxion.Renderer3D;

/// <summary>The meshes of a world's <see cref="PrimitiveMesh3D"/>s: one for each set of numbers, made when the first shape
/// has them and let go with the last.</summary>
public sealed class PrimitiveMeshes3D : WorldModule
{
    private sealed class Made
    {
        public Handle<Mesh3D> Mesh;
        public int Users;
    }

    /// <summary>What an entity's shape was made as, by the entity's index.</summary>
    private struct Held
    {
        public EntityId Owner;
        public Numbers Shape;
    }

    private static int _worlds;
    private readonly int _world = Interlocked.Increment(ref _worlds);
    private readonly ComponentChanges<PrimitiveMesh3D> _changes = new();
    private readonly Dictionary<Numbers, Made> _made = [];
    private Held[] _held = [];
    /// <summary>The mesh each was given, by the same index: looked at every frame, so beside nothing else.</summary>
    private Handle<Mesh3D>[] _meshes = [];
    private int _madeCount;

    internal ResourceManager? Resources { get; set; }

    /// <summary>How many different meshes there are.</summary>
    public int Count => _made.Count;

    protected override void Initialize() { }

    /// <summary>Makes the meshes of shapes that came or changed, and gives each to the instance beside it.</summary>
    internal void MakeChanged()
    {
        if (Resources is not { } resources) return;
        _changes.Follow(World.Entities);
        foreach (var gone in _changes.Gone) LetGo(resources, gone);
        WorkInTurns.MayPause();
        foreach (var changed in _changes.Changed)
        {
            Make(resources, changed);
            WorkInTurns.MayPause();
        }
        foreach (var chunk in World.Entities.Query<PrimitiveMesh3D, MeshInstance3D>())
        {
            var instances = chunk.Column<MeshInstance3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                var mesh = _meshes[entities[row].Index];
                if (instances[row].Mesh != mesh) instances[row].Mesh = mesh;
            }
            WorkInTurns.MayPause();
        }
    }

    private void Make(ResourceManager resources, EntityId entity)
    {
        var primitive = World.Entities.Get<PrimitiveMesh3D>(entity);
        var shape = primitive.Key;
        if (entity.Index >= (uint)_held.Length)
        {
            var room = (int)Math.Max(entity.Index + 1, _held.Length * 2);
            Array.Resize(ref _held, room);
            Array.Resize(ref _meshes, room);
        }
        var before = _held[entity.Index].Owner;
        if (before == entity && _held[entity.Index].Shape == shape) return;
        ref var made = ref CollectionsMarshal.GetValueRefOrAddDefault(_made, shape, out _);
        made ??= new Made { Mesh = resources.Add($"primitive/{_world}/{_madeCount++}", primitive.ToMesh()) };
        made.Users++;
        var mesh = made.Mesh;
        // After the new one is held, so that a mesh both have stays.
        LetGo(resources, before);
        (_held[entity.Index], _meshes[entity.Index]) = (new Held { Owner = entity, Shape = shape }, mesh);
    }

    private void LetGo(ResourceManager resources, EntityId entity)
    {
        if (entity.IsNone || entity.Index >= (uint)_held.Length || _held[entity.Index].Owner != entity) return;
        var shape = _held[entity.Index].Shape;
        (_held[entity.Index], _meshes[entity.Index]) = (default, default);
        if (!_made.TryGetValue(shape, out var made) || --made.Users > 0) return;
        _made.Remove(shape);
        resources.Release(made.Mesh);
    }

    public override void Dispose()
    {
        foreach (var made in _made.Values) Resources?.Release(made.Mesh);
        _made.Clear();
        base.Dispose();
    }
}

/// <summary>Gives each world its <see cref="PrimitiveMeshes3D"/>.</summary>
public sealed class PrimitiveMeshService(GameApplication application) : GameService
{
    protected override void WorldMade(GameWorld world) => world.ModuleOrAdd<PrimitiveMeshes3D>().Resources = application.Resources;
}

/// <summary>Makes the simple shapes' meshes as the game left them this frame.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
[RunsStill]
public sealed class MakePrimitiveMeshes3D : GameSystem
{
    protected override void Update()
    {
        if (World.TryGetModule<PrimitiveMeshes3D>(out var meshes)) meshes.MakeChanged();
    }
}
