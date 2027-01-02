// SPDX-License-Identifier: MIT OR Apache-2.0
using static Fluxion.Upgrades.Tests.Trial;

namespace Fluxion.Upgrades.Tests;

/// <summary>A whole upgrade: its list, its backup, and the way back.</summary>
internal static class PlanTests
{
    private const string Water = "void main() {\n  let tint = u_tint;\n  let u_tinted = 1;\n}\n";

    private static readonly UpgradeStep[] Steps =
    [
        new Step(static job => { job.RenameMember("Made.Drawing.Sprite", "Tint", "Color"); job.RenameField("Sprite", "tint", "color"); job.ByHand(".fxs", "u_tint", "use u_color"); }, title: "Sprite.Tint is now Sprite.Color"),
        new Step(static _ => throw new InvalidOperationException("a step of a later engine has run"), "1.0.0-alpha.3"),
        new Step(static _ => throw new InvalidOperationException("a step of an older engine has run"), Old),
    ];

    private static string OldTown()
    {
        var project = Project(("Game/Fox.cs", "class Fox\n{\n    void Hurt(Sprite sprite)\n    {\n        sprite.Tint = 1;\n    }\n}\n"), ("Game/Lamp.cs", "class Lamp : Sprite { int Half => Tint / 2; }\n"), ("Assets/Water.fxs", Water),
            ("scenes/main.json", "{ \"fluxion_scene\": 3, \"entities\": [ { \"Sprite\": { \"tint\": 1 } } ] }"), ("Game/bin/made.dll", "built"), (".git/HEAD", "a history"), (".fluxion/index.bin", "kept"),
            ("Plugins/Dialogue/installed.json", "{ \"id\": \"acme.dialogue\", \"name\": \"Dialogue\", \"version\": \"1.4.0\" }"), ("Plugins/Dialogue/package.json", "{ \"fluxion_package\": 1, \"id\": \"acme.dialogue\", \"name\": \"Dialogue\", \"fluxion\": \"1.0.0-alpha.1\" }"),
            ("Plugins/Tree/installed.json", "{ \"id\": \"b.tree\", \"name\": \"Tree\", \"version\": \"0.9\" }"), ("Plugins/Tree/package.json", "{ \"fluxion_package\": 1, \"id\": \"b.tree\", \"name\": \"Tree\", \"fluxion\": \"1.0.0-alpha.3\" }"));
        File.WriteAllBytes(Path.Combine(project, "Assets/door.glb"), [(byte)'{', 0xFF, 0, 1, 2]);
        return project;
    }

    public static void ListsWithoutChanging()
    {
        var project = OldTown();
        var before = Everything(project);
        var plan = UpgradePlan.For(project, Engine, Steps);
        Check(Everything(project).SequenceEqual(before), "the project is as it was");
        Same((plan.From, plan.To), (Old, New), "the numbers");
        Same(string.Join('\n', plan.Items.Select(item => $"{item.Part} {item.Title} {item.IsReady} {item.Files.Count}")),
            "Automatic Sprite.Tint is now Sprite.Color True 3\nAutomatic Engine 1.0.0-alpha.2 True 1\nByHand Sprite.Tint is now Sprite.Color False 1\nPlugin Dialogue 1.4.0 True 0\nPlugin Tree 0.9 False 0", "the list");
        Same(Text(plan.Items[0].Files[0]), "Game/Fox.cs\n4       {\n5 -         sprite.Tint = 1;\n5 +         sprite.Color = 1;\n6       }", "the lines of a file");
        Same(Text(plan.Items[2].Files[0]), "Assets/Water.fxs\n2   let tint = u_tint;", "a line to change by hand");
        Same(plan.Items[2].Why, "use u_color", "what to do there");
        Check(Text(plan.Items[1].Files[0]).Contains($"3 -     <FluxionVersion>{Old}</FluxionVersion> <!-- the engine -->"), "the engine's number: " + Text(plan.Items[1].Files[0]));
        var list = UpgradeList.Of(plan.ToJson());
        Same(list.Items.Count, plan.Items.Count, "the list for another program");
        Same(Text(list.Items[0].Files[0]), Text(plan.Items[0].Files[0]), "its lines");
    }

