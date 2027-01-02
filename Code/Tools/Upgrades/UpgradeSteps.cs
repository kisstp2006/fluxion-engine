// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.Upgrades;

/// <summary>What the engine has changed from version to version.</summary>
public static class UpgradeSteps
{
    /// <summary>In the order they were made.</summary>
    public static IReadOnlyList<UpgradeStep> All { get; } = [];

    /// <summary>Those that a project of one version needs for another.</summary>
    /// <param name="from">The project's number; null for one that names none, which needs all.</param>
    public static IEnumerable<UpgradeStep> Between(IEnumerable<UpgradeStep> steps, string? from, string to) => steps
        .Where(step => (from is null || VersionNumber.Compare(step.Version, from) > 0) && VersionNumber.Compare(step.Version, to) <= 0)
        .Order(Comparer<UpgradeStep>.Create(static (one, other) => VersionNumber.Compare(one.Version, other.Version)));
}
