// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using static Fluxion.PluginPackages.Tests.Trial;

namespace Fluxion.PluginPackages.Tests;

internal static class InstallTests
{

    private static InstalledNote Install(string file, string project, Func<PlannedFile, bool>? isTicked = null, Func<PlannedFile, IfOther>? choose = null)
    {
        using var package = PluginPackage.Open(file);
        var plan = InstallPlan.For(package, project);
        return plan.Put([.. plan.Files.Where(isTicked ?? (_ => true))], choose);
    }

    private static string Read(string project, string path) => File.ReadAllText(Path.Combine(project, path));

    public static void LeavesTheProjectAsBefore()
    {
        var (project, file) = (Project(), Packed(Plugin().Folder));
        var before = Everything(project);
        var note = Install(file, project);
        Check(Read(project, "Plugins/Dialogue/LICENSE") == "Do as you like.\n" && File.Exists(Path.Combine(project, "Plugins/Dialogue/Engine/DialoguePlugin.cs")), "the files are in a folder of the plugin's");
        Check(Read(project, "project.fluxion").Contains("\"Own\", \"Dialogue\"") && note.SwitchedOn is ["Dialogue"], "it is switched on, and the others are on still: " + Read(project, "project.fluxion"));
        Check(InstalledPlugins.In(project) is [{ Id: "acme.dialogue", Name: "Dialogue", Note: not null }], "the project knows it");
        Check(!Directory.Exists(Path.Combine(project, ".fluxion")), "nothing of the installing is left");
        var installed = Everything(project);
        using (var again = PluginPackage.Open(file))
        {
            var others = string.Join(", ", InstallPlan.For(again, project).Files.Where(planned => planned.State != FileState.Same).Select(planned => planned.File.Path));
            Check(others.Length == 0, "looked at again, all is the same, but for " + others);
        }
        Install(file, project);
        Check(Everything(project).SequenceEqual(installed), "installed twice it is as installed once");
        Check(InstalledPlugins.Remove(project, "acme.dialogue").Count == 0 && Everything(project).SequenceEqual(before), "taken out, the project is as before: " + string.Join("\n", Everything(project).Except(before)));
        Refused(() => InstalledPlugins.Remove(project, "acme.dialogue"), "what is not there");
    }

    public static void BringsItsSettings()
    {
        var (project, folder) = (Project(), Plugin().Folder);
        Write(folder, "package.json", """{ "fluxion_package": 1, "id": "acme.dialogue", "settings": { "dialogue": { "speed": 1.5, "font": "res://talk.ttf" }, "application": { "name": "Theirs" }, "plugins": { "enabled": [] } } }""");
        var (before, file) = (Everything(project), Packed(folder));
        Install(file, project);
        using (var said = System.Text.Json.JsonDocument.Parse(Read(project, "project.fluxion")))
        {
            Check(said.RootElement.GetProperty("dialogue").GetProperty("speed").GetDouble() == 1.5, "the project has the plugin's settings");
            Check(said.RootElement.GetProperty("application").GetProperty("name").GetString() == "Mine" && said.RootElement.GetProperty("plugins").GetProperty("enabled").GetArrayLength() == 3, "what it says itself stays");
        }
        InstalledPlugins.Remove(project, "acme.dialogue");
        Check(Everything(project).SequenceEqual(before), "they go with the plugin: " + Read(project, "project.fluxion"));

        Install(file, project);
        File.WriteAllText(Path.Combine(project, "project.fluxion"), Read(project, "project.fluxion").Replace("1.5", "2"));
        InstalledPlugins.Remove(project, "acme.dialogue");
        Check(Read(project, "project.fluxion").Contains("\"speed\": 2"), "changed ones stay: " + Read(project, "project.fluxion"));
    }

    public static void IsInstalledAndOff()
    {
        var (project, file) = (Project(), Packed(Plugin().Folder));
        var before = Read(project, "project.fluxion");
        using (var package = PluginPackage.Open(file))
        {
            var plan = InstallPlan.For(package, project);
            Check(plan.Put(plan.Files, switchesOn: false).SwitchedOn.Count == 0, "nothing is switched on");
        }
        Check(Read(project, "project.fluxion") == before, "the project's file is as it was");
    }

    public static void TakesOnlyWhatIsTicked()
    {
        var (project, file) = (Project(), Packed(Plugin().Folder));
        var before = Everything(project);
        using (var package = PluginPackage.Open(file))
        {
            var plan = InstallPlan.For(package, project);
            PlannedFile[] example = [.. plan.Files.Where(planned => planned.File.Part == PackagePart.Example)];
            Check(plan.Missing(example).Single() is { Of.File.Path: "Example/talk.json", Missing: "Assets/door.glb" }, "the scene would miss its model");
            Check(!plan.Missing(plan.Files).Any() && plan.Files.All(planned => planned.State == FileState.New), "and with all of them nothing is missing");
        }
        var note = Install(file, project, planned => planned.File.Part == PackagePart.Assets);
        Check(note.Files.Select(installed => installed.Path).Order(StringComparer.Ordinal).SequenceEqual(((string[])["Assets/door.glb", "Assets/door.glb.import", "Assets/door.glb.uid", "LICENSE", "package.json"]).Order(StringComparer.Ordinal)),
            "the ticked ones, and the license with them: " + string.Join(", ", note.Files.Select(installed => installed.Path)));
        Check(note.SwitchedOn.Count == 0 && !Read(project, "project.fluxion").Contains("Dialogue"), "without its half for the game nothing is switched on");
        InstalledPlugins.Remove(project, "acme.dialogue");
        Check(Everything(project).SequenceEqual(before), "and out again");
    }

