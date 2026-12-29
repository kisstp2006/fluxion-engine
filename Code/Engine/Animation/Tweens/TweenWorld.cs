// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Tweens;

/// <summary>
/// Takes properties from what they hold to what they are given over a time, along a curve: a panel faded in, a menu
/// slid over. A tween is an entity of its own that goes once it is done; its steps run one after another, or together
/// with the one before them after <c>Parallel</c>. A step takes the value its property holds when it starts and moves
/// it to the one it was given, by the curve <c>Ease</c> named last. Moved before the game's systems while the world
/// runs; <see cref="Tween.Finished"/> is said once it has played through <see cref="Loops"/> times (nought for ever),
/// and the entity goes the frame after.
/// <code>
/// var slide = world.Tween(menu).Parallel().Ease(Ease.QuadOut);
/// slide.Property(overlay, "Sprite.tint.a", TrackValue.Of(1f), 0.2f).Property(overlay, "Transform2D.x,y", TrackValue.Of(Vector2.Zero), 0.26f);
/// </code>
/// </summary>
[Component(Name = "Tween", SnakeCaseFields = true)]
[GraphNode("Tween", "Animation", Icon = "forward", Words = "slide change over time")]
public struct Tween
{
    /// <summary>Faster above one, slower below.</summary>
    public float Speed = 1;
    /// <summary>Times it plays through before it is done; nought for ever.</summary>
    public uint Loops = 1;
    /// <summary>Held where it is while on.</summary>
    public bool Paused;
    /// <summary>Seconds into this time through it.</summary>
    [Result] public float Elapsed;
    /// <summary>Times it has played through.</summary>
    [Result] public uint Passes;
    /// <summary>Played through the last time: it goes at the next pass.</summary>
    [Result] public bool Done;

    public Tween() { }

    /// <summary>Every step of a tween played, every loop of them: it is done.</summary>
    [GraphNode("The tween is over", "Animation", Icon = "forward", Words = "finished ended")]
    [Message] public readonly record struct Finished;
}

/// <summary>One step of a tween: a property moved, a wait, or a call.</summary>
internal sealed class TweenStep
{
    public EntityId Target;
    public PropertyField? Property;
    public TrackValue To;
    public float Seconds;
    public Ease Ease;
    /// <summary>Starts with the step before it, rather than after it.</summary>
    public bool WithBefore;
    /// <summary>Seconds it waits, after the ones it starts with have started.</summary>
    public float Delay;
    /// <summary>Where it starts, rather than what its property holds then.</summary>
    public TrackValue? StartAt;
    /// <summary>It moves by <see cref="To"/> from where it starts, rather than to it.</summary>
    public bool Relative;
    public Action? Callback;
    public Action<TrackValue>? Method;
    /// <summary>What the property held when the step started this time through, and where it goes.</summary>
    public TrackValue? From;
    public TrackValue Aim;
    public bool Finished;

    public float Length => Delay + Seconds;
}

/// <summary>Each tween's steps, and what the steps added next are like.</summary>
internal sealed class TweenPlan
{
    public readonly List<TweenStep> Steps = [];
    public bool Parallel;
    public Ease Ease;
    /// <summary>Ended with the tween, whether it was done or went before; null while nobody waits for it.</summary>
    public TaskCompletionSource? Over;
    /// <summary>What it takes somewhere, for one begun by <see cref="TweenWorld.Take"/>.</summary>
    public (EntityId Thing, string Path)? Takes;
}

/// <summary>Every tween's plan, and the pass that moves them: see <see cref="Tween"/>.</summary>
public sealed class TweenWorld : WorldModule
{
    private readonly Dictionary<EntityId, TweenPlan> _plans = [];
    private readonly List<EntityId> _ended = [];
    private readonly List<EntityId> _gone = [];
    /// <summary>The tween that takes a thing's property somewhere, for those begun by <see cref="Take"/>.</summary>
    private readonly Dictionary<(EntityId Thing, string Path), EntityId> _taking = [];

