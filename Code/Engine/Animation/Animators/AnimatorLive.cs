// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Animators;

/// <summary>
/// What the editor's page of a state machine and a game that is played from it say to each other, on <see cref="Channel"/>. The editor names the file, and
/// the game tells who plays it and how one of them is, the first where none is named:
/// <code>
/// editor: { "animator": "uid://…" }                    whoever plays the file, or an override of it
///         { "animator": "uid://…", "id": 42 }          and of these the one that is looked at
///         { "set": "speed", "to": 1.5 }                a parameter of that one; a trigger and a flag are on by any but nought
///         { "play": "Air/Rise", "layer": "Base" }      has it go into a state at once
///         { }                                          none any more
/// game:   { "world": 1, "figures": [ { "id": 42, "name": "Fox" } ] }       whenever others play it
///         { "id": 42, "values": { "speed": 2.4 }, "layers": [ { "name": "Base", "weight": 1, "state": "Move", "time": 1.64, "next": "Jump", "nextTime": 0.1,
///           "progress": 0.4, "from": "Move", "fromAny": false, "way": 1 } ] }                            as it goes on
/// </code>
/// States and machines are named by their path in the layer. A <c>time</c> is one for each time round. A layer that is in no transition has nothing after
/// its time, and one that a script asked for has no <c>way</c>: that is the place of the transition in the list of <c>from</c>.
/// </summary>
public sealed class AnimatorLive
{
    public const string Channel = "fluxion.animator";
    /// <summary>More often than this nobody sees it.</summary>
    private static readonly TimeSpan LeastBetween = TimeSpan.FromMilliseconds(8);

    private readonly GameApplication _application;
    private string? _file;
    private EntityId _figure;
    /// <summary>The world of which it was told who plays the file there.</summary>
    private GameWorld? _toldOf;
    private long _toldAt;
    private List<EntityId> _figures = [], _found = [];

    internal AnimatorLive(GameApplication application)
    {
        _application = application;
        Live.On(Channel, Hear);
    }

    internal void Close() => Live.Off(Channel);

    private void Hear(JsonElement message)
    {
        var animators = _application.State?.World is { } world && world.TryGetModule<AnimatorWorld>(out var found) ? found : null;
        if (message.TryGetProperty("set", out var parameter))
        {
            var to = message.TryGetProperty("to", out var given) && given.ValueKind == JsonValueKind.Number ? given.GetSingle() : 0;
            if (animators?.InstanceOf(_figure) is { } set) set.SetValue(set.ParameterIndex(parameter.GetString() ?? ""), to);
        }
        else if (message.TryGetProperty("play", out var state))
        {
            if (message.TryGetProperty("layer", out var named) && named.GetString() is { } layer && animators?.InstanceOf(_figure) is { } played)
                played.Play(AnimatorState.Of($"{layer}/{state.GetString()}"), new AnimatorLayer(Array.FindIndex(played.Graph.Layers, each => each.Name == layer)));
        }
        else
        {
            _file = message.TryGetProperty("animator", out var file) ? file.GetString() : null;
            _figure = message.TryGetProperty("id", out var id) && id.TryGetUInt64(out var number) ? new EntityId(number) : default;
            _toldOf = null;
        }
        // Also in a game that is held still, where no pass would tell it.
        _toldAt = 0;
        if (animators is not null) Tell(animators);
    }

    /// <summary>Tells who plays the file, if these are others than before, and how the one is that is looked at. After each pass of a world's animators.</summary>
    internal void Tell(AnimatorWorld animators)
    {
        if (_file is not { } file || !Live.IsWatched || _application.State?.World != animators.World || (_toldAt != 0 && Stopwatch.GetElapsedTime(_toldAt) < LeastBetween)) return;
        _toldAt = Stopwatch.GetTimestamp();
        _found.Clear();
        animators.FindWhoPlay(_application.Files.Assets.PathOf(file) ?? file, _found);
        if (_toldOf != animators.World || !_found.SequenceEqual(_figures))
        {
            (_figures, _found, _toldOf) = (_found, _figures, animators.World);
            SayFigures(animators.World, _figures);
        }
        if (!_figures.Contains(_figure)) _figure = _figures.Count > 0 ? _figures[0] : default;
        if (animators.InstanceOf(_figure) is { } instance) SayHowIs(instance);
    }

    // By themselves: what they hand on would be made anew each frame there, also for nobody.
    private static void SayFigures(GameWorld world, List<EntityId> figures) => Live.Send(Channel, json =>
    {
        json.WriteNumber("world", world.Number);
        json.WriteStartArray("figures");
        foreach (var figure in figures)
        {
            json.WriteStartObject();
            json.WriteNumber("id", figure.Value);
            json.WriteString("name", world.Tree.NameOf(figure));
            json.WriteEndObject();
        }
        json.WriteEndArray();
    });

    private static void SayHowIs(AnimatorInstance instance) => Live.Send(Channel, json =>
    {
        json.WriteNumber("id", instance.Entity.Value);
        json.WriteStartObject("values");
        var parameters = instance.Graph.Parameters;
        for (var at = 0; at < parameters.Length; at++) json.WriteNumber(parameters[at].Name, instance.ValueAt(at));
        json.WriteEndObject();
        json.WriteStartArray("layers");
        for (var at = 0; at < instance.LayerCount; at++) Write(json, instance, new AnimatorLayer(at));
        json.WriteEndArray();
    });

    private static void Write(Utf8JsonWriter json, AnimatorInstance instance, AnimatorLayer layer)
    {
        var (state, next, taken) = (instance.CurrentState(layer), instance.NextState(layer), instance.CurrentTransition(layer));
        json.WriteStartObject();
        json.WriteString("name", instance.Graph.Layers[layer.Index].Name);
        json.WriteNumber("weight", instance.LayerWeight(layer));
        json.WriteString("state", state.Path);
        json.WriteNumber("time", state.NormalizedTime);
        if (!next.IsNone)
        {
            json.WriteString("next", next.Path);
            json.WriteNumber("nextTime", next.NormalizedTime);
            json.WriteNumber("progress", instance.TransitionProgress(layer));
        }
        if (!taken.IsNone)
        {
            json.WriteString("from", taken.From);
            json.WriteBoolean("fromAny", taken.IsFromAny);
            json.WriteNumber("way", taken.Place);
        }
        json.WriteEndObject();
    }
}
