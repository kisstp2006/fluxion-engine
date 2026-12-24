// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Threading;

namespace Fluxion.Core.Scenes;

/// <summary>The files of a layer on their way: first the scenes it is made of, read whole on a loading thread, and then what those
/// name, each as its kind is read. Nothing of it waits on the game's thread.</summary>
internal sealed class LayerFiles
{
    private readonly byte[] _text;
    private readonly GameFiles _files;
    private readonly ResourceManager? _resources;
    private readonly IReadOnlyList<ISceneReadier> _readiers;
    private readonly Task<Dictionary<string, byte[]>> _scenes;
    private SceneFiles? _named;

    public LayerFiles(byte[] text, GameFiles files, ResourceManager? resources, IReadOnlyList<ISceneReadier> readiers)
    {
        (_text, _files, _resources, _readiers) = (text, files, resources, readiers);
        _scenes = BackgroundWork.Run(() => Gather(text));
    }

    public float Progress => _named?.Progress ?? 0;

    /// <summary>The scenes the layer is made of, by the paths they are named by; empty until they are read.</summary>
    public Dictionary<string, byte[]> Scenes => _scenes.IsCompletedSuccessfully ? _scenes.Result : [];

    /// <summary>Goes on for about <paramref name="time"/>: whether all is read and taken in.</summary>
    public bool Ready(TimeSpan time)
    {
        if (!_scenes.IsCompleted) return false;
        if (_resources is null) return true;
        _named ??= new SceneFiles(_text, _files, _resources, leavesLayers: true, Scenes);
        var contents = _named.Contents;
        contents.AllRead = _named.Current is null;
        var share = 1f;
        foreach (var readier in _readiers) share = Math.Min(share, readier.Ready(contents, time));
        return contents.AllRead && share >= 1;
    }

    /// <summary>The layer holds what it uses by now, or is not wanted any more.</summary>
    public void LetGo() => _named?.LetGo(evenAlone: true);

    /// <summary>A file that cannot be read is left for the reader of the layer, which says what is wrong with it.</summary>
    private Dictionary<string, byte[]> Gather(byte[] text)
    {
        var found = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var waiting = new Queue<byte[]>([text]);
        while (waiting.TryDequeue(out var next))
            foreach (var path in ScenesIn(next))
            {
                if (found.ContainsKey(path) || !SceneFiles.IsScene(path, _files)) continue;
                if (!_files.TryReadBytes(path, out var scene)) continue;
                found[path] = scene;
                waiting.Enqueue(scene);
            }
        return found;
    }

    private static List<string> ScenesIn(byte[] text)
    {
        var paths = new List<string>();
        var json = new Utf8JsonReader(text, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var (names, isInLayer) = (false, false);
        try
        {
            while (json.Read())
            {
                if (names && json.TokenType == JsonTokenType.String) paths.Add(json.GetString()!);
                var isName = json.TokenType == JsonTokenType.PropertyName;
                if (isName && json.CurrentDepth == SceneFiles.ComponentDepth) isInLayer = json.ValueTextEquals(Scene.LayerKey);
                names = isName && (json.ValueTextEquals(Scene.InstanceKey) || isInLayer && json.ValueTextEquals(Scene.LayerSceneKey));
            }
        }
        catch (JsonException)
        {
        }
        return paths;
    }
}
