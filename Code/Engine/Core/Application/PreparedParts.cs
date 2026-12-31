// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;
using Fluxion.Core.Threading;

namespace Fluxion.Core.Application;

/// <summary>
/// What a game makes on other threads while its window and its graphics device open, which take most of a second: a plugin begins
/// a part here (<see cref="Plugins.GamePlugin.Prepare"/>), and takes it where it would have made it.
/// <code>
/// public override void Prepare(PreparedParts parts) => parts.Begin(() => new SoundDevice());
///
/// // Where the service is made, whether the part was begun or not:
/// _device = application.Prepared.Take&lt;SoundDevice&gt;() ?? new SoundDevice();
/// </code></summary>
public sealed class PreparedParts : IDisposable
{
    /// <summary>Each part on its way, by its type, and what lets go of it once it is made.</summary>
    private readonly ConcurrentDictionary<Type, (Task Part, Action LetGo)> _begun = [];

    /// <summary>Whether the game is played as time goes by, and heard: not one that runs in fixed steps, or that a film is made of.</summary>
    public bool PlaysSound { get; init; }

    /// <summary>Begins to make the part of this type.</summary>
    public void Begin<TPart>(Func<TPart> make) where TPart : class
    {
        var making = BackgroundWork.Run(make);
        // What went wrong with a part that nobody wants is nobody's to hear.
        _begun[typeof(TPart)] = (making, () => making.ContinueWith(static made => { if (made.Exception is null) (made.Result as IDisposable)?.Dispose(); }, TaskScheduler.Default));
    }

    /// <summary>Begins with work whose outcome stays where it is done, as a table that is worked out once.</summary>
    public void Begin(Action work) => BackgroundWork.Run(work);

    /// <summary>The part, once it is made, which is its asker's from now on; null where nobody began it. What went wrong with it is thrown here.</summary>
    public TPart? Take<TPart>() where TPart : class =>
        _begun.TryRemove(typeof(TPart), out var begun) ? ((Task<TPart>)begun.Part).GetAwaiter().GetResult() : null;

    /// <summary>Lets go of the parts that nobody took, each as soon as it is made.</summary>
    public void Dispose()
    {
        foreach (var part in _begun.Keys)
            if (_begun.TryRemove(part, out var begun)) begun.LetGo();
    }
}
