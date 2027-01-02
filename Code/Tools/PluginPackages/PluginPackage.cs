// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Compression;
using System.Text;
using Fluxion.Core.Assets;

namespace Fluxion.PluginPackages;

/// <summary>A plugin as it is given out, one <c>.fxpackage</c> file, or as it lies in a folder: what it says of itself and its files. Nothing of it is run or written.
/// <code>
/// using var package = PluginPackage.Open("acme.dialogue-1.2.0.fxpackage");
/// foreach (var file in package.Files) Console.WriteLine($"{file.Part}  {file.Path}");
/// </code></summary>
public sealed class PluginPackage : IDisposable
{
    public const string Extension = ".fxpackage";
    /// <summary>More than this is no plugin, but a file made to fill a disk.</summary>
    private const long MostBytes = 2L << 30;
    private const int MostFiles = 20_000;

    private readonly ZipArchive? _zip;
    private readonly string _folder;
    /// <summary>All files by their paths, those that belong to others too.</summary>
    private readonly Dictionary<string, ZipArchiveEntry?> _all = new(StringComparer.OrdinalIgnoreCase);

    public PackageDescription About { get; }
    public IReadOnlyList<PackageFile> Files { get; }
    /// <summary>The file or folder that it was opened from.</summary>
    public string Source { get; }

    /// <exception cref="PackageException">It is no plugin, or one that may not be installed.</exception>
    public static PluginPackage Open(string source)
    {
        source = Path.GetFullPath(source);
        if (Directory.Exists(source)) return new(source, null);
        if (!File.Exists(source)) throw new PackageException($"{source} is not there.");
        ZipArchive? zip = null;
        try
        {
            zip = ZipFile.OpenRead(source);
            return new(source, zip);
        }
        catch (InvalidDataException wrong)
        {
            zip?.Dispose();
            throw new PackageException($"{source} is not a Fluxion package, or is damaged.", wrong);
        }
        catch
        {
            zip?.Dispose();
            throw;
        }
    }

    /// <summary>The files of a plugin that lies in a folder, which need not be described yet.</summary>
    public static IReadOnlyList<PackageFile> FilesIn(string folder) => new PluginPackage(Path.GetFullPath(folder), null, new()).Files;

    /// <param name="about">Null where the package says it itself.</param>
    private PluginPackage(string source, ZipArchive? zip, PackageDescription? about = null)
    {
        (Source, _folder, _zip) = (source, zip is null ? source : "", zip);
        var bytes = 0L;
        foreach (var (path, entry, size) in zip is null ? InFolder(source) : InZip(zip))
        {
            if (!_all.TryAdd(PackagePath.Checked(path), entry)) throw new PackageException($"The package has two files that Windows takes for one: \"{path}\". Nothing was installed.");
            if ((bytes += size) > MostBytes || _all.Count > MostFiles) throw new PackageException($"The package is larger than {MostBytes >> 30} GB or has more than {MostFiles} files. Nothing was installed.");
        }
        if (about is null && !_all.ContainsKey(PackageDescription.FileName)) throw new PackageException($"{source} has no {PackageDescription.FileName}: it is not a Fluxion plugin.");
        About = about ?? PackageDescription.Of(Read(PackageDescription.FileName));
        Files = [.. _all.Keys.Where(path => OwnerOf(path) is null).Select(FileAt).OrderBy(file => file.Part).ThenBy(file => file.Path, StringComparer.OrdinalIgnoreCase)];
    }

    private static IEnumerable<(string Path, ZipArchiveEntry? Entry, long Size)> InZip(ZipArchive zip) =>
        zip.Entries.Where(entry => !entry.FullName.EndsWith('/')).Select(entry => (entry.FullName, (ZipArchiveEntry?)entry, entry.Length));

    /// <summary>What a build made there, and what begins with a dot, is not the plugin's.</summary>
    private static IEnumerable<(string Path, ZipArchiveEntry? Entry, long Size)> InFolder(string root)
    {
        return Within(root);

        IEnumerable<(string, ZipArchiveEntry?, long)> Within(string folder)
        {
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
                if (!file.Name.StartsWith('.') && !file.Name.Equals(InstalledNote.FileName, StringComparison.OrdinalIgnoreCase))
                    yield return (Path.GetRelativePath(root, file.FullName).Replace('\\', '/'), null, file.Length);
            foreach (var inner in Directory.EnumerateDirectories(folder).Where(inner => !AssetDatabase.IsPassedOver(Path.GetFileName(inner))))
                foreach (var found in Within(inner)) yield return found;
        }
    }

    /// <summary>The file that another belongs to, as <c>door.glb</c> for <c>door.glb.uid</c>.</summary>
    private string? OwnerOf(string path) =>
        AssetFiles.Beside.FirstOrDefault(ending => path.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) is { } beside && path[..^beside.Length] is var owner && _all.ContainsKey(owner) ? owner : null;

    private PackageFile FileAt(string path)
    {
        string[] beside = [.. AssetFiles.Beside.Where(ending => _all.ContainsKey(path + ending))];
        AssetId? id = beside.Contains(AssetDatabase.UidExtension) && AssetId.TryParse(Encoding.UTF8.GetString(Read(path + AssetDatabase.UidExtension)).Trim(), out var read) ? read : null;
        return new(path, PackageFile.PartOf(path), SizeOf(path), id, beside);
    }

    private long SizeOf(string path) => _all[path] is { } entry ? entry.Length : new FileInfo(Path.Combine(_folder, path)).Length;

    /// <summary>A file's content; also of one that belongs to another.</summary>
    public byte[] Read(string path)
    {
        if (_all[path] is not { } entry) return File.ReadAllBytes(Path.Combine(_folder, path));
        // A file that says to be small and is not would be caught here: no more is read than it says.
        var bytes = new byte[entry.Length];
        using var stream = entry.Open();
        stream.ReadExactly(bytes);
        return stream.ReadByte() < 0 ? bytes : throw new PackageException($"{path} is larger than the package says. Nothing was installed.");
    }

    public void Dispose() => _zip?.Dispose();
}
