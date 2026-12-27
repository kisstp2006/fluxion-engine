// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>Where each <see cref="Particles3D"/> is in its cycle, kept on the CPU while its particles live on the GPU.
/// Each frame it moves every emitter's clock on by the world's time and turns that into which starts of its places fall
/// in the frame: a place's starts are its share of the cycle after the cycle began, once each cycle. The renderer spawns
/// those and moves the rest, and the same frame drawn twice, by two views, spawns them once. A one-shot emitter says
/// <see cref="Particles3D.Finished"/> once its last particle may be gone: its last start, or its last burst, a whole lifetime
/// ago.</summary>
public sealed class Particles3DWorld : WorldModule
{
    /// <summary>The longest a <see cref="Particles3D.Preprocess"/> runs, in seconds.</summary>
    public const float MostPreprocess = 600;

    /// <summary>One emitter's clock and what the frame asks of its particles on the GPU.</summary>
    internal sealed class Emitter
    {
        public EntityId Entity;
        /// <summary>How many places its particles have: the settings' amount when it began.</summary>
        public uint Places;
        /// <summary>Changes whenever its particles are all let go of: when it begins or starts again.</summary>
        public uint Generation;
        public uint Seed;
        /// <summary>Its own seconds since it began, its speed scale applied; and those at which the current run of
        /// cycles began, when it was last turned on.</summary>
        public double Now, CycleStart;
        /// <summary>The starts that fall in this frame are those in [<see cref="SpawnFrom"/>, <see cref="SpawnTo"/>):
        /// none where the two are the same.</summary>
        public double SpawnFrom, SpawnTo;
        /// <summary>Its seconds the frame moves the living particles on by.</summary>
        public float Moved;
        /// <summary>The particles asked for at once since the frame was worked out; those this frame lets go of, and
        /// where in the burst ring the first goes; the ring's next place and its size. The ring grows to fit a burst,
        /// letting go of those in it.</summary>
        public uint Asked, Bursts, BurstFirst, BurstCursor, BurstRoom;
        /// <summary>When its last burst was, in its own seconds.</summary>
        public double LastBurst = double.NegativeInfinity;
        public bool Begun, Spent, WasEmitting, Seen;
        /// <summary>The world frame this emitter's frame was worked out for.</summary>
        public ulong Frame;
    }

    private readonly Dictionary<EntityId, Emitter> _emitters = [];
    private readonly List<EntityId> _gone = [];
    private readonly List<EntityId> _finished = [];
    private readonly Random _seeds = new();
    private ulong _frame = ulong.MaxValue;
    private double _elapsed;

    protected override void Initialize() { }

    /// <summary>The emitters the last <see cref="Advance"/> worked out, by their entities.</summary>
    internal IReadOnlyDictionary<EntityId, Emitter> Emitters => _emitters;

    /// <summary>Starts <paramref name="entity"/>'s cycle again, every particle gone, and emitting.</summary>
    public void Restart(Entity entity)
    {
        ref var settings = ref entity.Get<Particles3D>().Value;
        settings.Emitting = true;
        var emitter = EmitterOf(entity.Id);
        emitter.Begun = false;
        emitter.WasEmitting = true;
    }

    /// <summary>Lets go of <paramref name="count"/> particles at once, over and above the cycle, in the next frame worked
    /// out, where the emitter is when it is drawn: as many as fit beside its places, the oldest burst's first given
    /// up.</summary>
    public void Burst(Entity entity, uint count)
    {
        if (!entity.Has<Particles3D>()) throw new InvalidOperationException($"{entity} has no Particles3D to burst");
        var emitter = EmitterOf(entity.Id);
        emitter.Asked = (uint)Math.Min((ulong)emitter.Asked + count, Particles3D.MaxAmount);
    }

