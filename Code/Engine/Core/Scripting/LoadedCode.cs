// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Fluxion.Core.Scripting;

/// <summary>What the engine's tables of types do when code handed to them is unloaded. A hot reload's code is in a
/// collectible load context, and a table that kept its types would keep that code from going.</summary>
internal static class LoadedCode
{
    private static readonly ConditionalWeakTable<Assembly, List<Action<Assembly>>> Watched = [];

    /// <summary>Calls <paramref name="forget"/> with <paramref name="assembly"/> when its load context unloads: once for
    /// each table, however often the table asks. Code that cannot unload is never forgotten.</summary>
    public static void WhenUnloaded(Assembly assembly, Action<Assembly> forget)
    {
        if (!assembly.IsCollectible) return;
        lock (Watched)
        {
            if (!Watched.TryGetValue(assembly, out var tables))
            {
                Watched.Add(assembly, tables = []);
                AssemblyLoadContext.GetLoadContext(assembly)!.Unloading += _ =>
                {
                    foreach (var table in tables) table(assembly);
                };
            }
            if (!tables.Contains(forget)) tables.Add(forget);
        }
    }

    /// <summary>As <see cref="WhenUnloaded"/>, for each assembly <paramref name="type"/> is made of: a generic type of
    /// one closed with another's goes when either does.</summary>
    public static void WhenAnyUnloaded(Type type, Action<Assembly> forget)
    {
        WhenUnloaded(type.Assembly, forget);
        if (type.HasElementType) WhenAnyUnloaded(type.GetElementType()!, forget);
        if (!type.IsConstructedGenericType) return;
        foreach (var argument in type.GenericTypeArguments) WhenAnyUnloaded(argument, forget);
    }

    /// <summary>Whether <paramref name="type"/> is of <paramref name="assembly"/>, or made of one of its types, such
    /// as a list of them.</summary>
    public static bool Uses(Type type, Assembly assembly)
    {
        if (type.Assembly == assembly) return true;
        if (type.HasElementType) return Uses(type.GetElementType()!, assembly);
        if (!type.IsConstructedGenericType) return false;
        foreach (var argument in type.GenericTypeArguments)
            if (Uses(argument, assembly)) return true;
        return false;
    }
}
