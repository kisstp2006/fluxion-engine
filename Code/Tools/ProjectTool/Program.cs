// SPDX-License-Identifier: MIT OR Apache-2.0
// fluxion run [<folder>] [-- <game's arguments>]: the game in the folder, built
// and run, its C# code loaded again as its files change.
// fluxion api [<folder>] [--out <file>]: the scripting API of the engine and of
// the game in the folder, built and loaded, as the scripting core's JSON, which
// the graph's node palette and the API reference read; its fingerprint after.
// fluxion scene list|set <file> …: the entities of a scene file, and one value of
// one of them changed: see SceneCommand.
// fluxion plugin card|why …: the card of a plugin for the tools, and why one is
// on or off: see PluginCommand.
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;
using Fluxion.ProjectTool;

const string RunUsage = "fluxion run [<folder>] [-- <the game's arguments>]";
const string ApiUsage = "fluxion api [<folder>] [--out <file>]";
const string Usage = "fluxion new <title> [<folder>] [options]   (see fluxion new --help)\n       " + RunUsage + "\n       " + ApiUsage + "\n       " + SceneCommand.Usage
    + "\n       fluxion plugin card <dll> [--out <file>] | fluxion plugin why <folder>";

if (args is ["--help" or "-h" or "help"])
{
    Console.WriteLine("usage: " + Usage);
    return 0;
}
try
{
    if (args.Length >= 1 && args[0] == "run") return Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "api") return Api(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "new") return NewProject.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "plugin") return PluginCommand.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "scene") return SceneCommand.Run(args.AsSpan(1));
    Console.Error.WriteLine("usage: " + Usage);
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
                             or InvalidDataException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

// The game's own program, its code a module of the scripting host and reloaded while it runs.
static int Run(ReadOnlySpan<string> arguments)
{
    var separator = arguments.IndexOf("--");
    var ours = separator < 0 ? arguments : arguments[..separator];
    var game = separator < 0 ? [] : arguments[(separator + 1)..].ToArray();
    if (ours is ["--help" or "-h"])
    {
        Console.WriteLine(RunUsage);
        Console.WriteLine("Build and run the game with hot reload. Pass game arguments after --.");
        return 0;
    }
    if (ours.Length > 1 || ours.Length == 1 && (ours[0].StartsWith('-') || string.IsNullOrWhiteSpace(ours[0])))
    {
        Console.Error.WriteLine("usage: " + RunUsage);
        return 2;
    }
    var folder = ours.Length == 1 ? ours[0] : ".";
    if (!File.Exists(Path.Combine(folder, ProjectFile.FileName)))
    {
        Console.Error.WriteLine($"{Path.GetFullPath(folder)} has no {ProjectFile.FileName}: it is not a game's folder");
        return 1;
    }
    if (!HasGame(folder)) return 1;
    using var run = DevelopmentRun.Start(folder);
    // The entry assembly here is the tool, so the game's build metadata cannot supply its root.
    return run.Loaded ? run.RunGame(["--project", run.ProjectFolder, .. game]) : 1;
}

static bool HasGame(string folder)
{
    var project = Path.GetFullPath(Path.Combine(folder, ProjectTemplate.GameProject));
    if (File.Exists(project)) return true;
    Console.Error.WriteLine($"Missing C# game project: {project}");
    return false;
}

// The scripting API: the engine's, and in a game's folder the game's and its plugins' too, from their code built and
// loaded with every assembly it uses.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The tool loads a game's code, so it runs on JIT.")]
static int Api(ReadOnlySpan<string> arguments)
{
    if (arguments is ["--help" or "-h"])
    {
        Console.WriteLine(ApiUsage);
        Console.WriteLine("Export the game's scripting API as JSON. Outside a game, use fluxion api for the engine API.");
        return 0;
    }
    string? folder = null, file = null;
    for (var at = 0; at < arguments.Length; at++)
    {
        var arg = arguments[at];
        if (arg == "--out" && file is null && at + 1 < arguments.Length
            && !arguments[at + 1].StartsWith('-') && !string.IsNullOrWhiteSpace(arguments[at + 1]))
            file = Path.GetFullPath(arguments[++at]);
        else if (folder is null && !arg.StartsWith('-') && !string.IsNullOrWhiteSpace(arg)) folder = arg;
        else
        {
            Console.Error.WriteLine("usage: " + ApiUsage);
            return 2;
        }
    }
    var root = Path.GetFullPath(folder ?? ".");
    var hasProject = File.Exists(Path.Combine(root, ProjectFile.FileName));
    if (folder is not null && !hasProject && !ProjectCatalog.IsEngine(root))
    {
        Console.Error.WriteLine($"No {ProjectFile.FileName} in {root}. Omit the folder for the engine API.");
        return 1;
    }
    if (hasProject && !HasGame(root)) return 1;
    using var engineOnly = hasProject ? null : new ScriptingHost();
    using var run = hasProject ? DevelopmentRun.Start(root) : null;
    if (run is not null)
    {
        if (run.Game is not { } game) return 1;
        var context = AssemblyLoadContext.GetLoadContext(game)!;
        foreach (var used in game.GetReferencedAssemblies())
            RuntimeHelpers.RunModuleConstructor(context.LoadFromAssemblyName(used).ManifestModule.ModuleHandle);
    }
    var api = (engineOnly ?? run!.Scripting).Api;
    var json = api.Describe();
    if (file is null) Console.WriteLine(json);
    else
    {
        if (Path.GetDirectoryName(file) is { } parent) Directory.CreateDirectory(parent);
        File.WriteAllText(file, json);
    }
    Console.Error.WriteLine($"fingerprint {api.Fingerprint:x16}");
    return 0;
}
