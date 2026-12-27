// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace Fluxion.Core.Scripting;

public sealed partial class Scripts
{
    /// <summary>A reload is coming: the older code's scripts stop hearing, so no handler of theirs is left to carry
    /// over.</summary>
    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    internal void LetGoOfHearing(CodeReload reload)
    {
        foreach (var onEntity in _byEntity.Values)
            foreach (var script in onEntity)
                if (script.Hearings is not null && reload.IsPrevious(script.GetType())) StopHearing(script);
    }

    /// <summary>Each script of the older code made again in the newer, in its place on its entity and in every hook it
    /// overrides now. Its waits end; what it hears by <see cref="IHears{TMessage}"/> is connected again. One whose type
    /// the newer code no longer has is taken off.</summary>
    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    internal void Swap(CodeReload reload)
    {
        reload.Expect(Count);
        var hearing = new List<Script>();
        var takenOff = false;
        // The script type of the script made last, as most of a world's scripts are of a few types.
        Type? lastType = null;
        ScriptType? table = null;
        foreach (var onEntity in _byEntity.Values)
            for (var index = onEntity.Count - 1; index >= 0; index--)
            {
                var script = onEntity[index];
                var remade = reload.Remake(script);
                if (remade == script) continue;
                if (remade is Script made)
                {
                    if (made.GetType() != lastType) table = ScriptTypes.Of(lastType = made.GetType());
                    made.ScriptType = table!;
                    made.Hooks = table!.Hooks;
                    onEntity[index] = made;
                    if (made.Started && !made.Stopped && made.ScriptType.Hears is not null) hearing.Add(made);
                }
                else
                {
                    reload.Lose($"{script.GetType().Name} on {script.Entity} is not in the newer code, so it is taken off");
                    onEntity.RemoveAt(index);
                    Count--;
                    takenOff = true;
                }
            }
        if (takenOff)
            foreach (var entity in _byEntity.Where(pair => pair.Value.Count == 0).Select(pair => pair.Key).ToList()) _byEntity.Remove(entity);
        SwapAll(_starting, reload);
        SwapAll(_heldBack, reload);
        SwapAll(_stopping, reload);
        HookAgain();
        EndWaitsOf(reload);
        hearing.Sort(InOrder);
        foreach (var script in hearing)
        {
            _current = script;
            try
            {
                script.ScriptType.Hears!(script);
            }
            catch (Exception failure)
            {
                Fail(script, "OnMessage", failure);
            }
        }
        _current = null;
    }

    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    private static void SwapAll(List<Script> scripts, CodeReload reload)
    {
        for (var index = scripts.Count - 1; index >= 0; index--)
        {
            if (!reload.IsPrevious(scripts[index].GetType())) continue;
            if (reload.Remake(scripts[index]) is Script made) scripts[index] = made;
            else scripts.RemoveAt(index);
        }
    }

    private static readonly Comparison<Script> InOrder = static (left, right) => left.Order.CompareTo(right.Order);

    /// <summary>Every started script in the hooks it overrides, in the order the scripts were added.</summary>
    private void HookAgain()
    {
        HookList[] hooks = [_fixed, _update, _input, _unhandled, _stop];
        foreach (var hook in hooks)
        {
            Array.Clear(hook.Items);
            hook.Count = 0;
        }
        var started = new List<Script>(Count);
        foreach (var onEntity in _byEntity.Values)
            foreach (var script in onEntity)
                if (script.Started) started.Add(script);
        started.Sort(InOrder);
        foreach (var script in started)
        {
            if ((script.Hooks & ScriptHooks.FixedUpdate) != 0) _fixed.Add(script);
            if ((script.Hooks & ScriptHooks.Update) != 0) _update.Add(script);
            if ((script.Hooks & ScriptHooks.Input) != 0) _input.Add(script);
            if ((script.Hooks & ScriptHooks.UnhandledInput) != 0) _unhandled.Add(script);
            if ((script.Hooks & ScriptHooks.Stop) != 0) _stop.Add(script);
        }
        _activeAt = ulong.MaxValue;
    }

    /// <summary>What the older code's scripts awaited is its code's: it never comes back, neither what waits here nor a task that ends later
    /// (<see cref="RunPosted"/>).</summary>
    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    private void EndWaitsOf(CodeReload reload)
    {
        var kept = 0;
        var ended = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var index = 0; index < _waitingCount; index++)
            if (!reload.IsPrevious(_waiting[index].Script.GetType())) _waiting[kept++] = _waiting[index];
            else CollectionsMarshal.GetValueRefOrAddDefault(ended, MethodOf(_waiting[index]), out _)++;
        foreach (var (method, count) in ended) reload.Lose(count == 1 ? $"a wait of {method} ended" : $"{count} waits of {method} ended");
        Array.Clear(_waiting, kept, _waitingCount - kept);
        _waitingCount = kept;
        lock (_postedGuard)
        {
            _posted.RemoveAll(posted => posted.Script is { } script && reload.IsPrevious(script.GetType()));
            _postedCount = _posted.Count;
        }
    }

    /// <summary>The method that waits, as <c>Door.Open</c>. The compiler makes a type of an async method, <c>&lt;Open&gt;d__5</c>, which .NET keeps in a
    /// generic one of its own.</summary>
    private static string MethodOf(in Waiting waiting)
    {
        var script = waiting.Script.GetType().Name;
        var name = waiting.Continuation.Target?.GetType().GenericTypeArguments is [.., var method] ? method.Name : "";
        return name.IndexOf('>') is var end and > 1 && name[0] == '<' ? $"{script}.{name[1..end]}" : script;
    }
}
