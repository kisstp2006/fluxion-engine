// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;
using GameEntity = Fluxion.Core.World.Entity;

namespace Fluxion.Core.Scenes;

/// <summary>What the scenes of a world have called when an entity sends a message, with no code between: a button that opens a
/// door, a timer that plays a sound. An entity's object in a scene lists it under <c>connections</c>:
/// <code>
/// { "uuid": "…", "name": "Button", "TouchButton": {},
///   "connections": [
///     { "on": "TouchButton.Pressed", "to": "…", "call": "Game.Door.Open",
///       "with": { "speed": 2, "who": { "sender": true }, "at": { "from": "Position" } }, "once": true, "later": true } ] }
/// </code>
/// <c>on</c> is a message by its name in the scripting API, heard on this entity. <c>to</c> is the entity that is called: left
/// out, this one. <c>call</c> is one of its parts, by the name a scene gives it, and a method of it: one of a script's marked
/// <see cref="ConnectableAttribute"/>, one of a component's in the scripting API, or <c>Entity.Despawn</c> and the others an entity
/// itself has. Both may be named by a file that has them, as a graph: <c>uid://….Opened</c>. <c>with</c> gives the method what it
/// takes, by the names of its parameters: a value, a field of the message (<c>from</c>), or the entity that sent it
/// (<c>sender</c>); what is left out has the method's default. <c>once</c> has the row gone before it is called, from a game saved
/// after it too. <c>later</c> has it called at the frame's end.
/// <para>Rows are called in their order, after what code has connected. The entity that is called is sought at each call, so
/// what comes later or comes and goes is found. A script that has not started is called once it has. A row that names what is not
/// there is kept as it is written, does nothing, and is said once with its place. An instance's list stands in place of the one its
/// own scene gives it.</para></summary>
public sealed unsafe class SceneConnections : WorldModule
{
    /// <summary>Calls put off, each with a copy of its message; the memory is used again.</summary>
    private sealed class CallQueue
    {
        private const int FirstCalls = 16, FirstBytes = 256, Alignment = 16;

        private (ConnectionRow Row, ConnectionCall Call, EntityId Target, int Message)[] _calls = [];
        private byte[] _messages = [];
        /// <summary>What was called last, whose memory is used again.</summary>
        private (ConnectionRow Row, ConnectionCall Call, EntityId Target, int Message)[] _spareCalls = [];
        private byte[] _spareMessages = [];
        private int _count, _used;

        public int Count => _count;

        public void Add(ConnectionRow row, ConnectionCall call, EntityId target, void* message)
        {
            if (_count == _calls.Length) Array.Resize(ref _calls, Math.Max(_count * 2, FirstCalls));
            if (_used + call.MessageSize > _messages.Length)
            {
                var larger = GC.AllocateUninitializedArray<byte>(Math.Max(Math.Max(_messages.Length * 2, FirstBytes), _used + call.MessageSize), pinned: true);
                _messages.AsSpan(0, _used).CopyTo(larger);
                _messages = larger;
            }
            new ReadOnlySpan<byte>(message, call.MessageSize).CopyTo(_messages.AsSpan(_used));
            _calls[_count++] = (row, call, target, _used);
            _used = (_used + call.MessageSize + Alignment - 1) / Alignment * Alignment;
        }

        /// <summary>Calls each that waits now. What is put off meanwhile waits for the next time: a call may have put another
        /// script in the place of the one that is waited for.</summary>
        public void Run(SceneConnections connections)
        {
            var (calls, messages, count) = (_calls, _messages, _count);
            (_calls, _messages, _spareCalls, _spareMessages) = (_spareCalls, _spareMessages, [], []);
            (_count, _used) = (0, 0);
            for (var index = 0; index < count; index++)
            {
                var (row, call, target, at) = calls[index];
                connections.CallAgain(row, call, target, messages.Length == 0 ? null : (byte*)Marshal.UnsafeAddrOfPinnedArrayElement(messages, at));
            }
            GC.KeepAlive(messages);
            Array.Clear(calls, 0, count);
            (_spareCalls, _spareMessages) = (calls, messages);
        }

        public void Clear()
        {
            Array.Clear(_calls, 0, _count);
            (_count, _used) = (0, 0);
        }
    }

    private readonly Dictionary<EntityId, List<ConnectionRow>> _byEntity = [];
    private readonly ConnectionNames _names = new();

    /// <summary>What finds the messages and methods that rows name by a file, <c>uid://….Opened</c>; null where nothing here does.</summary>
    public IPartByAsset? Files
    {
        get => _names.Files;
        set
        {
            _names.Files = value;
            FindFilesAgain();
        }
    }

    /// <summary>What waits for the frame's end, and for the script it calls to start.</summary>
    private readonly CallQueue _later = new(), _waiting = new();

