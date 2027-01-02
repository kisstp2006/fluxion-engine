// SPDX-License-Identifier: MIT OR Apache-2.0
// fluxion run [<folder>] [-- <game's arguments>]: the game in the folder, built
// and run, its C# code loaded again as its files change.
// fluxion describe [<folder>] [--out <file>]: the components, scripts and
// scripting API of the engine and of the game in the folder, built and loaded,
// as JSON.
// fluxion scene list|set <file> …: the entities of a scene file, and one value of
// one of them changed: see SceneCommand.
// fluxion export <folder>: a copy of the game that runs on another computer: see
// ExportCommand.
// fluxion ide [<folder>]: gives an older project what C# IDEs need to start its game
// so that it joins the editor: see IdeCommand.
// fluxion use source|packages …: whether a game is built with the engine's source or
// with an installed engine: see UseCommand.
// fluxion plugin card|why …: the card of a plugin for the tools, and why one is
// on or off: see PluginCommand.
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;
using Fluxion.ProjectTool;

const string RunUsage = "fluxion run [<folder>] [-- <the game's arguments>]";
const string Usage = "fluxion new <title> [<folder>] [options]   (see fluxion new --help)\n       " + RunUsage + "\n       " + DescribeCommand.Usage + "\n       " + SceneCommand.Usage + "\n       " + ExportCommand.Usage + "\n       " + IdeCommand.Usage + "\n       " + UseCommand.Usage + "\n       " + UpgradeCommand.Usage
    + "\n       fluxion plugin new|list|pack|look-into|add|remove|card|why|look … (fluxion plugin --help)";

if (args is ["--help" or "-h" or "help"])
{
    Console.WriteLine("usage: " + Usage);
    return 0;
}
try
{
    if (args.Length >= 1 && args[0] == "run") return Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "describe") return DescribeCommand.Run(args.AsSpan(1));
    // What a tool that follows the code starts; nobody types it.
    if (args is [CodeWorkerProgram.Command, var project]) return CodeWorkerProgram.Run(project);
    if (args.Length >= 1 && args[0] == "new") return NewProject.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "plugin") return PluginCommand.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "export") return ExportCommand.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "ide") return IdeCommand.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "use") return UseCommand.Run(args.AsSpan(1));
    if (args.Length >= 1 && args[0] == "upgrade") return UpgradeCommand.Run(args.AsSpan(1));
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
    if (!GameFolder.HasGame(folder)) return 1;
    using var run = DevelopmentRun.Start(folder);
    // The entry assembly here is the tool, so the game's build metadata cannot supply its root.
    return run.Loaded ? run.RunGame(["--project", run.ProjectFolder, .. game]) : 1;
}

internal static class GameFolder
{
    /// <summary>Whether the folder has a game's C# project; said when it has not.</summary>
    public static bool HasGame(string folder)
    {
        var project = Path.GetFullPath(Path.Combine(folder, ProjectTemplate.GameProject));
        if (File.Exists(project)) return true;
        Console.Error.WriteLine($"Missing C# game project: {project}");
        return false;
    }
}
