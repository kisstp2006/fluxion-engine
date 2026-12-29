// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;

namespace Fluxion.Core.Plugins;

/// <summary>A plugin it needs, by folder, and the oldest version that will do; empty for any.</summary>
public readonly record struct PluginDependency(string Plugin, string MinimumVersion);

/// <summary>One of a plugin's services: its type, and how it is made from what its constructor asks for.</summary>
public sealed record ServiceDescriptor(Type Type, Func<PluginContext, GameService> Create);

/// <summary>A plugin as the generator wrote it down from its attributes and its namespace.</summary>
public sealed record PluginDescriptor(
    string Id, Type Type, string Name, string Version, string MinimumEngine, string Description, string[] LeaveOut, Fluxion.Rhi.Backend Graphics,
    Func<GamePlugin> Create, PluginDependency[] DependsOn, string[] UsesIfPresent, ServiceDescriptor[] Services,
    Func<GameSystem>[] Systems)
{
    /// <summary>What it was called before, from <see cref="Scripting.FormerNameAttribute"/>: a project that still names it so has it.</summary>
    public string[] FormerIds { get; init; } = [];
}

/// <summary>Every plugin built into the game, handed in by the generated code of each assembly as it loads.</summary>
public static class PluginCatalog
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, PluginDescriptor> ById = new(StringComparer.Ordinal);

    public static void Add(PluginDescriptor plugin)
    {
        lock (Guard) ById[plugin.Id] = plugin;
        Scripting.LoadedCode.WhenUnloaded(plugin.Type.Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard)
            foreach (var plugin in ById.Values.Where(plugin => plugin.Type.Assembly == assembly).ToList()) ById.Remove(plugin.Id);
    }

    /// <param name="id">What it is called now, or was before.</param>
    public static PluginDescriptor? Find(string id)
    {
        lock (Guard) return ById.GetValueOrDefault(id) ?? ById.Values.FirstOrDefault(plugin => plugin.FormerIds.Contains(id));
    }

    /// <summary>What a plugin is called now that a project names; one that is not built in keeps the name it is given.</summary>
    public static string IdNow(string id) => Find(id)?.Id ?? id;

    public static IReadOnlyCollection<PluginDescriptor> All
    {
        get
        {
            lock (Guard) return [.. ById.Values];
        }
    }

    /// <summary>Whether <paramref name="version"/> is <paramref name="minimum"/> or later, dotted number by number;
    /// an empty minimum takes anything.</summary>
    public static bool AtLeast(string version, string minimum)
    {
        if (minimum.Length == 0) return true;
        var have = version.Split('.');
        var want = minimum.Split('.');
        for (var at = 0; at < Math.Max(have.Length, want.Length); at++)
        {
            var given = at < have.Length && int.TryParse(have[at], out var number) ? number : 0;
            var needed = at < want.Length && int.TryParse(want[at], out var other) ? other : 0;
            if (given != needed) return given > needed;
        }
        return true;
    }
}
