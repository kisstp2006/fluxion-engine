// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;

namespace Fluxion.Core.Scenes;

/// <summary>What is known of a scene before it opens, for an <see cref="ISceneReadier"/>: its files' resources that have
/// been read, and the names in it.</summary>
public sealed class SceneContents
{
    private readonly ResourceManager _resources;
    private readonly HashSet<string> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _components = new(StringComparer.Ordinal);
    private Action? _letGo;

    internal SceneContents(ResourceManager resources) => _resources = resources;

    /// <summary>The resources of type <typeparamref name="T"/> that are files the scene names, or parts of them, and are
    /// here by now.</summary>
    public IEnumerable<T> Loaded<T>() where T : class => _resources.LoadedFrom<T>(_files);

    /// <summary>Whether every file of the scene has been read, or could not be: until then more may come.</summary>
    public bool AllRead { get; internal set; } = true;

    /// <summary>Whether an entity of the scene, or of a scene it is made of, has the component of that name in the
    /// file.</summary>
    public bool Has(string component) => _components.Contains(component);

    /// <summary>Has <paramref name="letGo"/> called once the scene is open, or is not waited for any more: for a readier that holds something meanwhile. What the scene
    /// uses it may take hold of in its first frame only.</summary>
    public void WhenLetGo(Action letGo) => _letGo += letGo;

    internal void LetGo() => Interlocked.Exchange(ref _letGo, null)?.Invoke();

    internal void AddFile(string name) => _files.Add(_resources.KeyOf(name));

    internal void AddComponent(string name) => _components.Add(name);
}
