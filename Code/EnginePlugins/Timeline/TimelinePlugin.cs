// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation;
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;
using Fluxion.Id;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline.Playing;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Timeline;

/// <summary>Things of a scene moved along a line of time. Turned on by <c>"Timeline"</c> in <c>plugins.enabled</c>: every entity with a
/// <see cref="TimelinePlayer"/> plays its <see cref="Timeline"/> from then on.</summary>
[Plugin("Timeline", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Sequences that animate properties, clips, sprites, sounds, events and nested timelines.")]
[DependsOn(typeof(AnimationPlugin))]
[UsesIfPresent(typeof(AudioPlugin))]
[UsesIfPresent(typeof(Renderer2DPlugin))]
public sealed class TimelinePlugin : GamePlugin;

/// <summary>Makes timelines loadable, and gives each world its <see cref="Timelines"/>.</summary>
public sealed class TimelineResources : GameService
{
    private readonly GameApplication _application;
    private readonly TimelineLive _live;
    private readonly MovementLive _movement;
    private readonly TimelineReadier _readier;

    public TimelineResources(GameApplication application)
    {
        (_application, _live, _movement, _readier) = (application, new TimelineLive(application), new MovementLive(application), new TimelineReadier(application));
        application.SceneReadiers.Add(_readier);
        application.Resources.AddLoader(new TimelineLoader());
        application.Resources.AddKind<Timeline>(Timeline.Extension);
        application.Console.Add(new ConsoleCommand(PlayCommand, $"Plays a timeline of the scene from its start: {PlayCommand} <UUID of its player>", Play));
    }

    /// <summary>Has a player of the running scene play from its start, whatever it did before: for a program that has a scene played to see its timeline, or a film made
    /// of it. The player is named by the <c>uuid</c> of its entity.</summary>
    public const string PlayCommand = "timeline.play";

    private void Play(CommandConsole console, IReadOnlyList<string> words)
    {
        if (words is not [var name] || !Uuid.TryParse(name, out var id))
        {
            console.Print($"{PlayCommand} requires the UUID of an entity with a timeline player");
            return;
        }
        var world = _application.State?.World;
        var entity = world?.FindUuid(id).Id ?? default;
        if (world is null || !world.TryGetModule<Timelines>(out var timelines) || timelines.StateOf(entity) is not { } state)
        {
            console.Print($"The running scene has no timeline player with the UUID {id}");
            return;
        }
        // One that plays with the scene did what stands at its start already.
        if (state is { IsPlaying: true, IsPaused: false, Time: 0 }) return;
        ref var player = ref world.Entities.FindEvenDisabled<TimelinePlayer>(entity);
        player.Stop();
        player.Play();
    }

    protected override void WorldMade(GameWorld world) => world.AddModule(new Timelines(_application, _live));

    protected override void Update()
    {
        _readier.Update();
        _movement.Update();
    }

    protected override void Dispose(bool disposing)
    {
        _live.Close();
        _movement.Close();
        _application.Console.Remove(PlayCommand);
        _application.SceneReadiers.Remove(_readier);
    }
}
