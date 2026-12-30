// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Resources;

/// <summary>One hold on something that was loaded, which whoever has it lets go of once. Two on the same thing are equal, so that an owner needs
/// no more than one: for a plugin that keeps what it loads by numbers of its own rather than in a <see cref="ResourceManager"/>.</summary>
public abstract record ResourceHold
{
    public abstract void LetGo();
}

/// <summary>The resources held by one owner, such as a part of a scene, to let go of together: each once, however often the owner asked for it.</summary>
public sealed class HeldResources
{
    private readonly List<ResourceHold> _held = [];
    private readonly HashSet<ResourceHold> _known = [];

    private sealed record Hold<T>(ResourceManager Resources, Handle<T> Handle) : ResourceHold where T : class
    {
        public override void LetGo() => Resources.Release(Handle);
    }

    public bool IsEmpty => _held.Count == 0;

    /// <summary>Takes a hold over. One on what is held here already is let go of at once.</summary>
    public void Add(ResourceHold hold)
    {
        ArgumentNullException.ThrowIfNull(hold);
        if (_known.Add(hold)) _held.Add(hold);
        else hold.LetGo();
    }

    internal void Add<T>(ResourceManager resources, Handle<T> handle) where T : class => Add(new Hold<T>(resources, handle));

    /// <summary>Hands all of them over to <paramref name="other"/>.</summary>
    internal void MoveTo(HeldResources other)
    {
        foreach (var hold in _held) other.Add(hold);
        Forget();
    }

    /// <summary>Lets go of all of them: the last user of one frees it.</summary>
    public void LetGo()
    {
        // The last taken goes first: a model's parts before the model.
        for (var at = _held.Count - 1; at >= 0; at--) _held[at].LetGo();
        Forget();
    }

    private void Forget()
    {
        _held.Clear();
        _known.Clear();
    }

    /// <summary>Notes here what <paramref name="work"/> has <paramref name="resources"/> hold.</summary>
    public T While<T>(ResourceManager? resources, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var noting = new Noting(resources, this);
        return work();
    }

    /// <summary>Has what <paramref name="resources"/> hold noted by one owner until it is disposed of; by none where the owner is null.</summary>
    internal readonly struct Noting : IDisposable
    {
        private readonly ResourceManager? _resources;
        private readonly HeldResources? _outer;

        public Noting(ResourceManager? resources, HeldResources? owner)
        {
            if (resources is null) return;
            (_resources, _outer) = (resources, resources.Noting);
            resources.Noting = owner;
        }

        public void Dispose()
        {
            if (_resources is not null) _resources.Noting = _outer;
        }
    }
}
