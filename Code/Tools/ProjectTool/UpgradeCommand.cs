// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Project;
using Fluxion.Upgrades;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion upgrade</c>: has a project that was made with an older engine fit this one: see <see cref="UpgradePlan"/>.</summary>
internal static class UpgradeCommand
{
    public const string Usage = "fluxion upgrade [list | check | back] [<project>] [--engine <folder>] [--without-check] [--json]";
    private const string List = "list", Check = "check", Back = "back", Engine = "--engine", Json = "--json", Unchecked = "--without-check";
    private const string Help = """
        Has a game that was made with an older engine fit this one. The project is copied beside itself first; then its code,
        its scenes and the engine's number are changed, the game is built, and each scene is opened once.

          list     Says what would be changed, and what is left to do by hand. Nothing is changed.
          check    Builds the game and opens each scene once, with nothing to see or hear.
          back     Puts back every file as it was before the last upgrade. Files that are new since stay.

        --engine <folder>   The engine to go to. Without it, the one that this tool belongs to.
        --without-check     Changes the project and runs no code of it.
        --json              What is listed, and what was done, for another program: one object in a line for each step.

        The exit code is 1 when something is left to do by hand or does not work, and when nothing could be done.
        """;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        string? task = null, project = null, engine = null;
        var (isJson, isChecked) = (false, true);
        for (var at = 0; at < arguments.Length; at++)
        {
            if (arguments[at] is "--help" or "-h")
            {
                Console.WriteLine(Usage);
                Console.WriteLine(Help);
                return 0;
            }
            if (arguments[at] == Json) isJson = true;
            else if (arguments[at] == Unchecked) isChecked = false;
            else if (arguments[at] == Engine && at + 1 < arguments.Length) engine = arguments[++at];
            else if (at == 0 && arguments[at] is List or Check or Back) task = arguments[at];
            else if (project is null && !arguments[at].StartsWith('-')) project = arguments[at];
            else
            {
                Console.Error.WriteLine("usage: " + Usage);
                return 2;
            }
        }
        project = Path.GetFullPath(project ?? ".");
        engine ??= ProjectCatalog.FindEngine();
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, pressed) =>
        {
            pressed.Cancel = true;
            stop.Cancel();
        };
        return task switch
        {
            List => Show(UpgradePlan.For(project, engine), isJson),
            Check => Tell(CheckOf(project, isJson, stop.Token), isJson),
            Back => GoBack(project),
            _ => Upgrade(project, engine, isJson, isChecked, stop.Token),
        };
    }

    private static int Show(UpgradePlan plan, bool isJson)
    {
        if (isJson)
        {
            Console.WriteLine(plan.ToJson());
            return 0;
        }
        Console.WriteLine($"{plan.From ?? "an unknown engine"} to {plan.To}");
        foreach (var part in plan.Items.GroupBy(static item => item.Part))
        {
            Console.WriteLine(part.Key switch { UpgradePart.Automatic => "Changed for you:", UpgradePart.ByHand => "Left to do by hand:", _ => "Plugins:" });
            foreach (var item in part)
            {
                Console.WriteLine($"  {item.Title}{(item is { Part: UpgradePart.ByHand } ? ": " + item.Why : item.IsReady ? "" : ": made for a later engine")}");
                foreach (var file in item.Files)
                    foreach (var line in file.Places.SelectMany(static place => place))
                        Console.WriteLine($"    {file.Path}({line.Number}) {line.Sort switch { LineSort.Before => '-', LineSort.After => '+', _ => ' ' }} {line.Text}");
            }
        }
        return plan.Items.All(static item => item.IsReady) ? 0 : 1;
    }

    private static int Upgrade(string project, string engine, bool isJson, bool isChecked, CancellationToken stop)
    {
        var plan = UpgradePlan.For(project, engine);
        if (plan.From == plan.To)
        {
            Console.Error.WriteLine($"The project is made with {plan.To} already.");
            return 1;
        }
        var report = plan.Do(file => { if (isJson) Step("copy", file); }, stop);
        if (isJson) Step("done", report.Backup);
        else Console.WriteLine($"{report.Changed.Count + report.Made.Count} files are changed. The project as it was: {report.Backup}");
        var problems = isChecked ? CheckOf(project, isJson, stop) : [];
        (report with { Problems = problems }).Write(project);
        var isWell = Tell(problems, isJson) == 0;
        return (isJson || Show(plan, isJson: false) == 0) && isWell ? 0 : 1;
    }

    private static IReadOnlyList<string> CheckOf(string project, bool isJson, CancellationToken stop) => UpgradeCheck.Run(project,
        building: () => { if (isJson) Step("build", ""); else Console.WriteLine("Building the game"); },
        opening: scene => { if (isJson) Step("scene", scene); else Console.WriteLine($"Opening {scene}"); }, stop);

    private static int Tell(IReadOnlyList<string> problems, bool isJson)
    {
        foreach (var problem in problems)
            if (isJson) Step("problem", problem);
            else Console.Error.WriteLine(problem);
        return problems.Count == 0 ? 0 : 1;
    }

    private static int GoBack(string project)
    {
        if (UpgradeReport.Of(project) is not { CanRestore: true } last)
        {
            Console.Error.WriteLine("There is no upgrade to take back, or its copy is gone.");
            return 1;
        }
        Console.WriteLine($"{last.Restore(project).Count} files are as they were before the upgrade to {last.To}.");
        return 0;
    }

    private static void Step(string step, string of) => Console.WriteLine($"{{\"step\":\"{step}\",\"of\":\"{JsonEncodedText.Encode(of)}\"}}");
}
