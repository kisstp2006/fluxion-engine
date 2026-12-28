// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel.Tests.Shared;

namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>What plugins know of each other as they come and go, and what one that throws while it is used does to the rest.</summary>
static class CallTests
{
    private const string Giver = """
        [EditorPlugin("acme.giver")] public sealed class Plugin : EditorPlugin { }
        [Service(typeof(ISelection))] public sealed class Given : ISelection { public string Name => "given"; }
        [Panel("own")] public sealed class Own(Given given) : Panel { public override string Draw() => given.Name; }
        """;

    private static int _folders;

    public static void Run(Checks check)
    {
        KnownAgain(check);
        AskedEachTime(check);
        OwnClass(check);
        Gone(check);
        Places(check);
        Thrown(check);
        Told(check);
        Noted(check);
        WhenReady(check);
        ClosedWith(check);
    }

    private static string Folder() => Path.Combine(Toys.Folder, "calls" + _folders++);

    private static PluginHost Start(string folder) => PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });

    private static string Draw(PluginHost host, string row) => host.Context.Make<Panel>(host.Context.FindRow(row)!)!.Draw();

    /// <summary>Who may do without a service hears of it when it comes, comes back or was never there before.</summary>
    private static void KnownAgain(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Giver", Giver, folder);
        Toys.Plugin("User", """
            [EditorPlugin("acme.user")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do("start:" + (editor.FindService<ISelection>()?.Name ?? "nobody")); }
            [Service] public sealed class Holder(ISelection? selection = null) { public string Name => selection?.Name ?? "nobody"; }
            [Panel("shown")] public sealed class Shown(Holder holder) : Panel { public override string Draw() => holder.Name; }
            """, folder);
        using var host = Start(folder);
        check.Same($"{Draw(host, "acme.user.shown")} {Editor.Take()}", "given start:given", "a service that is there");
        for (var times = 0; times < 2; times++)
        {
            host.SwitchOff("acme.giver");
            check.Same($"{Draw(host, "acme.user.shown")} {Editor.Take()}", "nobody start:nobody", "while its plugin is off");
            host.SwitchOn("acme.giver");
            check.Same($"{Draw(host, "acme.user.shown")} {Editor.Take()}", "given start:given", "and once it is on again");
        }
        host.SwitchOff("acme.giver");
        Draw(host, "acme.user.shown");
        using (host.Context.Add("service", "other", new Other())) check.Same(Draw(host, "acme.user.shown"), "other", "one that the program adds while running");
        Editor.Take();
        check.That(host.Order.States["acme.user"].Status == PluginStatus.On && host.Problems.Count == 0, "nobody failed: " + string.Join("; ", host.Problems));
    }

    /// <summary>It can be told beforehand who is closed when a plugin is switched, and it is those that really are.</summary>
    private static void ClosedWith(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Giver", Giver, folder);
        Toys.Plugin("Holder", """
            [EditorPlugin("acme.holder")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Own(() => Editor.Do("holder")); }
            [Service] public sealed class Held(ISelection selection = null) { public string Name => selection?.Name ?? "nobody"; }
            [Panel("shown")] public sealed class Shown(Held held) : Panel { public override string Draw() => held.Name; }
            """, folder);
        Toys.Plugin("Above", """
            [EditorPlugin("acme.above"), Needs("acme.holder", "1.0")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Own(() => Editor.Do("above")); }
            """, folder);
        Toys.Plugin("Asker", """
            [EditorPlugin("acme.asker")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Own(() => Editor.Do("asker")); }
            [Panel("shown")] public sealed class Shown(IEditorContext editor) : Panel { public override string Draw() => editor.FindService<ISelection>()?.Name ?? "nobody"; }
            """, folder);
        using var host = Start(folder);
        check.Same(Closed(), "acme.giver", "before anything is made only the plugin itself goes");
        check.Same($"{Draw(host, "acme.holder.shown")} {Draw(host, "acme.asker.shown")}", "given given", "both have the service");
        check.Same(Closed(), "acme.above acme.giver acme.holder", "whoever holds a service goes with its giver, and so does what is built on that one; whoever only asks stays");
        Editor.Take();
        host.SwitchOff("acme.giver");
        check.Same(string.Join(' ', Editor.Take().Split(' ').Order()), "above holder", "and just those went");
        check.That(!host.IsClosedWith("acme.giver", "acme.giver"), "one that is off is not closed");
        check.Same($"{Draw(host, "acme.holder.shown")} {Closed()}", "nobody acme.above acme.holder", "whoever did without it goes when it comes");

        string Closed() => string.Join(' ', host.Order.States.Keys.Where(plugin => host.IsClosedWith(plugin, "acme.giver")).Order());
    }

    /// <summary>Whoever keeps what a plugin made can tell that it is of a run that is over.</summary>
    private static void Gone(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Giver", Giver, folder);
        using var host = Start(folder);
        var row = host.Context.FindRow("acme.giver.own")!;
        var made = host.Context.Make<Panel>(row)!;
        check.That(!PluginCalls.IsGone(made), "it stands while its plugin is on");
        host.SwitchOff("acme.giver");
        check.That(PluginCalls.IsGone(made), "and is gone with it");
        host.SwitchOn("acme.giver");
        check.That(PluginCalls.IsGone(made) && !PluginCalls.IsGone(host.Context.Make<Panel>(row)!), "also once the plugin is on again, which makes a new one");
    }

    /// <summary>What was caught by whoever called stands among the problems of the plugin that threw it.</summary>
    private static void Noted(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Burst", """
            [EditorPlugin("acme.burst")] public sealed class Plugin : EditorPlugin { }
            [Panel("burst")] public sealed class Burst : Panel { public override string Draw() => throw new InvalidOperationException("it burst"); }
            """, folder);
        using var host = Start(folder);
        try { Draw(host, "acme.burst.burst"); }
        catch (InvalidOperationException fault) { check.That(PluginCalls.Note(fault, "drawing"), "it is of a plugin"); }
        check.Same(string.Join("; ", host.Problems.Select(problem => $"{problem.PluginId}, {problem.Doing}: {problem.Fault.Message}")), "acme.burst, drawing: it burst", "a fault that was caught");
        check.That(!PluginCalls.Note(new InvalidOperationException("own"), "drawing") && host.Problems.Count == 1, "one of the program has no plugin");
    }

    private sealed class Other : ISelection { public string Name => "other"; }

    /// <summary>Who asks each time is not started anew for it, and keeps what it has.</summary>
    private static void AskedEachTime(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Giver", Giver, folder);
        Toys.Plugin("User", """
            [EditorPlugin("acme.user")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Asker(IEditorContext editor) { private int _times; [Command("ask", "")] public void Ask() => Editor.Do((editor.FindService<ISelection>()?.Name ?? "nobody") + ++_times); }
            """, folder);
        using var host = Start(folder);
        void Ask() => host.Context.Make<Action>(host.Context.FindRow("acme.user.ask")!)!();
        Ask();
        host.SwitchOff("acme.giver");
        Ask();
        host.SwitchOn("acme.giver");
        Ask();
        check.Same(Editor.Take(), "given1 nobody2 given3", "it is the same one that asks");
    }

    /// <summary>A plugin's parts work with its own class, whatever stands round it or in its place for the others.</summary>
    private static void OwnClass(Checks check)
    {
        foreach (var (mark, others) in new[] { ("Wraps", "round(given)"), ("Replaces", "round()") })
        {
            var folder = Folder();
            Toys.Plugin("Giver", Giver, folder);
            Toys.Plugin("Other", $$"""
                [EditorPlugin("acme.other")] public sealed class Plugin : EditorPlugin { }
                [Service(typeof(ISelection)), {{mark}}("acme.giver.given")] public sealed class Round({{(mark == "Wraps" ? "ISelection inner" : "")}}) : ISelection { public string Name => "round(" + {{(mark == "Wraps" ? "inner.Name" : "\"\"")}} + ")"; }
                """, folder);
            using var host = Start(folder);
            check.Same($"{Draw(host, "acme.giver.own")} {host.Context.Service<ISelection>().Name}", "given " + others, mark);
            check.That(host.Problems.Count == 0, mark + ": " + string.Join("; ", host.Problems));
        }
    }

    /// <summary>What a stranger adds without a word about its place stands after what the program has.</summary>
    private static void Places(Checks check)
    {
        var (ours, theirs) = (Folder(), Folder());
        static string Panels(string id, string first, string second) => $$"""
            [EditorPlugin("{{id}}")] public sealed class Plugin : EditorPlugin { }
            [Panel("one"{{first}})] public sealed class One : Panel { public override string Draw() => "one"; }
            [Panel("two"{{second}})] public sealed class Two : Panel { public override string Draw() => "two"; }
            """;
        Toys.Plugin("Ours", Panels("m.ours", "", ", Order = 5"), ours);
        Toys.Plugin("Theirs", Panels("a.theirs", "", ", Order = 3"), theirs);
        using var host = PluginHost.Start(new() { Folders = [new(ours, FromSource: true, Ours: true), new(theirs, FromSource: true, Ours: false)] });
        check.Same(string.Join(' ', host.Context.Rows<PanelAttribute>().Select(row => row.Card.Id)), "m.ours.one a.theirs.two m.ours.two a.theirs.one", "rows with and without a place");
    }

    /// <summary>What throws while it is used is named and left out, and its plugin stays on.</summary>
    private static void Thrown(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Bad", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { }
            [Panel("bad")] public sealed class Bad : Panel { public override string Draw() { Editor.Do("asked"); throw new Exception("no picture"); } }
            [Panel("well")] public sealed class Well : Panel { public override string Draw() => "well"; }
            """, folder);
        using var host = Start(folder);
        List<PluginProblem> told = [];
        host.Failed += told.Add;
        var changes = 0;
        host.Changed += () => changes++;
        var bad = host.Context.Make<Panel>(host.Context.FindRow("acme.bad.bad")!)!;
        check.Same(PluginCalls.Ask(bad, "drawing", "otherwise", bad.Draw), "otherwise", "the answer of one that throws");
        check.Same(PluginCalls.Ask(bad, "drawing", "otherwise", bad.Draw), "otherwise", "and of one that threw before");
        check.Same(Editor.Take(), "asked", "which is not asked again");
        check.That(told is [{ PluginId: "acme.bad", Doing: "drawing", Times: 1 } once] && once.Fault.Message == "no picture", "it is told of once, by its plugin: " + string.Join("; ", told));
        check.That(!PluginCalls.Do(bad, "mending", () => bad.Draw()) && !PluginCalls.Do(bad, "mending", () => bad.Draw()) && Editor.Take() == "asked asked", "what a person asks for is tried each time");
        check.That(PluginCalls.PluginOf(bad) == "acme.bad" && PluginCalls.PluginOf(host) is null, "whose something is");
        check.Same($"{Draw(host, "acme.bad.well")} {host.Order.States["acme.bad"].Status} {changes}", "well On 0", "the rest of the plugin goes on, and nothing is made anew for it");
        check.Throws<InvalidOperationException>(() => PluginCalls.Do(Ours, "drawing", () => throw new InvalidOperationException("ours")), "a fault of no plugin goes on", "ours");
        host.SwitchOff("acme.bad");
        host.SwitchOn("acme.bad");
        check.Same(host.Problems.Count, 0, "what it did before it was switched on is over");
        var anew = host.Context.Make<Panel>(host.Context.FindRow("acme.bad.bad")!)!;
        PluginCalls.Use(anew, "drawing", () => anew.Draw());
        check.Same(Editor.Take(), "asked", "one made anew is tried again");
    }

    /// <summary>Something that is of no plugin.</summary>
    private static readonly object Ours = new();

    /// <summary>Of those who listen, one that throws keeps no other from hearing.</summary>
    private static void Told(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Bad", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) { Action hear = () => throw new Exception("deaf"); Editor.Ticked += hear; editor.Own(() => Editor.Ticked -= hear); } }
            """, folder);
        using var host = Start(folder);
        void Hear() => Editor.Do("heard");
        Editor.Ticked += Hear;
        try
        {
            host.Failed += _ => throw new InvalidOperationException("whoever is told of faults");
            Action<string>? empty = null;
            empty.Tell("nobody listens");
            Editor.Tick();
            check.Same(Editor.Take(), "heard", "those after it hear all the same");
            check.That(host.Problems.Select(problem => problem.PluginId).SequenceEqual(["acme.bad", ""]), "and it is named: " + string.Join("; ", host.Problems));
            check.Same(host.Problems[0].Doing, "hearing of a change in Plugin.Start", "by the words of its code");
        }
        finally { Editor.Ticked -= Hear; }
        var heard = 0;
        Action listeners = () => throw new InvalidOperationException("ours");
        listeners += () => heard++;
        check.Throws<InvalidOperationException>(() => listeners.Tell(), "a fault of no plugin goes on once all were told", "ours");
        check.Same(heard, 1, "all were told");
    }

    /// <summary>Work for after the start is not done for a plugin that has gone or waits.</summary>
    private static void WhenReady(Checks check)
    {
        var folder = Folder();
        Toys.Plugin("Later", """
            [EditorPlugin("acme.later")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.WhenReady(() => { editor.Service<Watcher>(); Editor.Do("ready"); }); }
            [Service] public sealed class Watcher(ISelection selection) { }
            """, folder);
        var window = new Queue();
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(window);
        try
        {
            using var host = Start(folder);
            window.Work();
            check.Same($"{Editor.Take()} {host.Order.States["acme.later"].Status} {host.Problems.Count}", " Waiting 0", "it waits for what nobody gives, and that is no fault");
            using var given = host.Context.Add("service", "other", new Other());
            check.Same(Editor.Take(), "", "it is not done at its start");
            host.SwitchOff("acme.later");
            window.Work();
            check.Same($"{Editor.Take()} {host.Problems.Count}", " 0", "nor for one that has gone meanwhile");
            host.SwitchOn("acme.later");
            window.Work();
            check.Same(Editor.Take(), "ready", "it is done once all is there");
        }
        finally { SynchronizationContext.SetSynchronizationContext(before); }
    }

    /// <summary>The thread of a window, that does what it was handed when it is asked to.</summary>
    private sealed class Queue : SynchronizationContext
    {
        private readonly Queue<Action> _work = [];

        public override void Post(SendOrPostCallback act, object? state) => _work.Enqueue(() => act(state));

        public void Work()
        {
            while (_work.TryDequeue(out var act)) act();
        }
    }
}
