// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Ecs;

namespace Fluxion.Animation.Evaluation;

/// <summary>
/// A layer's mask as found on what its group poses: the bones it has and the entities, and whether all below each is
/// in it too. Which of its rig's slots it has is worked out once for each slot, between passes, so a pass only looks
/// it up.
/// </summary>
public sealed class MaskCache
{
    /// <summary>No deeper than this many steps up a tree, should a broken one go round.</summary>
    private const int DeepestTree = 4096;

    private readonly List<(EntityId Entity, int Bone)> _bones = [];
    private readonly List<EntityId> _entities = [];
    private bool _below = true;
    private bool[] _has = [];
    private int _slotsSeen;
    private AnimationLibrary? _library;
    private AnimationMask? _given;
    private int _revision = -1;
    private int _mask = -1;
    private AnimationRig? _rig;
    /// <summary>Whom the mask's paths begin at.</summary>
    private EntityId _root;

    /// <summary>The first that the mask names and that is not there; null where all of it is.</summary>
    public string? Missing { get; private set; }

    /// <summary>A mask as it is found from an entity now, for something that finds it anew by itself once the rig or anything there is another.</summary>
    public static MaskCache Of(AnimationMask mask, AnimationRig rig, EntityId root)
    {
        var made = new MaskCache { _given = mask, _rig = rig };
        made.Find(mask, rig, root);
        made.LookAtNewSlots(rig);
        return made;
    }

    /// <summary>Whether the mask has what the slot moves.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Has(int slot) => slot < _slotsSeen && _has[slot];

    /// <summary>The mask at <paramref name="mask"/> of <paramref name="library"/> found from the rig's root, again
    /// after a change to any of them or once something it has is gone; then each of the rig's slots it has not looked
    /// at yet. One the library has not moves nothing.</summary>
    internal void Prepare(AnimationLibrary library, int mask, AnimationRig rig)
    {
        if (_library != library || _given != null || _revision != library.Revision || _mask != mask || _rig != rig || !AllAlive(rig))
        {
            _library = library;
            _given = null;
            _revision = library.Revision;
            _mask = mask;
            _rig = rig;
            _slotsSeen = 0;
            Find(library, mask, rig);
        }
        LookAtNewSlots(rig);
    }

    /// <summary><paramref name="mask"/> found from the rig's root, again after it or the rig changed, after
    /// <paramref name="revision"/> moved on or once something it has is gone; then each of the rig's slots it has not
    /// looked at yet: an animator's own mask.</summary>
    internal void Prepare(AnimationMask mask, int revision, AnimationRig rig)
    {
        if (_given != mask || _revision != revision || _rig != rig || !AllAlive(rig))
        {
            _given = mask;
            _library = null;
            _revision = revision;
            _rig = rig;
            _slotsSeen = 0;
            _bones.Clear();
            _entities.Clear();
            Find(mask, rig, rig.Root);
        }
        LookAtNewSlots(rig);
    }

    private void LookAtNewSlots(AnimationRig rig)
    {
        if (_slotsSeen == rig.SlotCount) return;
        if (_has.Length < rig.SlotCount) Array.Resize(ref _has, Math.Max(rig.SlotCount, _has.Length * 2));
        for (; _slotsSeen < rig.SlotCount; _slotsSeen++) _has[_slotsSeen] = HasSlot(rig, rig.SlotAt(_slotsSeen));
    }

    private bool AllAlive(AnimationRig rig)
    {
        var entities = rig.World.Entities;
        foreach (var entity in _entities)
            if (!entities.IsAlive(entity)) return false;
        foreach (var (entity, _) in _bones)
            if (!entities.IsAlive(entity)) return false;
        return true;
    }

    private void Find(AnimationLibrary library, int mask, AnimationRig rig)
    {
        _bones.Clear();
        _entities.Clear();
        if ((uint)mask >= (uint)library.Masks.Count)
        {
            Fluxion.Core.Diagnostics.Log.Warning($"{library.Source}: Mask '{mask}' does not exist. The layer animates nothing.");
            _below = false;
            return;
        }
        Find(library.Masks[mask], rig, rig.Root);
    }

    private void Find(AnimationMask found, AnimationRig rig, EntityId root)
    {
        (_below, _root, Missing) = (found.Below, root, null);
        var world = rig.World;
        ref var avatar = ref world.Entities.Find<Avatar3D>(root);
        var humanoid = Unsafe.IsNullRef(ref avatar) ? null : rig.Resources?.Get(avatar.Rig);
        foreach (var name in found.Humanoid)
        {
            var place = humanoid != null && HumanBones.TryParse(name, out var bone) ? humanoid.PlaceOf(bone) : null;
            if (place is not { } its || !Add(rig, world.Tree.FindPath(root, its.Path), its.Bone)) Missing ??= name;
        }
        foreach (var bone in found.Bones)
            if (!Add(rig, rig.TargetOf(root, bone.Target), bone.Bone)) Missing ??= bone.Bone;
        foreach (var target in found.Targets)
            if (!Add(rig, rig.TargetOf(root, target), "")) Missing ??= target;
    }

    /// <summary>Adds an entity, or a bone of its skeleton; false where that is not there.</summary>
    private bool Add(AnimationRig rig, EntityId entity, string bone)
    {
        if (entity.IsNone) return false;
        if (bone.Length == 0)
        {
            _entities.Add(entity);
            return true;
        }
        var index = rig.PoseOf(entity)?.Skeleton.Find(bone) ?? -1;
        if (index >= 0) _bones.Add((entity, index));
        return index >= 0;
    }

    /// <summary>Whether what the slot moves is in it: its bone, or a bone it hangs from where all below one is; or its
    /// entity, or one it is under.</summary>
    private bool HasSlot(AnimationRig rig, in SlotTarget slot) =>
        (slot.Kind == SlotKind.Bone && HasBone(slot.Entity, slot.Pose!, slot.Index)) || HasEntity(rig, slot.Entity);

    private bool HasBone(EntityId entity, Skeletons.SkeletonPose pose, int index)
    {
        var bones = pose.Skeleton.Bones;
        for (var steps = 0; steps <= bones.Length && index >= 0; steps++)
        {
            foreach (var held in _bones)
                if (held.Entity == entity && held.Bone == index) return true;
            if (!_below || index >= bones.Length) return false;
            index = bones[index].Parent;
        }
        return false;
    }

    private bool HasEntity(AnimationRig rig, EntityId entity)
    {
        for (var steps = 0; steps < DeepestTree && !entity.IsNone; steps++)
        {
            if (_entities.Contains(entity)) return true;
            if (!_below || entity == _root) return false;
            entity = rig.World.Tree.ParentOf(entity);
        }
        return false;
    }
}
