// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Credits;

namespace Fluxion.Export;

/// <summary>The licences of the engine and of what others made in it, which each of them asks to be given with a copy, and
/// a list of who made what.</summary>
internal static class LicenceFiles
{
    private const string Folder = ExportResult.LicenceFolder + "/", List = Folder + "Credits.txt";
    /// <summary>Where the parts of the engine are that no game has: the tools.</summary>
    private const string NotInGames = "Code/Tools/";

    /// <summary>Those a copy with <paramref name="files"/> needs. One too many does no harm, so only what is surely not in
    /// the copy is left out.</summary>
    public static IReadOnlyList<ExportFile> For(IReadOnlyCollection<ExportFile> files)
    {
        var there = files.Select(file => file.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var list = new StringBuilder("This game is made with these. The licence of each is beside this file.\n");
        var made = new List<ExportFile>();
        foreach (var credit in EngineCredits.All.Where(credit => credit.Covers.Count == 0 || credit.Covers.Any(part => MayBeIn(part, there))).Prepend(EngineCredits.Engine))
        {
            var name = string.Concat(credit.Name.Split(Path.GetInvalidFileNameChars())).TrimStart('.') + ".txt";
            made.Add(new ExportFile(Folder + name, null, Encoding.UTF8.GetBytes(credit.Text)));
            list.Append($"\n{credit.Name} by {credit.Author}\n  {credit.Use}\n  {credit.Licence}: {name}\n  {credit.Link}\n");
        }
        made.Add(new ExportFile(List, null, Encoding.UTF8.GetBytes(list.ToString())));
        return made;
    }

    /// <summary>A part named with no folder is a library beside the program, which is seen to be there or not.</summary>
    private static bool MayBeIn(string part, HashSet<string> files) => part.Contains('/') ? !part.StartsWith(NotInGames, StringComparison.Ordinal) : files.Contains(part);
}
