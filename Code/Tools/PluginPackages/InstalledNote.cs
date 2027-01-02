// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text.Json;

namespace Fluxion.PluginPackages;

/// <summary>What was put where as a plugin was installed: <c>installed.json</c> in its folder, by which it is taken out whole, and by which a newer one sees what the
/// user changed.</summary>
public sealed record InstalledNote
{
    public const string FileName = "installed.json";

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string Author { get; set; } = "";
    /// <summary>The name of the file that it came from.</summary>
    public string From { get; set; } = "";
    public IReadOnlyList<InstalledFile> Files { get; set; } = [];
    /// <summary>The plugins that were switched on in the project for it.</summary>
    public IReadOnlyList<string> SwitchedOn { get; set; } = [];
    /// <summary>The sections that the project's file was given for it.</summary>
    public IReadOnlyDictionary<string, JsonElement> Settings { get; set; } = new Dictionary<string, JsonElement>();

    /// <exception cref="PackageException">It cannot be read.</exception>
    internal static InstalledNote Of(string file)
    {
        try { return JsonSerializer.Deserialize(File.ReadAllBytes(file), PackageDescription.Json.InstalledNote) ?? throw new JsonException("it is empty"); }
        catch (JsonException wrong) { throw new PackageException($"{file} cannot be read: {wrong.Message}", wrong); }
    }

    internal byte[] ToJson() => [.. JsonSerializer.SerializeToUtf8Bytes(this, PackageDescription.Json.InstalledNote), (byte)'\n'];

    internal static string HashOf(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

/// <param name="Path">From the plugin's folder.</param>
/// <param name="Hash">Of its content as it was put there.</param>
public sealed record InstalledFile(string Path, string Hash);
