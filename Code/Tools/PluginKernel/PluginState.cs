// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

public enum PluginStatus
{
    On,
    /// <summary>Somebody switched it off.</summary>
    Off,
    /// <summary>Something it needs is not on.</summary>
    Waiting,
    DllMissing,
    /// <summary>It threw, or its files cannot be read.</summary>
    Broken,
    /// <summary>Written for a program older than this one can still serve.</summary>
    TooOld,
    /// <summary>Written for a program newer than this one.</summary>
    TooNew,
    /// <summary>It needs others that need it.</summary>
    Circle,
    /// <summary>Another plugin stands in for it.</summary>
    Replaced,
    NotTrusted,
}

/// <summary>How a plugin fares, and why.</summary>
/// <param name="Reason">A sentence for a person.</param>
/// <param name="Because">The ids of the other plugins it is because of.</param>
public sealed record PluginState(PluginStatus Status, string Reason, IReadOnlyList<string> Because);

/// <summary>What is decided about plugins from outside of them.</summary>
public sealed record PluginChoices
{
    public IReadOnlySet<string> Off { get; init; } = NoIds;
    /// <summary>Whether a plugin from a place where that is asked (<see cref="PluginFolder.IsAsked"/>) may run on this computer, by what somebody said of it. It is asked each time
    /// that plugins are put in order, so a program that heard another answer has them looked for again (<see cref="PluginHost.LookIn"/>).</summary>
    public Func<PluginCard, bool> MayRun { get; init; } = static _ => false;
    /// <summary>The version of the program's public library; while it is 0.0.0 no plugin is asked what it was written
    /// against.</summary>
    public PluginVersion EditorApi { get; init; }
    /// <summary>Only the plugins that come with the program, for when another one keeps it from starting.</summary>
    public bool OnlyOurs { get; init; }

    private static readonly IReadOnlySet<string> NoIds = new HashSet<string>();
}

/// <summary>The plugins that are on, in the order they are started, and the state of each one there is.</summary>
public sealed record PluginOrder(IReadOnlyList<PluginCard> Started, IReadOnlyDictionary<string, PluginState> States)
{
    /// <summary>The plugins each one that is on was put after, as it needs them or works with them.</summary>
    internal IReadOnlyDictionary<string, IReadOnlyList<string>> BuiltOn { get; init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The plugins that are there and not on, by id.</summary>
    internal IReadOnlyList<PluginCard> LeftOut { get; init; } = [];
}
