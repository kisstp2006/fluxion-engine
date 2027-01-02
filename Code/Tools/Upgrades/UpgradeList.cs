// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fluxion.Upgrades;

/// <summary>Which of two states of a file a line belongs to.</summary>
public enum LineSort { Both, Before, After }

/// <summary>A line to show of a file that is changed.</summary>
/// <param name="Number">From one.</param>
public sealed record ShownLine(int Number, LineSort Sort, string Text);

/// <summary>Who does a thing of an upgrade.</summary>
public enum UpgradePart { Automatic, ByHand, Plugin }

/// <summary>A file that is changed, and its changed lines, one group for each place.</summary>
/// <param name="Path">From the project's folder.</param>
public sealed record ChangedFile(string Path, IReadOnlyList<IReadOnlyList<ShownLine>> Places);

/// <summary>One line of what an upgrade does, or leaves to do.</summary>
/// <param name="Id">What translations know it by.</param>
/// <param name="IsReady">Whether nothing is left to do for it.</param>
public sealed record UpgradeItem(UpgradePart Part, string Id, string Title, string Why, bool IsReady, IReadOnlyList<ChangedFile> Files);

/// <summary>A plan as another program reads it.</summary>
public sealed record UpgradeList
{
    /// <summary>The item that has the project name the other engine.</summary>
    public const string EngineItem = "engine";
    /// <summary>The item of a plugin.</summary>
    public const string PluginItem = "plugin";

    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Backup { get; set; } = "";
    public IReadOnlyList<UpgradeItem> Items { get; set; } = [];

    /// <exception cref="InvalidDataException">The text is none.</exception>
    public static UpgradeList Of(string json)
    {
        try { return JsonSerializer.Deserialize(json, UpgradeJson.Default.UpgradeList) ?? throw new InvalidDataException("the list is empty"); }
        catch (JsonException wrong) { throw new InvalidDataException(wrong.Message, wrong); }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(UpgradeList))]
[JsonSerializable(typeof(UpgradeReport))]
internal sealed partial class UpgradeJson : JsonSerializerContext;
