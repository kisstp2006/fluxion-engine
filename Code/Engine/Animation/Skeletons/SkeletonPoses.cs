// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Skeletons;

/// <summary>Where each bone of one <see cref="Skeleton3D"/> is now: each from its parent as an animation or a script
/// left it, and worked out from those when one moved, each in the skeleton's space and as the matrix that bends a mesh
/// by it.</summary>
public sealed class SkeletonPose
{
    private readonly BoneTransform[] _locals;
    private readonly Matrix4x4[] _globals;
    private readonly Matrix4x4[] _skinning;
    private bool _stale = true;
    private bool _skinningStale = true;

    public SkeletonPose(Skeleton skeleton, Handle<Skeleton> handle)
    {
        Skeleton = skeleton;
        Handle = handle;
        _locals = new BoneTransform[skeleton.Count];
        _globals = new Matrix4x4[skeleton.Count];
        _skinning = new Matrix4x4[skeleton.Count];
        ResetToRest();
    }

    public Skeleton Skeleton { get; }
    public Handle<Skeleton> Handle { get; }

    /// <summary>Counts up each time a bone moves: what keeps something drawn of the pose knows to draw it again.</summary>
    public int Revision { get; private set; }

    /// <summary>Each bone from its parent, to change: <see cref="Moved"/> after.</summary>
    public Span<BoneTransform> Locals => _locals;

    /// <summary>Each bone in the skeleton's space, worked out now if a bone moved since.</summary>
    public ReadOnlySpan<Matrix4x4> Globals
    {
        get
        {
            Update();
            return _globals;
        }
    }

    /// <summary>What bends a vertex by each bone: its inverse bind, then where the bone is now; worked out when asked,
    /// by what draws it.</summary>
    public ReadOnlySpan<Matrix4x4> Skinning
    {
        get
        {
            Update();
            if (!_skinningStale) return _skinning;
            var bones = Skeleton.Bones;
            for (var at = 0; at < bones.Length; at++) _skinning[at] = bones[at].InverseBind * _globals[at];
            _skinningStale = false;
            return _skinning;
        }
    }

    /// <summary>Where one bone is in the skeleton's space with the bones as they are now, worked out from those above it
    /// alone: for what moves a limb a bone at a time. The identity for no bone.</summary>
    public BoneTransform PlaceOf(int bone)
    {
        var placed = BoneTransform.Identity;
        var bones = Skeleton.Bones;
        for (var steps = 0; bone >= 0 && bone < bones.Length && steps <= bones.Length; steps++, bone = bones[bone].Parent)
            placed = placed.In(_locals[bone]);
        return placed;
    }

    /// <summary>Turns a bone so that it is turned <paramref name="turn"/> in the skeleton's space: <see cref="Moved"/> after.</summary>
    public void TurnTo(int bone, Quaternion turn) =>
        _locals[bone].Rotation = Quaternion.Normalize(Quaternion.Conjugate(PlaceOf(Skeleton.Bones[bone].Parent).Rotation) * turn);

    /// <summary>Moves a bone to <paramref name="place"/> in the skeleton's space: <see cref="Moved"/> after.</summary>
    public void MoveTo(int bone, Vector3 place) => _locals[bone].Translation = PlaceOf(Skeleton.Bones[bone].Parent).ApplyInverse(place);

    /// <summary>A bone moved: its places are worked out again when next asked.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Moved()
    {
        _stale = true;
        Revision++;
    }

    public bool Stale => _stale;

    /// <summary>Every bone back at its rest.</summary>
    public void ResetToRest()
    {
        var bones = Skeleton.Bones;
        for (var at = 0; at < bones.Length; at++) _locals[at] = bones[at].Rest;
        Moved();
    }

    /// <summary>The bones' places worked out from where each is from its parent, if one moved.</summary>
    public void Update()
    {
        if (!_stale) return;
        var bones = Skeleton.Bones;
        foreach (var at in Skeleton.Order)
        {
            var local = _locals[at].ToMatrix();
            var parent = bones[at].Parent;
            _globals[at] = parent >= 0 ? local * _globals[parent] : local;
        }
        _stale = false;
        _skinningStale = true;
    }
}

/// <summary>Every <see cref="Skeleton3D"/>'s pose, by its entity: made at rest when first asked for, and again when
/// its skeleton changed.</summary>
public sealed class SkeletonPoses : WorldModule
{
    private const int PosesAtOnce = 16;
    private readonly Dictionary<EntityId, SkeletonPose> _poses = [];
    private readonly List<SkeletonPose> _stale = [];
    private readonly PoseWork _work = new();
    private AnimationJobs? _jobs;
    private ushort _skeletonId;

    /// <summary>Counts up each time a pose is made or let go of: what a rig bound to poses looks at.</summary>
    public int Generation { get; private set; }

    /// <summary>What a skeleton's handle is found through: given by the animation plugin's service as the world is
    /// made.</summary>
    public ResourceManager? Resources { get; set; }

    /// <summary>The threads stale poses are worked out on; the animation players' when they are in the world.</summary>
    public AnimationJobs Jobs
    {
        get => _jobs ??= new AnimationJobs();
        set => _jobs = value;
    }

    protected override void Initialize()
    {
        _skeletonId = World.Entities.Id<Skeleton3D>();
    }

