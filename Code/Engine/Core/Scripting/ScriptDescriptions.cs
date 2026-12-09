// SPDX-License-Identifier: BSD-3-Clause
namespace Fluxion.Core.Scripting;

/// <summary>The hooks a script type overrides: only those are called.</summary>
[Flags]
public enum ScriptHooks : byte
{
    None = 0,
    Start = 1 << 0,
    FixedUpdate = 1 << 1,
    Update = 1 << 2,
    Stop = 1 << 3,
    Input = 1 << 4,
    UnhandledInput = 1 << 5,
    All = Start | FixedUpdate | Update | Stop | Input | UnhandledInput,
}

/// <summary>What the engine knows of a script type without reflection: the hooks it overrides, and what connects the
/// messages it hears (<see cref="IHears{TMessage}"/>), null when it hears none.</summary>
public readonly record struct ScriptDescription(ScriptHooks Hooks, Action<Script>? Hears = null);

/// <summary>Each script type's <see cref="ScriptDescription"/>, written down at compile time by Fluxion.Core.Generators
/// and handed over by a module initializer, so nothing is asked by reflection when the program runs.</summary>
public static class ScriptDescriptions
{
    private static readonly Dictionary<Type, ScriptDescription> Described = [];
    private static readonly Lock Guard = new();

    /// <summary>A script type's description; a generic one's is under its definition, <c>typeof(Some&lt;&gt;)</c>.</summary>
    public static void Add(Type script, ScriptHooks hooks, Action<Script>? hears = null)
    {
        lock (Guard) Described[script] = new(hooks, hears);
    }

    /// <summary>What <paramref name="script"/> is described as. A type the generator did not see, such as a private
    /// nested one, has every hook called, whose base ones are empty, and hears no message by
    /// <see cref="IHears{TMessage}"/>.</summary>
    public static ScriptDescription Of(Type script)
    {
        lock (Guard)
        {
            if (Described.TryGetValue(script, out var found)) return found;
            if (script.IsGenericType && Described.TryGetValue(script.GetGenericTypeDefinition(), out found)) return found;
        }
        return new(ScriptHooks.All);
    }
}
