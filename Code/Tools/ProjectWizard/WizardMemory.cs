// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fluxion.ProjectWizard;

/// <summary>The folder the last project was made in, so the next one starts beside it.</summary>
internal static class WizardMemory
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fluxion", "ProjectWizard.json");
    private const string Parent = "parent_folder";

    internal static string ParentFolder()
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(FilePath))?[Parent]?.GetValue<string>() is { Length: > 0 } folder && Directory.Exists(folder))
                return folder;
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            // Nothing kept yet, or nothing readable: start where a first project goes.
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Fluxion Projects");
    }

    internal static void Keep(string parent)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, new JsonObject { [Parent] = parent }.ToJsonString());
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException)
        {
            // The project is made; only the suggestion for the next one is lost.
        }
    }
}
