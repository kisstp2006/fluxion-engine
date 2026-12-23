// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Core.Messages;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>A script that hears <typeparamref name="TMessage"/> sent to its entity: connected for it when it starts,
/// by what Fluxion.Core.Generators writes, and let go when it stops.
/// <code>
/// public sealed class Door : Script, IHears&lt;Timer.Timeout&gt;, IHears&lt;Opened&gt;
/// {
///     public void OnMessage(in Timer.Timeout message) => Open = !Open;
///     public void OnMessage(in Opened message) => Speed = message.Speed;
/// }
/// </code></summary>
public interface IHears<TMessage> where TMessage : struct
{
    void OnMessage(in TMessage message);
}

/// <summary>One message type a script hears, connected to its entity; scripts keep theirs in a list through
/// <see cref="Next"/>.</summary>
internal abstract class ScriptHearing
{
    public ScriptHearing? Next;

    public abstract void Disconnect();
}

public sealed partial class Scripts
{
    private sealed class Hearing<TMessage> : ScriptHearing where TMessage : struct
    {
        private readonly Scripts _scripts;
        private readonly Script _script;
        private readonly IHears<TMessage> _hearer;
        private readonly MessageHandler<TMessage> _handler;

        public Hearing(Scripts scripts, Script script)
        {
            _scripts = scripts;
            _script = script;
            _hearer = (IHears<TMessage>)script;
            _handler = Hear;
            script.Entity.Connect(_handler);
        }

        private void Hear(Entity entity, in TMessage message)
        {
            if (_script.Stopped) return;
            try
            {
                _hearer.OnMessage(message);
            }
            catch (Exception failure)
            {
                _scripts.Fail(_script, "OnMessage", failure);
            }
        }

        public override void Disconnect()
        {
            if (_script.Entity.IsAlive) _script.Entity.Disconnect(_handler);
        }
    }

    /// <summary>Connects <paramref name="script"/>'s <see cref="IHears{TMessage}"/> to its entity: what the generated
    /// registration calls as the script starts.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Hear<TMessage>(Script script) where TMessage : struct
    {
        var scripts = script.Owner ?? throw new InvalidOperationException($"{script.GetType().Name} hears only while it is on an entity");
        script.Hearings = new Hearing<TMessage>(scripts, script) { Next = script.Hearings };
    }

    /// <summary>Lets go of what a stopping script hears; its entity, if it died, let go of everything already.</summary>
    private static void StopHearing(Script script)
    {
        for (var hearing = script.Hearings; hearing is not null; hearing = hearing.Next) hearing.Disconnect();
        script.Hearings = null;
    }
}
