// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace Fluxion.Core.Threading;

/// <summary>
/// Long work of the game's thread done a time at a go, though it is written in one piece. It runs on a thread of its own, but
/// only while <see cref="Continue"/> waits for it, so the two are never at work at once: what it does needs no locks and may use
/// what belongs to the game's thread, a graphics device too, but for OpenGL's, whose context stays with its thread. The work
/// says where it can be held with <see cref="MayPause"/>.
/// <code>
/// using var work = new WorkInTurns(() => { foreach (var picture in pictures) { Upload(picture); WorkInTurns.MayPause(); } });
/// // Each frame, until it is done:
/// if (work.Continue(TimeSpan.FromMilliseconds(8))) Show();
/// </code>
/// Who lets go of it half-way says whether what it has begun is to be there in the end (<see cref="Dispose"/>) or not (<see cref="GiveUp"/>).
/// </summary>
public sealed class WorkInTurns : IDisposable
{
    /// <summary>The work whose thread this is; none on any other.</summary>
    [ThreadStatic] private static WorkInTurns? _here;

    private readonly Action _work;
    private readonly SemaphoreSlim _go = new(0), _paused = new(0);
    private Thread? _thread;
    private ExceptionDispatchInfo? _fault;
    private long _until;
    private bool _isGivenUp;

    /// <summary>Work begun with the first <see cref="Continue"/>.</summary>
    public WorkInTurns(Action work) => _work = work;

    /// <summary>Whether all is done, or stopped at a fault.</summary>
    public bool Finished { get; private set; }

    /// <summary>Goes on with the work for about <paramref name="time"/>, or to its end for <see cref="Timeout.InfiniteTimeSpan"/>:
    /// true once it is done. Throws what the work threw, each time it is asked.</summary>
    public bool Continue(TimeSpan time)
    {
        if (Finished) return DoneOrThrown();
        _until = time == Timeout.InfiniteTimeSpan ? long.MaxValue : Stopwatch.GetTimestamp() + (long)(time.TotalSeconds * Stopwatch.Frequency);
        if (_thread is null)
        {
            _thread = new Thread(Run) { IsBackground = true, Name = "work in turns" };
            _thread.Start();
        }
        else _go.Release();
        _paused.Wait();
        if (!Finished) return false;
        _thread.Join();
        return DoneOrThrown();
    }

    private bool DoneOrThrown()
    {
        _fault?.Throw();
        return true;
    }

    /// <summary>Whether this is asked by such work: it may do more then, to have what comes after it be quick.</summary>
    public static bool IsHere => _here is not null;

    /// <summary>Said by work that can be held here: returns at once while there is time left, and outside of such work.</summary>
    public static void MayPause()
    {
        if (_here is { } here && Stopwatch.GetTimestamp() >= here._until) Pause();
    }

    /// <summary>Said by work that can do nothing more just now, as it waits for others: held until <see cref="Continue"/> is
    /// called again. False, and at once, where nobody has anything better to do than to wait along.</summary>
    public static bool Pause()
    {
        if (_here is not { } here || here._until == long.MaxValue) return false;
        here._paused.Release();
        here._go.Wait();
        if (here._isGivenUp) throw new WorkGivenUpException();
        return true;
    }

    /// <summary>Waits for what is done beside the game's thread; work that can be held lets the game go on until it is there.</summary>
    /// <param name="isThere">Whether it is there: what comes next takes it, and waits for it where nobody has anything better to do.</param>
    public static void PauseUntil(Func<bool> isThere)
    {
        while (!isThere() && Pause()) { }
    }

    /// <summary>Waits for a task as <see cref="PauseUntil"/> does, to its end everywhere.</summary>
    public static void Await(Task task)
    {
        PauseUntil(() => task.IsCompleted);
        task.Wait();
    }

    private void Run()
    {
        _here = this;
        try
        {
            _work();
        }
        catch (Exception fault)
        {
            _fault = ExceptionDispatchInfo.Capture(fault);
        }
        Finished = true;
        _paused.Release();
    }

    /// <summary>Has work whose outcome nobody wants any more end where it is held, for who closes and has no time for the rest of it:
    /// <see cref="Pause"/> and <see cref="MayPause"/> throw a <see cref="WorkGivenUpException"/> there, on whose way out the work lets go of what it
    /// has half made. It is held no more meanwhile. Not for work on things that live on, which would be left half changed.</summary>
    public void GiveUp()
    {
        _isGivenUp = true;
        Dispose();
    }

    /// <summary>Work begun is done to its end, as nothing of it may be left half made; what it throws then is passed over.</summary>
    public void Dispose()
    {
        try
        {
            if (_thread is not null) Continue(Timeout.InfiniteTimeSpan);
        }
        catch (Exception) when (_fault is not null)
        {
        }
        _go.Dispose();
        _paused.Dispose();
    }
}

/// <summary>Ends work that is given up (<see cref="WorkInTurns.GiveUp"/>), out of the place it was held at. Nobody is told of it, as it is no fault.</summary>
public sealed class WorkGivenUpException() : OperationCanceledException("the work was given up");
