// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Evaluation;

/// <summary>What a slot moves: a property of a component, a bone of a skeleton, a morph of a mesh, or an avatar's
/// expression.</summary>
public enum SlotKind : byte { Property, Bone, Morph, Expression }

/// <summary>One thing a rig's clips move, found once: where a value of it is put, and what it is at rest.</summary>
public struct SlotTarget
{
    public SlotKind Kind;
    public EntityId Entity;
    /// <summary>A bone's skeleton pose.</summary>
    public SkeletonPose? Pose;
    /// <summary>A bone's, a morph's or an expression's place.</summary>
    public int Index;
    public BoneChannel Channel;
    public PropertyField? Field;
    public ExpressionSet? Expressions;
    /// <summary>Whether it has a rest: a bone's, or nought for a morph's and an expression's weight; a property has
    /// none.</summary>
    public bool HasRest;
    public TrackValue Rest;
}

/// <summary>A clip's track bound to its rig's slot, with where its last sample was found among its keys.</summary>
public struct BoundTrack
{
    public int Track;
    public int Slot;
    public int Cursor;
    /// <summary>A person's track's fit to the bone it moves.</summary>
    public bool Fitted;
    public HumanoidFit Fit;
}

/// <summary>A clip's tracks bound for one rig, again after a change to its library or once an entity it moves is
/// gone.</summary>
public sealed class ClipBinding
{
    public int Revision = -1;
    public BoundTrack[] Tracks = [];
    public int Count;
    public EntityId[] Entities = [];
    public int EntityCount;
}

/// <summary>
/// What one player and the layers over it move, from its entity, the root their tracks' targets are found from: each
/// thing moved a slot, each clip's tracks bound to slots, the poses a pass blends in, and what the last pass put, so
/// that what is no longer moved goes back to its rest. Its slots and bindings are found between passes, on the game's
/// thread; a pass on the job threads only samples, blends and puts.
/// </summary>
public sealed class AnimationRig
{
    private readonly record struct SlotKey(EntityId Entity, SlotKind Kind, int Index, BoneChannel Channel, string? Property);

    private const string RotationProperty = "Transform3D.rotation";
    private const string PositionProperty = "Transform3D.position";

    private SlotTarget[] _slots = new SlotTarget[16];
    private int _count;
    private readonly Dictionary<SlotKey, int> _slotOf = [];
    private readonly Dictionary<AnimationClip, ClipBinding> _bindings = new(ReferenceEqualityComparer.Instance);
    private readonly GameWorld _world;
    private readonly SkeletonPoses _poses;
    private readonly ResourceManager? _resources;

    internal AnimationRig(GameWorld world, SkeletonPoses poses, ResourceManager? resources, EntityId root)
    {
        _world = world;
        _poses = poses;
        _resources = resources;
        Root = root;
    }

    /// <summary>The entity its tracks' targets are found from: its player's.</summary>
    public EntityId Root { get; }
    public int SlotCount => _count;
    public Pose Posed { get; } = new();
    public Pose Layer { get; } = new();
    public Pose Faded { get; } = new();
    /// <summary>What the last whole pass put.</summary>
    public Pose Worn { get; } = new();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref readonly SlotTarget SlotAt(int slot) => ref _slots[slot];

    /// <summary>The clip's tracks bound from <see cref="Root"/>: found again after a change to its library, or once an
    /// entity it moves is gone.</summary>
    public ClipBinding BindingOf(AnimationLibrary library, AnimationClip clip)
    {
        if (!_bindings.TryGetValue(clip, out var binding)) _bindings[clip] = binding = new ClipBinding();
        if (binding.Revision == library.Revision && AllAlive(binding)) return binding;
        Bind(clip, binding);
        binding.Revision = library.Revision;
        FitPoses();
        return binding;
    }

    /// <summary>The clip's tracks bound for once, with no player: what an editor scrubbing through it puts.</summary>
    public ClipBinding BindOnce(AnimationClip clip)
    {
        var binding = new ClipBinding();
        Bind(clip, binding);
        FitPoses();
        return binding;
    }

    private bool AllAlive(ClipBinding binding)
    {
        for (var at = 0; at < binding.EntityCount; at++)
            if (!_world.Entities.IsAlive(binding.Entities[at])) return false;
        return true;
    }

    private void FitPoses()
    {
        Posed.Fit(_count);
        Layer.Fit(_count);
        Faded.Fit(_count);
        Worn.Fit(_count);
    }

    /// <summary>The entity a track's target names from the root: the root for none, or <c>.</c>.</summary>
    public EntityId TargetOf(string target) => _world.Entities.IsAlive(Root) ? _world.Tree.FindPath(Root, target) : default;