    protected override void Initialize() { }

    /// <summary>What <paramref name="entity"/>'s messages have called, in order. A row that cannot be read is not among them.</summary>
    public IReadOnlyList<SceneConnection> Of(GameEntity entity) =>
        _byEntity.TryGetValue(entity.Id, out var rows) && entity.IsAlive ? [.. rows.Where(static row => row.Says is not null).Select(Seen)] : [];

    /// <summary>Adds a connection behind those the entity has, as a scene would. What is wrong with it is logged, and it is
    /// kept.</summary>
    public void Add(GameEntity entity, SceneConnection connection)
    {
        if (!entity.IsAlive) throw new InvalidOperationException($"{entity} is not alive to send anything");
        var row = new ConnectionRow(entity.Id, connection, $"{entity}'s connections");
        Add(row);
        if (row.Fault is { } fault) Log.Warning($"{row.Place}/{fault.Key}: {fault.Message}");
    }

    /// <summary>Takes away the first connection of the entity that says the same; false when none does.</summary>
    public bool Remove(GameEntity entity, SceneConnection connection)
    {
        if (!_byEntity.TryGetValue(entity.Id, out var rows)) return false;
        var row = rows.Find(row => row.Says is not null && Seen(row) == connection);
        if (row is null) return false;
        Drop(row);
        return true;
    }

    /// <summary>A row as the world sees it: with the UUIDs its entities have here, which are others inside an instance.</summary>
    private SceneConnection Seen(ConnectionRow row)
    {
        var says = row.Says! with { With = row.WithIn(World) };
        return says.To is { IsNil: false } to && row.Find(to, World) is { IsNone: false } found ? says with { To = World.Tree.UuidOrNew(found) } : says;
    }

    // ---- What a scene is read and written with ------------------------------------------------------

    /// <summary>Takes a row and binds what it names, unless something was wrong with it already.</summary>
    internal void Add(ConnectionRow row, bool isBound = true)
    {
        ref var rows = ref CollectionsMarshal.GetValueRefOrAddDefault(_byEntity, row.Sender, out _);
        (rows ??= []).Add(row);
        World.Tree.Connected(row.Sender);
        if (isBound) Bind(row);
    }

    /// <summary>Lets go of all an entity's rows.</summary>
    internal void Clear(EntityId entity)
    {
        if (!_byEntity.Remove(entity, out var rows)) return;
        foreach (var row in rows) Unbind(row);
    }

    /// <summary>The entity is dead, and its messages are let go of already.</summary>
    internal void Forget(EntityId entity) => _byEntity.Remove(entity);

    internal IReadOnlyList<ConnectionRow> RowsOf(EntityId entity) => _byEntity.GetValueOrDefault(entity) ?? [];

    private void Bind(ConnectionRow row)
    {
        if (row.Says is not { } says) return;
        row.IsSaid = false;
        row.Fault = null;
        if (ConnectionCall.Of(says, _names, out var wrong) is not { } call)
        {
            row.Fault = (wrong.Key, wrong.Message, SceneProblemKind.UnknownCall);
            return;
        }
        row.Connected = call.Message.Event.ConnectLast(World.EntityOf(row.Sender), message => Hear(row, message));
        if (row.Connected is null) row.Fault = (ConnectionRow.OnKey, $"{says.On} holds what only code can take, and nothing here hears it", SceneProblemKind.UnknownCall);
        else row.Call = call;
    }

    /// <summary>Finds again what rows name by a file, one of which was read anew, and says what is not there any more.</summary>
    public void FindFilesAgain()
    {
        _names.Forget();
        foreach (var rows in _byEntity.Values)
        {
            // All rows of an entity, so that they go on being called in their order.
            if (!rows.Exists(static row => row.Says is { } says && (ConnectionNames.IsInFile(says.On) || ConnectionNames.IsInFile(says.Call)))) continue;
            foreach (var row in rows) Unbind(row);
            BindAgain(rows);
        }
    }

    private void BindAgain(List<ConnectionRow> rows)
    {
        foreach (var row in rows)
        {
            Bind(row);
            if (row is { Says: not null, Fault: { } fault }) Log.Warning($"{row.Place}/{fault.Key}: {fault.Message}");
        }
    }

    private void Unbind(ConnectionRow row)
    {
        if (row is { Connected: { } connected, Call: { } call }) call.Message.Event.DisconnectLast(World.EntityOf(row.Sender), connected);
        (row.Connected, row.Call) = (null, null);
    }

    private void Drop(ConnectionRow row)
    {
        Unbind(row);
        if (!_byEntity.TryGetValue(row.Sender, out var rows)) return;
        rows.Remove(row);
        if (rows.Count == 0) _byEntity.Remove(row.Sender);
    }

    // ---- Calls --------------------------------------------------------------------------------------

