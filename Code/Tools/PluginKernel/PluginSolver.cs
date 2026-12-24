// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>Says which plugins can be on, in which order, and why the others are not. Nothing is ever refused as a whole:
/// what is wrong with one plugin puts off that one and those built on it.</summary>
public static class PluginSolver
{
    private static readonly Dictionary<string, PluginState> NoFaults = [];

    /// <summary>The order of the plugins. Of several with one id the first given wins; otherwise the order they are given
    /// in changes nothing.</summary>
    public static PluginOrder Solve(IReadOnlyList<PluginCard> cards, PluginChoices choices) => Solve(cards, choices, NoFaults);

    /// <param name="faults">The plugins already known not to work, and how.</param>
    internal static PluginOrder Solve(IReadOnlyList<PluginCard> cards, PluginChoices choices, IReadOnlyDictionary<string, PluginState> faults)
    {
        // A plugin that was to stand in for another and turns out to be off gives that one its place back, which may put
        // others on or off: it is all worked out again without that wish.
        var cannotStandIn = new HashSet<string>();
        while (true)
        {
            var attempt = new SolverAttempt(cards, choices, faults, cannotStandIn);
            if (!attempt.StandInsFellOut(cannotStandIn)) return attempt.Order();
        }
    }
}
