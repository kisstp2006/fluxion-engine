// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion describe [&lt;folder&gt;] [--out &lt;file&gt;]</c>: what a tool or an editor asks of a game's code, built
/// and loaded with every assembly it uses: its components, scripts, their fields and connections, and the scripting
/// API. Outside a game, the engine's own.</summary>
internal static class DescribeCommand
{
    public const string Usage = "fluxion describe [<folder>] [--out <file>]";

    public static int Run(ReadOnlySpan<string> arguments)
    {
        if (arguments is ["--help" or "-h"])
        {
            Console.WriteLine(Usage);
            Console.WriteLine("Describe the game's components, scripts and scripting API as JSON. Outside a game, describe the engine's.");
            return 0;
        }
        string? folder = null, file = null;
        for (var at = 0; at < arguments.Length; at++)
        {
            var argument = arguments[at];
            if (argument == "--out" && file is null && at + 1 < arguments.Length && IsPath(arguments[at + 1])) file = Path.GetFullPath(arguments[++at]);
            else if (folder is null && IsPath(argument)) folder = argument;
            else
            {
                Console.Error.WriteLine("usage: " + Usage);
                return 2;
            }
        }
        var root = Path.GetFullPath(folder ?? ".");
        var hasProject = File.Exists(Path.Combine(root, ProjectFile.FileName));
        if (folder is not null && !hasProject && !ProjectCatalog.IsEngine(root))
        {
            Console.Error.WriteLine($"No {ProjectFile.FileName} in {root}. Omit the folder to describe the engine.");
            return 1;
        }
        if (hasProject && !GameFolder.HasGame(root)) return 1;
        var code = hasProject ? OfGame(root) : OfEngine();
        if (file is null) Console.WriteLine(code.ToJson());
        else code.Write(file);
        foreach (var problem in code.Problems.Where(problem => problem.IsError)) Console.Error.WriteLine(problem);
        return code.Problems.Any(problem => problem.IsError) ? 1 : 0;
    }

    private static bool IsPath(string argument) => !argument.StartsWith('-') && !string.IsNullOrWhiteSpace(argument);

    private static CodeDescription OfEngine()
    {
        using var scripting = new ScriptingHost();
        return CodeDescription.OfLoaded(scripting);
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The tool loads a game's code, so it runs on JIT.")]
    private static CodeDescription OfGame(string root)
    {
        using var run = DevelopmentRun.Start(root);
        if (run.Game is { } game)
        {
            var context = AssemblyLoadContext.GetLoadContext(game)!;
            foreach (var used in game.GetReferencedAssemblies())
                RuntimeHelpers.RunModuleConstructor(context.LoadFromAssemblyName(used).ManifestModule.ModuleHandle);
        }
        var said = new[] { run.PluginsModule, run.GameModule }.Where(module => module != 0).SelectMany(module => run.Scripting.Host.Diagnostics(module));
        return CodeDescription.OfLoaded(run.Scripting, [.. said.Select(CodeProblem.Of)]);
    }
}
