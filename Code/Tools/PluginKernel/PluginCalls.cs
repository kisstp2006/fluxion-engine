// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;

namespace Fluxion.Plugins.Kernel;

/// <summary>The one way to call what plugins gave: a view of a field, a tool, a repair, whoever listens to an event. What one of
/// them throws goes no further: its plugin is named among the problems of the host and by <see cref="PluginHost.Failed"/>, and all
/// else goes on. The fault of what is of no plugin is thrown on, as there is nobody to name.
/// <code>if (!PluginCalls.Use(view, "drawing a field", () => view.Draw(ui, id, row))) DrawAsText(row);
/// Changed.Tell();</code></summary>
public static class PluginCalls
{
    /// <summary>What threw while it was used again and again. It holds nothing in memory.</summary>
    private static readonly ConditionalWeakTable<object, object> LeftOut = [];
    /// <summary>How long the plugin runs that made something.</summary>
    private static readonly ConditionalWeakTable<object, PluginLife> Lives = [];

    /// <summary>Calls something that is done once, as a repair that a person asked for.</summary>
    /// <param name="thing">The object or delegate that is called, by whose code its plugin is known.</param>
    /// <param name="doing">What it does, as "starting": it stands with the fault among the problems.</param>
    /// <returns>False where it threw.</returns>
    public static bool Do(object thing, string doing, Action call)
    {
        try
        {
            call();
            return true;
        }
        catch (Exception fault)
        {
            if (!Blame(thing, doing, fault)) throw;
            return false;
        }
    }

    /// <summary>Calls something that is used again and again, as what draws. Where it threw once it is left out from then on, until
    /// its plugin is started anew and another one is made.</summary>
    /// <returns>False where it threw, now or before.</returns>
    public static bool Use(object thing, string doing, Action call)
    {
        if (IsLeftOut(thing)) return false;
        if (Do(thing, doing, call)) return true;
        LeftOut.AddOrUpdate(thing, thing.GetType().Name);
        return false;
    }

    /// <summary>The same for a question.</summary>
    /// <param name="otherwise">The answer where it threw, now or before.</param>
    public static T Ask<T>(object thing, string doing, T otherwise, Func<T> ask)
    {
        var answer = otherwise;
        return Use(thing, doing, () => answer = ask()) ? answer : otherwise;
    }

    /// <summary>Whether it threw before, and is not used any more.</summary>
    public static bool IsLeftOut(object thing) => LeftOut.TryGetValue(thing, out _);

    /// <summary>Whether the plugin that made it was switched off or started anew since: whoever keeps what plugins give asks for another one then.</summary>
    public static bool IsGone(object thing) => Lives.TryGetValue(thing, out var life) && life.IsOver;

    internal static void LivesWith(object thing, PluginLife life) => Lives.AddOrUpdate(thing, life);

    /// <summary>Tells all who listen to an event, each by itself, so that one that throws does not keep the others from it.</summary>
    public static void Tell(this Action? listeners)
    {
        ExceptionDispatchInfo? own = null;
        foreach (var listener in Delegate.EnumerateInvocationList(listeners))
            try { listener(); }
            catch (Exception fault) { Note(listener, fault, ref own); }
        own?.Throw();
    }

    /// <inheritdoc cref="Tell(Action?)"/>
    public static void Tell<T>(this Action<T>? listeners, T what)
    {
        ExceptionDispatchInfo? own = null;
        foreach (var listener in Delegate.EnumerateInvocationList(listeners))
            try { listener(what); }
            catch (Exception fault) { Note(listener, fault, ref own); }
        own?.Throw();
    }

    /// <inheritdoc cref="Tell(Action?)"/>
    public static void Tell<T1, T2>(this Action<T1, T2>? listeners, T1 first, T2 second)
    {
        ExceptionDispatchInfo? own = null;
        foreach (var listener in Delegate.EnumerateInvocationList(listeners))
            try { listener(first, second); }
            catch (Exception fault) { Note(listener, fault, ref own); }
        own?.Throw();
    }

    /// <summary>Puts a fault that was caught, and is shown where it happened, among the problems of the plugin in whose code it was thrown.</summary>
    /// <returns>False where none of a plugin's code was on the way.</returns>
    public static bool Note(Exception fault, string doing)
    {
        if (CodeIn(fault) is not { Host: { } host } code) return false;
        host.Blame(code.Name!, doing, fault);
        return true;
    }

    /// <summary>The id of the plugin in whose code something was thrown; null where none of a plugin's code was on the way.</summary>
    public static string? PluginIn(Exception fault) => CodeIn(fault)?.Name;

    private static PluginCode? CodeIn(Exception fault) =>
        new StackTrace(fault).GetFrames().Select(frame => frame.GetMethod()?.Module.Assembly).Select(CodeOf).FirstOrDefault(code => code is not null);

    /// <summary>The id of the plugin that an object or a delegate is of; null for one of the program's.</summary>
    public static string? PluginOf(object thing) => CodeOf(AssemblyOf(thing))?.Name;

    private static void Note(Delegate listener, Exception fault, ref ExceptionDispatchInfo? own)
    {
        if (!Blame(listener, $"hearing of a change in {NameOf(listener.Method)}", fault)) own ??= ExceptionDispatchInfo.Capture(fault);
    }

    /// <summary>What a method is called in its code. What the compiler made of a lambda is named by the class and the method it is written in.</summary>
    private static string NameOf(MethodInfo method)
    {
        var (type, name) = (method.DeclaringType, method.Name);
        while (type is { DeclaringType: { } around } && type.Name.StartsWith('<')) type = around;
        return $"{type?.Name}.{(name.StartsWith('<') && name.IndexOf('>') is > 1 and var end ? name[1..end] : name)}";
    }

    private static bool Blame(object thing, string doing, Exception fault)
    {
        if (CodeOf(AssemblyOf(thing)) is not { Host: { } host } code) return false;
        host.Blame(code.Name!, doing, fault);
        return true;
    }

    private static Assembly AssemblyOf(object thing) => thing is Delegate call ? call.Method.Module.Assembly : thing.GetType().Assembly;

    private static PluginCode? CodeOf(Assembly? assembly) => assembly is null ? null : AssemblyLoadContext.GetLoadContext(assembly) as PluginCode;
}
