// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.PluginPackages;
using Fluxion.Plugins.Kernel;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion plugin</c>: plugins given from project to project (<see cref="PackageCommand"/>), the card of an editor plugin for its build, and why plugins are on or off.</summary>
internal static class PluginCommand
{
    private const string Help = PackageCommand.Help + "\n" + """
        fluxion plugin card <dll> [--references <file>]
            Write the plugin's card, editor-plugin.json, beside its DLL. A build does it after each compile, and names
            in the file the DLLs the plugin was compiled against, one on each line.
        fluxion plugin why <folder> [<id>]
            List the plugins in a folder, or one of them, each with its state and the reason. Nothing of them is run.
        fluxion plugin look <folder>
            Have Windows look over the DLLs in a folder, as it does with each that is new before it is used: at the end of a build, so that
            nobody waits for it at the first start.
        """;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        try
        {
            if (PackageCommand.Run(arguments) is { } done) return done;
            switch (arguments)
            {
                case ["--help" or "-h"]:
                    Console.WriteLine(Help);
                    return 0;
                case ["card", var dll] when !dll.StartsWith('-'):
                    return WriteCard(dll, null);
                case ["card", var dll, "--references", var file] when !dll.StartsWith('-'):
                    return WriteCard(dll, File.ReadAllLines(file));
                case ["look", var folder] when !folder.StartsWith('-'):
                    FirstLook.AtAllIn(folder);
                    return 0;
                case ["why", var folder] when !folder.StartsWith('-'):
                    return Why(folder, null);
                case ["why", var folder, var id] when !folder.StartsWith('-'):
                    return Why(folder, id);
                default:
                    Console.Error.WriteLine("usage: " + Help);
                    return 2;
            }
        }
        catch (Exception error) when (error is PluginCardException or PackageException)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private static int WriteCard(string dll, string[]? references)
    {
        var card = CardMaker.Make(dll, references);
        var file = Path.Combine(card.Folder, PluginCard.FileName);
        card.Write(file);
        FirstLook.AtAllIn(card.Folder);
        Console.WriteLine(file);
        return 0;
    }

    private static int Why(string folder, string? id)
    {
        if (!Directory.Exists(folder))
        {
            Console.Error.WriteLine($"There is no folder {Path.GetFullPath(folder)}.");
            return 1;
        }
        var states = PluginHost.Look(new() { Folders = [new(folder, FromSource: false, Ours: false)] }).States;
        if (id is not null && !states.ContainsKey(id))
        {
            Console.Error.WriteLine($"There is no plugin {id} in {Path.GetFullPath(folder)}.");
            return 1;
        }
        foreach (var (plugin, state) in states.Where(each => id is null || each.Key == id).OrderBy(each => each.Key, StringComparer.Ordinal))
            Console.WriteLine($"{plugin}  {state.Status}  {state.Reason}");
        return 0;
    }
}
