// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Fluxion.Core.Project;

/// <summary>What a project needs to be started from a C# IDE so that the game joins the editor: launch profiles, and in its solution
/// every engine project the game is built with. A new project has all of it; an older one is given what it lacks, and what is
/// there stays as it is, byte for byte.
/// <code>
/// foreach (var done in IdeFiles.Add(folder)) Console.WriteLine(done);
/// </code></summary>
public static class IdeFiles
{
    private const string LaunchProfiles = ProjectTemplate.GameFolder + "/Properties/launchSettings.json", BuildProps = "Directory.Build.props";
    /// <summary>Taken from the files every new project gets.</summary>
    private static readonly string[] LaunchFiles = [LaunchProfiles, ".vscode/launch.json"];
    private const string Hook = "Fluxion.PlayJoin";
    private const string EngineFolderName = "/Fluxion/", Indent = "  ";

    /// <summary>Whether a game of the project joins the editor when an IDE starts it, by its launch profiles.</summary>
    public static bool Joins(string folder) =>
        Path.Combine(folder, LaunchProfiles) is var profiles && File.Exists(profiles) && File.ReadAllText(profiles).Contains(Hook, StringComparison.Ordinal);

    /// <summary>Writes what is missing.</summary>
    /// <param name="engineFolder">The engine the project is built with; null is the one its <c>Directory.Build.props</c> names.</param>
    /// <returns>What was done, and what is left to do by hand, in words; empty where nothing was missing.</returns>
    public static IReadOnlyList<string> Add(string folder, string? engineFolder = null)
    {
        folder = Path.GetFullPath(folder);
        if (!File.Exists(Path.Combine(folder, ProjectTemplate.GameProject))) throw new FileNotFoundException($"{folder} has no {ProjectTemplate.GameProject}: it is not a C# game's folder");
        var catalog = new ProjectCatalog(engineFolder ?? EngineOf(folder));
        var done = new List<string>();
        // The solution first: a profile that joins needs the engine project the solution restores.
        var solutions = Directory.GetFiles(folder, "*.slnx");
        foreach (var solution in solutions) AddProjects(folder, solution, catalog, done);
        if (solutions.Length == 0) done.Add("There is no .slnx to look through: an IDE that restores only what a solution lists needs the engine's Code/Tools/PlayJoin/Fluxion.PlayJoin.csproj in it.");
        foreach (var file in LaunchFiles)
        {
            var path = Path.Combine(folder, file);
            if (File.Exists(path)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Path.Combine(catalog.Templates, "common", file), path);
            done.Add($"{file} is written.");
        }
        if (!Joins(folder)) done.Add($"{LaunchProfiles} is your own and stays as it is: a profile joins the editor when its environmentVariables have \"DOTNET_STARTUP_HOOKS\": \"{Hook}\".");
        return done;
    }

    /// <summary>The engine a project's build uses, as <c>Directory.Build.props</c> of a new project looks for it.</summary>
    internal static string EngineOf(string folder)
    {
        var props = Path.Combine(folder, BuildProps);
        string? FromVariable(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } set && ProjectCatalog.IsEngine(set) ? set : null;
        if (FromVariable("FluxionEngine") is { } given) return given;
        if (File.Exists(props))
            foreach (var named in XElement.Load(props).Descendants("FluxionEngine"))
            {
                var engine = Regex.Replace(named.Value.Trim(), @"\$\(MSBuildThisFileDirectory\)", _ => folder + Path.DirectorySeparatorChar, RegexOptions.IgnoreCase);
                if (engine.Length > 0 && !engine.Contains("$(", StringComparison.Ordinal) && ProjectCatalog.IsEngine(Path.GetFullPath(engine, folder))) return Path.GetFullPath(engine, folder);
            }
        return FromVariable("FLUXION_ENGINE") ?? throw new DirectoryNotFoundException($"{props} names no engine that is there: name it, or set FLUXION_ENGINE to its folder");
    }

    private static void AddProjects(string folder, string solution, ProjectCatalog catalog, List<string> done)
    {
        var bytes = File.ReadAllBytes(solution);
        var start = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        string text;
        XDocument read;
        try
        {
            text = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes, start, bytes.Length - start);
            read = XDocument.Parse(text, LoadOptions.SetLineInfo);
        }
        catch (Exception wrong) when (wrong is XmlException or DecoderFallbackException)
        {
            throw new InvalidDataException($"{solution} cannot be read and is left as it is: {wrong.Message}", wrong);
        }
        var listed = read.Descendants("Project").Attributes("Path").Select(path => Path.GetFullPath(path.Value.Replace('\\', '/'), folder)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = catalog.SolutionProjects([], listed).Where(project => !listed.Contains(project)).ToArray();
        if (missing.Length == 0 || read.Root is not { } root) return;

        var within = root.Elements("Folder").FirstOrDefault(each => (string?)each.Attribute("Name") == EngineFolderName);
        var newLine = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var outer = within is null ? Indent : IndentOf(text, within);
        var lines = string.Concat(missing.Select(project =>
            $"{newLine}{outer}{Indent}<Project Path=\"{SecurityElement.Escape(Path.GetRelativePath(folder, project).Replace('\\', '/'))}\" />"));
        if (within is null) lines = $"{newLine}{outer}<Folder Name=\"{EngineFolderName}\">{lines}{newLine}{outer}</Folder>";
        // Right behind the start of what holds them, which is the one place every such file has.
        var at = EndOfTag(text, within ?? root);
        string changed;
        if (text[at - 1] == '/') changed = $"{text[..(at - 1)].TrimEnd()}>{lines}{newLine}{(within is null ? "" : outer)}</{(within ?? root).Name.LocalName}>{text[(at + 1)..]}";
        else changed = text[..(at + 1)] + lines + text[(at + 1)..];
        Replace(solution, [.. bytes.AsSpan(0, start), .. Encoding.UTF8.GetBytes(changed)]);
        done.Add($"{Path.GetFileName(solution)} lists {string.Join(", ", missing.Select(Path.GetFileNameWithoutExtension))} too.");
    }

    /// <summary>Where the start tag of an element ends: at its <c>&gt;</c>.</summary>
    private static int EndOfTag(string text, XElement element)
    {
        var at = OffsetOf(text, element);
        for (char? quote = null; ; at++)
        {
            if (quote is null && text[at] == '>') return at;
            if (quote is null && text[at] is '"' or '\'') quote = text[at];
            else if (text[at] == quote) quote = null;
        }
    }

    private static string IndentOf(string text, XElement element)
    {
        // Before the "<", which is before the name.
        var end = OffsetOf(text, element) - 1;
        var start = end;
        while (start > 0 && text[start - 1] is ' ' or '\t') start--;
        return start == 0 || text[start - 1] is '\n' or '\r' ? text[start..end] : Indent;
    }

    /// <summary>Where the name of an element is in the text, by the line and column its reader noted.</summary>
    private static int OffsetOf(string text, IXmlLineInfo element)
    {
        var at = 0;
        for (var line = 1; line < element.LineNumber; line++)
        {
            at = text.IndexOfAny(['\r', '\n'], at);
            at += text.AsSpan(at).StartsWith("\r\n") ? 2 : 1;
        }
        return at + element.LinePosition - 1;
    }

    /// <summary>The file is the old one or the new one, whatever happens meanwhile.</summary>
    private static void Replace(string file, byte[] bytes)
    {
        var written = file + ".new";
        File.WriteAllBytes(written, bytes);
        File.Move(written, file, overwrite: true);
    }
}