    protected override void Initialize() { }

    /// <summary>A tween hanging from <paramref name="owner"/>, so it goes with it; none for the top of the tree.</summary>
    public Component<Tween> Make(EntityId owner)
    {
        var made = World.Spawn(new Tween());
        if (!owner.IsNone) World.Tree.SetParent(made.Id, owner);
        return made.Get<Tween>();
    }

    private TweenPlan PlanOf(EntityId tween)
    {
        if (!World.Entities.Has<Tween>(tween)) throw new ArgumentException($"{tween} is not a tween", nameof(tween));
        if (!_plans.TryGetValue(tween, out var plan)) _plans[tween] = plan = new TweenPlan();
        return plan;
    }

    private TweenStep Add(EntityId tween, TweenStep step)
    {
        var plan = PlanOf(tween);
        step.Ease = plan.Ease;
        step.WithBefore = plan.Parallel && plan.Steps.Count > 0;
        plan.Steps.Add(step);
        return step;
    }

    /// <summary>A step: the property <paramref name="path"/> of <paramref name="moved"/> moved from what it holds when
    /// the step starts to <paramref name="to"/> over <paramref name="seconds"/>.</summary>
    public void AddProperty(EntityId tween, EntityId moved, string path, TrackValue to, float seconds)
    {
        var field = PropertyField.Resolve(path) ?? throw new ArgumentException($"no component has a property {path}", nameof(path));
        if (to.Kind != field.Kind) throw new ArgumentException($"{path} holds a {field.Kind}, not a {to.Kind}", nameof(to));
        Add(tween, new TweenStep { Target = moved, Property = field, To = to, Seconds = MathF.Max(seconds, 0) });
    }

    /// <summary>A step that waits <paramref name="seconds"/>.</summary>
    public void AddInterval(EntityId tween, float seconds) => Add(tween, new TweenStep { Seconds = MathF.Max(seconds, 0) });

    /// <summary>A step that calls <paramref name="callback"/> when it is reached.</summary>
    public void AddCallback(EntityId tween, Action callback) => Add(tween, new TweenStep { Callback = callback });

    /// <summary>A step that calls <paramref name="method"/> with each value from <paramref name="from"/> to
    /// <paramref name="to"/> over <paramref name="seconds"/>, along the curve.</summary>
    public void AddMethod(EntityId tween, Action<TrackValue> method, TrackValue from, TrackValue to, float seconds) =>
        Add(tween, new TweenStep { Method = method, StartAt = from, To = to, Seconds = MathF.Max(seconds, 0) });

    /// <summary>The steps added after this start together with the one before them, rather than after it.</summary>
    public void SetParallel(EntityId tween, bool together) => PlanOf(tween).Parallel = together;

    /// <summary>The curve the steps added after this move by.</summary>
    public void SetEase(EntityId tween, Ease ease) => PlanOf(tween).Ease = ease;

    /// <summary>The step added last starts from <paramref name="from"/>, rather than from what its property holds.</summary>
    public void StartFrom(EntityId tween, TrackValue from) => LastStep(tween).StartAt = from;

    /// <summary>The step added last moves by its value from where it starts, rather than to it.</summary>
    public void MakeRelative(EntityId tween) => LastStep(tween).Relative = true;

    /// <summary>The step added last waits <paramref name="seconds"/> before it starts.</summary>
    public void SetDelay(EntityId tween, float seconds) => LastStep(tween).Delay = MathF.Max(seconds, 0);

    /// <summary>Done when every step of the tween is played, or when it goes before that.
    /// <code>await world.Module&lt;TweenWorld>().Over(tween.Entity.Id);</code></summary>
    public Task Over(EntityId tween) => (PlanOf(tween).Over ??= new TaskCompletionSource()).Task;

