// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.ExceptionServices;

namespace Fluxion.Animation.Evaluation;

/// <summary>Work split into ranges of items, each range run on whichever thread takes it.</summary>
public interface IRangeWork
{
    void Run(int start, int end);
}

/// <summary>
/// Runs ranges of a piece of work on the thread pool's threads and the caller's together, the caller back once every
/// range is done. Each helper is one work item made once and queued again each time, so a frame's fan-out takes no
/// memory; a piece of work smaller than a range runs on the caller alone. The caller waits only for helpers at work: one
/// the pool has not begun by the time no range is left finds the gate closed and leaves, or helps with whatever is run
/// when it begins.
/// </summary>
public sealed class AnimationJobs : IDisposable
{
    /// <summary>The gate with nobody inside while closed; an open one is how many helpers are inside.</summary>
    private const int Closed = int.MinValue;

    private readonly Helper[] _helpers;
    private readonly ManualResetEventSlim _allLeft = new(false);
    private IRangeWork? _work;
    private int _next, _count, _grain, _gate = Closed;
    private ExceptionDispatchInfo? _failure;

    /// <summary>Jobs with <paramref name="helpers"/> threads beside the caller's: one less than the processors by
    /// default.</summary>
    public AnimationJobs(int? helpers = null)
    {
        _helpers = new Helper[Math.Max(helpers ?? Environment.ProcessorCount - 1, 0)];
        for (var at = 0; at < _helpers.Length; at++) _helpers[at] = new Helper(this);
    }

    public int HelperCount => _helpers.Length;

    /// <summary>Runs <paramref name="work"/> over items nought to <paramref name="count"/>, <paramref name="grain"/>
    /// at a time; back once all are done, throwing what one of them threw.</summary>
    public void Run(IRangeWork work, int count, int grain)
    {
        grain = Math.Max(grain, 1);
        var ranges = (count + grain - 1) / grain;
        var helping = Math.Min(_helpers.Length, ranges - 1);
        if (helping <= 0)
        {
            if (count > 0) work.Run(0, count);
            return;
        }
        _work = work;
        _count = count;
        _grain = grain;
        _next = 0;
        _failure = null;
        _allLeft.Reset();
        // Opened last: a helper left waiting in the pool by an earlier run may come in at once.
        Volatile.Write(ref _gate, 0);
        for (var at = 0; at < helping; at++) _helpers[at].Queue();
        Drain();
        if (Interlocked.Add(ref _gate, Closed) != Closed) _allLeft.Wait();
        _work = null;
        _failure?.Throw();
    }

    private void Drain()
    {
        try
        {
            while (true)
            {
                var start = Interlocked.Add(ref _next, _grain) - _grain;
                if (start >= _count) return;
                _work!.Run(start, Math.Min(start + _grain, _count));
            }
        }
        catch (Exception failure)
        {
            _failure ??= ExceptionDispatchInfo.Capture(failure);
            Volatile.Write(ref _next, _count);
        }
    }

    /// <summary>A helper's part: in while the gate is open, and the last out of a closed one tells the caller.</summary>
    private void Help()
    {
        var inside = Volatile.Read(ref _gate);
        while (inside >= 0)
        {
            var found = Interlocked.CompareExchange(ref _gate, inside + 1, inside);
            if (found == inside)
            {
                Drain();
                if (Interlocked.Decrement(ref _gate) == Closed) _allLeft.Set();
                return;
            }
            inside = found;
        }
    }

    public void Dispose() => _allLeft.Dispose();

    private sealed class Helper(AnimationJobs owner) : IThreadPoolWorkItem
    {
        private int _isQueued;

        /// <summary>Puts it in the pool's queue, unless it is still there from an earlier run.</summary>
        public void Queue()
        {
            if (Interlocked.Exchange(ref _isQueued, 1) == 0) ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        }

        public void Execute()
        {
            // Before it looks at the gate, so that a run that finds it still queued is one it comes to.
            Interlocked.Exchange(ref _isQueued, 0);
            owner.Help();
        }
    }
}
