// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Core.Scenes;

/// <summary>The files a scene names - models, materials, animations, whatever <see cref="ResourceManager.AddKind{T}"/> was
/// told of - and those of the scenes it is made of, on their way on the loading threads. A scene opened when all are here
/// reads nothing itself; one by one, as its entities ask for them, they would be read on a single core.</summary>
internal sealed class SceneFiles
{
    private readonly ResourceManager _resources;
    private readonly List<ResourceManager.LoadingFile> _loading = [];
    private readonly SceneNames _names;
    private int _read;

    /// <param name="leavesLayers">Passes over the layers a game makes only when it is near.</param>
    public SceneFiles(ReadOnlySpan<byte> scene, GameFiles files, ResourceManager resources, bool leavesLayers = false)
    {
        (_resources, _names) = (resources, new SceneNames(files, leavesLayers, Start));
        _names.Find(scene);
        Contents = ContentsOf(_names);
    }

    /// <summary>Begins to load what was found in a scene already.</summary>
    public SceneFiles(SceneNames names, ResourceManager resources)
    {
        (_resources, _names) = (resources, names);
        foreach (var (name, component) in names.ToLoad) Start(name, component);
        Contents = ContentsOf(names);
    }

    /// <summary>What the scene is seen to hold, for those that take it in before it opens.</summary>
    public SceneContents Contents { get; }

    /// <summary>The scenes it is made of, by the paths they are named by.</summary>
    public IReadOnlyDictionary<string, byte[]> Scenes => _names.Scenes;

    /// <summary>How much of them is read, nought to one.</summary>
    public float Progress => _loading.Count == 0 ? 1 : (float)_loading.Count(static file => file.Finished) / _loading.Count;

    /// <summary>The first that is still being read; null when all are.</summary>
    public string? Current
    {
        get
        {
            while (_read < _loading.Count && _loading[_read].Finished) _read++;
            return _read < _loading.Count ? _loading[_read].Path : null;
        }
    }

    /// <summary>Has the <paramref name="readiers"/> take in more of what is read, for about <paramref name="time"/>: how much of that
    /// is in. All of it is once <see cref="SceneContents.AllRead"/> is true too.</summary>
    public float Ready(IReadOnlyList<ISceneReadier> readiers, TimeSpan time)
    {
        // Asked first: what is read while the rest is taken in waits for the next frame.
        Contents.AllRead = Current is null;
        var share = 1f;
        foreach (var readier in readiers) share = Math.Min(share, readier.Ready(Contents, time));
        return share;
    }

    /// <summary>Waits for all of them, reading on this thread too.</summary>
    public void Finish()
    {
        foreach (var file in _loading) file.FinishNow();
    }

    /// <summary>The scene is open: what was held for it is <paramref name="owner"/>'s from now on, as what the scene names may be asked for later.</summary>
    public void HandTo(HeldResources owner)
    {
        foreach (var file in _loading) file.HandTo(owner);
        Contents.LetGo();
    }

    /// <summary>The scene is not waited for any more: what was held for it is let go, and goes where nothing else uses it.</summary>
    public void LetGo()
    {
        foreach (var file in _loading) file.LetGo();
        Contents.LetGo();
    }

    private void Start(string name, string component)
    {
        if (_resources.LoadFile(name, component) is { } loading) _loading.Add(loading);
    }

    private SceneContents ContentsOf(SceneNames names)
    {
        var contents = new SceneContents(_resources);
        foreach (var name in names.All) contents.AddFile(name);
        foreach (var component in names.Components) contents.AddComponent(component);
        return contents;
    }
}
