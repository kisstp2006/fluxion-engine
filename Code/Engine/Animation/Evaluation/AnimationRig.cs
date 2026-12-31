// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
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
    /// <summary>A person's track played on the other side: its value seen in a mirror before it is fitted.</summary>
    public bool Mirrored;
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
    /// <summary>The tracks that move nothing, in their order, with why.</summary>
    public IReadOnlyList<StillTrack> Problems = [];
}

/// <summary>A clip's track that moves nothing, by its place in the clip.</summary>
public readonly record struct StillTrack(int Track, TrackProblem Problem);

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
    private readonly Dictionary<AnimationClip, ClipBinding> _mirroredBindings = new(ReferenceEqualityComparer.Instance);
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
    public ClipBinding BindingOf(AnimationLibrary library, AnimationClip clip) => BindingOf(library, clip, mirrored: false);

    /// <summary>The clip's tracks bound from <see cref="Root"/>, a person's left for its right where
    /// <paramref name="mirrored"/>: see the other.</summary>
    public ClipBinding BindingOf(AnimationLibrary library, AnimationClip clip, bool mirrored)
    {
        var bindings = mirrored ? _mirroredBindings : _bindings;
        if (!bindings.TryGetValue(clip, out var binding)) bindings[clip] = binding = new ClipBinding();
        if (binding.Revision == library.Revision && AllAlive(binding)) return binding;
        Bind(clip, binding, Root, mirrored);
        binding.Revision = library.Revision;
        FitPoses();
        return binding;
    }

    /// <summary>The clip's tracks bound from <see cref="Root"/> again now, whatever changed: what a skeleton made since
    /// may move.</summary>
    internal ClipBinding BindAgain(AnimationLibrary library, AnimationClip clip, bool mirrored)
    {
        var bindings = mirrored ? _mirroredBindings : _bindings;
        if (bindings.TryGetValue(clip, out var binding)) binding.Revision = -1;
        return BindingOf(library, clip, mirrored);
    }

    /// <summary>Lets go of what was bound of a library that another took the place of.</summary>
    internal void Forget(AnimationLibrary library)
    {
        foreach (var clip in library.Clips)
        {
            _bindings.Remove(clip);
            _mirroredBindings.Remove(clip);
        }
    }

    /// <summary>Lets go of what was bound of clips that are not among <paramref name="clips"/>.</summary>
    internal void KeepOnly(AnimationClip?[] clips)
    {
        foreach (var bindings in (ReadOnlySpan<Dictionary<AnimationClip, ClipBinding>>)[_bindings, _mirroredBindings])
            foreach (var clip in bindings.Keys)
                if (!clips.Contains(clip)) bindings.Remove(clip);
    }

    /// <summary>The clip's tracks bound with no player, each target found from <paramref name="root"/>, which may be another one than <see cref="Root"/>: the binding is the
    /// caller's, to be made again after a change to the clip, or once it is not <see cref="AllAlive"/>.</summary>
    public ClipBinding Bind(AnimationClip clip, EntityId root, bool mirrored = false)
    {
        var binding = new ClipBinding();
        Bind(clip, binding, root, mirrored);
        FitPoses();
        return binding;
    }

    /// <summary>One track bound to an entity itself, whatever path the track has: null when it cannot move anything of it. One whose component is not there is bound, and
    /// <paramref name="problem"/> says so.</summary>
    public BoundTrack? Bind(AnimationTrack track, EntityId target, out TrackProblem problem, bool mirrored = false)
    {
        var bound = BindTrack(track, target, mirrored, out problem);
        FitPoses();
        return bound;
    }

    /// <summary>Whether a track of the clip that <paramref name="binding"/> says is still would do otherwise bound now: then the clip is worth binding again. The binding is as it
    /// was, so ask it as often as things come and go.</summary>
    public bool CanBindMore(AnimationClip clip, ClipBinding binding, EntityId root, bool mirrored = false)
    {
        for (var at = 0; at < binding.Problems.Count; at++)
        {
            var still = binding.Problems[at];
            if ((uint)still.Track >= (uint)clip.Tracks.Count) return true;
            var track = clip.Tracks[still.Track];
            BindTrack(track, TargetOf(root, track.Target), mirrored, out var problem);
            FitPoses();
            if (problem != still.Problem) return true;
        }
        return false;
    }

    /// <summary>Whether every entity the binding moves is still there.</summary>
    public bool AllAlive(ClipBinding binding)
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
    public EntityId TargetOf(string target) => TargetOf(Root, target);

    /// <summary>The same from another entity.</summary>
    public EntityId TargetOf(EntityId root, string target) => _world.Entities.IsAlive(root) ? _world.Tree.FindPath(root, target) : default;

    private void Bind(AnimationClip clip, ClipBinding binding, EntityId root, bool mirrored)
    {
        var tracks = clip.Tracks;
        if (binding.Tracks.Length < tracks.Count) binding.Tracks = new BoundTrack[tracks.Count];
        binding.Count = 0;
        binding.EntityCount = 0;
        List<StillTrack>? problems = null;
        for (var at = 0; at < tracks.Count; at++)
        {
            var bound = BindTrack(tracks[at], TargetOf(root, tracks[at].Target), mirrored, out var problem);
            if (problem != TrackProblem.None) (problems ??= []).Add(new(at, problem));
            if (bound is not { } found) continue;
            found.Track = at;
            binding.Tracks[binding.Count++] = found;
            var entity = _slots[found.Slot].Entity;
            if (Array.IndexOf(binding.Entities, entity, 0, binding.EntityCount) >= 0) continue;
            if (binding.EntityCount == binding.Entities.Length) Array.Resize(ref binding.Entities, Math.Max(4, binding.EntityCount * 2));
            binding.Entities[binding.EntityCount++] = entity;
        }
        binding.Problems = problems ?? (IReadOnlyList<StillTrack>)[];
    }

    private BoundTrack? BindTrack(AnimationTrack track, EntityId target, bool mirrored, out TrackProblem problem)
    {
        problem = TrackProblem.None;
        if (!_world.Entities.IsAlive(target)) return Not(TrackProblem.NoEntity, out problem);
        if (track.Morph.Length > 0)
        {
            ref var weights = ref _world.Entities.Find<MorphWeights3D>(target);
            if (Unsafe.IsNullRef(ref weights) || _resources?.Get(weights.Morphs) is not { } morphs) return Not(TrackProblem.NoMorphs, out problem);
            var index = morphs.Find(track.Morph);
            if (index < 0 || index >= MorphWeights3D.MaxMorphs) return Not(TrackProblem.NoMorph, out problem);
            return new BoundTrack { Slot = SlotOf(new SlotKey(target, SlotKind.Morph, index, default, null)) };
        }
        if (track.Humanoid.Length > 0) return BindHumanoid(track, target, mirrored, out problem);
        if (track.Expression.Length > 0)
        {
            ref var weights = ref _world.Entities.Find<Expressions3D>(target);
            if (Unsafe.IsNullRef(ref weights) || _resources?.Get(weights.Set) is not { } set) return Not(TrackProblem.NoExpressions, out problem);
            var index = set.Find(track.Expression);
            if (index < 0 || Unsafe.IsNullRef(ref weights.WeightOf(set, index))) return Not(TrackProblem.NoExpression, out problem);
            var slot = SlotOf(new SlotKey(target, SlotKind.Expression, index, default, null));
            _slots[slot].Expressions = set;
            return new BoundTrack { Slot = slot };
        }
        if (track.Bone.Length > 0)
        {
            if (!TrackProperties.TryChannel(track.Property, out var channel)) return Not(TrackProblem.NoField, out problem);
            if (_poses.Of(target) is not { } pose) return Not(TrackProblem.NoSkeleton, out problem);
            var index = pose.Skeleton.Find(track.Bone);
            return index < 0 ? Not(TrackProblem.NoBone, out problem) : new BoundTrack { Slot = BoneSlot(target, pose, index, channel) };
        }
        return PropertySlot(target, track.Property, out problem) is { } property ? new BoundTrack { Slot = property } : null;
    }

    private static BoundTrack? Not(TrackProblem why, out TrackProblem problem)
    {
        problem = why;
        return null;
    }

    private BoundTrack? BindHumanoid(AnimationTrack track, EntityId target, bool mirrored, out TrackProblem problem)
    {
        problem = TrackProblem.None;
        if (!HumanBones.TryParse(track.Humanoid, out var bone)) return Not(TrackProblem.NoBone, out problem);
        if (mirrored) bone = HumanBones.MirrorOf(bone);
        HumanChannel channel;
        if (track.Property == TrackProperties.Rotation) channel = HumanChannel.Rotation;
        else if (track.Property == TrackProperties.Position) channel = HumanChannel.Position;
        else return Not(TrackProblem.NoField, out problem);
        ref var avatar = ref _world.Entities.Find<Avatar3D>(target);
        if (Unsafe.IsNullRef(ref avatar) || _resources?.Get(avatar.Rig) is not { } rig) return Not(TrackProblem.NoAvatar, out problem);
        if (rig.FitOf(bone, channel) is not { } fit || rig.PlaceOf(bone) is not { } place) return Not(TrackProblem.NoBone, out problem);
        var entity = _world.Tree.FindPath(target, place.Path);
        if (entity.IsNone) return Not(TrackProblem.NoBone, out problem);
        var rest = channel == HumanChannel.Rotation ? TrackValue.Of(fit.Onto(Quaternion.Identity)) : TrackValue.Of(fit.Onto(fit.RestPlace));
        int slot;
        if (place.Bone.Length > 0)
        {
            if (_poses.Of(entity) is not { } pose) return Not(TrackProblem.NoSkeleton, out problem);
            var index = pose.Skeleton.Find(place.Bone);
            if (index < 0) return Not(TrackProblem.NoBone, out problem);
            slot = BoneSlot(entity, pose, index, channel == HumanChannel.Rotation ? BoneChannel.Rotation : BoneChannel.Position);
        }
        else if (PropertySlot(entity, channel == HumanChannel.Rotation ? RotationProperty : PositionProperty, out problem) is { } property) slot = property;
        else return null;
        ref var held = ref _slots[slot];
        if (!held.HasRest)
        {
            held.HasRest = true;
            held.Rest = rest;
        }
        return new BoundTrack { Slot = slot, Fitted = true, Mirrored = mirrored, Fit = fit };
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

    private int? PropertySlot(EntityId entity, string property, out TrackProblem problem)
    {
        if (PropertyField.Resolve(property, out problem) is not { } field) return null;
        if (!field.IsThere(_world.Entities, entity)) problem = TrackProblem.NoComponent;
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
            if (value.IsNone || (bound.Fitted && !TryFit(bound, ref value))) continue;
            pose.Add(bound.Slot, value, weight);
        }
    }

    /// <summary>What one of a clip's bound tracks says <paramref name="time"/> seconds in, fitted as a pose takes it,
    /// from where <paramref name="cursor"/> was left among its keys: none for nothing it can say.</summary>
    public static TrackValue SampleTrack(AnimationClip clip, in BoundTrack bound, float time, ref int cursor) =>
        (uint)bound.Track < (uint)clip.Tracks.Count ? SampleTrack(clip.Tracks[bound.Track], bound, time, ref cursor) : default;

    /// <summary>What a track bound by itself says <paramref name="time"/> seconds in: see the other.</summary>
    public static TrackValue SampleTrack(AnimationTrack track, in BoundTrack bound, float time, ref int cursor) => Fit(bound, track.Sample(time, ref cursor));

    /// <summary>A bound track's value as a pose takes it: a person's in the space of the bone that it moves. None for nothing it can say.</summary>
    public static TrackValue Fit(in BoundTrack bound, TrackValue value) => value.IsNone || (bound.Fitted && !TryFit(bound, ref value)) ? default : value;

    /// <summary>The same for what is added to the slot's value: a person's turn is to be set before the turn that the bone has.</summary>
    public static TrackValue FitAdded(in BoundTrack bound, in TrackValue value)
    {
        if (!bound.Fitted) return value;
        if (bound.Fit.Channel == HumanChannel.Rotation)
            return value.Kind == ValueKind.Rotation ? TrackValue.Of(bound.Fit.OntoFurther(bound.Mirrored ? HumanBones.Mirrored(value.Rotation) : value.Rotation)) : default;
        return value.Kind == ValueKind.Vector3 ? TrackValue.Of(bound.Fit.OntoFurther(bound.Mirrored ? HumanBones.Mirrored(value.Vector3) : value.Vector3)) : default;
    }

    /// <summary>A person's value in the bone's space: seen in a mirror first for a track played on the other side.
    /// False for a value of a kind its channel takes not.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool TryFit(in BoundTrack bound, ref TrackValue value)
    {
        if (bound.Fit.Channel == HumanChannel.Rotation)
        {
            if (value.Kind != ValueKind.Rotation) return false;
            var turn = bound.Mirrored ? HumanBones.Mirrored(value.Rotation) : value.Rotation;
            value = TrackValue.Of(bound.Fit.Onto(turn));
            return true;
        }
        if (value.Kind != ValueKind.Vector3) return false;
        var place = bound.Mirrored ? HumanBones.Mirrored(value.Vector3) : value.Vector3;
        value = TrackValue.Of(bound.Fit.Onto(place));
        return true;
    }

    /// <summary>The slot of a bone's channel, or -1 for one no clip bound yet.</summary>
    public int FindBoneSlot(EntityId entity, int bone, BoneChannel channel) =>
        _slotOf.TryGetValue(new SlotKey(entity, SlotKind.Bone, bone, channel, null), out var slot) ? slot : -1;

    /// <summary>The slot of an entity's property, <c>Transform3D.position</c>, or -1 for one no clip bound yet.</summary>
    public int FindPropertySlot(EntityId entity, string property) =>
        _slotOf.TryGetValue(new SlotKey(entity, SlotKind.Property, -1, default, property), out var slot) ? slot : -1;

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
            case SlotKind.Morph or SlotKind.Expression when value.Kind == ValueKind.Number:
                ref var weight = ref WeightOf(target);
                if (!Unsafe.IsNullRef(ref weight)) weight = target.Kind == SlotKind.Morph ? value.Number : Math.Clamp(value.Number, 0, 1);
                break;
        }
    }

    /// <summary>What is there now, as <see cref="Put"/> takes it: false for an entity, a component or a bone that is gone.</summary>
    public bool TryRead(int slot, out TrackValue value)
    {
        value = default;
        ref readonly var target = ref _slots[slot];
        switch (target.Kind)
        {
            case SlotKind.Property:
                return target.Field!.TryRead(_world.Entities, target.Entity, out value);
            case SlotKind.Bone:
                var bones = target.Pose!.Locals;
                if ((uint)target.Index >= (uint)bones.Length || !_world.Entities.IsAlive(target.Entity)) return false;
                ref readonly var bone = ref bones[target.Index];
                value = target.Channel switch
                {
                    BoneChannel.Position => TrackValue.Of(bone.Translation),
                    BoneChannel.Rotation => TrackValue.Of(bone.Rotation),
                    _ => TrackValue.Of(bone.Scale),
                };
                return true;
            default:
                ref readonly var weight = ref WeightOf(target);
                if (Unsafe.IsNullRef(in weight)) return false;
                value = TrackValue.Of(weight);
                return true;
        }
    }

    /// <summary>The weight of a morph or an expression where its entity has it; a null reference where it has none.</summary>
    private ref float WeightOf(in SlotTarget target)
    {
        if (target.Kind == SlotKind.Morph)
        {
            ref var morphs = ref _world.Entities.Find<MorphWeights3D>(target.Entity);
            if (!Unsafe.IsNullRef(ref morphs)) return ref morphs.Weights[target.Index];
        }
        else
        {
            ref var expressions = ref _world.Entities.Find<Expressions3D>(target.Entity);
            if (!Unsafe.IsNullRef(ref expressions) && target.Index < target.Expressions!.Count) return ref expressions.WeightOf(target.Expressions, target.Index);
        }
        return ref Unsafe.NullRef<float>();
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

    private int _posesSeen = -1, _componentsSeen = -1;

    /// <summary>Whether each bone it moves is still of the pose it was bound to, and each field of the component that has the name now: a rig whose skeleton was made again
    /// since, or whose component newer code has otherwise, is made anew. Looked at only once the poses or the components changed.</summary>
    public bool StillFits()
    {
        var components = SceneComponents.Changes;
        if (_posesSeen == _poses.Generation && _componentsSeen == components) return true;
        for (var at = 0; at < _count; at++)
        {
            ref readonly var slot = ref _slots[at];
            if (slot.Kind == SlotKind.Bone && _world.Entities.IsAlive(slot.Entity) && _poses.Of(slot.Entity) != slot.Pose) return false;
            if (slot.Field?.Component is { } component && SceneComponents.Find(component.Name) != component) return false;
        }
        (_posesSeen, _componentsSeen) = (_poses.Generation, components);
        return true;
    }

    /// <summary>The skeleton pose of the entity, for a mask's bones.</summary>
    internal SkeletonPose? PoseOf(EntityId entity) => _poses.Of(entity);

    internal GameWorld World => _world;
    internal ResourceManager? Resources => _resources;
}
