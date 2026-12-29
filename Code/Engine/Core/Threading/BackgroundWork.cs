// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;

namespace Fluxion.Core.Threading;

/// <summary>Where long work the game does not wait for is done - files decoded, meshes measured - on threads of its own,
/// a core left out for the game's. On the thread pool hundreds of such pieces would stand before the few a frame shares
/// out and waits for, and the frame would wait for them all.</summary>
/// <remarks>These threads are as important as any other. Less so, they would get no time at all while other programs keep the
/// cores busy, and the whole game would stand still for as long: before memory is tidied, each thread has to come to a halt,
/// for which it has to run.</remarks>
public sealed class BackgroundWork : TaskScheduler
{
    private static readonly BackgroundWork Shared = new("Background work");

    /// <summary>For a <see cref="Parallel"/> loop in work that is done both here and on the game's thread: shared out
    /// among these threads where one of them runs it, and among the thread pool's elsewhere.</summary>
    public static ParallelOptions SharedAlike { get; } = new() { TaskScheduler = null };

    /// <summary>Other such threads for what the game may come to wait for, as the graphics driver's making of pipelines: no
    /// file or mesh stands before it there.</summary>
    public static BackgroundWork Awaited => AwaitedThreads.Made;

    /// <summary>For a <see cref="Parallel"/> loop that a frame waits for: those threads help, and what none of them has begun is done
    /// by who waits. On the thread pool it would wait until that has a thread for the loop, however long others keep them all.</summary>
    public static ParallelOptions WaitedFor => AwaitedThreads.Loop;

    /// <summary>Begun with the first work for them, as many a game has none.</summary>
    private static class AwaitedThreads
    {
        public static readonly BackgroundWork Made = new("Awaited work");
        public static readonly ParallelOptions Loop = new() { TaskScheduler = Made };
    }

    /// <summary>Whose thread this is; none on any other.</summary>
    [ThreadStatic] private static BackgroundWork? _own;

    /// <summary>Work given by others, first come first done; and the parts of what is being done, which go before it.</summary>
    private readonly ConcurrentQueue<Task> _given = new();
    private readonly ConcurrentStack<Task> _parts = new();
    private readonly SemaphoreSlim _waiting = new(0);

    private BackgroundWork(string name)
    {
        MaximumConcurrencyLevel = Math.Max(Environment.ProcessorCount - 1, 1);
        for (var thread = 0; thread < MaximumConcurrencyLevel; thread++)
            new Thread(DoWork) { IsBackground = true, Name = name }.Start();
    }

    public override int MaximumConcurrencyLevel { get; }

    /// <summary>Has <paramref name="work"/> done on one of these threads.</summary>
    public static Task Run(Action work) => Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.DenyChildAttach, Shared);

    /// <summary>Has <paramref name="work"/> done on one of these threads, for what it makes.</summary>
    public static Task<T> Run<T>(Func<T> work) => Task.Factory.StartNew(work, CancellationToken.None, TaskCreationOptions.DenyChildAttach, Shared);

    private void DoWork()
    {
        _own = this;
        while (true)
        {
            _waiting.Wait();
            if (_parts.TryPop(out var work) || _given.TryDequeue(out work)) TryExecuteTask(work);
        }
    }

    protected override void QueueTask(Task task)
    {
        if (_own == this) _parts.Push(task);
        else _given.Enqueue(task);
        _waiting.Release();
    }

    /// <summary>Work waited for before its turn is done by the thread that waits, whose place in the line is then
    /// passed over.</summary>
    protected override bool TryExecuteTaskInline(Task task, bool taskWasPreviouslyQueued) => TryExecuteTask(task);

    protected override IEnumerable<Task> GetScheduledTasks() => [.. _parts, .. _given];
}
