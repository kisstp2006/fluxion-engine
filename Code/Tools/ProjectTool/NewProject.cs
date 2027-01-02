// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;

namespace Fluxion.ProjectTool;

internal static class NewProject
{
    private const string Help = """
        fluxion new <title> [<folder>] [options]
        fluxion new --list [--engine <folder>]

          --template <id>       Starter to use (see --list for the default), or the whole path of the folder of another one
          --option <id>         One of the ways the template can be made (see --list)
          --modules <id,...>    Extra modules, including their required dependencies
          --namespace <name>    C# namespace and solution name (derived from the title by default)
          --engine <folder>     Engine containing Fluxion.props (overrides FLUXION_ENGINE)
          --dry-run             Preview without creating any files

        The destination must be new or empty. It defaults to a folder named after the namespace.

        fluxion new --list
        fluxion new "Night Flight" --dry-run
        fluxion new "Night Flight" "./My games/NightFlight" --template <id> --modules <id,...>
        """;

    public static int Run(ReadOnlySpan<string> args)
    {
        if (args is ["--help" or "-h"])
        {
            Console.WriteLine(Help);
            return 0;
        }
        var values = new Dictionary<string, string>();
        var positional = new List<string>();
        for (int i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (!key.StartsWith('-'))
            {
                positional.Add(key);
                continue;
            }
            if (values.ContainsKey(key)) return Error($"Repeated option '{key}'.");
            if (key is "--list" or "--dry-run") values.Add(key, "");
            else if (key is "--engine" or "--template" or "--option" or "--namespace" or "--modules")
            {
                if (++i == args.Length || string.IsNullOrWhiteSpace(args[i]) || args[i].StartsWith('-'))
                    return Error($"Expected a value after {key}.");
                values.Add(key, args[i]);
            }
            else return Error($"Unknown option '{key}'.");
        }
        var list = values.ContainsKey("--list");
        if (list && (positional.Count != 0 || values.Keys.Any(k => k is not ("--list" or "--engine"))))
            return Error("Only --engine can be combined with --list.");
        if (!list && positional.Count is not (1 or 2)) return Error("Provide a title and optionally a destination folder.");

        var catalog = new ProjectCatalog(values.GetValueOrDefault("--engine") ?? ProjectCatalog.FindEngine());
        if (list)
        {
            Console.WriteLine($"Templates (default: {catalog.Starters[0].Id})");
            foreach (var group in catalog.Starters.GroupBy(s => s.Group))
            {
                Console.WriteLine($"  {group.Key}");
                foreach (var item in group)
                {
                    Console.WriteLine($"    {item.Id,-22} {item.Name,-16} {item.Description}");
                    foreach (var option in item.Options) Console.WriteLine($"      --option {option.Id,-11} {option.Name}");
                }
            }
            Console.WriteLine("Modules");
            foreach (var item in catalog.Modules)
            {
                var needs = item.Requires.Length == 0 ? "" : $" (requires {string.Join(", ", item.Requires)})";
                Console.WriteLine($"  {item.Id,-16} {item.Name}{needs}");
            }
            return 0;
        }

        var title = positional[0];
        var name = values.GetValueOrDefault("--namespace") ?? ProjectTemplate.SuggestName(title);
        var folder = positional.Count == 2 ? positional[1] : name;
        var modules = values.GetValueOrDefault("--modules")?.Split(',', StringSplitOptions.TrimEntries);
        var plan = ProjectTemplate.Plan(catalog, folder, title, values.GetValueOrDefault("--template"), modules, name, values.GetValueOrDefault("--option"));

        var preview = values.ContainsKey("--dry-run");
        if (!preview) plan.Create();
        Console.WriteLine($"{(preview ? "Preview" : "Created")} {plan.Name} ({plan.Starter.Name}) in {plan.Folder}");
        if (plan.Modules.Count > 0) Console.WriteLine("Modules: " + string.Join(", ", plan.Modules.Select(m => m.Id)));
        if (preview)
            foreach (var file in plan.Files) Console.WriteLine("  " + file);
        else
        {
            Console.WriteLine($"  dotnet build \"{plan.Solution}\"");
            Console.WriteLine($"  fluxion run \"{plan.Folder}\"");
        }
        return 0;
    }

    private static int Error(string message)
    {
        Console.Error.WriteLine($"{message} See 'fluxion new --help'.");
        return 2;
    }
}
