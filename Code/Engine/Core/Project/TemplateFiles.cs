// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.RegularExpressions;
using Fluxion.Core.Assets;
using Fluxion.Core.Scenes;

namespace Fluxion.Core.Project;

/// <summary>The files that folders of <c>Templates</c> become, before any of them is written. In the text of a <c>.tpl</c> and in the names of files, <c>{{Namespace}}</c> is the
/// name of what is made; <c>{{Asset:path}}</c> is the id of a file that is made with it, and the other marks are <paramref name="words"/>.</summary>
internal sealed partial class TemplateFiles(string name, IReadOnlyDictionary<string, string> words)
{
    private const string Ending = ".tpl", NameMark = "{{Namespace}}", AssetsFolder = "Assets/";
    private static readonly EnumerationOptions All = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false };

    /// <summary>A scene names them by these and finds them wherever they move.</summary>
    private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What writes each, by its path with <c>/</c> between the names.</summary>
    public Dictionary<string, Action<Stream>> Writers { get; } = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{\{(?:Asset:([^{}]+)|(\w+))\}\}")]
    private static partial Regex Marks { get; }

    /// <summary>What every scene says of itself first.</summary>
    public static IEnumerable<KeyValuePair<string, string>> SceneWords =>
        [new("SceneHeader", Scene.Header), new("SceneVersion", Scene.Version.ToString(System.Globalization.CultureInfo.InvariantCulture))];

    /// <summary>Adds all files of a folder; one that is there already gives way.</summary>
    /// <param name="leavesOut">Says so of a file by its path in the folder.</param>
    public void Add(string root, Func<string, bool>? leavesOut = null)
    {
        foreach (var source in Directory.EnumerateFiles(root, "*", All))
        {
            var path = Path.GetRelativePath(root, source).Replace('\\', '/').Replace(NameMark, name);
            if (leavesOut?.Invoke(path) == true) continue;
            if (path.EndsWith(Ending, StringComparison.Ordinal))
            {
                // The name has no marks in it. All others are filled in at once: a title with a mark in it is the user's own text.
                var text = Marks.Replace(File.ReadAllText(source).Replace(NameMark, name), mark => mark.Groups[1].Success ? IdOf(mark.Groups[1].Value)
                    : words.TryGetValue(mark.Groups[2].Value, out var word) ? word : throw new InvalidDataException($"Unknown placeholder {mark.Value} in {path}."));
                WriteText(path[..^Ending.Length], text);
            }
            else
            {
                // A preview never has to read large textures or meshes.
                Writers[path] = output =>
                {
                    using var input = File.OpenRead(source);
                    input.CopyTo(output);
                };
            }
        }
    }

    public void WriteText(string path, string text) => Writers[path] = output => output.Write(Encoding.UTF8.GetBytes(text.TrimEnd().ReplaceLineEndings("\n") + "\n"));

    /// <summary>What one of them is to hold.</summary>
    public byte[] Read(string path)
    {
        using var held = new MemoryStream();
        Writers[path](held);
        return held.ToArray();
    }

    /// <summary>Gives every asset its id beside it: those in a folder <c>Assets</c>, and wherever they are those that another file names.</summary>
    /// <returns>A file that is named and not there; null where all are.</returns>
    public string? AddIds()
    {
        foreach (var path in Writers.Keys.Where(IsAsset).ToArray())
            if (!Writers.ContainsKey(path + AssetDatabase.UidExtension)) AddId(path);
        return _ids.Keys.FirstOrDefault(path => !Writers.ContainsKey(path + AssetDatabase.UidExtension));
    }

    private bool IsAsset(string path) => !path.EndsWith(AssetDatabase.UidExtension, StringComparison.OrdinalIgnoreCase)
        && (path.StartsWith(AssetsFolder, StringComparison.OrdinalIgnoreCase) || path.Contains("/" + AssetsFolder, StringComparison.OrdinalIgnoreCase) || _ids.ContainsKey(path));

    public string AddId(string path)
    {
        var id = IdOf(path);
        WriteText(path + AssetDatabase.UidExtension, id);
        return id;
    }

    private string IdOf(string path) => _ids.TryGetValue(path, out var id) ? id : _ids[path] = AssetId.Scheme + Guid.NewGuid().ToString("D");
}
