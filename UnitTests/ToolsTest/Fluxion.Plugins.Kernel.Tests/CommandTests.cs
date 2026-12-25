// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>The command lines <c>fluxion plugin card</c> and <c>fluxion plugin why</c>, and the build that uses the first.</summary>
static class CommandTests
{
    public static void Run(Checks check)
    {
        var work = Directory.CreateTempSubdirectory("Fluxion plugin Égi út ");
        try
        {
            Run(check, work.CreateSubdirectory("Dialogue").FullName);
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    private static void Run(Checks check, string project)
    {
        var fluxion = Path.Combine(AppContext.BaseDirectory, "fluxion.dll");

        File.WriteAllText(Path.Combine(project, "Dialogue.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><Reference Include="{typeof(Shared.Panel).Assembly.Location}" Private="false" /></ItemGroup>
              <Import Project="{Toys.EngineRoot}Code/Tools/PluginKernel/build/EditorPlugin.targets" />
            </Project>
            """);
        File.WriteAllText(Path.Combine(project, "Dialogue.cs"), """
            using Fluxion.Plugins.Kernel;
            using Fluxion.Plugins.Kernel.Tests.Shared;
            [EditorPlugin("acme.dialogue", Title = "Dialogue"), Needs("acme.scene", "1.0")] public sealed class Dialogue : EditorPlugin;
            [Panel("lines", Place = Place.Bottom)] public sealed class Lines;
            """);
        Directory.CreateDirectory(Path.Combine(project, "words"));
        File.WriteAllText(Path.Combine(project, "words", "en.json"), "{}");
        Invoke(check, 0, "build", project, "-v", "q", "-nologo", $"-p:FluxionCommand=dotnet \"{fluxion}\"");
        var card = PluginCard.Read(Directory.GetFiles(project, PluginCard.FileName, SearchOption.AllDirectories).Single());
        check.That(card is { Id: "acme.dialogue", Words: "words", Rows: [{ Values: var values }] } && values["place"] == "bottom", "a build writes the card, with what its references say");
        check.Same(string.Join(' ', Directory.GetFiles(card.Folder, "*.dll").Select(Path.GetFileName)), "Dialogue.dll", "and puts no DLL of the program beside the plugin");

        var why = Invoke(check, 0, fluxion, "plugin", "why", card.Folder);
        check.That(why.Contains("acme.dialogue") && why.Contains("Waiting") && why.Contains("acme.scene 1.0.0, which is not here"), "why a plugin is off: " + why);
        check.That(Invoke(check, 0, fluxion, "plugin", "why", card.Folder, "acme.dialogue").Contains("Waiting"), "the same for one");
        check.That(Invoke(check, 1, fluxion, "plugin", "why", card.Folder, "acme.gone").Contains("acme.gone"), "a plugin that is not there");
        check.That(Invoke(check, 1, fluxion, "plugin", "card", typeof(CommandTests).Assembly.Location).Contains("[EditorPlugin]"), "a DLL that is no plugin");
        Invoke(check, 0, fluxion, "plugin", "look", card.Folder);
        Invoke(check, 1, fluxion, "plugin", "look", Path.Combine(card.Folder, "gone"));
        Invoke(check, 2, fluxion, "plugin", "wrong");
    }

    /// <summary>Runs .NET with these arguments, and takes what it says.</summary>
    private static string Invoke(Checks check, int expected, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetTempPath() };
        // A build that stays afterwards would hold the folder.
        start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync();
        var said = process.StandardOutput.ReadToEnd() + errors.Result;
        process.WaitForExit();
        check.That(process.ExitCode == expected, $"{string.Join(' ', arguments)} ends with {process.ExitCode}, not {expected}: {said}");
        return said;
    }
}
