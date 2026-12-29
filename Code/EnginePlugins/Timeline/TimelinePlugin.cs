// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation;
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline.Playing;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Timeline;

/// <summary>Things of a scene moved along a line of time. Turned on by <c>"Timeline"</c> in <c>plugins.enabled</c>: every entity with a
/// <see cref="TimelinePlayer"/> plays its <see cref="Timeline"/> from then on.</summary>
[Plugin("Timeline", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Moves the things of a scene along a line of time: fields of components and scripts, clips, sprite animations, sounds, events and other timelines.")]
[DependsOn(typeof(AnimationPlugin))]
[UsesIfPresent(typeof(AudioPlugin))]
[UsesIfPresent(typeof(Renderer2DPlugin))]
public sealed class TimelinePlugin : GamePlugin;

/// <summary>Makes timelines loadable, and gives each world its <see cref="Timelines"/>.</summary>
public sealed class TimelineResources : GameService
{
    private readonly GameApplication _application;
    private readonly TimelineLive _live;
    private readonly TimelineReadier _readier;

    public TimelineResources(GameApplication application)
    {
        (_application, _live, _readier) = (application, new TimelineLive(application), new TimelineReadier(application));
        application.SceneReadiers.Add(_readier);
        application.Resources.AddLoader(new TimelineLoader());
        application.Resources.AddKind<Timeline>(Timeline.Extension);
    }

    protected override void WorldMade(GameWorld world) => world.AddModule(new Timelines(_application, _live));

    protected override void Update() => _readier.Update();

    protected override void Dispose(bool disposing)
    {
        _live.Close();
        _application.SceneReadiers.Remove(_readier);
    }
}
