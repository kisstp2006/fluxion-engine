// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Animation.Animators;

/// <summary>
/// A world's animators as they play. Each frame, on the game's thread, every animator due is found its runtime (made
/// the first time, and again for another controller), its clips bound again where they changed; then all are stepped
/// and posed on the job threads, one job an animator; then what each did is told, on the game's thread: its states'
/// messages and behaviours, its clips' events, its IK passes, and its root motion moved onto its entity. One off
/// screen, or far from <see cref="Viewer"/>, is updated as its culling says.
/// </summary>
public sealed class AnimatorWorld : WorldModule
{
    private const int AnimatorsAtOnce = 4;
    private const int HalfRate = 2;
    private const int QuarterRate = 4;
    internal const float UsualFullRateDistance = 20, UsualHalfRateDistance = 40;
    private const string VelocityProperty = "CharacterBody3D.velocity";

    private enum Turn : byte { Skipped, Owed, Stepped, Posed }

    private readonly List<AnimatorInstance?> _instances = [];
    private readonly Stack<int> _free = [];
    private readonly Dictionary<AnimatorController, ControllerRuntime> _runtimes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<ControllerRuntime, int> _users = new(ReferenceEqualityComparer.Instance);
    private readonly List<AnimatorInstance> _due = [];
    private readonly StepWork _work;
    private SkeletonPoses _poses = null!;
    private Transforms3D _transforms = null!;
    private Transforms2D _transforms2D = null!;
    private AvatarBones _bones = null!;
    private ushort _animatorId;
    private int _frame;
    private PropertyField? _velocity;
    private bool _velocityLooked;

    public AnimatorWorld() => _work = new StepWork(this);

    /// <summary>What a controller's and a library's handles are found through: given by the animation plugin's service
    /// as the world is made.</summary>
    public ResourceManager? Resources { get; set; }

    /// <summary>Who tells an editor how they are, if any does.</summary>
    internal AnimatorLive? Live { get; set; }

    /// <summary>Where the game is seen from, for animators that are not always animated: within
    /// <see cref="FullRateDistance"/> every frame, within <see cref="HalfRateDistance"/> every second, farther every
    /// fourth. None updates every one every frame.</summary>
    public Vector3? Viewer { get; set; }

    public float FullRateDistance { get; set; } = UsualFullRateDistance;
    public float HalfRateDistance { get; set; } = UsualHalfRateDistance;

    /// <summary>How many places for runtimes there are: what <see cref="At"/> takes.</summary>
    public int Count => _instances.Count;

    protected override void Initialize()
    {
        _poses = World.ModuleOrAdd<SkeletonPoses>();
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _transforms2D = World.ModuleOrAdd<Transforms2D>();
        _bones = new AvatarBones(World, World.ModuleOrAdd<AvatarWorld>(), _transforms, _poses);
        _animatorId = World.Entities.Id<Animator>();
    }

    private ResourceManager? ResourcesNow => Resources ?? _poses.Resources;

    /// <summary>The runtime at a place, or null for none.</summary>
    public AnimatorInstance? At(int slot) => (uint)slot < (uint)_instances.Count ? _instances[slot] : null;

    /// <summary>The runtime of the animator on <paramref name="entity"/>, made now if it has none yet; null for an
    /// entity with no animator, or one whose controller is not there.</summary>
    public AnimatorInstance? InstanceOf(EntityId entity)
    {
        ref var animator = ref World.Entities.Find<Animator>(entity, _animatorId);
        return Unsafe.IsNullRef(ref animator) ? null : InstanceFor(entity, ref animator);
    }

