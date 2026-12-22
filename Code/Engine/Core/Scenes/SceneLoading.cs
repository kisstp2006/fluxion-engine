// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>A scene on its way in the background: what <see cref="Application.GameState.LoadSceneAsync"/> gives, for a
/// loading screen to show. The files the scene names are read on the loading threads, and the state opens it in the frame
/// they are all here.</summary>
public sealed class SceneLoading
{
    private readonly GameWorld _world;
    private readonly GameFiles _files;
    private readonly ResourceManager _resources;
    private readonly EntityId _parent;
    private readonly byte[]? _scene;
    private readonly SceneFiles? _named;

    internal SceneLoading(GameWorld world, GameFiles files, ResourceManager resources, string path, EntityId parent)
    {
        (_world, _files, _resources, _parent, Path) = (world, files, resources, parent, path);
        try
        {
            _scene = files.ReadBytes(path);
            _named = new SceneFiles(_scene, files, resources);
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    public string Path { get; }

    /// <summary>How much of the scene's files is read, nought to one.</summary>
    public float Progress => Finished ? 1 : _named?.Progress ?? 0;

    /// <summary>The file a loading screen can say it waits for; null when all are read.</summary>
    public string? CurrentFile => Finished ? null : _named?.Current;

    /// <summary>Whether the scene is open, or could not be: <see cref="Error"/> says which.</summary>
    public bool Finished { get; private set; }

    /// <summary>Why the scene could not be opened; null for one that was, or is still on its way. A file of its that
    /// cannot be read does not stop it, as with <see cref="Application.GameState.LoadScene"/>.</summary>
    public string? Error { get; private set; }

    /// <summary>The roots the scene made; empty until it is open.</summary>
    public IReadOnlyList<Entity> Roots { get; private set; } = [];

    /// <summary>Whether it only waits to be opened.</summary>
    internal bool FilesRead => Finished || _named!.Current is null;

    /// <summary>Opens the scene, its files read.</summary>
    internal void Open()
    {
        if (Finished) return;
        try
        {
            Roots = Scene.Load(_world, _scene, new SceneLoadOptions { Files = _files, Resources = _resources, Parent = _parent }, Path);
            _named!.LetGo();
            Finished = true;
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    private void Fail(Exception failure)
    {
        Error = failure.Message;
        Finished = true;
        Log.Error(failure.Message.Contains(Path, StringComparison.Ordinal) ? failure.Message : $"{Path}: {failure.Message}");
    }
}
