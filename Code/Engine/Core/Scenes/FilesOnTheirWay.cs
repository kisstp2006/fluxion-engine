// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;

namespace Fluxion.Core.Scenes;

/// <summary>The files of a scene or of one of its layers on their way: first the scenes it is made of, read whole on a loading thread,
/// and then what those name, each as its kind is read. Nothing of it waits on the game's thread.</summary>
internal sealed class FilesOnTheirWay
{
    private readonly ResourceManager? _resources;
    private readonly IReadOnlyList<ISceneReadier> _readiers;
    private readonly Task<SceneNames>? _names;
    private SceneFiles? _named;
    private float _readied;

    /// <param name="isLayer">Whether <paramref name="text"/> is a layer's own, whose first entity is the layer.</param>
    public FilesOnTheirWay(byte[] text, GameFiles files, ResourceManager? resources, IReadOnlyList<ISceneReadier> readiers, bool isLayer, bool leavesLayers)
    {
        (_resources, _readiers) = (resources, readiers);
        _names = BackgroundWork.Run(() =>
        {
            var names = new SceneNames(files, leavesLayers);
            names.Find(text, keepsFirst: isLayer);
            return names;
        });
    }

    /// <summary>Files whose names are known already.</summary>
    public FilesOnTheirWay(SceneFiles named, IReadOnlyList<ISceneReadier> readiers) => (_named, _readiers) = (named, readiers);

    /// <summary>How much of them is read, nought to one.</summary>
    public float Progress => _named?.Progress ?? 0;

    /// <summary>How much of them the readiers have taken in, nought to one; nought until all are read.</summary>
    public float Readied => _named is { Contents.AllRead: true } ? _readied : 0;

    /// <summary>The file it waits for; null while it is not known which there are, and when all are read.</summary>
    public string? Current => _named?.Current;

    /// <summary>The scenes it is made of, by the paths they are named by; null until they are read.</summary>
    public IReadOnlyDictionary<string, byte[]>? Scenes => _named?.Scenes ?? (_names is { IsCompletedSuccessfully: true } ? _names.Result.Scenes : null);

    /// <summary>Goes on for about <paramref name="time"/>: whether all is read and taken in.</summary>
    public bool Ready(TimeSpan time)
    {
        if (_names is { IsCompleted: false }) return false;
        if (!Begin()) return true;
        _readied = _named!.Ready(_readiers, time);
        return _readied >= 1 && _named.Contents.AllRead;
    }

    /// <summary>Waits until all of them are read, reading on this thread too.</summary>
    public void Finish()
    {
        if (Begin()) _named!.Finish();
    }

    /// <summary>What was held for it is let go: it holds what it uses by now, or is not wanted any more.</summary>
    /// <param name="onlyIfShared">Keeps what nothing else holds, which was asked for by the scene all the same.</param>
    public void LetGo(bool onlyIfShared = false)
    {
        if (onlyIfShared) _named?.LetGo();
        else _named?.LetGoOfAll();
    }

    /// <summary>Has the files read that the text names; false where nothing loads any.</summary>
    private bool Begin()
    {
        if (_named is null && _names!.GetAwaiter().GetResult() is var names && _resources is not null) _named = new SceneFiles(names, _resources);
        return _named is not null;
    }
}
