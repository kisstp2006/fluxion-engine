// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>A scene on its way in the background: what <see cref="Application.GameState.LoadSceneAsync"/> gives, for a
/// loading screen to show. The files the scene names are read on the loading threads, the application's
/// <see cref="Application.GameApplication.SceneReadiers"/> take in what they hold, a little a frame, and the state opens it in
/// the frame all of that is done.</summary>
public sealed class SceneLoading
{
    /// <summary>The part of the progress that is taking in the last of the files once they are read.</summary>
    private const float ReadyingShare = 0.1f;
    private const double DefaultReadyingMilliseconds = 8;

    private readonly GameWorld _world;
    private readonly GameFiles _files;
    private readonly ResourceManager _resources;
    private readonly EntityId _parent;
    private readonly byte[]? _scene;
    private readonly SceneFiles? _named;
    private readonly IReadOnlyList<ISceneReadier> _readiers;
    private float _readied;

    internal SceneLoading(GameWorld world, GameFiles files, ResourceManager resources, string path, EntityId parent, IReadOnlyList<ISceneReadier> readiers)
    {
        (_world, _files, _resources, _parent, Path, _readiers) = (world, files, resources, parent, path, readiers);
        try
        {
            _scene = files.ReadBytes(path);
            _named = new SceneFiles(_scene, files, resources, leavesLayers: true);
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    public string Path { get; }

    /// <summary>How long each frame may take in what has been read, for all the scenes on their way: longer opens a scene
    /// sooner, and shorter draws the loading screen more often.</summary>
    public static TimeSpan ReadyingTime { get; set; } = TimeSpan.FromMilliseconds(DefaultReadyingMilliseconds);

    /// <summary>How much of the scene's files is read and taken in, nought to one.</summary>
    public float Progress => Finished ? 1 : (_named?.Progress ?? 0) * (1 - ReadyingShare) + (FilesRead ? _readied * ReadyingShare : 0);

    /// <summary>The file a loading screen can say it waits for; null when all are read.</summary>
    public string? CurrentFile => Finished ? null : _named?.Current;

    /// <summary>Whether the scene is open, or could not be: <see cref="Error"/> says which.</summary>
    public bool Finished { get; private set; }

    /// <summary>Why the scene could not be opened; null for one that was, or is still on its way. A file of its that
    /// cannot be read does not stop it, as with <see cref="Application.GameState.LoadScene"/>.</summary>
    public string? Error { get; private set; }

    /// <summary>The roots the scene made; empty until it is open.</summary>
    public IReadOnlyList<Entity> Roots { get; private set; } = [];

    private bool FilesRead => Finished || _named!.Current is null;

    /// <summary>Takes in more of what has been read, for about <paramref name="time"/>; whether the scene only waits to be
    /// opened.</summary>
    internal bool Ready(TimeSpan time)
    {
        if (Finished) return true;
        // Asked first: what is read while the rest is taken in waits for the next frame.
        var contents = _named!.Contents;
        contents.AllRead = FilesRead;
        _readied = 1;
        foreach (var readier in _readiers) _readied = Math.Min(_readied, readier.Ready(contents, time));
        return contents.AllRead && _readied >= 1;
    }

    /// <summary>Opens the scene, its files read.</summary>
    internal void Open()
    {
        if (Finished) return;
        try
        {
            Roots = Scene.Load(_world, _scene, OptionsOf(_files, _resources, _parent, _readiers), Path);
            _named!.LetGo();
            Finished = true;
        }
        catch (Exception failure)
        {
            Fail(failure);
        }
    }

    /// <summary>How a game opens its scenes: the layers are made when a viewpoint is near.</summary>
    internal static SceneLoadOptions OptionsOf(GameFiles files, ResourceManager resources, EntityId parent, IReadOnlyList<ISceneReadier> readiers) =>
        new() { Files = files, Resources = resources, Parent = parent, LayersByDistance = true, Readiers = readiers };

    private void Fail(Exception failure)
    {
        Error = failure.Message;
        Finished = true;
        Log.Error(failure.Message.Contains(Path, StringComparison.Ordinal) ? failure.Message : $"{Path}: {failure.Message}");
    }
}
