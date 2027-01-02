// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.PluginPackages;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion plugin new|pack|add|remove|list</c>: plugins begun in a project, and given from project to project as one file.</summary>
internal static class PackageCommand
{
    public const string Help = """
        fluxion plugin new <name> [--project <folder>] [--option <id>]
            Begin a plugin in a project, with an example to change: for the game and the editor, or for one of them (--option game, --option editor).
        fluxion plugin list [<project>]
            List the plugins that lie in a project's folder Plugins.
        fluxion plugin pack <folder> [--to <folder>] [--code source|compiled|both] [--without <file or folder>]… [--nuget]
            Make one file of a plugin that lies in a project, to be given out; with --nuget also a package for nuget.org, which you upload yourself.
        fluxion plugin look-into <file or folder> [--project <folder>]
            Say what a plugin is and list its files, without installing anything; with a project, how each stands to what is there.
        fluxion plugin add <file or folder> [--project <folder>] [--without <file or folder>]… [--if-other keep-mine|replace|keep-both] [--accept-license]
            Install a plugin into a project, all of it or what is not left out. Where another file is there, yours is kept if nothing else is said.
        fluxion plugin remove <id> [--project <folder>]
            Take a plugin out of a project. What you changed since it was installed stays.
        """;

    private const string Without = "--without", Project = "--project", To = "--to", Code = "--code", Other = "--if-other", Accept = "--accept-license", Option = "--option", NuGet = "--nuget";

    /// <returns>Null where the arguments are none of these commands.</returns>
    public static int? Run(ReadOnlySpan<string> arguments)
    {
        if (arguments is not [var command and ("new" or "pack" or "add" or "remove" or "list" or "look-into"), ..]) return null;
        if (Options.Read(arguments[1..]) is not { } options) return null;
        var (named, project) = (options.Named, options.Value(Project) ?? ".");
        switch (command)
        {
            case "new" when named.Count == 1 && options.Only(Project, Option):
                Console.WriteLine($"Created {NewPlugin.Make(project, named[0], options.Value(Option))}");
                return 0;
            case "list" when named.Count <= 1 && options.Only():
                return List(named.FirstOrDefault() ?? ".");
            case "pack" when named.Count == 1 && options.Only(To, Code, Without, NuGet) && (options.Value(Code) is null || Choice(options.Value(Code), PackedCode.Source) is not null):
                var code = options.Value(Code) is { } word ? Choice(word, PackedCode.Source) : null;
                var packer = new PluginPacker(named[0]);
                foreach (var secret in packer.Secrets().Where(path => !options.LeavesOut(path)))
                    Console.Error.WriteLine($"{secret} seems to hold a key or the path of your own folder: leave it out with {Without} if others are not to have it");
                var packed = packer.Pack(options.Value(To) ?? ".", code, file => options.LeavesOut(file.Path), said => Console.WriteLine($"Compiling {said}"));
                Console.WriteLine(packed);
                if (options.Has(NuGet)) Console.WriteLine(NuGetPackage.Make(packed));
                return 0;
            case "look-into" when named.Count == 1 && options.Only(Project):
                return LookInto(named[0], options.Value(Project));
            case "add" when named.Count == 1 && options.Only(Project, Without, Other, Accept) && Choice(options.Value(Other), IfOther.KeepMine) is { } other:
                return Add(named[0], project, options, other);
            case "remove" when named.Count == 1 && options.Only(Project):
                foreach (var left in InstalledPlugins.Remove(project, named[0])) Console.WriteLine($"{left} stays, as it was changed");
                return 0;
            default:
                return null;
        }
    }

    /// <summary><c>keep-mine</c> is <see cref="IfOther.KeepMine"/>; null for a word that is none of them.</summary>
    private static T? Choice<T>(string? word, T otherwise) where T : struct, Enum =>
        word is null ? otherwise : Enum.TryParse<T>(word.Replace("-", ""), ignoreCase: true, out var chosen) && Enum.IsDefined(chosen) ? chosen : null;

