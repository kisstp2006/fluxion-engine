// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fluxion.PluginPackages;

/// <summary>What a plugin is given out as: its <c>package.json</c>. In a project it lies in the plugin's folder and may leave out what the plugin's code says of itself;
/// in a package it is whole.</summary>
public sealed record PackageDescription
{
    public const string FileName = "package.json";
    private const int Newest = 1;
    private const string Marks = ".-_";

    // Set rather than init: what a file leaves out keeps its first value only so (System.Text.Json).

    /// <summary>The form of this file; a newer one than this program knows is not read.</summary>
    public int FluxionPackage { get; set; } = Newest;
    /// <summary>What it is known by, as <c>acme.dialogue</c>: it stays the same for all versions.</summary>
    public string Id { get; set; } = "";
    /// <summary>What people call it.</summary>
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public string Web { get; set; } = "";
    /// <summary>A short name as <c>MIT</c>, by which people know a license.</summary>
    public string License { get; set; } = "";
    public string LicenseFile { get; set; } = "";
    /// <summary>Whether the license is to be accepted before anything is installed.</summary>
    public bool AcceptLicense { get; set; }
    /// <summary>The file with the licenses of what others made and that it holds.</summary>
    public string NoticesFile { get; set; } = "";
    public string Icon { get; set; } = "";
    /// <summary>The oldest engine it runs on; empty where it does not matter.</summary>
    [JsonPropertyName("fluxion")]
    public string OldestEngine { get; set; } = "";
    /// <summary>The engine's modules and the other plugins that it is built on, by their ids: that of another plugin is asked for with a dot in it.</summary>
    public IReadOnlyList<string> Needs { get; set; } = [];
    internal IEnumerable<string> Modules => Needs.Where(need => !need.Contains('.'));
    /// <summary>The settings that a project has of it at first, by the sections of <c>project.fluxion</c>.</summary>
    public IReadOnlyDictionary<string, JsonElement> Settings { get; set; } = new Dictionary<string, JsonElement>();
    /// <summary>How its C# is given out where nobody says it then: <c>source</c>, <c>compiled</c> or <c>both</c>, as <see cref="PackedCode"/>.</summary>
    public string Code { get; set; } = "";
    [JsonIgnore]
    public PackedCode PackedCode => Enum.TryParse<PackedCode>(Code, ignoreCase: true, out var code) ? code : PackedCode.Source;
    /// <summary>Whether its folder with an example is given out too.</summary>
    public bool Example { get; set; } = true;
    /// <summary>The plugins of its engine half, by the names a project switches them on with.</summary>
    public IReadOnlyList<string> Plugins { get; set; } = [];

    internal static readonly DescriptionJson Json = new(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, WriteIndented = true, IndentSize = 2, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
    });

    /// <exception cref="PackageException">It is none, or one for a newer program.</exception>
    public static PackageDescription Of(ReadOnlySpan<byte> json)
    {
        try
        {
            var read = JsonSerializer.Deserialize(json, Json.PackageDescription) ?? throw new JsonException("it is empty");
            return read.FluxionPackage is > 0 and <= Newest ? read
                : throw new PackageException($"{FileName} has the form {read.FluxionPackage}, which a newer Fluxion made: this one reads up to {Newest}");
        }
        catch (JsonException wrong) { throw new PackageException($"{FileName} cannot be read: {wrong.Message}", wrong); }
    }

    public byte[] ToJson() => [.. JsonSerializer.SerializeToUtf8Bytes(this, Json.PackageDescription), (byte)'\n'];

    /// <summary>What keeps it from being given out or installed, one sentence each.</summary>
    public IEnumerable<string> Faults()
    {
        if (Id.Length == 0) yield return "The plugin has no id.";
        else if (!IsId(Id)) yield return $"The id {Id} may hold only the letters a to z, numbers, and dots, dashes and underscores between them.";
        if (Name.Trim().Length == 0) yield return "The plugin has no name.";
        if (!IsVersion(Version)) yield return $"\"{Version}\" is not a version such as 1.2.0 or 1.2.0-beta.1.";
        if (OldestEngine.Length > 0 && !IsVersion(OldestEngine)) yield return $"\"{OldestEngine}\" is not a version of Fluxion.";
        if (AcceptLicense && LicenseFile.Length == 0) yield return "A license that has to be accepted needs its text: no license file is named.";
    }

    private static bool IsId(string id) => id.All(sign => char.IsAsciiLetterLower(sign) || char.IsAsciiDigit(sign) || Marks.Contains(sign)) && !Marks.Contains(id[0]) && !Marks.Contains(id[^1]) && !id.Contains("..");

    private static bool IsVersion(string version)
    {
        var numbers = version.Split('-', 2)[0].Split('.');
        return numbers.Length is 2 or 3 && numbers.All(number => number.Length is > 0 and < 10 && number.All(char.IsAsciiDigit)) && version.All(sign => char.IsAsciiLetterOrDigit(sign) || sign is '.' or '-') && version[^1] is not ('.' or '-');
    }
}

[JsonSerializable(typeof(PackageDescription)), JsonSerializable(typeof(InstalledNote)), JsonSerializable(typeof(PluginTrust.Trusted))]
internal sealed partial class DescriptionJson : JsonSerializerContext;