    public static void GivesNewIds()
    {
        var (folder, model, scene) = Plugin();
        var project = Project();
        WriteAsset(project, "Assets/door of mine.glb", "another door", model);
        Install(Packed(folder), project);
        Check(AssetId.TryParse(Read(project, "Plugins/Dialogue/Assets/door.glb.uid").Trim(), out var now) && now != model, "an id that another file has is not given twice");
        Check(Read(project, "Plugins/Dialogue/Example/talk.json") == $"{{ \"model\": \"{now}\" }}", "the scene names the door by its new id");
        Check(Read(project, "Plugins/Dialogue/Example/talk.json.uid").Trim() == scene.ToString() && Read(project, "Assets/door of mine.glb.uid").Trim() == model.ToString(), "all others keep theirs");
        InstalledPlugins.Remove(project, "acme.dialogue");
        Check(!Directory.Exists(Path.Combine(project, "Plugins/Dialogue")), "it goes whole all the same");
    }

    public static void AsksAboutOthers()
    {
        var file = Packed(Plugin().Folder);
        foreach (var how in Enum.GetValues<IfOther>())
        {
            var project = Project();
            Install(file, project);
            var id = Read(project, "Plugins/Dialogue/Assets/door.glb.uid");
            Write(project, "Plugins/Dialogue/Assets/door.glb", "my door");
            var asked = new List<string>();
            Install(file, project, choose: planned =>
            {
                asked.Add(planned.File.Path);
                return how;
            });
            Check(asked is ["Assets/door.glb"], "only what the user changed is asked about");
            Check(Read(project, "Plugins/Dialogue/Assets/door.glb") == (how == IfOther.Replace ? "a door" : "my door") && Read(project, "Plugins/Dialogue/Assets/door.glb.uid") == id, $"{how}: what is there, called as before");
            var beside = Path.Combine(project, "Plugins/Dialogue/Assets/door 2.glb");
            Check(File.Exists(beside) == (how == IfOther.KeepBoth), $"{how}: the other beside it");
            if (how == IfOther.KeepBoth) Check(File.ReadAllText(beside) == "a door" && File.ReadAllText(beside + ".uid") is var other && other != id && Read(project, "Plugins/Dialogue/Example/talk.json").Contains(other.Trim()), "with an id of its own, which the scene names");
            var left = InstalledPlugins.Remove(project, "acme.dialogue");
            Check(how == IfOther.Replace ? left.Count == 0 : left.Order(StringComparer.Ordinal).SequenceEqual(["Plugins/Dialogue/Assets/door.glb", "Plugins/Dialogue/Assets/door.glb.import", "Plugins/Dialogue/Assets/door.glb.uid"]),
                $"{how}: what the user changed stays, with its id: {string.Join(", ", left)}");
        }
    }

    public static void TakesANewerVersion()
    {
        var (folder, _, _) = Plugin();
        var project = Project();
        Install(Packed(folder), project);
        File.Delete(Path.Combine(folder, "Editor/DialogueEditor.cs"));
        Write(folder, "Engine/DialoguePlugin.cs", Read(folder, "Engine/DialoguePlugin.cs").Replace("1.2.0", "1.3.0"));
        Write(folder, "Engine/Voice.cs", "namespace Acme.Game.Plugins.Dialogue;\n");
        Write(folder, "Assets/door.glb", "a better door");
        var id = Read(project, "Plugins/Dialogue/Assets/door.glb.uid");
        var note = Install(Packed(folder), project, choose: planned => throw new InvalidOperationException("nobody changed " + planned.File.Path));
        Check(note.Version == "1.3.0" && note.SwitchedOn is ["Dialogue"], "the newer one is noted");
        Check(Read(project, "Plugins/Dialogue/Assets/door.glb") == "a better door" && Read(project, "Plugins/Dialogue/Assets/door.glb.uid") == id, "what changed is new, by the same id");
        Check(File.Exists(Path.Combine(project, "Plugins/Dialogue/Engine/Voice.cs")) && !File.Exists(Path.Combine(project, "Plugins/Dialogue/Editor/DialogueEditor.cs")), "what came is there, and what went is gone");
    }

    public static void ChangesAllOrNothing()
    {
        var (project, file) = (Project(), Packed(Plugin().Folder));
        var before = Everything(project);
        using (File.Open(Path.Combine(project, "project.fluxion"), FileMode.Open, FileAccess.Read, FileShare.Read))
            Check(Refused(() => Install(file, project), "a file that another program holds").StartsWith("Nothing was changed", StringComparison.Ordinal), "it is said that nothing was changed");
        Check(Everything(project).SequenceEqual(before), "and nothing was");
    }
}