    private static int List(string project)
    {
        foreach (var plugin in InstalledPlugins.In(project))
            Console.WriteLine($"{plugin.Id,-32} {plugin.Name}  {plugin.Note?.Version ?? plugin.About?.Version}{(plugin.Note is null ? "  made here" : "")}");
        return 0;
    }

    private static int LookInto(string source, string? project)
    {
        using var package = PluginPackage.Open(source);
        Describe(package);
        var states = project is null ? null : InstallPlan.For(package, project).Files.ToDictionary(file => file.File.Path, file => file.State);
        foreach (var part in package.Files.GroupBy(file => file.Part))
        {
            Console.WriteLine(part.Key);
            foreach (var file in part) Console.WriteLine($"  {file.Path}{(states is null ? "" : "  " + Said(states[file.Path]))}");
        }
        return 0;
    }

    private static string Said(FileState state) => state switch { FileState.New => "new", FileState.Same => "is there", FileState.Earlier => "an earlier version is there", _ => "another file is there" };

    private static void Describe(PluginPackage package)
    {
        var about = package.About;
        Console.WriteLine($"{about.Name} {about.Version}{(about.Author.Length > 0 ? " by " + about.Author : "")}{(about.License.Length > 0 ? ", license " + about.License : "")}");
        if (about.Description.Length > 0) Console.WriteLine(about.Description);
    }

    private static int Add(string source, string project, Options options, IfOther other)
    {
        using var package = PluginPackage.Open(source);
        Describe(package);
        if (package.About.AcceptLicense && !options.Has(Accept))
        {
            Console.Error.WriteLine($"Its license is to be accepted first. Read it, then say {Accept}:\n\n{System.Text.Encoding.UTF8.GetString(package.Read(package.About.LicenseFile))}");
            return 1;
        }
        var plan = InstallPlan.For(package, project);
        PlannedFile[] chosen = [.. plan.Files.Where(file => !options.LeavesOut(file.File.Path))];
        foreach (var (of, missing) in plan.Missing(chosen)) Console.WriteLine($"{of.File.Path} uses {missing}, which is left out");
        foreach (var plugin in plan.MissingPlugins) Console.WriteLine($"It is built on the plugin {plugin}, which this project does not have");
        if (other == IfOther.KeepMine)
            foreach (var file in chosen.Where(file => file.State == FileState.Other)) Console.WriteLine($"{Path.GetRelativePath(project, file.Target)} is another file and stays as it is");
        var note = plan.Put(chosen, _ => other);
        Console.WriteLine($"{note.Files.Count} files in {plan.Folder}");
        if (chosen.Any(file => file.File.IsCode)) Console.WriteLine("It has code, which runs with the game or the editor and can do what every program can do: use it only if you trust its author.");
        return 0;
    }

    /// <summary>What was typed behind a command: names, and options with their values.</summary>
    private sealed class Options
    {
        private readonly Dictionary<string, List<string>> _values = [];

        public List<string> Named { get; } = [];

        /// <returns>Null where an option has no value.</returns>
        public static Options? Read(ReadOnlySpan<string> arguments)
        {
            var read = new Options();
            for (var at = 0; at < arguments.Length; at++)
            {
                var word = arguments[at];
                if (!word.StartsWith("--", StringComparison.Ordinal)) read.Named.Add(word);
                else if (word is Accept or NuGet) read._values[word] = [];
                else if (at + 1 < arguments.Length) (read._values.TryGetValue(word, out var values) ? values : read._values[word] = []).Add(arguments[++at]);
                else return null;
            }
            return read;
        }

        public bool Only(params ReadOnlySpan<string> known)
        {
            foreach (var option in _values.Keys)
                if (!known.Contains(option)) return false;
            return true;
        }

        public bool Has(string option) => _values.ContainsKey(option);
        public string? Value(string option) => _values.TryGetValue(option, out var values) ? values[^1] : null;

        public bool LeavesOut(string file) => _values.GetValueOrDefault(Without) is { } left
            && left.Select(path => path.Replace('\\', '/').TrimEnd('/')).Any(path => file.Equals(path, StringComparison.OrdinalIgnoreCase) || file.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase));
    }
}
