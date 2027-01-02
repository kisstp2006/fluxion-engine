// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Project;
using static Fluxion.PluginPackages.Tests.Trial;

namespace Fluxion.PluginPackages.Tests;

/// <summary>Plugins begun from the engine's template, beside a game and as a project of their own.</summary>
internal static class NewPluginTests
{
    private static readonly ProjectCatalog Catalog = new(ProjectCatalog.FindEngine());

    private static string NewProject(string template, string title, string? option = null)
    {
        var folder = Path.Combine(NewFolder("made"), "Project");
        ProjectTemplate.Plan(Catalog, folder, title, template, option: option).Create();
        return folder;
    }

    private static bool Has(string folder, string path) => File.Exists(Path.Combine(folder, path)) || Directory.Exists(Path.Combine(folder, path));
    private static string Read(string folder, string path) => File.ReadAllText(Path.Combine(folder, path));

    public static void IsAProjectOfItsOwn()
    {
        foreach (var option in NewPlugin.Options(Catalog))
        {
            var (isForGame, isForEditor) = (option.Id != "editor", option.Id != "game");
            var project = NewProject("plugin", "Say \"hi\"", option.Id);
            var folder = Path.Combine(project, "Plugins", "SayHi");
            Check(Has(folder, "Engine") == isForGame && Has(folder, "Example") == isForGame && Has(project, "Tests") == isForGame, $"{option.Id}: the half for the game, with an example and a test");
            Check(Has(folder, "Editor") == isForEditor, $"{option.Id}: the half for the editor");
            Check(InstalledPlugins.EnabledIn(project).Contains("SayHi") == isForGame, $"{option.Id}: what the game has is switched on");
            var solution = Read(project, "SayHi.slnx");
            Check(solution.Contains("Path=\"Tests/Tests.csproj\"") == isForGame && solution.Contains("Path=\"Plugins/SayHi/Editor/SayHi.Editor.csproj\"><Build Project=\"false\" />") == isForEditor, $"{option.Id}: the solution lists what there is: {solution}");

            var packer = new PluginPacker(folder);
            var about = packer.Describe();
            var faults = string.Join(" ", packer.Faults(about));
            Check(faults.Length == 0, $"{option.Id}: it can be given out as it is: {faults}");
            Check((about.Id, about.Name, about.Version, about.LicenseFile) == ("sayhi", "Say \"hi\"", "1.0.0", "LICENSE"), $"{option.Id}: it says what it is: {about}");
            Check(about.Needs.SequenceEqual(isForGame ? ["Renderer3D"] : []) && about.Plugins.SequenceEqual(isForGame ? ["SayHi"] : []), $"{option.Id}: what it is built on");
        }
    }

    public static void IsBegunInAProject()
    {
        var project = NewProject("2d-basic", "Night Flight");
        var before = Everything(project);
        var folder = NewPlugin.Make(project, "Dialogue tools");
        Check(folder == Path.Combine(project, "Plugins", "DialogueTools") && Has(folder, "Engine/DialogueToolsPlugin.cs") && Has(folder, "Editor/DialogueTools.Editor.csproj"), "it has a folder of its own");
        Check(!Has(project, "Tests") && Read(project, "Plugins/DialogueTools/Example/Turning.json").Contains(Read(folder, "Assets/Orange.mat3d.uid").Trim()), "the room around it stays out, and its example finds its assets");
        Check(InstalledPlugins.EnabledIn(project) is var enabled && enabled.Contains("DialogueTools") && enabled.Contains("Renderer3D") && enabled.Contains("Renderer2D"), "it is on with what it is built on: " + string.Join(", ", enabled));
        foreach (var solution in Directory.GetFiles(project, "*.slnx"))
            Check(File.ReadAllText(solution).Contains("Plugins/DialogueTools/Editor/DialogueTools.Editor.csproj") && (!solution.EndsWith(".Source.slnx") || File.ReadAllText(solution).Contains("Renderer3D")), $"{solution} lists it");
        var changed = before.Except(Everything(project)).Select(line => line.Split(' ')[0]).ToArray();
        Check(changed.All(path => path is "project.fluxion" or "NightFlight.slnx" or "NightFlight.Source.slnx" || path.EndsWith(".csproj")), "nothing else is another: " + string.Join(", ", changed));

        var made = Everything(project);
        Refused(() => NewPlugin.Make(project, "Dialogue Tools"), "a name that is taken");
        Check(Everything(project).SequenceEqual(made), "refused, all is as it was");
        Refused(() => NewPlugin.Make(NewFolder("no project"), "Dialogue"), "a folder that is no project");
        NewPlugin.Make(project, "Árnyék", "game");
        Check(new PluginPacker(Path.Combine(project, "Plugins/Árnyék")).Describe().Id == "arnyek" && !Has(project, "Plugins/Árnyék/Editor"), "a name with letters that an id cannot have");
    }
}
