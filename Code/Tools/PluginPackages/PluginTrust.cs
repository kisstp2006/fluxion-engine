// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fluxion.Plugins.Kernel;

namespace Fluxion.PluginPackages;

/// <summary>Which plugins of others a person said may run on this computer, in a file of their own. A plugin is known by what its DLLs hold and not by what it says of itself,
/// which anybody can write into one.</summary>
public sealed class PluginTrust(string file)
{
    /// <summary>What the file holds.</summary>
    internal sealed record Trusted
    {
        /// <summary>By what the DLLs of a plugin hold: what it was called when it was trusted, for who reads the file.</summary>
        public Dictionary<string, string> Code { get; set; } = [];
        /// <summary>The plugins whose later versions may run too, as <see cref="Called"/> puts them.</summary>
        public HashSet<string> LaterVersions { get; set; } = [];
    }

    /// <summary>Whether a plugin may run; one without code always may.</summary>
    public bool Allows(PluginCard card) => card.Dll is null || Read().Code.ContainsKey(CodeIn(card.Folder));

    /// <summary>Lets the plugin in a folder run, as it is now.</summary>
    /// <param name="name">Its name and author, for who reads the file.</param>
    public void Allow(string folder, string name)
    {
        var trusted = Read();
        trusted.Code[CodeIn(folder)] = name;
        Write(trusted);
    }

    /// <summary>Whether later versions of a plugin were trusted with an earlier one.</summary>
    /// <param name="source">Who vouches for the id, as <c>nuget.org</c>, where nobody else can give out a version under it. The name in a file vouches for nothing.</param>
    public bool AllowsLater(string id, string author, string source) => Read().LaterVersions.Contains(Called(id, author, source));

    public void AllowLater(string id, string author, string source)
    {
        var trusted = Read();
        if (trusted.LaterVersions.Add(Called(id, author, source))) Write(trusted);
    }

    /// <summary>Another author under the same id is another one to trust.</summary>
    private static string Called(string id, string author, string source) => $"{source}/{id} by {author}";

    /// <summary>What tells the code of a plugin from any other: all of its DLLs, by their names and what they hold.</summary>
    private static string CodeIn(string folder)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var dll in Directory.EnumerateFiles(folder, "*.dll", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, dll)));
            hash.AppendData(SHA256.HashData(File.ReadAllBytes(dll)));
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>It is read each time: another window of the editor may have been told something meanwhile. One that cannot be read says nothing, and the person is asked again.</summary>
    private Trusted Read()
    {
        try { return File.Exists(file) ? JsonSerializer.Deserialize(File.ReadAllBytes(file), PackageDescription.Json.Trusted) ?? new() : new(); }
        catch (Exception fault) when (fault is JsonException or IOException or UnauthorizedAccessException) { return new(); }
    }

    private void Write(Trusted trusted)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
        File.WriteAllBytes(file, [.. JsonSerializer.SerializeToUtf8Bytes(trusted, PackageDescription.Json.Trusted), (byte)'\n']);
    }
}
