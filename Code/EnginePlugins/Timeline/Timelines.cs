// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.World;

namespace Fluxion.Plugins.Timeline;

/// <summary>A world's timelines: what each <see cref="TimelinePlayer"/> moves, and the pass that plays them.</summary>
public sealed class Timelines(GameApplication application) : WorldModule
{
    internal GameApplication Application { get; } = application;

    protected override void Initialize() { }
}
