// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Core.Scenes;

/// <summary>The files a scene names - models, materials, animations, whatever <see cref="ResourceManager.AddKind{T}"/> was
/// told of - and those of the scenes it is made of, on their way on the loading threads. A scene opened when all are here
/// reads nothing itself; one by one, as its entities ask for them, they would be read on a single core.</summary>
internal sealed class SceneFiles
{
    /// <summary>How deep in a scene's JSON an entity's components are named: in the file, its list of entities and the
    /// entity.</summary>
    public const int ComponentDepth = 3;

    private readonly GameFiles _files;
    private readonly ResourceManager _resources;
    private readonly HashSet<string> _named = new(StringComparer.Ordinal);
    private readonly List<ResourceManager.LoadingFile> _loading = [];
    private readonly bool _leavesLayers;
    private readonly Dictionary<string, byte[]>? _scenes;
    private int _read;

    /// <param name="leavesLayers">Passes over the layers a game makes only when it is near.</param>
    /// <param name="layerScenes">The scenes a layer is made of, read already: <paramref name="scene"/> is then the layer's own text, whose
    /// first entity is the layer and is not passed over.</param>
    public SceneFiles(ReadOnlySpan<byte> scene, GameFiles files, ResourceManager resources, bool leavesLayers = false, Dictionary<string, byte[]>? layerScenes = null)
    {
        (_files, _resources, Contents, _leavesLayers, _scenes) = (files, resources, new SceneContents(resources), leavesLayers, layerScenes);
        Find(scene, keepsFirst: layerScenes is not null);
    }

    /// <summary>What the scene is seen to hold, for those that take it in before it opens.</summary>
    public SceneContents Contents { get; }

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

    /// <summary>Waits for all of them, reading on this thread too.</summary>
    public void Finish()
    {
        foreach (var file in _loading) file.FinishNow();
    }

    /// <summary>The scene holds what it uses by now: what was held for it is let go.</summary>
    public void LetGo()
    {
        foreach (var file in _loading) file.LetGo(onlyIfShared: true);
    }

    /// <summary>The scene is not waited for any more: what was held for it is let go, and goes where nothing else uses it.</summary>
    public void LetGoOfAll()
    {
        foreach (var file in _loading) file.LetGo(onlyIfShared: false);
    }

    /// <summary>Starts reading every file a string in <paramref name="scene"/> names. JSON that is not whole is left for
    /// the reader of the scene, which says what is wrong with it.</summary>
    private void Find(ReadOnlySpan<byte> scene, bool keepsFirst = false)
    {
        var json = new Utf8JsonReader(scene, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var (isInstance, isInLayer) = (false, false);
        try
        {
            var mayLeave = _leavesLayers && LayerText.IsIn(scene);
            while (json.Read())
            {
                if (mayLeave && json.TokenType == JsonTokenType.StartObject && json.CurrentDepth == ComponentDepth - 1)
                {
                    if (!keepsFirst && LayerText.Of(json).IsLeftOut) json.Skip();
                    keepsFirst = false;
                }
                if (json.TokenType == JsonTokenType.String && NamesFile(json.ValueSpan)) Start(json.GetString()!, isInstance);
                var isName = json.TokenType == JsonTokenType.PropertyName;
                isInstance = isName && (json.ValueTextEquals(Scene.InstanceKey) || isInLayer && json.ValueTextEquals(Scene.LayerSceneKey));
                if (!isName || json.CurrentDepth != ComponentDepth) continue;
                isInLayer = json.ValueTextEquals(Scene.LayerKey);
                Contents.AddComponent(json.GetString()!);
            }
        }
        catch (JsonException)
        {
        }
    }

    private static bool NamesFile(ReadOnlySpan<byte> text) => text.StartsWith("uid://"u8) || text.StartsWith("res://"u8);

    private void Start(string name, bool isInstance)
    {
        // A part is read with the whole file it is of.
        if (name.IndexOf(AssetDatabase.PartSeparator) is var part and >= 0) name = name[..part];
        if (!_named.Add(name)) return;
        Contents.AddFile(name);
        if (isInstance && IsScene(name, _files))
        {
            if (TryReadScene(name, out var scene)) Find(scene);
        }
        else if (_resources.LoadFile(name) is { } loading) _loading.Add(loading);
    }

    /// <summary>Whether what an instance names is a scene, and no model or other file that a plugin makes entities of.</summary>
    internal static bool IsScene(string path, GameFiles files) => Path.GetExtension(files.Assets.PathOf(path) ?? path) is ".scene" or ".json";

    private bool TryReadScene(string name, out byte[] scene) =>
        _scenes?.TryGetValue(name, out scene!) == true || _files.TryReadBytes(name, out scene);
}