    /// <summary>Takes the property <paramref name="path"/> of <paramref name="thing"/> to <paramref name="to"/> over
    /// <paramref name="seconds"/>, from where it is, in place of what took it elsewhere until now; done when it is there, or is taken
    /// elsewhere itself.</summary>
    internal Task Take(EntityId thing, string path, TrackValue to, float seconds, Ease ease)
    {
        if (_taking.TryGetValue((thing, path), out var before)) End(before);
        var tween = Make(thing).Entity.Id;
        _taking[(thing, path)] = tween;
        PlanOf(tween).Takes = (thing, path);
        SetEase(tween, ease);
        AddProperty(tween, thing, path, to, seconds);
        return Over(tween);
    }

    /// <summary>A tween that is over goes, and whoever waits for it goes on.</summary>
    private void End(EntityId tween)
    {
        if (_plans.Remove(tween, out var plan))
        {
            if (plan.Takes is { } taken) _taking.Remove(taken);
            plan.Over?.TrySetResult();
        }
        World.Tree.Destroy(tween);
    }

    private TweenStep LastStep(EntityId tween)
    {
        var plan = PlanOf(tween);
        return plan.Steps.Count > 0 ? plan.Steps[^1] : throw new InvalidOperationException($"{tween} has no step yet");
    }

    /// <summary>Every tween moved on <paramref name="delta"/> seconds: see <see cref="Tween"/>.</summary>
    public void Update(float delta)
    {
        _ended.Clear();
        _gone.Clear();
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<Tween>())
        {
            var tweens = chunk.Column<Tween>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < entities.Length; row++)
            {
                ref var tween = ref tweens[row];
                if (tween.Done)
                {
                    _gone.Add(entities[row]);
                    continue;
                }
                if (tween.Paused || !(delta > 0) || !running.Has(entities[row])) continue;
                // One with nothing in it has nothing to wait for.
                if (!_plans.TryGetValue(entities[row], out var plan))
                {
                    tween.Done = true;
                    _ended.Add(entities[row]);
                    continue;
                }
                tween.Elapsed += delta * MathF.Max(tween.Speed, 0);
                var length = Advance(plan, tween.Elapsed);
                if (tween.Elapsed < length) continue;
                tween.Passes++;
                // Done; or, with nothing in it to take time, done at once rather than round for ever in one frame.
                if ((tween.Loops != 0 && tween.Passes >= tween.Loops) || !(length > 0))
                {
                    tween.Done = true;
                    _ended.Add(entities[row]);
                    continue;
                }
                tween.Elapsed = (tween.Elapsed - length) % length;
                foreach (var step in plan.Steps)
                {
                    step.From = null;
                    step.Finished = false;
                }
            }
        }
        foreach (var tween in _ended)
        {
            World.Messages.Send(tween, new Tween.Finished());
            if (_plans.TryGetValue(tween, out var done)) done.Over?.TrySetResult();
        }
        foreach (var tween in _gone) End(tween);
        ForgetDead();
    }

    private void ForgetDead()
    {
        _gone.Clear();
        foreach (var tween in _plans.Keys)
            if (!World.Entities.IsAlive(tween)) _gone.Add(tween);
        foreach (var tween in _gone) End(tween);
    }

    /// <summary>Every step as it is <paramref name="elapsed"/> seconds into the plan; how long the plan takes.</summary>
    private float Advance(TweenPlan plan, float elapsed)
    {
        var steps = plan.Steps;
        var start = 0f;
        for (var first = 0; first < steps.Count;)
        {
            // The steps that start together.
            var end = first + 1;
            while (end < steps.Count && steps[end].WithBefore) end++;
            var length = 0f;
            for (var at = first; at < end; at++) length = MathF.Max(length, steps[at].Length);
            if (elapsed >= start)
                for (var at = first; at < end; at++) Move(steps[at], elapsed - start);
            start += length;
            first = end;
        }
        return start;
    }

    private void Move(TweenStep step, float since)
    {
        if (step.Finished) return;
        var local = since - step.Delay;
        if (local < 0) return;
        var amount = step.Seconds > 0 ? Math.Clamp(local / step.Seconds, 0, 1) : 1;
        if (step.Property is { } property)
        {
            if (step.From == null)
            {
                if (step.StartAt is { } given) step.From = given;
                else if (property.TryRead(World.Entities, step.Target, out var held)) step.From = held;
                else
                {
                    // Its entity, or its component, is gone.
                    step.Finished = true;
                    return;
                }
                step.Aim = step.Relative ? Plus(step.From.Value, step.To) : step.To;
            }
            var value = amount >= 1 ? step.Aim : TrackValue.Lerp(step.From.Value, step.Aim, Easing.Apply(step.Ease, amount));
            property.Write(World.Entities, step.Target, value);
        }
        else if (step.Method is { } method)
        {
            var from = step.StartAt ?? step.To;
            method(amount >= 1 ? step.To : TrackValue.Lerp(from, step.To, Easing.Apply(step.Ease, amount)));
        }
        else if (amount >= 1) step.Callback?.Invoke();
        if (amount >= 1) step.Finished = true;
    }

    /// <summary><paramref name="more"/> on top of <paramref name="from"/>: numbers added, a turn after the other; a
    /// flag or a name is the one given.</summary>
    private static TrackValue Plus(in TrackValue from, in TrackValue more) => more.Kind switch
    {
        ValueKind.Rotation => TrackValue.Of(Quaternion.Normalize(from.Rotation * more.Rotation)),
        ValueKind.Flag or ValueKind.Name => more,
        _ => TrackValue.Raw(more.Kind, from.Data + more.Data),
    };
}

