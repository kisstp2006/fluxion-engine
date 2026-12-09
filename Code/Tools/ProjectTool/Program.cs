// SPDX-License-Identifier: BSD-3-Clause
// fluxion new <Name> [<folder>] [--engine <folder>]: a new game, built against
// the engine this tool came from unless --engine says another.
using System.Reflection;
using Fluxion.Core.Project;

const string Usage = "fluxion new <Name> [<folder>] [--engine <folder>]";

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