    private void Bind(AnimationClip clip, ClipBinding binding)
    {
        var tracks = clip.Tracks;
        if (binding.Tracks.Length < tracks.Count) binding.Tracks = new BoundTrack[tracks.Count];
        binding.Count = 0;
        binding.EntityCount = 0;
        for (var at = 0; at < tracks.Count; at++)
        {
            var bound = BindTrack(tracks[at]);
            if (bound is not { } found) continue;
            found.Track = at;
            binding.Tracks[binding.Count++] = found;
            var entity = _slots[found.Slot].Entity;
            if (Array.IndexOf(binding.Entities, entity, 0, binding.EntityCount) >= 0) continue;
            if (binding.EntityCount == binding.Entities.Length) Array.Resize(ref binding.Entities, Math.Max(4, binding.EntityCount * 2));
            binding.Entities[binding.EntityCount++] = entity;
        }
    }

    private BoundTrack? BindTrack(AnimationTrack track)
    {
        var target = TargetOf(track.Target);
        if (target.IsNone) return null;
        if (track.Morph.Length > 0)
        {
            ref var weights = ref _world.Entities.Find<MorphWeights3D>(target);
            if (Unsafe.IsNullRef(ref weights) || _resources?.Get(weights.Morphs) is not { } morphs) return null;
            var index = morphs.Find(track.Morph);
            if (index < 0 || index >= MorphWeights3D.MaxMorphs) return null;
            return new BoundTrack { Slot = SlotOf(new SlotKey(target, SlotKind.Morph, index, default, null)) };
        }
        if (track.Humanoid.Length > 0) return BindHumanoid(track, target);
        if (track.Expression.Length > 0)
        {
            ref var weights = ref _world.Entities.Find<Expressions3D>(target);
            if (Unsafe.IsNullRef(ref weights) || _resources?.Get(weights.Set) is not { } set) return null;
            var index = set.Find(track.Expression);
            if (index < 0 || Unsafe.IsNullRef(ref weights.WeightOf(set, index))) return null;
            var slot = SlotOf(new SlotKey(target, SlotKind.Expression, index, default, null));
            _slots[slot].Expressions = set;
            return new BoundTrack { Slot = slot };
        }
        if (track.Bone.Length > 0)
        {
            if (!TrackProperties.TryChannel(track.Property, out var channel) || _poses.Of(target) is not { } pose) return null;
            var index = pose.Skeleton.Find(track.Bone);
            return index < 0 ? null : new BoundTrack { Slot = BoneSlot(target, pose, index, channel) };
        }
        return PropertySlot(target, track.Property) is { } property ? new BoundTrack { Slot = property } : null;
    }

    private BoundTrack? BindHumanoid(AnimationTrack track, EntityId target)
    {
        if (!HumanBones.TryParse(track.Humanoid, out var bone)) return null;
        HumanChannel channel;
        if (track.Property == TrackProperties.Rotation) channel = HumanChannel.Rotation;
        else if (track.Property == TrackProperties.Position) channel = HumanChannel.Position;
        else return null;
        ref var avatar = ref _world.Entities.Find<Avatar3D>(target);
        if (Unsafe.IsNullRef(ref avatar) || _resources?.Get(avatar.Rig) is not { } rig) return null;
        if (rig.FitOf(bone, channel) is not { } fit || rig.PlaceOf(bone) is not { } place) return null;
        var entity = _world.Tree.FindPath(target, place.Path);
        if (entity.IsNone) return null;
        var rest = channel == HumanChannel.Rotation ? TrackValue.Of(fit.Onto(Quaternion.Identity)) : TrackValue.Of(fit.Onto(fit.RestPlace));
        int slot;
        if (place.Bone.Length > 0)
        {
            if (_poses.Of(entity) is not { } pose) return null;
            var index = pose.Skeleton.Find(place.Bone);
            if (index < 0) return null;
            slot = BoneSlot(entity, pose, index, channel == HumanChannel.Rotation ? BoneChannel.Rotation : BoneChannel.Position);
        }
        else if (PropertySlot(entity, channel == HumanChannel.Rotation ? RotationProperty : PositionProperty) is { } property) slot = property;
        else return null;
        ref var held = ref _slots[slot];
        if (!held.HasRest)
        {
            held.HasRest = true;
            held.Rest = rest;
        }
        return new BoundTrack { Slot = slot, Fitted = true, Fit = fit };
    }

    private int BoneSlot(EntityId entity, SkeletonPose pose, int index, BoneChannel channel)
    {
        var slot = SlotOf(new SlotKey(entity, SlotKind.Bone, index, channel, null));
        ref var held = ref _slots[slot];
        held.Pose = pose;
        held.Channel = channel;
        var rest = pose.Skeleton.Bones[index].Rest;
        held.Rest = channel switch
        {
            BoneChannel.Position => TrackValue.Of(rest.Translation),
            BoneChannel.Rotation => TrackValue.Of(rest.Rotation),
            _ => TrackValue.Of(rest.Scale),
        };
        held.HasRest = true;
        return slot;
    }

    private int? PropertySlot(EntityId entity, string property)
    {
        if (PropertyField.Resolve(property) is not { } field) return null;
        var slot = SlotOf(new SlotKey(entity, SlotKind.Property, -1, default, property));
        _slots[slot].Field = field;
        return slot;
    }

