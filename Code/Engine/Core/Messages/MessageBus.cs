// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Messages;

/// <summary>Called with each message of its type, in the order they were sent, and the entity it is about.</summary>
public delegate void MessageHandler<TMessage>(Entity entity, in TMessage message) where TMessage : struct;

/// <summary>Typed messages about entities: a hit taken, a trigger entered, a timer run out. Components tell each
/// other what happened instead of calling each other, and a component's signals are such messages, declared inside it:
/// <c>Timer.Timeout</c>, <c>Area2D.BodyEntered</c>. A message is held until the end of the system or engine pass that
/// sent it, then handed to every handler of its type and then to the connections of the entity it is about, a scene's last; what a
/// handler sends is delivered in the same round, so everything a system set off is heard before the next one runs.
/// Nothing is allocated once a type's queue has grown to what a frame sends.</summary>
public sealed class MessageBus
{
    /// <summary>Rounds of handlers sending messages that send messages, before it is taken for a loop.</summary>
    public const int MaxDeliveryRounds = 64;

    private abstract class Channel
    {
        public abstract void Deliver(GameWorld world);
        public abstract void Clear();
        public abstract void Forget(EntityId entity);
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
        [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
        public abstract void Swap(Scripting.CodeReload reload, MessageBus bus);
    }

    private sealed class Channel<TMessage> : Channel where TMessage : struct
    {
        /// <summary>Each message type's index into a world's channels, the same in every world.</summary>
        public static readonly int Index = Interlocked.Increment(ref _nextIndex) - 1;

        /// <summary>Replaced, never changed, so a handler may add or remove one while they are called.</summary>
        public MessageHandler<TMessage>[] Handlers = [];
        /// <summary>Each connected entity's own handlers, replaced the same way.</summary>
        public readonly Dictionary<EntityId, MessageHandler<TMessage>[]> Connections = [];
        /// <summary>Those called after the others, however early they were connected: what a scene connects.</summary>
        public readonly Dictionary<EntityId, MessageHandler<TMessage>[]> LastConnections = [];
        private readonly MessageBus _owner;
        private (EntityId Target, TMessage Message)[] _queued = new (EntityId, TMessage)[InitialCapacity];
        private (EntityId Target, TMessage Message)[] _delivering = new (EntityId, TMessage)[InitialCapacity];
        private int _queuedCount;

        public Channel(MessageBus owner) => _owner = owner;

        public void Queue(EntityId target, in TMessage message)
        {
            _owner._waiting = true;
            if (_queuedCount == _queued.Length) Array.Resize(ref _queued, _queued.Length * 2);
            _queued[_queuedCount++] = (target, message);
        }

        /// <summary>Hands the queued messages over, those queued meanwhile waiting for the next round.</summary>
        public override void Deliver(GameWorld world)
        {
            if (_queuedCount == 0) return;
            (_queued, _delivering) = (_delivering, _queued);
            var count = _queuedCount;
            _queuedCount = 0;
            foreach (var handler in Handlers)
                for (var position = 0; position < count; position++)
                    handler(new Entity(world, _delivering[position].Target), in _delivering[position].Message);
            if (Connections.Count + LastConnections.Count != 0)
                for (var position = 0; position < count; position++)
                {
                    ref readonly var queued = ref _delivering[position];
                    // Both are asked first: a handler may let the entity go, and with it all its connections.
                    var connected = Connections.GetValueOrDefault(queued.Target);
                    var last = LastConnections.GetValueOrDefault(queued.Target);
                    if (connected is not null) foreach (var handler in connected) handler(new Entity(world, queued.Target), in queued.Message);
                    if (last is not null) foreach (var handler in last) handler(new Entity(world, queued.Target), in queued.Message);
                }
            Array.Clear(_delivering, 0, count);
        }

        public override void Clear() => _queuedCount = 0;

        public override void Forget(EntityId entity)
        {
            Connections.Remove(entity);
            LastConnections.Remove(entity);
        }