    /// <summary>Every animator stepped and posed <paramref name="delta"/> seconds on: see the type.</summary>
    public void Update(float delta)
    {
        _frame++;
        _due.Clear();
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<Animator>())
        {
            var animators = chunk.Column<Animator>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < animators.Length; row++)
            {
                ref var animator = ref animators[row];
                if (InstanceFor(entities[row], ref animator) is not { } instance) continue;
                instance.SeenFrame = _frame;
                if (animator.Paused || !(delta > 0) || !running.Has(entities[row])) continue;
                var turn = TurnOf(entities[row], animator, instance);
                if (turn == Turn.Skipped) continue;
                if (turn == Turn.Owed)
                {
                    instance.Owed += delta;
                    continue;
                }
                var seconds = instance.Owed + delta;
                instance.Owed = 0;
                instance.FrameSeconds = seconds;
                instance.StepDelta = seconds * animator.Speed;
                instance.PoseNow = turn == Turn.Posed;
                instance.RootMode = animator.RootMotion;
                instance.RootTurns = animator.RootRotation;
                instance.RootBone = animator.RootBone;
                instance.MaxHeadTurn = animator.MaxHeadTurn;
                instance.Prepare(_frame, _bones);
                _due.Add(instance);
            }
        }
        _poses.Jobs.Run(_work, _due.Count, AnimatorsAtOnce);
        foreach (var instance in _due) Deliver(instance);
        Sweep();
        Live?.Tell(this);
    }

    /// <summary>Adds the entities that play the controller of a file, or an override of it, in the order of their places.</summary>
    internal void FindWhoPlay(string path, List<EntityId> into)
    {
        foreach (var instance in _instances)
            if (instance != null && (PathOf(instance.Controller.Source) == path || PathOf(instance.Graph.Source) == path)) into.Add(instance.Entity);

        string PathOf(string source) => ResourcesNow?.Files.Assets.PathOf(source) ?? source;
    }

    /// <summary>Whether an animator is stepped and posed this frame, stepped only, owes the time for a later frame,
    /// or does nothing: as its culling says off screen, and as far as it is from the viewer.</summary>
    private Turn TurnOf(EntityId entity, in Animator animator, AnimatorInstance instance)
    {
        if (animator.Culling == AnimatorCulling.AlwaysAnimate) return Turn.Posed;
        if (!animator.Visible) return animator.Culling == AnimatorCulling.CullCompletely ? Turn.Skipped : Turn.Stepped;
        if (Viewer is not { } viewer || !TryPlace(entity, out var place)) return Turn.Posed;
        var distance = Vector3.Distance(viewer, place);
        var rate = distance <= FullRateDistance ? 1 : distance <= HalfRateDistance ? HalfRate : QuarterRate;
        return (_frame + instance.Slot) % rate == 0 ? Turn.Posed : Turn.Owed;
    }

    /// <summary>Where an entity is in the world, a 2D one at a depth of nought.</summary>
    private bool TryPlace(EntityId entity, out Vector3 place)
    {
        if (_transforms.TryWorldTransform(entity, out var placed))
        {
            place = placed.Position;
            return true;
        }
        var found = _transforms2D.TryWorldTransform(entity, out var flat);
        place = new Vector3(flat.Position, 0);
        return found;
    }

    private AnimatorInstance? InstanceFor(EntityId entity, ref Animator animator)
    {
        if (ResourcesNow is not { } resources) return null;
        var slot = animator.Slot - 1;
        var asset = resources.Get(animator.Controller);
        if ((uint)slot < (uint)_instances.Count && _instances[slot] is { } found && found.Entity == entity)
        {
            if (found.Handle == animator.Controller && ReferenceEquals(asset, found.Controller) && !found.Runtime.IsStale) return found;
        }
        else found = null;
        if (asset == null)
        {
            if (found != null) Release(slot);
            return null;
        }
        if (!_runtimes.TryGetValue(asset, out var runtime) || runtime.IsStale)
        {
            runtime = new ControllerRuntime(asset, resources);
            _runtimes[asset] = runtime;
        }
        _users[runtime] = _users.GetValueOrDefault(runtime) + 1;
        var made = _free.Count > 0 ? _free.Pop() : _instances.Count;
        if (made == _instances.Count) _instances.Add(null);
        var instance = new AnimatorInstance(World, entity, animator.Controller, runtime, _poses, resources) { Slot = made + 1, SeenFrame = _frame };
        // The same controller, whose file was read again.
        if (found != null && found.Handle == animator.Controller) instance.GoOnFrom(found);
        // Once what it needs is held for the new one, so that nothing of it is read anew.
        if (found != null) Release(slot);
        _instances[made] = instance;
        animator.Slot = made + 1;
        return instance;
    }

    private void Release(int slot)
    {
        if (_instances[slot] is not { } instance) return;
        _instances[slot] = null;
        _free.Push(slot);
        var runtime = instance.Runtime;
        var users = _users.GetValueOrDefault(runtime) - 1;
        if (users > 0)
        {
            _users[runtime] = users;
            return;
        }
        _users.Remove(runtime);
        if (_runtimes.TryGetValue(runtime.Asset, out var held) && held == runtime) _runtimes.Remove(runtime.Asset);
        runtime.Dispose();
    }

    /// <summary>The runtimes of animators gone, or whose entity no longer has one, let go.</summary>
    private void Sweep()
    {
        for (var slot = 0; slot < _instances.Count; slot++)
            if (_instances[slot] is { } instance && instance.SeenFrame != _frame) Release(slot);
    }

    /// <summary>What an animator's step did told, on the game's thread: see the type.</summary>
    private void Deliver(AnimatorInstance instance)
    {
        var entity = instance.Entity;
        var graph = instance.Graph;
        foreach (var happening in instance.Happenings)
        {
            switch (happening.Kind)
            {
                case HappeningKind.Entered:
                    World.Messages.Send(entity, new Animator.StateEntered(happening.Layer, graph.States[happening.State].Hash));
                    Behave(instance, happening.Layer, happening.State, BehaviourCall.Enter);
                    break;
                case HappeningKind.Exited:
                    World.Messages.Send(entity, new Animator.StateExited(happening.Layer, graph.States[happening.State].Hash));
                    Behave(instance, happening.Layer, happening.State, BehaviourCall.Exit);
                    break;
                case HappeningKind.TransitionStarted:
                    World.Messages.Send(entity, new Animator.TransitionStarted(happening.Layer, graph.States[happening.State].Hash,
                                                                              graph.States[happening.Other].Hash));
                    break;
                default:
                    var passed = happening.Event;
                    World.Messages.Send(entity, new ClipEventReached(passed.Name, passed.Number, passed.Text));
                    break;
            }
        }
        var layers = instance.Layers;
        for (var layer = 0; layer < layers.Length; layer++)
        {
            if (graph.Layers[layer].SyncedTo >= 0) continue;
            Behave(instance, layer, layers[layer].Current, BehaviourCall.Update);
            Behave(instance, layer, layers[layer].Next, BehaviourCall.Update);
        }
        if (instance.PoseNow)
            for (var layer = 0; layer < graph.Layers.Length; layer++)
                if (graph.Layers[layer].IkPass) World.Messages.Send(entity, new Animator.IKPass(layer));
        if (instance.RootMode != RootMotionMode.Off && World.Entities.IsAlive(entity)) MoveRoot(instance);
    }

    private enum BehaviourCall : byte { Enter, Update, Exit }

    private void Behave(AnimatorInstance instance, int layer, int state, BehaviourCall call)
    {
        if (instance.BehavioursOf(state) is not { Count: > 0 } behaviours) return;
        var run = instance.Layers[layer];
        var time = state == run.Next ? run.NextTime : run.CurrentTime;
        var context = new AnimatorStateContext(World.EntityOf(instance.Entity), new AnimatorLayer(layer), new AnimatorState(instance.Graph.States[state].Hash), time);
        foreach (var behaviour in behaviours)
        {
            switch (call)
            {
                case BehaviourCall.Enter:
                    behaviour.OnStateEnter(context);
                    break;
                case BehaviourCall.Update:
                    behaviour.OnStateUpdate(context);
                    break;
                default:
                    behaviour.OnStateExit(context);
                    break;
            }
        }
    }

    /// <summary>The base layer's root motion moved onto the entity: its place moved, or its character's velocity set
    /// with what it had upward kept; its turn turned.</summary>
    private void MoveRoot(AnimatorInstance instance)
    {
        var entity = instance.Entity;
        ref var placed = ref World.Entities.Find<Transform3D>(entity);
        if (Unsafe.IsNullRef(ref placed)) return;
        var moved = Vector3.Transform(instance.RootDelta * placed.Scale, placed.Rotation);
        var rotation = placed.Rotation;
        if (instance.RootYaw != 0) rotation = Quaternion.Normalize(rotation * Quaternion.CreateFromAxisAngle(Vector3.UnitY, instance.RootYaw));
        placed.Rotation = rotation;
        if (instance.RootMode == RootMotionMode.Character && instance.FrameSeconds > 0 && VelocityField() is { } velocity)
        {
            var upward = velocity.TryRead(World.Entities, entity, out var had) && had.Kind == ValueKind.Vector3 ? had.Vector3.Y : 0;
            var wanted = moved / instance.FrameSeconds;
            if (velocity.Write(World.Entities, entity, TrackValue.Of(new Vector3(wanted.X, upward, wanted.Z)))) return;
            placed = ref World.Entities.Find<Transform3D>(entity);
            if (Unsafe.IsNullRef(ref placed)) return;
        }
        placed.Position += moved;
    }

    private PropertyField? VelocityField()
    {
        if (_velocityLooked) return _velocity;
        _velocityLooked = true;
        return _velocity = PropertyField.Resolve(VelocityProperty);
    }

    private sealed class StepWork(AnimatorWorld world) : IRangeWork
    {
        public void Run(int start, int end)
        {
            var due = world._due;
            for (var at = start; at < end; at++)
            {
                var instance = due[at];
                instance.Step(instance.StepDelta);
                if (instance.PoseNow) instance.Pose(instance.StepDelta);
            }
        }
    }
}

/// <summary>Every animator stepped and posed after the players, before the game's systems.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
[RunAfter(typeof(Players.AnimatePlayers))]
public sealed class AnimateAnimators : AnimatingSystem
{
    private AnimatorWorld _animators = null!;

    protected override void OnAdded() => _animators = World.ModuleOrAdd<AnimatorWorld>();

    protected override void Update() => _animators.Update(Time.Delta);
}

/// <summary>Reads <c>.animator</c> files: what an animator's controller handle loads. An override controller's base is
/// found as it is first played, not here.</summary>
public sealed class AnimatorControllerLoader : ResourceLoader<AnimatorController, AnimatorController>
{
    public override IReadOnlyList<string> Endings => [AnimatorController.Extension];
    public override bool Reloads(string part) => part.Length == 0;

    protected override AnimatorController Decode(byte[] bytes, string path) => AnimatorFile.Read(bytes, path);

    protected override AnimatorController Create(AnimatorController decoded, string path) => decoded;
}
