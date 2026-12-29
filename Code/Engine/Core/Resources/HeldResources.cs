// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Resources;

/// <summary>The resources held by one owner, such as a part of a scene, to let go of together.</summary>
public sealed class HeldResources
{
    private readonly List<Action> _letGo = [];

    public bool IsEmpty => _letGo.Count == 0;

    internal void Add<T>(ResourceManager resources, Handle<T> handle) where T : class => _letGo.Add(() => resources.Release(handle));

    /// <summary>Lets go of all of them, once each time they were held: the last user of one frees it.</summary>
    public void LetGo()
    {
        // The last taken goes first: a model's parts before the model.
        for (var at = _letGo.Count - 1; at >= 0; at--) _letGo[at]();
        _letGo.Clear();
    }

    /// <summary>Notes here what <paramref name="work"/> has <paramref name="resources"/> hold.</summary>
    public T While<T>(ResourceManager? resources, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (resources is null) return work();
        var outer = resources.Noting;
        resources.Noting = this;
        try
        {
            return work();
        }
        finally
        {
            resources.Noting = outer;
        }
    }
}
