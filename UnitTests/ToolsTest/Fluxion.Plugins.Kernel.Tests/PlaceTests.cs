// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel.Tests.Shared;

namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>Plugins that come and go with the places they are looked for in, while the program runs.</summary>
static class PlaceTests
{
    public static void Run(Checks check)
    {
        ComeAndGo(check);
        TakesItsPlace(check);
        WaitsForTrust(check);
        IsRenewed(check);
    }

    private static string Folder(string name) => Path.Combine(Toys.Folder, name);

    private static string? Draw(PluginHost host, string row) => host.Context.FindRow(row) is { } found ? host.Context.Make<Panel>(found)?.Draw() : null;

    private static void ComeAndGo(Checks check)
    {
        PluginFolder ours = new(Folder("ours"), FromSource: true, Ours: true), project = new(Folder("project"), FromSource: true, Ours: false);
        var scene = Toys.Plugin("Halls", """
            [EditorPlugin("acme.halls")] public sealed class HallsPlugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do("halls"); }
            [Service] public sealed class Halls { public string Open => "hall"; }
            """, ours.Path);
        Toys.Plugin("Lamps", """
            [EditorPlugin("acme.lamps"), Needs("acme.halls", "1.0")] public sealed class LampsPlugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do("lamps"); }
            [Panel("lamps")] public sealed class LampsPanel(Halls halls) : Panel { public override string Draw() => "a lamp in the " + halls.Open; }
            """, project.Path, scene);
        using var host = PluginHost.Start(new() { Folders = [ours] });
        check.Same(Editor.Take(), "halls", "what comes with the program");
        var changed = 0;
        host.Changed += () => changed++;

        host.LookIn([ours, project]);
        check.Same(Editor.Take(), "lamps", "a project's own is started, and nothing else again");
        check.Same(Draw(host, "acme.lamps.lamps"), "a lamp in the hall", "and uses what is there");
        check.Same(changed, 1, "which is told once");

        host.LookIn([ours]);
        check.That(host.Context.FindRow("acme.lamps.lamps") is null && !host.Order.States.ContainsKey("acme.lamps"), "it goes with its place");
        check.Same(host.Order.States["acme.halls"].Status, PluginStatus.On, "and the others stay");

        host.SwitchOff("acme.lamps");
        host.LookIn([ours, project]);
        check.Same(host.Order.States["acme.lamps"].Status, PluginStatus.Off, "one that was switched off is off when it comes back");
        host.SwitchOn("acme.lamps");
        check.Same(Draw(host, "acme.lamps.lamps"), "a lamp in the hall", "until it is switched on");
        check.Same(string.Join("; ", host.Problems), "", "problems");
    }

    private static void IsRenewed(Checks check)
    {
        PluginFolder place = new(Folder("written"), FromSource: true, Ours: false);
        using var host = PluginHost.Start(new() { Folders = [place] });
        check.Same(host.Order.States.Count, 0, "nothing was built there yet");
        Build("acme.written", "first");
        host.Renew(place);
        check.Same(Draw(host, "acme.written.one"), "first", "what was built there is found");
        Build("acme.written", "second");
        host.Renew(place);
        check.Same(Draw(host, "acme.written.one"), "second", "and its newer code is taken");
        Build("acme.other", "third");
        host.Renew(place);
        check.Same(Draw(host, "acme.other.one"), "third", "also where it is called otherwise now");
        check.That(!host.Order.States.ContainsKey("acme.written"), "and the former name is gone");
        check.Same(string.Join("; ", host.Problems), "", "problems");

        void Build(string id, string drawn) => Toys.Plugin("Written", $$"""
            [EditorPlugin("{{id}}")] public sealed class WrittenPlugin : EditorPlugin { }
            [Panel("one")] public sealed class One : Panel { public override string Draw() => "{{drawn}}"; }
            """, place.Path);
    }

    private static void WaitsForTrust(Checks check)
    {
        PluginFolder theirs = new(Folder("theirs"), FromSource: true, Ours: false, IsAsked: true);
        Toys.Plugin("Guest", """
            [EditorPlugin("acme.guest", Author = "Acme")] public sealed class GuestPlugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do("guest"); }
            """, theirs.Path);
        Editor.Take();
        var isTrusted = false;
        using var host = PluginHost.Start(new() { Folders = [theirs], Choices = new() { MayRun = card => isTrusted && card.Author == "Acme" } });
        check.Same(Editor.Take(), "", "nothing runs of a plugin that nobody trusted");
        check.Same(host.Order.States["acme.guest"].Status, PluginStatus.NotTrusted, "which its state says");
        isTrusted = true;
        host.LookIn(host.Folders);
        check.Same(Editor.Take(), "guest", "until somebody does");
        isTrusted = false;
        host.LookIn(host.Folders);
        check.Same(host.Order.States["acme.guest"].Status, PluginStatus.NotTrusted, "and no longer once that is taken back");
    }

    private static void TakesItsPlace(Checks check)
    {
        PluginFolder first = new(Folder("first"), FromSource: true, Ours: false), second = new(Folder("second"), FromSource: true, Ours: false);
        Toys.Plugin("Old", """
            [EditorPlugin("acme.same")] public sealed class OldPlugin : EditorPlugin { public override void Start(IEditorContext editor) => throw new System.Exception("old and broken"); }
            """, second.Path);
        using var host = PluginHost.Start(new() { Folders = [second] });
        check.Same(host.Order.States["acme.same"].Status, PluginStatus.Broken, "one that fails");
        Toys.Plugin("New", """
            [EditorPlugin("acme.same")] public sealed class NewPlugin : EditorPlugin { }
            [Panel("one")] public sealed class One : Panel { public override string Draw() => "new"; }
            """, first.Path);
        host.LookIn([first, second]);
        check.Same(Draw(host, "acme.same.one"), "new", "another of the same id in an earlier place takes its place");
        check.Same(string.Join("; ", host.Problems), "", "and what was wrong with the first is not wrong with it");
        host.LookIn([second]);
        check.Same(host.Order.States["acme.same"].Status, PluginStatus.Broken, "until that place is gone");
    }
}
