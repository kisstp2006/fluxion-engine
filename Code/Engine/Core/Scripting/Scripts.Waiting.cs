// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;

namespace Fluxion.Core.Scripting;

/// <summary>What <see cref="Script.Wait"/> and <see cref="Script.NextFrame"/> give, to be awaited in an
/// <c>async</c> hook. What follows the <c>await</c> runs at the top of a later frame, before the scripts'
/// <c>OnUpdate</c>s, as the script's own: it stands still while the script would not run, and never runs if the
/// script is taken off or its entity dies first. Nothing is allocated for an <c>await</c> past a method's first.
/// <code>
/// protected override async void OnStart()
/// {
///     await Wait(1.5f);
///     Open = true;
///     while (Open)
///     {
///         Entity.Get&lt;Transform2D&gt;().Value.Rotation += Time.Delta;
///         await NextFrame();
///     }
/// }
/// </code></summary>
public readonly struct ScriptWait : ICriticalNotifyCompletion
{
    private readonly Script _script;
    private readonly float _seconds;

    internal ScriptWait(Script script, float seconds)
    {
        _script = script;
        _seconds = seconds;
    }

    public ScriptWait GetAwaiter() => this;

    /// <summary>Never: even a wait of nought comes back at the next frame.</summary>
    public bool IsCompleted => false;

    public void GetResult() { }

    public void OnCompleted(Action continuation) => UnsafeOnCompleted(continuation);

    public void UnsafeOnCompleted(Action continuation) =>
        (_script.Owner ?? throw new InvalidOperationException($"{_script.GetType().Name} waits only while it is on an entity"))
        .Wait(_script, _seconds, continuation);
}

/// <summary>The scripts' context made current while their code runs (<see cref="TimedCalls.Enter"/>), and the one before put back.</summary>
public readonly struct ScriptContextScope : IDisposable
{
    private readonly SynchronizationContext? _before;

    internal ScriptContextScope(SynchronizationContext context)
    {
        _before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
    }

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_before);
}

public sealed partial class Scripts
{
    /// <summary>What an <c>await</c> of a script comes back to.</summary>
    private struct Waiting
    {
        public Script Script;
        public Action Continuation;
        public float SecondsLeft;
        /// <summary>The frame it began in, which does not count: even a wait of nought comes back in the next.</summary>
        public long Frame;
    }

    /// <summary>Where code a script awaited comes back to: queued for the main thread, so a task finished elsewhere
    /// comes back to the game; and where an <c>async void</c> hook's exception is thrown, reported rather than taking
    /// the program down.</summary>
    private sealed class ScriptContext(Scripts scripts) : SynchronizationContext
    {
        public override void Post(SendOrPostCallback callback, object? state) => scripts.Queue(callback, state);
        public override void Send(SendOrPostCallback callback, object? state) => scripts.Queue(callback, state);
        public override SynchronizationContext CreateCopy() => this;
    }

    private ScriptContext _context = null!;
    private Waiting[] _waiting = new Waiting[InitialCapacity];
    private int _waitingCount;
    /// <summary>Counted at each frame's end.</summary>
    private long _frame;
    /// <summary>The script whose code is running on the main thread, outside the hot walks: what a posted exception is
    /// put down to.</summary>
    private Script? _current;
    private int _mainThread;
    private readonly Lock _postedGuard = new();
    private readonly List<(SendOrPostCallback Callback, object? State, Script? Script)> _posted = [], _running = [];
    private volatile int _postedCount;

    internal ScriptContextScope Enter() => new(_context);

    internal void Wait(Script script, float seconds, Action continuation)
    {
        if (script.Stopped) return;
        if (_waitingCount == _waiting.Length) Array.Resize(ref _waiting, _waitingCount * 2);
        _waiting[_waitingCount++] = new Waiting { Script = script, Continuation = continuation, SecondsLeft = seconds, Frame = _frame };
    }

    /// <summary>Brings back what has waited long enough, in the order it began waiting; a wait stands still while its
    /// script would not run. What a resumed method waits on next is added behind and waits for the next frame.</summary>
    private void ResumeWaiting()
    {
        var delta = World.Time.Delta;
        for (var index = 0; index < _waitingCount; index++)
        {
            var waiting = _waiting[index];
            var script = waiting.Script;
            if (waiting.Frame == _frame || script.Stopped || !Runs(script)) continue;
            if (waiting.SecondsLeft > 0 && (_waiting[index].SecondsLeft -= delta) > 0) continue;
            _waiting[index].Script = null!;
            _current = script;
            try
            {
                waiting.Continuation();
            }
            catch (Exception failure)
            {
                Fail(script, "await", failure);
            }
        }
        _current = null;
        var kept = 0;
        for (var index = 0; index < _waitingCount; index++)
            if (_waiting[index].Script is { Stopped: false }) _waiting[kept++] = _waiting[index];
        Array.Clear(_waiting, kept, _waitingCount - kept);
        _waitingCount = kept;
        if (_postedCount > 0) RunPosted();
    }

    private void Queue(SendOrPostCallback callback, object? state)
    {
        var script = Environment.CurrentManagedThreadId == _mainThread ? _current : null;
        lock (_postedGuard)
        {
            _posted.Add((callback, state, script));
            _postedCount = _posted.Count;
        }
    }

    /// <summary>Runs what was posted to the scripts' context: code coming back from a task, and an <c>async void</c>
    /// hook's exception, which is reported here.</summary>
    private void RunPosted()
    {
        lock (_postedGuard)
        {
            _running.AddRange(_posted);
            _posted.Clear();
            _postedCount = 0;
        }
        using var scope = Enter();
        foreach (var (callback, state, script) in _running)
        {
            // A task that older code awaited ended after newer code had taken its place.
            if (LoadedCode.IsGone(state as Action ?? (Delegate)callback)) continue;
            _current = script;
            try
            {
                callback(state);
            }
            catch (Exception failure)
            {
                Fail(script is { Stopped: false } ? script : null, "async code", failure);
            }
        }
        _current = null;
        _running.Clear();
    }
}
