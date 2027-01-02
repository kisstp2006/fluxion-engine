// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion use</c>: has a game built with the engine's source or with an installed engine: see <see cref="ProjectEngine"/>.</summary>
internal static class UseCommand
{
    public const string Usage = "fluxion use source <folder of the engine> [<project>] | fluxion use packages [<number>] [<project>]";
    private const string Help = """
        fluxion use source <folder of the engine> [<project>]
        fluxion use packages [<number>] [<project>]

        Says what a game is built with.

          source     The engine's source in a folder of this computer. Changes of the engine are in the game with its next
                     build, and a debugger steps through its code. The folder is written into Fluxion.local.props, and a second
                     solution is made with the engine's projects in it, <name>.Source.slnx: open that one in an IDE. Neither
                     belongs in the project's Git.
          packages   An engine that is installed, by its number: 1.0.0-alpha.1. Without one, that which the project names.

        The project is the folder that this is started in, unless another is given.
        """;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        if (arguments is ["--help" or "-h"])
        {
            Console.WriteLine(Help);
            return 0;
        }
        if (arguments is ["source", var source]) return Use(source, ".");
        if (arguments is ["source", var from, var project]) return Use(from, project);
        if (arguments is ["packages"]) return UseInstalled(null, ".");
        // A number begins with a digit; a folder that does can be written as ./2d-game.
        if (arguments is ["packages", var given]) return char.IsAsciiDigit(given[0]) ? UseInstalled(given, ".") : UseInstalled(null, given);
        if (arguments is ["packages", var number, var folder]) return UseInstalled(number, folder);
        Console.Error.WriteLine("usage: " + Usage);
        return 2;
    }

    private static int UseInstalled(string? version, string project)
    {
        version ??= EngineFolders.VersionNamedBy(Path.GetFullPath(project)) ?? throw new InvalidDataException($"{Path.GetFullPath(project)} names no engine by its number: say which, or build it with a source.");
        return Use(EngineFolders.InstalledFolder(version), project);
    }

    private static int Use(string engine, string project)
    {
        engine = Path.GetFullPath(engine);
        if (!EngineFolders.IsEngine(engine)) throw new DirectoryNotFoundException($"There is no engine in {engine}.");
        var named = ProjectEngine.Of(project) ?? throw new InvalidDataException($"{Path.GetFullPath(project)} has no C# project that names an engine.");
        var changed = named.ChangeTo(engine);
        Console.WriteLine($"The game is built with the engine in {engine}.");
        foreach (var file in changed) Console.WriteLine("  " + Path.GetFileName(file));
        return 0;
    }
}