    private int SlotOf(SlotKey key)
    {
        if (_slotOf.TryGetValue(key, out var known)) return known;
        if (_count == _slots.Length) Array.Resize(ref _slots, _count * 2);
        var made = _count++;
        _slots[made] = new SlotTarget
        {
            Kind = key.Kind,
            Entity = key.Entity,
            Index = key.Index,
            Channel = key.Channel,
            HasRest = key.Kind is SlotKind.Morph or SlotKind.Expression,
            Rest = key.Kind is SlotKind.Morph or SlotKind.Expression ? TrackValue.Of(0f) : default,
        };
        _slotOf[key] = made;
        return made;
    }

    /// <summary>What a clip says <paramref name="time"/> seconds in, as <paramref name="weight"/> of what is said, into
    /// <paramref name="pose"/>: each track from where it was last found among its keys.</summary>
    public void Sample(AnimationClip clip, ClipBinding binding, float time, float weight, Pose pose)
    {
        var tracks = clip.Tracks;
        for (var at = 0; at < binding.Count; at++)
        {
            ref var bound = ref binding.Tracks[at];
            if ((uint)bound.Track >= (uint)tracks.Count) continue;
            var value = tracks[bound.Track].Sample(time, ref bound.Cursor);
            if (value.IsNone) continue;
            if (bound.Fitted)
            {
                if (bound.Fit.Channel == HumanChannel.Rotation)
                {
                    if (value.Kind != ValueKind.Rotation) continue;
                    value = TrackValue.Of(bound.Fit.Onto(value.Rotation));
                }
                else
                {
                    if (value.Kind != ValueKind.Vector3) continue;
                    value = TrackValue.Of(bound.Fit.Onto(value.Vector3));
                }
            }
            pose.Add(bound.Slot, value, weight);
        }
    }

    /// <summary><paramref name="value"/> put where the slot's target is: a value of a kind it does not take is passed
    /// over.</summary>
    public void Put(int slot, in TrackValue value)
    {
        ref readonly var target = ref _slots[slot];
        switch (target.Kind)
        {
            case SlotKind.Property:
                target.Field!.Write(_world.Entities, target.Entity, value);
                break;
            case SlotKind.Bone:
                PutBone(target, value);
                break;
            case SlotKind.Morph:
                if (value.Kind != ValueKind.Number) return;
                ref var weights = ref _world.Entities.Find<MorphWeights3D>(target.Entity);
                if (!Unsafe.IsNullRef(ref weights)) weights.Weights[target.Index] = value.Number;
                break;
            case SlotKind.Expression:
                if (value.Kind != ValueKind.Number) return;
                ref var expressions = ref _world.Entities.Find<Expressions3D>(target.Entity);
                if (Unsafe.IsNullRef(ref expressions) || target.Index >= target.Expressions!.Count) return;
                ref var weight = ref expressions.WeightOf(target.Expressions, target.Index);
                if (!Unsafe.IsNullRef(ref weight)) weight = Math.Clamp(value.Number, 0, 1);
                break;
        }
    }

    private static void PutBone(in SlotTarget target, in TrackValue value)
    {
        var pose = target.Pose!;
        var locals = pose.Locals;
        if ((uint)target.Index >= (uint)locals.Length) return;
        ref var bone = ref locals[target.Index];
        switch (target.Channel)
        {
            case BoneChannel.Position when value.Kind == ValueKind.Vector3:
                bone.Translation = value.Vector3;
                break;
            case BoneChannel.Rotation when value.Kind == ValueKind.Rotation:
                bone.Rotation = Quaternion.Normalize(value.Rotation);
                break;
            case BoneChannel.Scale when value.Kind == ValueKind.Vector3:
                bone.Scale = value.Vector3;
                break;
            default:
                return;
        }
        pose.Moved();
    }

    /// <summary>What the last whole pass put and this one did not, of what is still there, back at its rest (a
    /// property held as it was); then what this one put kept for the next.</summary>
    public void PutBackWhatWasWorn()
    {
        foreach (var slot in Worn.Used)
        {
            if (!Worn.Has(slot) || Posed.Has(slot)) continue;
            ref readonly var target = ref _slots[slot];
            if (target.HasRest && _world.Entities.IsAlive(target.Entity)) Put(slot, target.Rest);
        }
        Worn.Clear();
        foreach (var slot in Posed.Used)
            if (Posed.Has(slot)) Worn.Set(slot, Posed.ValueOf(slot));
    }

    private int _posesSeen = -1;

    /// <summary>Whether each bone it moves is still of the pose it was bound to: a rig whose skeleton was made again
    /// since is made anew. Looked at only once the poses changed.</summary>
    internal bool StillFits()
    {
        if (_posesSeen == _poses.Generation) return true;
        _posesSeen = _poses.Generation;
        for (var at = 0; at < _count; at++)
        {
            ref readonly var slot = ref _slots[at];
            if (slot.Kind == SlotKind.Bone && _world.Entities.IsAlive(slot.Entity) && _poses.Of(slot.Entity) != slot.Pose) return false;
        }
        return true;
    }

    /// <summary>The skeleton pose of the entity, for a mask's bones.</summary>
    internal SkeletonPose? PoseOf(EntityId entity) => _poses.Of(entity);

    internal GameWorld World => _world;
    internal ResourceManager? Resources => _resources;
}