    private static string Text(ChangedFile file) => file.Path + string.Concat(file.Places.SelectMany(static place => place).Select(static line => $"\n{line.Number} {line.Sort switch { LineSort.Before => '-', LineSort.After => '+', _ => ' ' }} {line.Text}"));

    public static void IsTakenBack()
    {
        var project = OldTown();
        var before = Everything(project);
        var report = UpgradePlan.For(project, Engine, Steps).Do();
        Check(Path.GetFileName(report.Backup).StartsWith("Old Town backup ") && report.Backup.EndsWith($"({Old})"), "the copy's name: " + report.Backup);
        Check(Everything(report.Backup).SequenceEqual(before.Where(static file => !file.StartsWith("Game/bin") && !file.StartsWith(".git"))), "the copy is whole, without what is built");
        Check(Read(project, "Game/Fox.cs").Contains("sprite.Color = 1") && Read(project, "Directory.Build.props").Contains(New) && Read(project, "scenes/main.json").Contains("color"), "the project is changed");
        Check(UpgradePlan.For(project, Engine, Steps).Items.All(static item => item.Part != UpgradePart.Automatic || item.Files.Count == 0), "nothing is left to change");
        var last = UpgradeReport.Of(project)!;
        Check(last is { CanRestore: true, To: New } && last.Changed.Count == 4, "the report is kept: " + last);
        Check(last.ChangedSince(project).Count == 0, "nobody changed a file since");
        Write(project, "Game/New.cs", "class New;");
        Write(project, "Assets/Water.fxs", Water + "// by hand\n");
        Same(string.Join(' ', last.ChangedSince(project)), "Assets/Water.fxs", "what somebody changed since");
        last.Restore(project);
        Check(File.Exists(Path.Combine(project, "Game/New.cs")), "a file that is new since stays");
        File.Delete(Path.Combine(project, "Game/New.cs"));
        Check(Everything(project).SequenceEqual(before), "all else is byte for byte as before");
        Check(UpgradeReport.Of(project) is { CanRestore: false }, "it is taken back once");
    }

    public static void IsAllOrNothing()
    {
        var project = OldTown();
        var before = Everything(project);
        var plan = UpgradePlan.For(project, Engine, Steps);
        using (File.Open(Path.Combine(project, "Game/Lamp.cs"), FileMode.Open, FileAccess.Read, FileShare.Read))
            try
            {
                plan.Do();
                Check(false, "a file that is held cannot be changed");
            }
            catch (IOException refused) { Check(refused.Message.StartsWith("Nothing was changed"), "why: " + refused.Message); }
        Check(Everything(project).SequenceEqual(before), "the project is as it was");
        Check(UpgradeReport.Of(project) is null, "nothing is reported");
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        var folders = Directory.GetDirectories(Path.GetDirectoryName(project)!).Length;
        try { plan.Do(stop: stopped.Token); }
        catch (OperationCanceledException) { }
        Same(Directory.GetDirectories(Path.GetDirectoryName(project)!).Length, folders, "a copy that is stopped leaves nothing");
    }

    /// <summary>The engine's own steps are in their order, and each says what it is.</summary>
    public static void OwnStepsAreWhole()
    {
        Check(UpgradeSteps.All.All(static step => step.Title.Length > 0 && step.Why.Length > 0), "each has its words");
        Same(UpgradeSteps.All.Select(static step => step.Id).Distinct().Count(), UpgradeSteps.All.Count, "each has a name of its own");
        Check(UpgradeSteps.Between(UpgradeSteps.All, null, "9999").SequenceEqual(UpgradeSteps.All), "they are in the order of their versions");
    }
}
