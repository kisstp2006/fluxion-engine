// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Compression;
using Fluxion.Core.Project;

namespace Fluxion.PluginPackages;

/// <summary>How the C# of a plugin is given out.</summary>
public enum PackedCode
{
    /// <summary>As files that the other's project compiles, and may read and change.</summary>
    Source,
    Compiled,
    /// <summary>Compiled, with its source to read.</summary>
    Both,
}

/// <summary>Makes one file of a plugin that lies in a project, to be given out.
/// <code>
/// var made = new PluginPacker("C:/Games/Mine/Plugins/Dialogue").Pack("C:/Given out", PackedCode.Source);
/// </code></summary>
/// <param name="folder">The plugin's.</param>
public sealed class PluginPacker(string folder)
{
    private const string EngineFolder = nameof(PackagePart.Engine), EditorFolder = nameof(PackagePart.Editor), SourceFolder = nameof(PackagePart.Source);
    private const string FirstVersion = "1.0.0";
    private static readonly string[] SourceEndings = [".cs", ".csproj"], KeyEndings = [".key", ".pfx", ".pem", ".env", ".snk"];
    /// <summary>A larger file is a picture or a sound, and not searched for words.</summary>
    private const long MostSearched = 4 * 1024 * 1024;

    private readonly string _folder = Path.GetFullPath(folder);

    /// <summary>What it is given out as: what its <c>package.json</c> says, and for what that leaves out, what its code does.</summary>
    /// <exception cref="PackageException">The file cannot be read.</exception>
    public PackageDescription Describe() => Describe(Path.Combine(_folder, PackageDescription.FileName) is var file && File.Exists(file) ? PackageDescription.Of(File.ReadAllBytes(file)) : new());

    /// <summary>The same for a description that is not saved yet.</summary>
    public PackageDescription Describe(PackageDescription said)
    {
        var code = PluginCode.ForGameIn(Path.Combine(_folder, EngineFolder));
        PluginCode[] halves = [.. code, .. PluginCode.ForEditorIn(Path.Combine(_folder, EditorFolder))];
        // The half for the game goes before that for the editor, as it is what the plugin is taken for.
        string Or(string own, Func<PluginCode, string> inCode, string otherwise = "") => own.Length > 0 ? own : halves.Select(inCode).FirstOrDefault(word => word.Length > 0) ?? otherwise;
        string Known(string own, params string[] names) => own.Length > 0 ? own : names.FirstOrDefault(name => File.Exists(Path.Combine(_folder, name))) ?? "";
        return said with
        {
            Id = said.Id.Length > 0 ? said.Id : ProjectTemplate.PluginIdFor(Path.GetFileName(_folder)), Name = Or(said.Name, half => half.Name, Path.GetFileName(_folder)),
            Version = Or(said.Version, half => half.Version, FirstVersion), Author = Or(said.Author, half => half.Author), Description = Or(said.Description, half => half.Description),
            OldestEngine = Or(said.OldestEngine, half => half.MinimumEngine),
            LicenseFile = Known(said.LicenseFile, "LICENSE", "LICENSE.txt", "LICENSE.md"), Icon = Known(said.Icon, "icon.png"), Plugins = [.. code.Select(plugin => plugin.Id)],
        };
    }

    /// <summary>What keeps it from being given out, a sentence each.</summary>
    public IReadOnlyList<string> Faults(PackageDescription about) =>
    [
        .. about.Faults(),
        .. ((string[])[about.LicenseFile, about.NoticesFile, about.Icon]).Where(file => file.Length > 0 && !File.Exists(Path.Combine(_folder, file))).Select(file => $"{file} is not in {_folder}."),
    ];

    /// <summary>The files that hold what is nobody else's to see: a path of this computer, or a key.</summary>
    public IReadOnlyList<string> Secrets()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] own = home.Length == 0 ? [] : [home, home.Replace('\\', '/'), home.Replace("\\", "\\\\")];
        return [.. PluginPackage.FilesIn(_folder).Select(static file => file.Path).Where(path => KeyEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) || HasOneOf(Path.Combine(_folder, path), own)).Order(StringComparer.Ordinal)];
    }

    private static bool HasOneOf(string file, string[] words)
    {
        if (new FileInfo(file).Length > MostSearched) return false;
        var text = File.ReadAllText(file, System.Text.Encoding.Latin1);
        return words.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <param name="into">The folder that the file is written to.</param>
    /// <param name="code">How its C# is given out; null for what its description says, which is its source where that says nothing.</param>
    /// <param name="leaveOut">Says of a file whether it stays here; without it, none does but an example that the description leaves out.</param>
    /// <param name="said">Is told what is being done, where that takes long.</param>
    /// <returns>The file that was made.</returns>
    /// <exception cref="PackageException">Something is missing, or the C# does not compile.</exception>
    public string Pack(string into, PackedCode? code = null, Func<PackageFile, bool>? leaveOut = null, Action<string>? said = null)
    {
        var about = Describe();
        if (Faults(about) is [var fault, ..]) throw new PackageException(fault);
        code ??= about.PackedCode;
        // A folder is opened as a package is, which needs the whole description.
        var work = Directory.CreateTempSubdirectory("Fluxion package ").FullName;
        try
        {
            var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in PluginPackage.FilesIn(_folder).Where(file => (file.Part != PackagePart.Example || about.Example) && leaveOut?.Invoke(file) != true))
                foreach (var path in (string[])[file.Path, .. file.Beside.Select(ending => file.Path + ending)])
                {
                    var isSource = file.Part is PackagePart.Engine or PackagePart.Editor && SourceEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
                    if (isSource && code == PackedCode.Compiled) continue;
                    files[isSource && code == PackedCode.Both ? $"{SourceFolder}/{path}" : path] = Path.Combine(_folder, path);
                }
            if (code != PackedCode.Source)
                foreach (var (path, made) in new PluginCompiler(_folder, about, work).Compile(said)) files[path] = made;
            var description = Path.Combine(work, PackageDescription.FileName);
            File.WriteAllBytes(description, about.ToJson());
            files[PackageDescription.FileName] = description;
            return Write(Path.Combine(Path.GetFullPath(into), $"{about.Id}-{about.Version}{PluginPackage.Extension}"), files);
        }
        finally { Directory.Delete(work, recursive: true); }
    }

    private static string Write(string target, IReadOnlyDictionary<string, string> files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var made = target + ".part";
        try
        {
            File.Delete(made);
            using (var zip = ZipFile.Open(made, ZipArchiveMode.Create))
                foreach (var (path, file) in files) zip.CreateEntryFromFile(file, PackagePath.Checked(path), CompressionLevel.Optimal);
            // As whoever gets it opens it: what is not fit to be installed is not given out either.
            using (PluginPackage.Open(made)) { }
            File.Move(made, target, overwrite: true);
            return target;
        }
        finally { File.Delete(made); }
    }
}
