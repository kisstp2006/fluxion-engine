// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Animation.Evaluation;

namespace Fluxion.Animation.Tests;

using static Checks;

/// <summary>Work shared out over the pool's threads: every item done once and none after the caller is back, however busy
/// the pool is, and the caller held up by no helper that has not begun.</summary>
internal static class JobsTests
{
    private const int StressRuns = 200_000, MostItems = 40, MostGrain = 4, BusyEvery = 64;
    private const int StressSeconds = 3;
    private static readonly TimeSpan PoolHeld = TimeSpan.FromSeconds(5);

    /// <summary>Counts how often each item is done, and what is done after the caller took the work for finished.</summary>
    private sealed class Counting : IRangeWork
    {
        public readonly int[] Done = new int[MostItems];
        public volatile bool Finished;
        public int Late, Throws = -1;

        public void Run(int start, int end)
        {
            if (Finished) Interlocked.Increment(ref Late);
            for (var at = start; at < end; at++)
            {
                if (at == Throws) throw new InvalidOperationException("asked to");
                Interlocked.Increment(ref Done[at]);
            }
            // Longer now and then, so that helpers come and go while the caller works, ends and begins again.
            Thread.SpinWait(start * 4);
            if (Finished) Interlocked.Increment(ref Late);
        }
    }

    public static void Run()
    {
        EveryItemIsDoneOnce();
        ABusyPoolHoldsNothingUp();
        AFailureIsThrownToTheCaller();
    }

    private static void EveryItemIsDoneOnce()
    {
        using var jobs = new AnimationJobs(helpers: 7);
        // Two pieces of work in turn: a helper late for the one must not touch it once the other is under way.
        Counting[] works = [new(), new()];
        var random = new Random(20261224);
        var (runs, wrong, started) = (0, 0, Stopwatch.GetTimestamp());
        for (; runs < StressRuns && Stopwatch.GetElapsedTime(started).TotalSeconds < StressSeconds; runs++)
        {
            var work = works[runs % 2];
            var count = random.Next(MostItems + 1);
            Array.Clear(work.Done);
            work.Finished = false;
            // The pool's threads taken by others now and then, so helpers begin late or in a later run.
            if (runs % BusyEvery == 0)
                for (var one = 0; one < Environment.ProcessorCount; one++) ThreadPool.UnsafeQueueUserWorkItem(static _ => Thread.SpinWait(5_000), null);
            jobs.Run(work, count, random.Next(1, MostGrain + 1));
            work.Finished = true;
            for (var at = 0; at < MostItems; at++)
                if (work.Done[at] != (at < count ? 1 : 0)) wrong++;
        }
        Check(wrong == 0 && works[0].Late + works[1].Late == 0, $"in {runs} runs every item is done once and before the caller is back: {wrong} not, {works[0].Late + works[1].Late} late");
    }

    private static void ABusyPoolHoldsNothingUp()
    {
        ThreadPool.GetMinThreads(out var leastWorkers, out var leastPorts);
        ThreadPool.GetMaxThreads(out var mostWorkers, out var mostPorts);
        var processors = Environment.ProcessorCount;
        // Not disposed of here: a thread of a busy computer may look at it only after this test is over.
        var release = new ManualResetEventSlim(false);
        using var taken = new CountdownEvent(processors);
        // No more threads than there are, and all of them held.
        Check(ThreadPool.SetMinThreads(processors, leastPorts) && ThreadPool.SetMaxThreads(processors, mostPorts), "the pool is made as small as the processor");
        try
        {
            for (var one = 0; one < processors; one++)
                ThreadPool.UnsafeQueueUserWorkItem(_ =>
                {
                    taken.Signal();
                    release.Wait(PoolHeld);
                }, null);
            Check(taken.Wait(PoolHeld), "every thread of the pool is taken");
            using var jobs = new AnimationJobs(helpers: 3);
            var work = new Counting();
            var started = Stopwatch.GetTimestamp();
            for (var run = 1; run <= 3; run++)
            {
                jobs.Run(work, MostItems, 1);
                Check(Array.TrueForAll(work.Done, done => done == run), "the caller does all of it alone");
            }
            var took = Stopwatch.GetElapsedTime(started);
            Check(!release.IsSet && took < PoolHeld / 2, $"and waits for no helper that has not begun: {took.TotalMilliseconds:0.0} ms");
        }
        finally
        {
            release.Set();
            ThreadPool.SetMaxThreads(mostWorkers, mostPorts);
            ThreadPool.SetMinThreads(leastWorkers, leastPorts);
        }
    }

    private static void AFailureIsThrownToTheCaller()
    {
        using var jobs = new AnimationJobs(helpers: 3);
        var work = new Counting { Throws = 17 };
        string? said = null;
        try
        {
            jobs.Run(work, MostItems, 1);
        }
        catch (InvalidOperationException failure)
        {
            said = failure.Message;
        }
        Check(said == "asked to", "what an item throws, the caller throws");
        work.Throws = -1;
        Array.Clear(work.Done);
        jobs.Run(work, MostItems, 1);
        Check(Array.TrueForAll(work.Done, done => done == 1), "and the next work is done whole");
    }
}