    private void Hear(ConnectionRow row, void* message)
    {
        if (row is not { Call: { } call, Says: { } says }) return;
        var target = TargetOf(row, says);
        if (!Finds(row, call, target, out var script)) return;
        if (says.Once) Drop(row);
        if (says.Later) _later.Add(row, call, target, message);
        else if (script is { Started: false })
        {
            _waiting.Add(row, call, target, message);
            script.Owner!.WhenStarted = RunWaiting;
        }
        else Run(row, call, target, script, (byte*)message);
    }

    private void RunWaiting() => _waiting.Run(this);

    /// <summary>A call that was put off: what it calls may be gone by now.</summary>
    private void CallAgain(ConnectionRow row, ConnectionCall call, EntityId target, byte* message)
    {
        if (!World.Entities.IsAlive(target) || !Finds(row, call, target, out var script)) return;
        if (script is not { Started: false }) Run(row, call, target, script, message);
        else
        {
            _waiting.Add(row, call, target, message);
            script.Owner!.WhenStarted = RunWaiting;
        }
    }

    private EntityId TargetOf(ConnectionRow row, SceneConnection says)
    {
        if (says.To is not { } to) return row.Sender;
        if (row.Target.IsNone || !World.Entities.IsAlive(row.Target)) row.Target = row.Find(to, World);
        return row.Target;
    }

    /// <summary>Whether the entity has what is called, with the script it is a method of; said once where not.</summary>
    private bool Finds(ConnectionRow row, ConnectionCall call, EntityId target, out Script? script)
    {
        script = null;
        var method = call.Method;
        if (target.IsNone)
        {
            SayOnce(row, ConnectionRow.ToKey, row.Says!.To is { IsNil: false } to ? $"no entity here has the UUID {to}" : "the entity it called was deleted");
            return false;
        }
        if (method.Script is not null || method.InFile is not null)
        {
            script = method.InFile is { } inFile ? inFile.On(World.EntityOf(target))
                : World.TryGetModule<Scripts>(out var scripts) ? scripts.Find(target, method.Script!) : null;
            if (script is not null) return true;
        }
        else if (method.Component is not { } component || component.Find(target.Value) != 0) return true;
        SayOnce(row, ConnectionRow.CallKey, $"{World.EntityOf(target)} has no {method.Part}");
        return false;
    }

    private static void SayOnce(ConnectionRow row, string key, string what)
    {
        if (row.IsSaid) return;
        row.IsSaid = true;
        Log.Warning($"{row.Place}/{key}: {what}, and {row.Says!.Call} is not called");
    }

    private void Run(ConnectionRow row, ConnectionCall call, EntityId target, Script? script, byte* message)
    {
        try
        {
            call.Run(row, World, target, script, message);
        }
        catch (Exception failure)
        {
            if (script is not null) script.Owner!.Fail(script, call.Method.Name, failure);
            else Log.Error($"{row.Place}: {row.Says!.Call} on {World.EntityOf(target)} threw {failure.GetType().Name}: {failure.Message}");
        }
    }

    protected internal override void OnFrameEnd()
    {
        if (_later.Count > 0) _later.Run(this);
    }

    // ---- A reload of the game's code -----------------------------------------------------------------

    /// <summary>Lets go of the older code before a newer takes its place.</summary>
    [RequiresUnreferencedCode(CodeReload.Why)]
    [RequiresDynamicCode(CodeReload.Why)]
    internal void LetGoOfCode(CodeReload reload)
    {
        foreach (var rows in _byEntity.Values)
            foreach (var row in rows) Unbind(row);
        _names.Forget();
        if (_later.Count + _waiting.Count > 0) reload.Lose($"{_later.Count + _waiting.Count} calls of a scene's connections that waited are let go");
        _later.Clear();
        _waiting.Clear();
    }

    /// <summary>Finds everything again by its name in the newer code, and says what is not there any more.</summary>
    internal void BindAgain()
    {
        foreach (var rows in _byEntity.Values) BindAgain(rows);
    }
}

/// <summary>An entity's connections in a scene, under <c>connections</c>.</summary>
internal sealed class ConnectionsInScenes() : SceneBeside(Scene.ConnectionsKey)
{
    public override void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json) => reader.ReadConnections(entity, ref json);

    public override void Write(SceneWriter writer, EntityId entity)
    {
        if (!writer.World.TryGetModule<SceneConnections>(out var connections) || connections.RowsOf(entity) is not { Count: > 0 } rows) return;
        writer.Json.WriteStartArray(Key);
        foreach (var row in rows) row.Write(writer);
        writer.Json.WriteEndArray();
    }

    public override void TakeOff(GameWorld world, EntityId entity)
    {
        if (world.TryGetModule<SceneConnections>(out var connections)) connections.Clear(entity);
    }
}
