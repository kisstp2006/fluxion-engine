// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Plugins.Timeline;

/// <summary>
/// Writes down how things move in a game that is played from the editor, so that tracks can be made of it: where each is in its parent, how it is turned and how large, and the same of its
/// bones and of what hangs from it. On <see cref="Channel"/>:
/// <code>
/// editor: { "begin": [{ "uuid": "8f0c…" }, { "id": 42 }], "world": 1 }   from now on
///         { "end": true }                                                 what there is of it is sent
/// game:   { "seconds": 1.25 }                                             at once, and a few times a second meanwhile
///         { "thing": 0, "id": 42, "uuid": "8f0c…", "name": "Car", "flat": false }    once it is over, for each thing,
///         { "thing": 1, …, "name": "Wheel", "under": 0, "path": "Body/Wheel" }        also for those below, and then what of them moved:
///         { "thing": 0, "bone": "hips", "what": "turn", "values": "…" }   the numbers of all frames, four bytes each, as Base64; without "bone" of the thing itself;
///                                                                         with "steps": true for what moved in the world's fixed steps alone, as bodies do
///         { "times": "…", "steps": "…", "over": true }                    the seconds of the frames and of the last fixed step before each, and nothing more comes
///         { "wrong": "scene" }                                            the game is in another world, or "nowhere": none of the things is anywhere
/// </code>
/// Of a flat thing a place has two numbers, a turn one, in radians, and a size two; of any other they have three, four and three. What stood still the whole time is left out.
/// What moves in the fixed steps is at a frame's end where the last step left it, so its numbers are those of the steps' seconds; by the frames' it would go in jerks.
/// It is over too when the world is left, after <see cref="MostSeconds"/>, and once more is written down than the memory should hold.
/// </summary>
public sealed class MovementLive
{
    public const string Channel = "fluxion.movement";
    /// <summary>What is longer is no movement that a person makes keys of.</summary>
    public const int MostSeconds = 600;
    /// <summary>Of four bytes each.</summary>
    private const long MostNumbers = 40_000_000;
    private const double ToldEvery = 0.25;

    private readonly GameApplication _application;
    private WriteMovement? _writer;
    private SeeSteps? _steps;
    private GameWorld? _world;
    private double _told;

    internal MovementLive(GameApplication application)
    {
        _application = application;
        Live.On(Channel, Hear);
    }

    internal void Close()
    {
        Live.Off(Channel);
        End();
    }

    /// <summary>Between two frames. What was written down is sent too where the game has left the world meanwhile.</summary>
    internal void Update()
    {
        if (_writer is not { } writer) return;
        if (writer.Seconds >= MostSeconds || writer.Numbers > MostNumbers || _application.State?.World != _world) End();
        else if (writer.Seconds - _told >= ToldEvery) Tell(writer.Seconds);
    }

    /// <summary>By itself, as what is captured is made anew wherever its method begins: in each frame of every game otherwise.</summary>
    private void Tell(double seconds)
    {
        _told = seconds;
        Live.Send(Channel, json => json.WriteNumber("seconds", seconds));
    }

    // ---- From when to when

    private void Hear(JsonElement message)
    {
        if (message.TryGetProperty("end", out _)) End();
        else if (message.TryGetProperty("begin", out var things)) Begin(things, message.TryGetProperty("world", out var world) ? world.GetInt32() : 0);
    }

    private void Begin(JsonElement things, int number)
    {
        End();
        if (_application.State?.World is not { } world || number != 0 && number != world.Number)
        {
            Wrong("scene");
            return;
        }
        Entity[] wanted = [.. things.EnumerateArray().Select(named => Find(world, named)).Where(static entity => entity.IsAlive).DistinctBy(static entity => entity.Id)];
        var moved = new List<MovedThing>();
        foreach (var entity in wanted)
            if (!HangsFromAny(entity, wanted)) MovedThing.AddAll(moved, world, entity);
        if (moved.Count == 0)
        {
            Wrong("nowhere");
            return;
        }
        (_world, _writer, _steps) = (world, world.AddSystem(new WriteMovement(moved)), world.AddSystem(new SeeSteps(moved)));
        // Whoever asked knows by it that somebody hears them, also in a game that is held.
        Tell(0);
    }

    private static Entity Find(GameWorld world, JsonElement named) =>
        named.TryGetProperty("uuid", out var uuid) && Uuid.TryParse(uuid.GetString(), out var id) ? world.FindUuid(id) : world.EntityOf(new EntityId(named.GetProperty("id").GetUInt64()));

    /// <summary>It is written down with that already.</summary>
    private static bool HangsFromAny(Entity entity, Entity[] others)
    {
        for (var above = entity.Parent; above.IsAlive; above = above.Parent)
            if (Array.Exists(others, other => other.Id == above.Id)) return true;
        return false;
    }

    private void End()
    {
        if (_writer is not { } writer) return;
        if (_application.State?.World == _world)
        {
            _world!.RemoveSystem(writer);
            _world.RemoveSystem(_steps!);
        }
        (_writer, _steps, _world) = (null, null, null);
        for (var number = 0; number < writer.Things.Count; number++) Send(number, writer.Things[number]);
        Live.Send(Channel, json =>
        {
            Write(json, "times", writer.Times);
            Write(json, "steps", writer.Steps);
            json.WriteBoolean("over", true);
        });
    }

    // ---- What is said

    private static void Send(int number, MovedThing thing)
    {
        Live.Send(Channel, json =>
        {
            json.WriteNumber("thing", number);
            json.WriteNumber("id", thing.Id.Value);
            if (!thing.Uuid.IsNil) json.WriteString("uuid", thing.Uuid.ToString());
            json.WriteString("name", thing.Name);
            json.WriteBoolean("flat", thing.IsFlat);
            if (thing.Under is not { } under) return;
            json.WriteNumber("under", under);
            json.WriteString("path", thing.Path);
        });
        foreach (var (bone, what, line) in thing.Lines())
        {
            if (!line.HasMoved) continue;
            Live.Send(Channel, json =>
            {
                json.WriteNumber("thing", number);
                if (bone is not null) json.WriteString("bone", bone);
                json.WriteString("what", what);
                if (line.MovesInSteps) json.WriteBoolean("steps", true);
                Write(json, "values", line.Values);
            });
        }
    }

    private static void Write(Utf8JsonWriter json, string name, List<float> numbers) => json.WriteBase64String(name, MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(numbers)));

    private static void Wrong(string why) => Live.Send(Channel, json => json.WriteString("wrong", why));
}
