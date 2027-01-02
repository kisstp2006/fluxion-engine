// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Kernel;

/// <summary>A card file that was found: the plugin it is of, or its folder where the card could never be read.</summary>
/// <param name="Fault">What is known to be wrong before anything of it runs.</param>
internal sealed record FoundPlugin(PluginFolder Place, string File, string Id, PluginCard? Card, PluginState? Fault);

/// <summary>Looks for plugins on the disk.</summary>
internal static class PluginFinder
{
    /// <summary>An installed plugin lies in a folder of its version, in one of its id.</summary>
    private const int FoldersDeep = 2;

    /// <summary>All there are, those to be preferred first: by place, and in one place the newest version that fits the
    /// program, as programs of several ages may use the same installed plugins.</summary>
    public static List<FoundPlugin> Find(PluginHostOptions options) => [.. options.Folders.SelectMany(place => Find(options, place))];

    public static IEnumerable<FoundPlugin> Find(PluginHostOptions options, PluginFolder place) => In(place, place.Path, FoldersDeep)
        .OrderBy(found => found.Id, StringComparer.Ordinal)
        .ThenByDescending(found => found.Card is { } card && (card.EditorApi is not { } wanted || options.Choices.EditorApi == default || options.Choices.EditorApi.Serves(wanted)))
        .ThenByDescending(found => found.Card?.Version);

    /// <param name="knownId">The plugin's id, where its card could be read before.</param>
    public static FoundPlugin Read(PluginFolder place, string file, string? knownId = null)
    {
        try
        {
            var card = PluginCard.Read(file) with { Place = place };
            if (!place.Ours) card = card with { Rows = [.. card.Rows.Select(row => row.WithPlace())] };
            return new(place, file, card.Id, card, MissingFile(card));
        }
        catch (Exception error) when (error is PluginCardException or IOException or UnauthorizedAccessException)
        {
            return Unreadable(place, file, knownId, "The plugin's card cannot be read: " + error.Message);
        }
    }

    /// <summary>The state of a plugin whose DLL, or one its DLL calls, is not beside its card; null where they are.</summary>
    public static PluginState? MissingFile(PluginCard card)
    {
        IEnumerable<string> files = card.Dll is { } dll ? [dll, .. card.Natives] : [];
        return files.FirstOrDefault(file => !File.Exists(Path.Combine(card.Folder, file))) is { } missing
            ? new(PluginStatus.DllMissing, $"{card.Title} has a file missing: {missing} is not in {card.Folder}.", []) : null;
    }

    private static FoundPlugin[] In(PluginFolder place, string folder, int deeper)
    {
        var file = Path.Combine(folder, PluginCard.FileName);
        if (File.Exists(file)) return [Read(place, file)];
        if (deeper == 0 || !Directory.Exists(folder)) return [];
        try
        {
            return [.. Directory.EnumerateDirectories(folder).SelectMany(inside => In(place, inside, deeper - 1))];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [Unreadable(place, file, null, "The folder cannot be looked into for plugins: " + error.Message)];
        }
    }

    /// <summary>The whole folder is its name then: many are called the same, as a version or net10.0.</summary>
    private static FoundPlugin Unreadable(PluginFolder place, string file, string? knownId, string reason) =>
        new(place, file, knownId ?? PluginCard.FolderOf(file), null, new(PluginStatus.Broken, reason, []));
}
