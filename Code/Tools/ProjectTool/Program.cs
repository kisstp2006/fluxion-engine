// SPDX-License-Identifier: MIT OR Apache-2.0
// fluxion run [<folder>] [-- <game's arguments>]: the game in the folder, built
// and run, its C# code loaded again as its files change.
// fluxion api [<folder>] [--out <file>]: the scripting API of the engine and of
// the game in the folder, built and loaded, as the scripting core's JSON, which
// the graph's node palette and the API reference read; its fingerprint after.
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;
using Fluxion.ProjectTool;

const string Usage = "fluxion new <title> [<folder>] [options]   (see fluxion new --help)\n       fluxion run [<folder>] [-- <the game's arguments>]\n"
                     + "       fluxion api [<folder>] [--out <file>]";

if (args is ["--help" or "-h" or "help"])
{
    Console.WriteLine("usage: " + Usage);
    return 0;
}
if (args.Length >= 1 && args[0] == "run") return Run(args.AsSpan(1));
if (args.Length >= 1 && args[0] == "api") return Api(args.AsSpan(1));
if (args.Length >= 1 && args[0] == "new") return NewProject.Run(args.AsSpan(1));
Console.Error.WriteLine("usage: " + Usage);
return 2;

// The game's own program, its code a module of the scripting host and reloaded while it runs.
static int Run(ReadOnlySpan<string> arguments)
{
    var separator = arguments.IndexOf("--");
    var ours = separator < 0 ? arguments : arguments[..separator];
    var game = separator < 0 ? [] : arguments[(separator + 1)..].ToArray();
    if (ours.Length > 1)
    {
        Console.Error.WriteLine("usage: " + Usage);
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
    var project = Path.GetFullPath(Path.Combine(folder, ProjectTemplate.GameFolder, ProjectTemplate.GameFolder + ".csproj"));
    if (File.Exists(project)) return true;
    Console.Error.WriteLine($"Missing C# game project: {project}");
    return false;
}

// The scripting API: the engine's, and in a game's folder the game's and its plugins' too, from their code built and
// loaded with every assembly it uses.
[System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The tool loads a game's code, so it runs on JIT.")]
static int Api(ReadOnlySpan<string> arguments)
{
    string? folder = null, file = null;
    for (var at = 0; at < arguments.Length; at++)
    {
        if (arguments[at] == "--out" && at + 1 < arguments.Length) file = arguments[++at];
        else if (folder is null) folder = arguments[at];
        else
        {
            Console.Error.WriteLine("usage: " + Usage);
            return 2;
        }
    }
    folder ??= ".";
    using var engineOnly = File.Exists(Path.Combine(folder, ProjectFile.FileName)) ? null : new ScriptingHost();
    if (engineOnly is null && !HasGame(folder)) return 1;
    using var run = engineOnly is null ? DevelopmentRun.Start(folder) : null;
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
    else File.WriteAllText(file, json);
    Console.Error.WriteLine($"fingerprint {api.Fingerprint:x16}");
    return 0;
}
