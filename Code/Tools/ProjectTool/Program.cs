// SPDX-License-Identifier: BSD-3-Clause
// fluxion new <Name> [<folder>] [--engine <folder>]: a new game, built against
// the engine this tool came from unless --engine says another.
// fluxion run [<folder>] [-- <game's arguments>]: the game in the folder, built
// and run, its C# code loaded again as its files change.
using System.Reflection;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;

const string Usage = "fluxion new <Name> [<folder>] [--engine <folder>]\n       fluxion run [<folder>] [-- <the game's arguments>]";

if (args.Length >= 1 && args[0] == "run") return Run(args.AsSpan(1));
if (args.Length < 2 || args[0] != "new")
{
    Console.Error.WriteLine("usage: " + Usage);
    return 2;
}
var name = args[1];
string? folder = null;
var engine = typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(metadata => metadata.Key == "FluxionEngine")?.Value ?? "";
for (var at = 2; at < args.Length; at++)
{
    if (args[at] == "--engine" && at + 1 < args.Length) engine = args[++at];
    else if (folder is null) folder = args[at];
    else
    {
        Console.Error.WriteLine("usage: " + Usage);
        return 2;
    }
}
try
{
    folder ??= name;
    var written = ProjectTemplate.Create(folder, name, engine);
    Console.WriteLine($"{name} is in {Path.GetFullPath(folder)}: {written.Count} files. Build it with: dotnet build {Path.Combine(folder, name + ".slnx")}");
    return 0;
}
catch (Exception problem) when (problem is IOException or ArgumentException or UnauthorizedAccessException)
{
    Console.Error.WriteLine(problem.Message);
    return 1;
}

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
    using var run = DevelopmentRun.Start(folder);
    return run.Loaded ? run.RunGame(game) : 1;
}
