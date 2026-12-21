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
/// memory; a piece of work smaller than a range runs on the caller alone.
/// </summary>
public sealed class AnimationJobs : IDisposable
{
    private readonly Helper[] _helpers;
    private readonly ManualResetEventSlim _done = new(false);
    private IRangeWork? _work;
    private int _next, _count, _grain, _pending;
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
        _pending = helping;
        _done.Reset();
        for (var at = 0; at < helping; at++) ThreadPool.UnsafeQueueUserWorkItem(_helpers[at], preferLocal: false);
        Drain();
        _done.Wait();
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

    public void Dispose() => _done.Dispose();

    private sealed class Helper(AnimationJobs owner) : IThreadPoolWorkItem
    {
        public void Execute()
        {
            owner.Drain();
            if (Interlocked.Decrement(ref owner._pending) == 0) owner._done.Set();
        }
    }
}
