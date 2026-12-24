// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>A card file that was found: the plugin it is of, or, where it cannot be read, its folder's name.</summary>
/// <param name="Fault">What is known to be wrong before anything of it runs.</param>
internal sealed record FoundPlugin(PluginFolder Place, string File, string Id, PluginCard? Card, PluginState? Fault);

/// <summary>Looks for plugins on the disk.</summary>
internal static class PluginFinder
{
    /// <summary>An installed plugin lies in a folder of its version, in one of its id.</summary>
    private const int FoldersDeep = 2;

    /// <summary>All there are, those to be preferred first: by place, and in one place the newest version that fits the
    /// program, as programs of several ages may use the same installed plugins.</summary>
    public static List<FoundPlugin> Find(PluginHostOptions options) =>
        [.. options.Folders.SelectMany(place => Files(place.Path, FoldersDeep).Select(file => Read(place, file))
            .OrderBy(found => found.Id, StringComparer.Ordinal)
            .ThenByDescending(found => found.Card is { } card && (card.EditorApi is not { } wanted || options.Choices.EditorApi == default || options.Choices.EditorApi.Serves(wanted)))
            .ThenByDescending(found => found.Card?.Version))];

    public static FoundPlugin Read(PluginFolder place, string file)
    {
        try
        {
            var card = PluginCard.Read(file) with { Place = place };
            return new(place, file, card.Id, card, MissingFile(card));
        }
        catch (Exception error) when (error is PluginCardException or IOException or UnauthorizedAccessException)
        {
            return new(place, file, Path.GetFileName(PluginCard.FolderOf(file)), null, new(PluginStatus.Broken, $"The plugin's card cannot be read: {error.Message}", []));
        }
    }

    /// <summary>The state of a plugin whose DLL, or one its DLL calls, is not beside its card; null where they are.</summary>
    public static PluginState? MissingFile(PluginCard card)
    {
        IEnumerable<string> files = card.Dll is { } dll ? [dll, .. card.Natives] : [];
        return files.FirstOrDefault(file => !File.Exists(Path.Combine(card.Folder, file))) is { } missing
            ? new(PluginStatus.DllMissing, $"{card.Title} has a file missing: {missing} is not in {card.Folder}.", []) : null;
    }

    private static IEnumerable<string> Files(string folder, int deeper)
    {
        var file = Path.Combine(folder, PluginCard.FileName);
        if (File.Exists(file)) return [file];
        return deeper > 0 && Directory.Exists(folder) ? Directory.EnumerateDirectories(folder).SelectMany(inside => Files(inside, deeper - 1)) : [];
    }
}
