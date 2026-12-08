// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Messages;

/// <summary>Called with each message of its type, in the order they were sent.</summary>
public delegate void MessageHandler<TMessage>(GameWorld world, Entity target, in TMessage message) where TMessage : struct;

/// <summary>Typed messages to entities: a hit, a trigger entered, an animation's event. Components tell each other
/// what happened instead of calling each other. A message is held until the end of the system or engine pass that
/// sent it, then handed to every handler of its type; what a handler sends is delivered in the same round, so
/// everything a system set off is heard before the next one runs. Nothing is allocated once a type's queue has
/// grown to what a frame sends.</summary>
public sealed class MessageBus
{
    /// <summary>Rounds of handlers sending messages that send messages, before it is taken for a loop.</summary>
    public const int MaxDeliveryRounds = 64;

    private abstract class Channel
    {
        public abstract void Deliver(GameWorld world);
        public abstract void Clear();
    }

    private sealed class Channel<TMessage> : Channel where TMessage : struct
    {
        /// <summary>Each message type's index into a world's channels, the same in every world.</summary>
        public static readonly int Index = Interlocked.Increment(ref _nextIndex) - 1;

        public readonly List<MessageHandler<TMessage>> Handlers = [];
        private readonly MessageBus _owner;
        private (Entity Target, TMessage Message)[] _queued = new (Entity, TMessage)[InitialCapacity];
        private (Entity Target, TMessage Message)[] _delivering = new (Entity, TMessage)[InitialCapacity];
        private int _queuedCount;

        public Channel(MessageBus owner) => _owner = owner;

        public void Queue(Entity target, in TMessage message)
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
                    handler(world, _delivering[position].Target, in _delivering[position].Message);
            Array.Clear(_delivering, 0, count);
        }

        public override void Clear() => _queuedCount = 0;
    }

    private const int InitialCapacity = 16;
    private static int _nextIndex;

    private Channel?[] _channels = new Channel?[InitialCapacity];
    private readonly List<Channel> _inUse = [];
    /// <summary>Whether anything was sent since the last delivery: most systems send nothing.</summary>
    private bool _waiting;

    /// <summary>Sends <paramref name="message"/> to <paramref name="target"/>, delivered after the running system.</summary>
    public void Send<TMessage>(Entity target, in TMessage message) where TMessage : struct => ChannelOf<TMessage>().Queue(target, message);

    /// <summary>Calls <paramref name="handler"/> with every message of its type from now on.</summary>
    public void Handle<TMessage>(MessageHandler<TMessage> handler) where TMessage : struct => ChannelOf<TMessage>().Handlers.Add(handler);

    public bool StopHandling<TMessage>(MessageHandler<TMessage> handler) where TMessage : struct => ChannelOf<TMessage>().Handlers.Remove(handler);

    /// <summary>Delivers until nothing is waiting. Run by the schedule after every system.</summary>
    public void Deliver(GameWorld world)
    {
        for (var round = 0; round < MaxDeliveryRounds; round++)
        {
            if (!_waiting) return;
            _waiting = false;
            foreach (var channel in _inUse) channel.Deliver(world);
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
