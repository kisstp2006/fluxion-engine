// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel;

namespace Fluxion.ProjectTool;

/// <summary><c>fluxion plugin</c>: the card of an editor plugin, for its build.</summary>
internal static class PluginCommand
{
    private const string Help = """
        fluxion plugin card <dll> [--references <file>]
            Write the plugin's card, editor-plugin.json, beside its DLL. A build does it after each compile, and names
            in the file the DLLs the plugin was compiled against, one on each line.
        """;

    public static int Run(ReadOnlySpan<string> arguments)
    {
        try
        {
            switch (arguments)
            {
                case ["--help" or "-h"]:
                    Console.WriteLine(Help);
                    return 0;
                case ["card", var dll] when !dll.StartsWith('-'):
                    return WriteCard(dll, null);
                case ["card", var dll, "--references", var file] when !dll.StartsWith('-'):
                    return WriteCard(dll, File.ReadAllLines(file));
                default:
                    Console.Error.WriteLine("usage: " + Help);
                    return 2;
            }
        }
        catch (PluginCardException error)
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
        Console.WriteLine(file);
        return 0;
    }
}