        /// <summary>The handlers of a reload's older code made the newer's, but for a scene's, which are connected anew; a channel of an older message type
        /// moves to the newer type's, its waiting messages let go.</summary>
        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
        [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
        public override void Swap(Scripting.CodeReload reload, MessageBus bus)
        {
            if (!reload.IsPrevious(typeof(TMessage)))
            {
                Handlers = [.. Handlers.Select(handler => Remade(reload, handler)).OfType<MessageHandler<TMessage>>()];
                foreach (var (entity, connected) in Connections.ToArray())
                {
                    MessageHandler<TMessage>[] kept = [.. connected.Select(handler => Remade(reload, handler)).OfType<MessageHandler<TMessage>>()];
                    if (kept.Length == 0) Connections.Remove(entity);
                    else Connections[entity] = kept;
                }
                return;
            }
            bus.Drop(this, Index);
            if (reload.Newer(typeof(TMessage)) is not { } newer)
            {
                if (Handlers.Length + Connections.Count > 0) reload.Lose($"Message {typeof(TMessage).Name} does not exist in the new code. Its handlers were removed.");
                return;
            }
            var handlerType = typeof(MessageHandler<>).MakeGenericType(newer);
            foreach (var handler in Handlers)
                if (reload.RemakeHandler(handler, handlerType) is { } made) bus.HandleAny(newer, made);
            foreach (var (entity, connected) in Connections)
                foreach (var handler in connected)
                    if (reload.RemakeHandler(handler, handlerType) is { } made) bus.ConnectAny(newer, entity, made);
        }

        [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
        [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
        private static Delegate? Remade(Scripting.CodeReload reload, MessageHandler<TMessage> handler) =>
            reload.IsPrevious(handler.Method.DeclaringType!) || (handler.Target is { } target && reload.IsPrevious(target.GetType()))
                ? reload.RemakeHandler(handler, typeof(MessageHandler<TMessage>))
                : handler;
    }

    private const int InitialCapacity = 16;
    private static int _nextIndex;

    private Channel?[] _channels = new Channel?[InitialCapacity];
    private readonly List<Channel> _inUse = [];
    private readonly List<Channel> _connected = [];
    /// <summary>Whether anything was sent since the last delivery: most systems send nothing.</summary>
    private bool _waiting;

    /// <summary>Sends <paramref name="message"/> about <paramref name="entity"/>, delivered after the running
    /// system.</summary>
    public void Send<TMessage>(EntityId entity, in TMessage message) where TMessage : struct => ChannelOf<TMessage>().Queue(entity, message);

    /// <summary>Calls <paramref name="handler"/> with every message of its type from now on.</summary>
    public void Handle<TMessage>(MessageHandler<TMessage> handler) where TMessage : struct
    {
        ArgumentNullException.ThrowIfNull(handler);
        var channel = ChannelOf<TMessage>();
        channel.Handlers = [.. channel.Handlers, handler];
    }

    public bool StopHandling<TMessage>(MessageHandler<TMessage> handler) where TMessage : struct
    {
        var channel = ChannelOf<TMessage>();
        var at = Array.IndexOf(channel.Handlers, handler);
        if (at < 0) return false;
        channel.Handlers = [.. channel.Handlers.AsSpan(0, at), .. channel.Handlers.AsSpan(at + 1)];
        return true;
    }

    /// <summary>Calls <paramref name="handler"/> with every message of its type about <paramref name="entity"/>, after
    /// the handlers of every message: until it is disconnected, or the entity dies through the world's tree.</summary>
    public void Connect<TMessage>(EntityId entity, MessageHandler<TMessage> handler) where TMessage : struct
    {
        var channel = ChannelOf<TMessage>();
        Add(channel, channel.Connections, entity, handler);
    }

    /// <summary>As <see cref="Connect"/>, called after all that is connected so, as what a scene has called is.</summary>
    public void ConnectLast<TMessage>(EntityId entity, MessageHandler<TMessage> handler) where TMessage : struct
    {
        var channel = ChannelOf<TMessage>();
        Add(channel, channel.LastConnections, entity, handler);
    }

    public bool Disconnect<TMessage>(EntityId entity, MessageHandler<TMessage> handler) where TMessage : struct =>
        Remove(ChannelOf<TMessage>().Connections, entity, handler);

    public bool DisconnectLast<TMessage>(EntityId entity, MessageHandler<TMessage> handler) where TMessage : struct =>
        Remove(ChannelOf<TMessage>().LastConnections, entity, handler);

    private void Add<TMessage>(Channel channel, Dictionary<EntityId, MessageHandler<TMessage>[]> connections, EntityId entity, MessageHandler<TMessage> handler) where TMessage : struct
    {
        ArgumentNullException.ThrowIfNull(handler);
        if (connections.Count == 0 && !_connected.Contains(channel)) _connected.Add(channel);
        connections[entity] = connections.TryGetValue(entity, out var connected) ? [.. connected, handler] : [handler];
    }

    private static bool Remove<TMessage>(Dictionary<EntityId, MessageHandler<TMessage>[]> connections, EntityId entity, MessageHandler<TMessage> handler) where TMessage : struct
    {
        if (!connections.TryGetValue(entity, out var connected)) return false;
        var at = Array.IndexOf(connected, handler);
        if (at < 0) return false;
        if (connected.Length == 1) connections.Remove(entity);
        else connections[entity] = [.. connected.AsSpan(0, at), .. connected.AsSpan(at + 1)];
        return true;
    }

    /// <summary>A reload's newer code in place of the older in every channel.</summary>
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    internal void Swap(Scripting.CodeReload reload)
    {
        foreach (var channel in _channels.ToArray()) channel?.Swap(reload, this);
    }

    private void Drop(Channel channel, int index)
    {
        channel.Clear();
        _channels[index] = null;
        _inUse.Remove(channel);
        _connected.Remove(channel);
    }

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    private void HandleAny(Type message, Delegate handler) =>
        typeof(MessageBus).GetMethod(nameof(Handle))!.MakeGenericMethod(message).Invoke(this, [handler]);

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    private void ConnectAny(Type message, EntityId entity, Delegate handler) =>
        typeof(MessageBus).GetMethod(nameof(Connect))!.MakeGenericMethod(message).Invoke(this, [entity, handler]);

    /// <summary>Drops every connection of a dead entity.</summary>
    internal void Forget(EntityId entity)
    {
        foreach (var channel in _connected) channel.Forget(entity);
    }

    /// <summary>Delivers until nothing is waiting. Run by the schedule after every system.</summary>
    public void Deliver(GameWorld world)
    {
        for (var round = 0; round < MaxDeliveryRounds; round++)
        {
            if (!_waiting) return;
            _waiting = false;
            // Counted anew at each: a handler may send a message of a kind that was never sent before.
            for (var index = 0; index < _inUse.Count; index++) _inUse[index].Deliver(world);
        }
        throw new InvalidOperationException($"messages kept sending messages for {MaxDeliveryRounds} rounds: a handler answers itself");
    }

    /// <summary>Drops what is waiting: after a system failed, what it half did is not heard.</summary>
    public void Clear()
    {
        _waiting = false;
        foreach (var channel in _inUse) channel.Clear();
    }

    private Channel<TMessage> ChannelOf<TMessage>() where TMessage : struct
    {
        var index = Channel<TMessage>.Index;
        if (index >= _channels.Length) Array.Resize(ref _channels, Math.Max(index + 1, _channels.Length * 2));
        if (_channels[index] is Channel<TMessage> existing) return existing;
        var made = new Channel<TMessage>(this);
        _channels[index] = made;
        _inUse.Add(made);
        return made;
    }
}
