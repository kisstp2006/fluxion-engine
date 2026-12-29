// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Plugins.Timeline;

/// <summary>
/// What the editor's panel of timelines and a game that is played from it say to each other, on <see cref="Channel"/>. The editor names one player and the
/// game tells how it is, whenever that is another than it told last, so once a frame while it plays:
/// <code>
/// editor: { "uuid": "8f0c…" }                          the player of that id, the first where instances have several
///         { "world": 1, "id": 42 }                     or the entity, as the tree of the played game names it
///         { "timeline": "uid://…" }                    or whoever plays that file, one that is playing first
///         { "uuid": "8f0c…", "do": "seek", "to": 1.5 } play, pause, stop, skip or seek, for the one named here or, without a name, the last one
///         { }                                          no player any more
/// game:   { "world": 1, "id": 42, "time": 1.5, "length": 3, "speed": 1, "playing": true, "paused": false }
///         { "gone": true }                             there is no such player, or not any more
///         { "wrong": "…" }                             what was asked makes no sense
/// </code>
/// <c>speed</c> is how many of the timeline's seconds go by in one of the clock's now: nought while anything holds it. A game that is held still shows the time
/// that it is sought to.
/// </summary>
public sealed class TimelineLive
{
    public const string Channel = "fluxion.timeline";

    private readonly record struct Told(EntityId Player, PlayingState State);

    private readonly GameApplication _application;
    private EntityId _player;
    private GameWorld? _world;
    private Told? _told;

    internal TimelineLive(GameApplication application)
    {
        _application = application;
        Live.On(Channel, Hear);
    }

    internal void Close() => Live.Off(Channel);

    private void Hear(JsonElement message)
    {
        var world = _application.State?.World;
        var isNamed = TryName(message, world, out var named);
        var isOrder = message.TryGetProperty("do", out var order);
        if (isNamed || !isOrder) (_player, _world, _told) = (named, world, null);
        if (!isNamed && !isOrder) return;
        if (_world is null || !_world.TryGetModule<Timelines>(out var timelines) || timelines.StateOf(_player) is null)
        {
            Lose();
            return;
        }
        if (isOrder && !Do(order, message))
        {
            Live.Send(Channel, json => json.WriteString("wrong", $"a timeline's player knows play, pause, stop, skip and seek with a time to go to, and not {message.GetRawText()}"));
            return;
        }
        if (_application.IsHeld)
        {
            // The world's systems do not run: the pass is made here, and what is seen is worked out after it.
            timelines.Update(0, 0);
            _world.Look();
            _application.DrawAgain();
        }
        Tell(timelines);
    }

    /// <summary>The player that a message names: whether it names any.</summary>
    private bool TryName(JsonElement message, GameWorld? world, out EntityId player)
    {
        player = default;
        if (message.TryGetProperty("uuid", out var uuid))
        {
            if (Uuid.TryParse(uuid.GetString(), out var id) && world is not null) player = world.FindUuid(id).Id;
            return true;
        }
        if (message.TryGetProperty("id", out var entity))
        {
            if (message.TryGetProperty("world", out var number) && world is not null && number.GetInt64() == world.Number) player = new EntityId(entity.GetUInt64());
            return true;
        }
        if (!message.TryGetProperty("timeline", out var file)) return false;
        if (world is not null && world.TryGetModule<Timelines>(out var timelines)) player = timelines.WhoPlays(file.GetString() ?? "");
        return true;
    }

    private bool Do(JsonElement order, JsonElement message)
    {
        ref var player = ref _world!.Entities.FindEvenDisabled<TimelinePlayer>(_player);
        switch (order.GetString())
        {
            case "play":
                player.Play();
                return true;
            case "pause":
                player.Pause();
                return true;
            case "stop":
                player.Stop();
                return true;
            case "skip":
                player.Skip();
                return true;
            case "seek" when message.TryGetProperty("to", out var to) && to.ValueKind == JsonValueKind.Number:
                player.Seek(to.GetSingle());
                return true;
            default:
                return false;
        }
    }

    /// <summary>Tells how the player is, if that is another than it was told last. After each pass of a world's timelines.</summary>
    internal void Tell(Timelines timelines)
    {
        if (_world is null || !Live.IsWatched || (_told is null && _player.IsNone)) return;
        // The pass of another world: its own is gone with the state that the game has left, or has a pass to come.
        if (timelines.World != _world && _application.State?.World == _world) return;
        if (timelines.World != _world || timelines.StateOf(_player) is not { } state)
        {
            Lose();
            return;
        }
        var now = new Told(_player, state);
        if (now == _told) return;
        _told = now;
        Say(_world.Number, now);
    }

    // By itself: what it hands on would be made anew each frame there, also for nobody.
    private static void Say(int world, Told now) => Live.Send(Channel, json =>
    {
        json.WriteNumber("world", world);
        json.WriteNumber("id", now.Player.Value);
        json.WriteNumber("time", now.State.Time);
        json.WriteNumber("length", now.State.Length);
        json.WriteNumber("speed", now.State.Speed);
        json.WriteBoolean("playing", now.State.IsPlaying);
        json.WriteBoolean("paused", now.State.IsPaused);
    });

    private void Lose()
    {
        (_player, _world, _told) = (default, null, null);
        Live.Send(Channel, static json => json.WriteBoolean("gone", true));
    }
}

/// <summary>How a player is as a tool shows it.</summary>
/// <param name="Speed">The timeline's seconds in one of the clock's.</param>
internal readonly record struct PlayingState(float Time, float Length, float Speed, bool IsPlaying, bool IsPaused);
