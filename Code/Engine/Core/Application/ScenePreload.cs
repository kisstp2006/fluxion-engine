// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Application;

/// <summary>The files of a scene got ready while another plays: what <see cref="GameApplication.Preload"/> gives. They are read
/// on the loading threads and taken in a little a frame, as with <see cref="GameState.LoadSceneAsync"/>, but the scene is not
/// opened: once <see cref="Finished"/>, it opens at once in whichever state loads it.</summary>
public sealed class ScenePreload
{
    private readonly SceneFiles? _named;
    private float _readied;

    internal ScenePreload(GameApplication application, string path)
    {
        Path = path;
        try
        {
            _named = new SceneFiles(application.Files.ReadBytes(path), application.Files, application.Resources);
        }
        catch (Exception failure)
        {
            (Error, Finished) = (failure.Message, true);
            Log.Error($"{path} is not made ready: {failure.Message}");
        }
    }

    public string Path { get; }

    /// <summary>How much of it is ready, nought to one: its files are half of it, and taking them in the other.</summary>
    public float Progress => Finished ? 1 : (_named!.Progress + (_named.Contents.AllRead ? _readied : 0)) / 2;

    /// <summary>Whether all of it is ready, or was let go, or its scene could not be read: <see cref="Error"/> says so.</summary>
    public bool Finished { get; private set; }

    /// <summary>Why the scene could not be read; null for one that was.</summary>
    public string? Error { get; }

    /// <summary>Keeps its files ready no longer: for a player who turned back at the door, and once the scene is open, which
    /// then holds what it uses itself. A file that nothing else uses goes from memory.</summary>
    public void LetGo()
    {
        _named?.LetGoOfAll();
        Finished = true;
    }

    /// <summary>Takes in more of what has been read, for about <paramref name="time"/>.</summary>
    internal void Update(IReadOnlyList<ISceneReadier> readiers, TimeSpan time)
    {
        var contents = _named!.Contents;
        contents.AllRead = _named.Current is null;
        _readied = 1;
        foreach (var readier in readiers) _readied = Math.Min(_readied, readier.Ready(contents, time));
        Finished = contents.AllRead && _readied >= 1;
    }
}
