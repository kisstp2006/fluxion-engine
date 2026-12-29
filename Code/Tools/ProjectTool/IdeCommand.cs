// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion ide</c>: gives an older project what a new one has for C# IDEs: see <see cref="IdeFiles"/>.</summary>
internal static class IdeCommand
{
    public const string Usage = "fluxion ide [<folder>] [--engine <folder>]";
    private const string Help = $"""
        {Usage}

        Writes what a project made by an older engine lacks to be started from a C# IDE: the launch
        profiles in Game/Properties/launchSettings.json and .vscode/launch.json, with which the game
        joins the editor that has the project open, the engine projects its solution does not list, and
        the sorts of files that Game/Game.csproj does not give the generators, for names in code.
        Files that are there stay as they are, and a second run changes nothing. The engine is the one
        the project's Directory.Build.props names, unless --engine says another.
        """;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        if (arguments is ["--help" or "-h"])
        {
            Console.WriteLine(Help);
            return 0;
        }
        string? folder = null, engine = null;
        for (var at = 0; at < arguments.Length; at++)
        {
            if (arguments[at] == "--engine" && engine is null && at + 1 < arguments.Length) engine = arguments[++at];
            else if (folder is null && !arguments[at].StartsWith('-') && !string.IsNullOrWhiteSpace(arguments[at])) folder = arguments[at];
            else
            {
                Console.Error.WriteLine("usage: " + Usage);
                return 2;
            }
        }
        var done = IdeFiles.Add(folder ?? ".", engine);
        foreach (var line in done) Console.WriteLine(line);
        if (done.Count == 0) Console.WriteLine("Nothing was missing.");
        return 0;
    }
}