    /// <summary>Every emitter's clock moved on to the world's time, once a frame, however many ask: the game before its
    /// frame, so that <see cref="Particles3D.Finished"/> is said in it, and the renderer as it draws, for a world whose
    /// systems do not run.</summary>
    public void Advance()
    {
        var time = World.Time;
        if (time.Frame == _frame) return;
        var delta = _frame == ulong.MaxValue ? 0 : (float)Math.Max(time.Elapsed - _elapsed, 0);
        (_frame, _elapsed) = (time.Frame, time.Elapsed);
        foreach (var emitter in _emitters.Values) emitter.Seen = false;
        _finished.Clear();
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<Particles3D>())
        {
            var all = chunk.Column<Particles3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < all.Length; row++)
            {
                var emitter = EmitterOf(entities[row]);
                emitter.Seen = true;
                if (Step(emitter, ref all[row], running.Has(entities[row]) ? delta : 0)) _finished.Add(entities[row]);
            }
        }
        foreach (var (entity, emitter) in _emitters)
            if (!emitter.Seen) _gone.Add(entity);
        foreach (var entity in _gone) _emitters.Remove(entity);
        _gone.Clear();
        foreach (var entity in _finished) World.Messages.Send(entity, new Particles3D.Finished());
    }

    private Emitter EmitterOf(EntityId entity)
    {
        if (!_emitters.TryGetValue(entity, out var emitter)) _emitters[entity] = emitter = new Emitter { Entity = entity };
        return emitter;
    }

    private void Begin(Emitter emitter, in Particles3D settings)
    {
        emitter.Places = Math.Clamp(settings.Amount, 1, Particles3D.MaxAmount);
        emitter.Generation++;
        emitter.Seed = settings.Seed != 0 ? settings.Seed : (uint)_seeds.Next(1, int.MaxValue);
        (emitter.Now, emitter.CycleStart, emitter.SpawnFrom, emitter.SpawnTo, emitter.Moved) = (0, 0, 0, 0, 0);
        (emitter.Bursts, emitter.BurstCursor, emitter.LastBurst) = (0, 0, double.NegativeInfinity);
        emitter.Spent = false;
        emitter.Begun = true;
    }

    /// <summary>One emitter moved on by <paramref name="delta"/> of the world's seconds. True when a one-shot has just
    /// ended.</summary>
    private bool Step(Emitter emitter, ref Particles3D settings, float delta)
    {
        // What the last frame asked is done: a new frame asks only its own.
        (emitter.SpawnFrom, emitter.SpawnTo, emitter.Moved, emitter.Bursts) = (emitter.Now, emitter.Now, 0, 0);
        emitter.Frame = _frame;
        var amount = Math.Clamp(settings.Amount, 1, Particles3D.MaxAmount);
        var lifetime = Math.Max(settings.Lifetime, Particles3DMath.LeastLifetime);
        var turnedOn = settings.Emitting && !emitter.WasEmitting;
        emitter.WasEmitting = settings.Emitting;
        if (turnedOn && emitter.Begun && emitter.Places == amount)
        {
            emitter.CycleStart = emitter.Now;
            emitter.Spent = false;
        }
        if (!emitter.Begun || emitter.Places != amount)
        {
            Begin(emitter, settings);
            if (settings.Preprocess > 0 && settings.Emitting)
            {
                // Every place's latest start before then spawns, however long ago, and is moved on from it.
                emitter.Now = Math.Min(settings.Preprocess, MostPreprocess) * settings.Speed;
                (emitter.SpawnFrom, emitter.SpawnTo) = (double.NegativeInfinity, emitter.Now);
                if (settings.OneShot && emitter.Now - emitter.CycleStart >= lifetime) emitter.Spent = true;
            }
        }
        if (emitter.Asked > 0) TakeBursts(emitter);
        if (delta <= 0) return false;
        var moved = delta * settings.Speed;
        var before = emitter.Now;
        emitter.Now += moved;
        emitter.Moved = moved;
        if (settings.Emitting && !emitter.Spent)
        {
            if (emitter.SpawnTo <= emitter.SpawnFrom) emitter.SpawnFrom = before;
            emitter.SpawnTo = emitter.Now;
            if (settings.OneShot && emitter.Now - emitter.CycleStart >= lifetime) emitter.Spent = true;
        }
        if (!settings.OneShot || !emitter.Spent) return false;
        var lastStart = emitter.CycleStart + Particles3DMath.StartOf(amount - 1, amount, lifetime, settings.Explosiveness);
        var allGone = Math.Max(lastStart, emitter.LastBurst) + lifetime;
        if (emitter.Now < allGone || !settings.Emitting) return false;
        settings.Emitting = false;
        emitter.WasEmitting = false;
        return true;
    }

    /// <summary>The particles asked for at once made the frame's: the ring grown to fit them where it is too small, and
    /// its cursor moved past them.</summary>
    private static void TakeBursts(Emitter emitter)
    {
        var most = Particles3D.MaxAmount - emitter.Places;
        var count = Math.Min(emitter.Asked, most);
        emitter.Asked = 0;
        if (count == 0) return;
        if (count > emitter.BurstRoom)
        {
            var grown = Math.Max(Math.Max(BitOperations.RoundUpToPowerOf2(count), emitter.BurstRoom * 2), Particles3DMath.LeastBurstRoom);
            (emitter.BurstRoom, emitter.BurstCursor) = (Math.Min(grown, most), 0);
        }
        emitter.BurstFirst = emitter.BurstCursor;
        emitter.Bursts = count;
        emitter.BurstCursor = (emitter.BurstCursor + count) % emitter.BurstRoom;
        emitter.LastBurst = emitter.Now;
    }
}

/// <summary>Moves the 3D particles' cycles on, before the game's frame, so that what it does sees where they are.</summary>
[RunIn(Phase.Update, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
public sealed class AdvanceParticles3D : GameSystem
{
    private Particles3DWorld _particles = null!;

    protected override void OnAdded() => _particles = World.ModuleOrAdd<Particles3DWorld>();

    protected override void Update() => _particles.Advance();
}
