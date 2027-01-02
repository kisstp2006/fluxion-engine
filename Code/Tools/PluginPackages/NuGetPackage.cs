// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Fluxion.PluginPackages;

/// <summary>A plugin's package within one of NuGet's, for those who want it to be found on nuget.org: nuget.org shows what the plugin says of itself, and whoever
/// installs it gets the <c>.fxpackage</c> out of it. It is no library for a C# project.</summary>
public static class NuGetPackage
{
    public const string Extension = ".nupkg";
    /// <summary>What plugins are found by there.</summary>
    public const string Tag = "fluxion-plugin";
    private const string Folder = "fluxion/", Readme = "README.md";
    private static readonly XNamespace Manifest = "http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd", Types = "http://schemas.openxmlformats.org/package/2006/content-types",
        Relations = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>Makes one beside a plugin's package.</summary>
    /// <param name="package">The <c>.fxpackage</c>.</param>
    /// <returns>The file that was made.</returns>
    /// <exception cref="PackageException">nuget.org would refuse it for what the plugin does not say.</exception>
    public static string Make(string package)
    {
        using var plugin = PluginPackage.Open(package);
        var about = plugin.About;
        if (about.Author.Length == 0) throw new PackageException("A NuGet package needs an author: the plugin names none.");
        if (about.Description.Length == 0) throw new PackageException("A NuGet package needs a description: the plugin has none.");
        // What its page on nuget.org shows lies open in it, and the rest once in the plugin's own package.
        string[] shown = [.. plugin.Files.Select(static file => file.Path).Where(path => path == about.LicenseFile || path == about.Icon || path.Equals(Readme, StringComparison.OrdinalIgnoreCase))];
        var target = Path.ChangeExtension(package, Extension);
        var made = target + ".part";
        try
        {
            File.Delete(made);
            using (var zip = ZipFile.Open(made, ZipArchiveMode.Create))
            {
                void Put(string path, XElement content)
                {
                    using var stream = zip.CreateEntry(path).Open();
                    new XDocument(new XDeclaration("1.0", "utf-8", null), content).Save(stream);
                }
                var manifest = about.Id + ".nuspec";
                Put("[Content_Types].xml", TypesOf([manifest, "_rels/.rels", Path.GetFileName(package), .. shown]));
                Put("_rels/.rels", new(Relations + "Relationships", new XElement(Relations + "Relationship", new XAttribute("Type", "http://schemas.microsoft.com/packaging/2010/07/manifest"), new XAttribute("Target", "/" + manifest), new XAttribute("Id", "manifest"))));
                Put(manifest, ManifestOf(about, shown));
                zip.CreateEntryFromFile(package, Folder + Path.GetFileName(package), CompressionLevel.NoCompression);
                foreach (var path in shown)
                {
                    using var stream = zip.CreateEntry(path).Open();
                    stream.Write(plugin.Read(path));
                }
            }
            File.Move(made, target, overwrite: true);
            return target;
        }
        finally { File.Delete(made); }
    }

    private static XElement ManifestOf(PackageDescription about, string[] shown)
    {
        XElement Say(string name, object value) => new(Manifest + name, value);
        XElement? If(string name, string value) => value.Length == 0 ? null : Say(name, value);
        var license = about.License.Length > 0 ? new XElement(Manifest + "license", new XAttribute("type", "expression"), about.License)
            : about.LicenseFile.Length > 0 ? new XElement(Manifest + "license", new XAttribute("type", "file"), about.LicenseFile) : null;
        return new(Manifest + "package", new XElement(Manifest + "metadata", Say("id", about.Id), Say("version", about.Version), If("title", about.Name), Say("authors", about.Author),
            license is not null && about.AcceptLicense ? Say("requireLicenseAcceptance", "true") : null, license, If("icon", about.Icon), If("readme", shown.FirstOrDefault(static path => path.Equals(Readme, StringComparison.OrdinalIgnoreCase)) ?? ""),
            If("projectUrl", about.Web), Say("description", about.Description), Say("tags", Tag)));
    }

    /// <summary>Each file's kind, by its ending, or by its name where it has none.</summary>
    private static XElement TypesOf(IEnumerable<string> files)
    {
        static string Ending(string file) => Path.GetExtension(file).TrimStart('.').ToLowerInvariant();
        static string KindOf(string ending) => ending == "rels" ? "application/vnd.openxmlformats-package.relationships+xml" : "application/octet";
        return new(Types + "Types",
            files.Select(Ending).Where(static ending => ending.Length > 0).Distinct().Select(ending => new XElement(Types + "Default", new XAttribute("Extension", ending), new XAttribute("ContentType", KindOf(ending)))),
            files.Where(static file => Ending(file).Length == 0).Select(file => new XElement(Types + "Override", new XAttribute("PartName", "/" + file), new XAttribute("ContentType", KindOf("")))));
    }

    /// <summary>Takes the plugin's package out of one of NuGet's.</summary>
    /// <param name="into">The folder that it is written to.</param>
    /// <exception cref="PackageException">There is none in it.</exception>
    public static string TakeOut(string file, string into)
    {
        try
        {
            using var zip = ZipFile.OpenRead(file);
            var entry = zip.Entries.FirstOrDefault(static entry => entry.FullName.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) && entry.Name.EndsWith(PluginPackage.Extension, StringComparison.OrdinalIgnoreCase))
                ?? throw new PackageException($"{Path.GetFileName(file)} holds no Fluxion plugin.");
            var target = Path.Combine(Directory.CreateDirectory(into).FullName, Path.GetFileName(PackagePath.Checked(entry.Name)));
            entry.ExtractToFile(target, overwrite: true);
            return target;
        }
        catch (InvalidDataException wrong) { throw new PackageException($"{Path.GetFileName(file)} is damaged.", wrong); }
    }
}
