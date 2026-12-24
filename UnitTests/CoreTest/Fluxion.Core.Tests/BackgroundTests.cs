// SPDX-License-Identifier: MIT OR Apache-2.0
// Long work done beside the game: on threads of its own, which leave the thread pool to what a frame shares out.
using Fluxion.Core.Threading;

internal static partial class Program
{
    private static void Background()
    {
        const int Items = 1000, WaitedMilliseconds = 10_000;
        // More pieces than there are threads, all standing still: a frame's loop on the pool goes on regardless.
        using var held = new ManualResetEventSlim();
        var pieces = Enumerable.Range(0, Environment.ProcessorCount * 4).Select(_ => BackgroundWork.Run(held.Wait)).ToArray();
        var shared = Task.Factory.StartNew(() => Parallel.For(0, Items, _ => Thread.SpinWait(Items)), TaskCreationOptions.LongRunning);
        Check(shared.Wait(WaitedMilliseconds), "a frame shares out its work while long work holds every thread of its own");
        var ownThread = Environment.CurrentManagedThreadId;
        var behind = BackgroundWork.Run(() => Environment.CurrentManagedThreadId);
        Check(behind.Result == ownThread, "work waited for before its turn is done by who waits");
        var awaited = Task.Factory.StartNew(() => Environment.CurrentManagedThreadId, CancellationToken.None, TaskCreationOptions.None, BackgroundWork.Awaited);
        Check(SpinWait.SpinUntil(() => awaited.IsCompleted, WaitedMilliseconds) && awaited.Result != ownThread, "what is awaited is done meanwhile, on threads of its own");
        held.Set();
        Task.WaitAll(pieces);

        var (counted, others) = (0, 0);
        var done = BackgroundWork.Run(() =>
        {
            Parallel.For(0, Items, BackgroundWork.SharedAlike, _ =>
            {
                Interlocked.Increment(ref counted);
                if (Thread.CurrentThread.IsThreadPoolThread || Environment.CurrentManagedThreadId == ownThread) Interlocked.Increment(ref others);
            });
        });
        // Looked at rather than waited for, which would do it here.
        Check(SpinWait.SpinUntil(() => done.IsCompleted, WaitedMilliseconds) && counted == Items && others == 0,
              $"a loop in long work is shared out among the same threads: {counted} done, {others} elsewhere");
        var failing = BackgroundWork.Run(() => throw new InvalidOperationException("on purpose"));
        Check(SpinWait.SpinUntil(() => failing.IsCompleted, WaitedMilliseconds) && failing.IsFaulted && BackgroundWork.Run(() => Items).Result == Items,
              "work that fails says so and stops nothing else");

        // Other programs that keep every core busy, as a compiler does: threads of this one stand for them.
        const int Steps = 200_000_000;
        var isBusy = true;
        var programs = Enumerable.Range(0, Environment.ProcessorCount * 2).Select(_ => new Thread(() => { while (Volatile.Read(ref isBusy)) Thread.SpinWait(Items); }) { IsBackground = true }).ToArray();
        foreach (var other in programs) other.Start();
        var beside = BackgroundWork.Run(() =>
        {
            var sum = 0u;
            for (var step = 0u; step < Steps; step++) sum = sum * 31 + step;
            return sum;
        });
        var began = Environment.TickCount64;
        var isDone = SpinWait.SpinUntil(() => beside.IsCompleted, WaitedMilliseconds);
        GC.Collect(0);
        Console.WriteLine($"      done after {Environment.TickCount64 - began} ms with a halt while every core is busy with something else");
        Volatile.Write(ref isBusy, false);
        foreach (var other in programs) other.Join();
        Check(isDone, "it goes on while other programs keep every core busy");
    }
}
