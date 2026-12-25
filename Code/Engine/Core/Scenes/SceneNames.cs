// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Assets;
using Fluxion.Core.Files;

namespace Fluxion.Core.Scenes;

/// <summary>What a scene's text names, and that of the scenes it is made of: its files, its components, and those scenes themselves,
/// read whole. It asks nothing of the game's thread, so a loading thread can find it.</summary>
/// <param name="leavesLayers">Passes over the layers a game makes only when it is near.</param>
/// <param name="whenFound">Told each file to load, and the component that names it, the moment it is found.</param>
internal sealed class SceneNames(GameFiles files, bool leavesLayers = false, Action<string, string>? whenFound = null)
{
    /// <summary>How deep in a scene's JSON an entity's components are named: in the file, its list of entities and the
    /// entity.</summary>
    private const int ComponentDepth = 3;

    private readonly HashSet<string> _named = new(StringComparer.Ordinal);

    /// <summary>Every file, the scenes among them.</summary>
    public IReadOnlyCollection<string> All => _named;
    /// <summary>The files that are no scenes, in the order they are named, each with the first component that names it.</summary>
    public List<(string Name, string Component)> ToLoad { get; } = [];
    public HashSet<string> Components { get; } = new(StringComparer.Ordinal);
    /// <summary>The scenes it is made of, by the paths they are named by.</summary>
    public Dictionary<string, byte[]> Scenes { get; } = new(StringComparer.Ordinal);

    /// <summary>Finds what <paramref name="scene"/> names. JSON that is not whole is left for the reader of the scene, which says
    /// what is wrong with it.</summary>
    /// <param name="keepsFirst">For a layer's own text, whose first entity is the layer and is not passed over.</param>
    public void Find(ReadOnlySpan<byte> scene, bool keepsFirst = false)
    {
        var json = new Utf8JsonReader(scene, HandWrittenJson.Reader);
        var (isInstance, isInLayer) = (false, false);
        var component = "";
        try
        {
            var mayLeave = leavesLayers && LayerText.IsIn(scene);
            while (json.Read())
            {
                if (mayLeave && json.TokenType == JsonTokenType.StartObject && json.CurrentDepth == ComponentDepth - 1)
                {
                    if (!keepsFirst && LayerText.Of(json).IsLeftOut) json.Skip();
                    keepsFirst = false;
                }
                if (json.TokenType == JsonTokenType.String && NamesFile(json.ValueSpan)) Take(json.GetString()!, component, isInstance);
                var isName = json.TokenType == JsonTokenType.PropertyName;
                isInstance = isName && (json.ValueTextEquals(Scene.InstanceKey) || isInLayer && json.ValueTextEquals(Scene.LayerSceneKey));
                if (!isName || json.CurrentDepth != ComponentDepth) continue;
                isInLayer = json.ValueTextEquals(Scene.LayerKey);
                Components.Add(component = json.GetString()!);
            }
        }
        catch (JsonException)
        {
        }
    }

    private static bool NamesFile(ReadOnlySpan<byte> text) => text.StartsWith("uid://"u8) || text.StartsWith("res://"u8);

    private void Take(string name, string component, bool isInstance)
    {
        // A part is read with the whole file it is of.
        if (name.IndexOf(AssetDatabase.PartSeparator) is var part and >= 0) name = name[..part];
        if (!_named.Add(name)) return;
        if (isInstance && IsScene(name))
        {
            // One that cannot be read is left for the reader of the scene as well.
            if (!files.TryReadBytes(name, out var scene)) return;
            Scenes[name] = scene;
            Find(scene);
            return;
        }
        ToLoad.Add((name, component));
        whenFound?.Invoke(name, component);
    }

    /// <summary>Whether what an instance names is a scene, and no model or other file that a plugin makes entities of.</summary>
    private bool IsScene(string path) => Path.GetExtension(files.Assets.PathOf(path) ?? path) is ".scene" or ".json";
}