/// <summary>Every tween moved on, before the game's systems.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class MoveTweens : AnimatingSystem
{
    private TweenWorld _tweens = null!;

    protected override void OnAdded() => _tweens = World.ModuleOrAdd<TweenWorld>();

    protected override void Update() => _tweens.Update(Time.Delta);
}

/// <summary>Tweens made and built on through a world or the tween's handle, each step added in turn.</summary>
public static class TweenComponents
{
    extension(GameWorld world)
    {
        /// <summary>A tween hanging from <paramref name="owner"/>, so it goes with it; none for the top of the tree.</summary>
        public Component<Tween> Tween(EntityId owner = default) => world.ModuleOrAdd<TweenWorld>().Make(owner);
    }

    extension(Component<Tween> tween)
    {
        private TweenWorld Tweens => tween.Entity.World.ModuleOrAdd<TweenWorld>();

        public Component<Tween> Property(EntityId moved, string path, TrackValue to, float seconds)
        {
            tween.Tweens.AddProperty(tween.Entity.Id, moved, path, to, seconds);
            return tween;
        }

        public Component<Tween> Interval(float seconds)
        {
            tween.Tweens.AddInterval(tween.Entity.Id, seconds);
            return tween;
        }

        public Component<Tween> Callback(Action callback)
        {
            tween.Tweens.AddCallback(tween.Entity.Id, callback);
            return tween;
        }

        public Component<Tween> Method(Action<TrackValue> method, TrackValue from, TrackValue to, float seconds)
        {
            tween.Tweens.AddMethod(tween.Entity.Id, method, from, to, seconds);
            return tween;
        }

        public Component<Tween> Parallel(bool together = true)
        {
            tween.Tweens.SetParallel(tween.Entity.Id, together);
            return tween;
        }

        public Component<Tween> Ease(Ease ease)
        {
            tween.Tweens.SetEase(tween.Entity.Id, ease);
            return tween;
        }

        public Component<Tween> From(TrackValue from)
        {
            tween.Tweens.StartFrom(tween.Entity.Id, from);
            return tween;
        }

        public Component<Tween> Relative()
        {
            tween.Tweens.MakeRelative(tween.Entity.Id);
            return tween;
        }

        public Component<Tween> Delay(float seconds)
        {
            tween.Tweens.SetDelay(tween.Entity.Id, seconds);
            return tween;
        }
    }
}
