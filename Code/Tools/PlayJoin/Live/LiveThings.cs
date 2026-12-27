// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Play;

namespace Fluxion.PlayJoin.Live;

/// <summary>What is picked in the running world: its fields are told each time that they are others, and changed as the editor asks.</summary>
internal sealed class LiveThings
{
    private sealed class Picked(EntityId id)
    {
        public EntityId Id { get; } = id;
        /// <summary>What it had when it was told last.</summary>
        public byte[]? Seen;
        public string? Own;
        public bool IsGoneTold;
    }

    private readonly LiveTalk _talk;
    private readonly GameApplication _application;
    private readonly SceneLoadOptions _options;
    private List<Picked> _picked = [];
    private bool _tellsOwn;
    private GameWorld? _world;
    private EntityWatch? _watch;

    public LiveThings(LiveTalk talk, GameApplication application)
    {
        (_talk, _application) = (talk, application);
        _options = new() { Files = application.Files, Resources = application.Resources };
        Fields = new(LookAtFields(), TimeSpan.FromMilliseconds(100));
    }

    public LiveLook Fields { get; }

    public void Follow(GameWorld? world)
    {
        _world = world;
        _picked.Clear();
        Forget();
    }

    /// <summary>What components there are may be others, as after the game's code was changed.</summary>
    public void Forget()
    {
        _watch = _world is null ? null : new(_world, _application.Resources);
        foreach (var picked in _picked) (picked.Seen, picked.Own) = (null, null);
        Fields.Soon();
    }

    public void Pick(JsonElement message)
    {
        if (message.WholeOf("world") != _world?.Number) return;
        var ids = message.ListOf("ids").Select(id => id.ValueKind == JsonValueKind.Number && id.TryGetUInt64(out var value) ? value : 0).Where(id => id != 0).Distinct();
        var before = _picked.ToDictionary(each => each.Id.Value);
        // What was picked before is told again only when it changes.
        _picked = [.. ids.Select(id => before.GetValueOrDefault(id) ?? new(new(id)))];
        _tellsOwn = message.IsSet("own");
        Fields.Soon();
    }

    public bool HasPicked => _picked.Count > 0;

    /// <summary>Lays what is picked and still there into a list.</summary>
    public void PickedNow(List<Entity> into)
    {
        into.Clear();
        if (_world is null) return;
        foreach (var picked in _picked)
            if (_world.EntityOf(picked.Id) is { IsAlive: true } thing) into.Add(thing);
    }

    private IEnumerable<bool> LookAtFields()
    {
        while (true)
        {
            for (var at = 0; at < _picked.Count; at++)
            {
                if (_world is { } world) LookAt(world, _picked[at]);
                if (at + 1 < _picked.Count) yield return false;
            }
            yield return true;
        }
    }

    private void LookAt(GameWorld world, Picked picked)
    {
        if (picked.IsGoneTold) return;
        var entity = world.EntityOf(picked.Id);
        string? json = null, own = null;
        if (entity.IsAlive)
        {
            var hasChanged = _watch!.HasChanged(entity, ref picked.Seen);
            own = _tellsOwn ? LiveOwn.Of(entity) : null;
            if (!hasChanged && own == picked.Own) return;
            picked.Own = own;
            json = _watch.All(entity);
        }
        else picked.IsGoneTold = true;
        Tell(picked.Id, json, own);
    }

    private void Tell(EntityId id, string? json, string? own) =>
        _talk.Send(LiveWire.Thing, message =>
        {
            message.WriteNumber("world", _world!.Number);
            message.WriteNumber("id", id.Value);
            WriteJson(message, "has", json);
            if (own is not null) WriteJson(message, "own", own);
        });

    /// <summary>Does a change and answers what was there and what is there now, or why it was not done.</summary>
    public void Set(JsonElement message)
    {
        string? was = null, now = null, wrong = null;
        var isGone = false;
        var (id, path) = (new EntityId(message.ThingOf("id")), message.TextOf("path") ?? "");
        try
        {
            if (_world is not { } world || message.WholeOf("world") != _world?.Number || !world.Entities.IsAlive(id)) isGone = true;
            else
            {
                var change = new LiveChange(world.EntityOf(id), path, _options, _watch!);
                was = change.Now();
                change.Do(message.JsonOf("value"));
                now = change.Now();
            }
        }
        catch (Exception refused) when (refused is SceneException or ArgumentException or InvalidOperationException or FormatException or JsonException or KeyNotFoundException or NotSupportedException)
        {
            wrong = refused.Message;
        }
        Fields.Soon();
        if (!message.TryGetProperty("n", out var number)) return;
        _talk.Send(LiveWire.Did, json =>
        {
            json.WritePropertyName("n");
            number.WriteTo(json);
            WriteJson(json, "was", was);
            WriteJson(json, "now", now);
            if (wrong is not null) json.WriteString("wrong", wrong);
            if (isGone) json.WriteBoolean("gone", true);
        });
    }

    private static void WriteJson(Utf8JsonWriter message, string member, string? json)
    {
        message.WritePropertyName(member);
        if (json is null) message.WriteNullValue();
        else message.WriteRawValue(json);
    }
}
