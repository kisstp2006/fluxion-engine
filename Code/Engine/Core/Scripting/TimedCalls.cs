// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>A runtime of the scripting core whose code can wait for a call, as a graph does: told of the call's end later, on the
/// game's thread.</summary>
public interface ITimedCaller
{
    /// <summary>Inside a call: the number it is ended by later; nought when none of this runtime's code is in the middle of a call it
    /// would wait for.</summary>
    ulong Later();

    /// <summary>It is done: <paramref name="result"/> points to what it gives, laid out as the API has it, or is null for nothing.</summary>
    unsafe void Finish(ulong number, void* result);

    /// <summary>It failed, and so does what waits for it.</summary>
    void Fail(ulong number, string message);
}

/// <summary>Puts what a call gives where the caller has room for it.</summary>
public delegate void ApiStore<in T>(T value, ApiResult result);

/// <summary>
/// Calls of the scripting API that take time: those that give a <see cref="Task"/>, a <see cref="ValueTask"/> or a
/// <see cref="ScriptWait"/>. The generator writes them; whoever calls one is told of its end by its <see cref="ITimedCaller"/>.
/// One that nobody waits for, as a scene's connection does not, goes on by itself, and what it throws is logged as a script's is.
/// <code>
/// using var context = TimedCalls.Enter();
/// TimedCalls.Give(((Door)script).OpenAsync(), result, static (value, result) => result.Set&lt;int>(value));
/// </code></summary>
public static class TimedCalls
{
    private static ITimedCaller[] _callers = [];
    private static readonly Lock Guard = new();

    public static void Add(ITimedCaller caller)
    {
        lock (Guard) _callers = [.. _callers, caller];
    }

    public static void Remove(ITimedCaller caller)
    {
        lock (Guard) _callers = Array.FindAll(_callers, known => known != caller);
    }

    /// <summary>Has the code called until this is disposed come back to the game's thread after each <c>await</c>, as a script's
    /// does. Throws while no world is stepped, as nothing would bring it back.</summary>
    public static ScriptContextScope Enter() => ApiCall.Current<GameWorld>().ModuleOrAdd<Scripts>().Enter();

    /// <summary>What <paramref name="task"/> gives, now if it is done, or once it is.</summary>
    public static void Give<T>(Task<T> task, ApiResult result, ApiStore<T> store)
    {
        if (task.IsCompleted) store(task.GetAwaiter().GetResult(), result);
        else Follow(task, store);
    }

    public static void Give(Task task)
    {
        if (task.IsCompleted) task.GetAwaiter().GetResult();
        else Follow(task);
    }

    public static void Give<T>(ValueTask<T> task, ApiResult result, ApiStore<T> store) => Give(task.AsTask(), result, store);

    public static void Give(ValueTask task) => Give(task.AsTask());

    public static void Give(ScriptWait wait)
    {
        Give(Waited(wait));

        static async Task Waited(ScriptWait wait) => await wait;
    }

    private static (ITimedCaller? Caller, ulong Number) Later()
    {
        foreach (var caller in Volatile.Read(ref _callers))
            if (caller.Later() is not 0 and var number) return (caller, number);
        return default;
    }

    // Each comes back by the scripts' context, on the game's thread; what is thrown where nobody waits is thrown there, and logged.
    private static async void Follow(Task task)
    {
        var (caller, number) = Later();
        try
        {
            await task;
            End(caller, number);
        }
        catch (Exception failure) when (caller is not null)
        {
            caller.Fail(number, failure.Message);
        }
    }

    private static async void Follow<T>(Task<T> task, ApiStore<T> store)
    {
        var (caller, number) = Later();
        try
        {
            End(caller, number, await task, store);
        }
        catch (Exception failure) when (caller is not null)
        {
            caller.Fail(number, failure.Message);
        }
    }

    private static unsafe void End(ITimedCaller? caller, ulong number) => caller?.Finish(number, null);

    private static unsafe void End<T>(ITimedCaller? caller, ulong number, T value, ApiStore<T> store)
    {
        if (caller is null) return;
        // A text is given as a pointer and a length, and what is held by a handle as that: neither is larger than this.
        var words = (Math.Max(Unsafe.SizeOf<T>(), sizeof(ApiText)) + sizeof(ulong) - 1) / sizeof(ulong);
        var room = stackalloc ulong[words];
        store(value, new ApiResult(room));
        caller.Finish(number, room);
    }
}
