// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Fluxion.Core.Scripting;

/// <summary>Lets go of code that newer code took the place of. A hot reload's code is in a collectible load context, and a table of the
/// engine's that kept its types would keep that code from going, or make things of the older code.</summary>
public static class LoadedCode
{
    private static readonly ConditionalWeakTable<Assembly, List<Action<Assembly>>> Watched = [];
    private static readonly ConditionalWeakTable<Assembly, object> Gone = [];
    /// <summary>.NET unloads a context that nobody holds, though its code still runs.</summary>
    private static readonly HashSet<AssemblyLoadContext> Held = [];
    private static volatile bool _isAnyGone;

    /// <summary>Keeps a context loaded until its assembly is let go of.</summary>
    internal static void Hold(AssemblyLoadContext context)
    {
        lock (Held) Held.Add(context);
    }

    /// <summary>Has the engine's tables forget the types of an assembly whose objects were made again in newer code, and unloads it where it can be. The
    /// code a program was started with stays in memory.</summary>
    public static void LetGo(Assembly assembly)
    {
        Gone.TryAdd(assembly, assembly.GetName());
        _isAnyGone = true;
        if (!assembly.IsCollectible)
        {
            Forget(assembly);
            return;
        }
        if (AssemblyLoadContext.GetLoadContext(assembly) is not { } context) return;
        lock (Held) Held.Remove(context);
        // It has the tables forget as it does so.
        context.Unload();
    }

    /// <summary>Whether code that was let go of would run, as what comes back from a task that it had begun.</summary>
    internal static bool IsGone(Delegate code) => _isAnyGone && (IsGone(code.Method.Module.Assembly) || code.Target?.GetType() is { } target && IsGone(target));

    /// <summary>Whether newer code of the same name runs in the place of an assembly, and not only the older is gone.</summary>
    public static bool IsReplaced(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        return Array.Exists(AppDomain.CurrentDomain.GetAssemblies(), other => other != assembly && !IsGone(other) && other.GetName().Name == name);
    }

    private static bool IsGone(Type type) => IsGone(type.Assembly) || Array.Exists(type.GenericTypeArguments, IsGone);

    private static bool IsGone(Assembly assembly) => Gone.TryGetValue(assembly, out _);

    private static void Forget(Assembly assembly)
    {
        Action<Assembly>[] tables;
        lock (Watched)
        {
            if (!Watched.TryGetValue(assembly, out var watching)) return;
            tables = [.. watching];
        }
        foreach (var table in tables) table(assembly);
    }

    /// <summary>Calls <paramref name="forget"/> with <paramref name="assembly"/> when its load context unloads, or when newer code took its place: once
    /// for each table, however often the table asks.</summary>
    public static void WhenUnloaded(Assembly assembly, Action<Assembly> forget)
    {
        // Nothing takes the place of code that was compiled ahead.
        if (!RuntimeFeature.IsDynamicCodeSupported) return;
        lock (Watched)
        {
            if (!Watched.TryGetValue(assembly, out var tables))
            {
                Watched.Add(assembly, tables = []);
                if (assembly.IsCollectible) AssemblyLoadContext.GetLoadContext(assembly)!.Unloading += _ => Forget(assembly);
            }
            if (!tables.Contains(forget)) tables.Add(forget);
        }
    }

    /// <summary>As <see cref="WhenUnloaded"/>, for each assembly <paramref name="type"/> is made of: a generic type of
    /// one closed with another's goes when either does.</summary>
    internal static void WhenAnyUnloaded(Type type, Action<Assembly> forget)
    {
        WhenUnloaded(type.Assembly, forget);
        if (type.HasElementType) WhenAnyUnloaded(type.GetElementType()!, forget);
        if (!type.IsConstructedGenericType) return;
        foreach (var argument in type.GenericTypeArguments) WhenAnyUnloaded(argument, forget);
    }

    /// <summary>Whether <paramref name="type"/> is of <paramref name="assembly"/>, or made of one of its types, such
    /// as a list of them.</summary>
    internal static bool Uses(Type type, Assembly assembly)
    {
        if (type.Assembly == assembly) return true;
        if (type.HasElementType) return Uses(type.GetElementType()!, assembly);
        if (!type.IsConstructedGenericType) return false;
        foreach (var argument in type.GenericTypeArguments)
            if (Uses(argument, assembly)) return true;
        return false;
    }
}
