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
    All = Start | FixedUpdate | Update | Stop,
}

/// <summary>Which hooks each script type overrides, written down at compile time by Fluxion.Core.Generators and handed
/// over by a module initializer, so nothing is asked by reflection when the program runs.</summary>
public static class ScriptDescriptions
{
    private static readonly Dictionary<Type, ScriptHooks> Described = [];
    private static readonly Lock Guard = new();

    /// <summary>A script type's hooks; a generic one's are under its definition, <c>typeof(Some&lt;&gt;)</c>.</summary>
    public static void Add(Type script, ScriptHooks hooks)
    {
        lock (Guard) Described[script] = hooks;
    }

    /// <summary>The hooks <paramref name="script"/> overrides; every one for a type the generator did not see, such as
    /// a private nested one, whose base hooks then cost an empty call.</summary>
    public static ScriptHooks Of(Type script)
    {
        lock (Guard)
        {
            if (Described.TryGetValue(script, out var hooks)) return hooks;
            if (script.IsGenericType && Described.TryGetValue(script.GetGenericTypeDefinition(), out hooks)) return hooks;
        }
        return ScriptHooks.All;
    }
}
