// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Spatial;

/// <summary>Which 3D things may stand elsewhere in the world than when last followed: those whose own
/// <see cref="Transform3D"/> came or was written, those drawn between two fixed steps while they move, those hung from
/// another parent, and all that hangs from any of these. What is not named is where it was.</summary>
public sealed class TransformChanges3D : IDisposable
{
    private readonly GameWorld _world;
    private readonly Transforms3D _transforms;
    // Of the switched off as well: a thing switched on again is then not taken for one that came.
    private readonly ComponentChanges<Transform3D> _own = new(switchedOffToo: true);
    /// <summary>Where each interpolated thing that has not come to rest was last drawn, in its parent's space.</summary>
    private readonly Dictionary<EntityId, Transform3D> _stepped = [];
    private readonly List<EntityId> _hung = [];
    /// <summary>The pass each entity, by its index, was last named in.</summary>
    private uint[] _named = [];
    private uint _pass;

    public TransformChanges3D(GameWorld world)
    {
        (_world, _transforms) = (world, world.ModuleOrAdd<Transforms3D>());
        world.Tree.Hung += _hung.Add;
    }

    /// <summary>The entities that may have moved, each once.</summary>
    public List<EntityId> Moved { get; } = [];
    /// <summary>The entities that no longer have a <see cref="Transform3D"/>, or are no longer alive.</summary>
    public List<EntityId> Gone => _own.Gone;

    /// <summary>Finds what moved, as things stand <paramref name="alpha"/> of the way through the fixed step.</summary>
    public void Follow(float alpha)
    {
        Moved.Clear();
        if (++_pass == 0)
        {
            Array.Clear(_named);
            _pass = 1;
        }
        _own.Follow(_world.Entities);
        foreach (var entity in _own.Changed)
        {
            Name(entity);
            if (_world.Entities.Find<Transform3D>(entity).Interpolate) _stepped.TryAdd(entity, default);
        }
        // Without its transform it no longer moves what hangs from it.
        foreach (var gone in _own.Gone) NameChildren(gone);
        foreach (var entity in _hung) Name(entity);
        _hung.Clear();
        FollowInterpolated(alpha);
        // The list grows as it is gone through: what hangs from each is named after it.
        for (var at = 0; at < Moved.Count; at++) NameChildren(Moved[at]);
    }

    private void FollowInterpolated(float alpha)
    {
        foreach (var entity in _stepped.Keys)
        {
            ref var local = ref _world.Entities.Find<Transform3D>(entity);
            if (Unsafe.IsNullRef(ref local) || !local.Interpolate)
            {
                _stepped.Remove(entity);
                continue;
            }
            var now = _transforms.Stepped(entity, local, alpha);
            ref var last = ref CollectionsMarshal.GetValueRefOrNullRef(_stepped, entity);
            if (now.Position != last.Position || now.Rotation != last.Rotation || now.Scale != last.Scale)
            {
                last = now;
                Name(entity);
            }
            // One at rest is looked at again once its transform is written.
            if (_transforms.Rests(entity, local)) _stepped.Remove(entity);
        }
    }

    /// <summary>Names an entity, where it has a transform and was not named yet.</summary>
    private void Name(EntityId entity)
    {
        if (!_own.Has(entity)) return;
        if (entity.Index >= (uint)_named.Length) Array.Resize(ref _named, (int)Math.Max(entity.Index + 1, _named.Length * 2));
        if (_named[entity.Index] == _pass) return;
        _named[entity.Index] = _pass;
        Moved.Add(entity);
    }

    private void NameChildren(EntityId entity)
    {
        foreach (var child in _world.Tree.ChildrenOf(entity)) Name(child.Id);
    }

    public void Dispose() => _world.Tree.Hung -= _hung.Add;
}