    /// <summary>The pose of the entity's <see cref="Skeleton3D"/>, or null when it has none or its skeleton is not
    /// there.</summary>
    public SkeletonPose? Of(EntityId entity)
    {
        ref var component = ref World.Entities.Find<Skeleton3D>(entity, _skeletonId);
        if (Unsafe.IsNullRef(ref component)) return null;
        // Another skeleton under the same handle is its model's, read again.
        if (_poses.TryGetValue(entity, out var held) && held.Handle == component.Skeleton
            && (held.Handle.IsNone || Resources?.Get(held.Handle) is not { } now || now == held.Skeleton)) return held;
        if (Resources?.Get(component.Skeleton) is not { } skeleton)
        {
            if (_poses.Remove(entity)) Generation++;
            return null;
        }
        var made = new SkeletonPose(skeleton, component.Skeleton);
        _poses[entity] = made;
        Generation++;
        return made;
    }

    /// <summary>The pose of the entity's skeleton made from <paramref name="skeleton"/> itself, for a skeleton made in
    /// code and kept by no handle.</summary>
    public SkeletonPose Adopt(EntityId entity, Skeleton skeleton, Handle<Skeleton> handle = default)
    {
        var made = new SkeletonPose(skeleton, handle);
        _poses[entity] = made;
        Generation++;
        return made;
    }

    /// <summary>The place of the entity's skeleton's bone called <paramref name="name"/>, or -1.</summary>
    public int FindBone(EntityId entity, string name) => Of(entity)?.Skeleton.Find(name) ?? -1;

    /// <summary>Every stale pose worked out, on the job threads, and every <see cref="BoneAttachment3D"/> moved to its
    /// bone.</summary>
    public void Update()
    {
        ForgetDead();
        _stale.Clear();
        foreach (var pose in _poses.Values)
            if (pose.Stale) _stale.Add(pose);
        _work.Poses = _stale;
        Jobs.Run(_work, _stale.Count, PosesAtOnce);
        Attach();
    }

    private void Attach()
    {
        foreach (var chunk in World.Entities.Query<BoneAttachment3D, Transform3D>())
        {
            var attachments = chunk.Column<BoneAttachment3D>(0);
            var transforms = chunk.Column<Transform3D>(1);
            var entities = chunk.Entities;
            for (var at = 0; at < entities.Length; at++)
            {
                var parent = World.Tree.ParentOf(entities[at]);
                if (parent.IsNone || Of(parent) is not { } pose)
                {
                    SayOfNoSkeleton(entities[at], parent);
                    continue;
                }
                var name = attachments[at].BoneName;
                var bone = pose.Skeleton.Find(name);
                if (bone < 0)
                {
                    if (name.Length > 0 && WarnsFirst(entities[at], out var thing))
                        Log.Warning($"{thing}: The bone attachment has no effect. The skeleton of {World.EntityOf(parent)} has no bone \"{name}\".", thing);
                    continue;
                }
                var placed = BoneTransform.FromMatrix(pose.Globals[bone]);
                transforms[at].Position = placed.Translation;
                transforms[at].Rotation = placed.Rotation;
                transforms[at].Scale = placed.Scale;
            }
        }
    }

    /// <summary>A skeleton that is only not loaded yet is no fault.</summary>
    private void SayOfNoSkeleton(EntityId attached, EntityId parent)
    {
        if (!parent.IsNone && !Unsafe.IsNullRef(ref World.Entities.Find<Skeleton3D>(parent, _skeletonId)) || !WarnsFirst(attached, out var thing)) return;
        var near = parent.IsNone ? null : SkeletonUnder(World.EntityOf(parent));
        var remedy = near is { } skeleton ? $"Make it a child of {skeleton}, which has one." : "Make it a child of the entity that has one.";
        Log.Warning($"{thing}: The bone attachment has no effect. Its parent has no Skeleton3D. {remedy}", thing);
    }

    private static Entity? SkeletonUnder(Entity thing)
    {
        foreach (var child in thing.Children)
            if (child.Has<Skeleton3D>()) return child;
            else if (SkeletonUnder(child) is { } deeper) return deeper;
        return null;
    }

    private void ForgetDead()
    {
        List<EntityId>? gone = null;
        foreach (var entity in _poses.Keys)
            if (!World.Entities.IsAlive(entity) || Unsafe.IsNullRef(ref World.Entities.Find<Skeleton3D>(entity, _skeletonId))) (gone ??= []).Add(entity);
        if (gone == null) return;
        foreach (var entity in gone) _poses.Remove(entity);
        Generation++;
    }

    private sealed class PoseWork : IRangeWork
    {
        public List<SkeletonPose> Poses = [];

        public void Run(int start, int end)
        {
            for (var at = start; at < end; at++) Poses[at].Update();
        }
    }
}

/// <summary>Every skeleton's bones worked out where they moved, and what hangs from a bone moved to it: once after the
/// animations, so the game's systems find them where they are.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunAfter(typeof(Players.AnimatePlayers))]
[RunAfter(typeof(Animators.AnimateAnimators))]
public sealed class PoseSkeletons : GameSystem
{
    private SkeletonPoses _poses = null!;

    protected override void OnAdded() => _poses = World.ModuleOrAdd<SkeletonPoses>();

    protected override void Update() => _poses.Update();
}

/// <summary>What the game's systems and scripts moved of a skeleton worked out again, before the frame is drawn.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
[RunsStill]
public sealed class PoseSkeletonsLate : GameSystem
{
    private SkeletonPoses _poses = null!;

    protected override void OnAdded() => _poses = World.ModuleOrAdd<SkeletonPoses>();

    protected override void Update() => _poses.Update();
}
