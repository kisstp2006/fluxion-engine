// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Plugins.Kernel.Tests.Shared;

namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>A plugin that fails puts off itself and those built on it, and nothing else.</summary>
static class FaultTests
{
    private static int _folders;

    public static void Run(Checks check)
    {
        One(check, "starting", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) { editor.Own(() => Editor.Do("undone")); throw new Exception("no start"); } }
            [Service] public sealed class Given { }
            """, host => { }, PluginStatus.Broken, "no start", "undone");
        One(check, "a row's constructor", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Given { }
            [Panel("one")] public sealed class One : Panel { public One() => throw new Exception("no panel"); public override string Draw() => ""; }
            """, host => check.That(host.Context.Make<Panel>(host.Context.FindRow("acme.bad.one")!) is null, "a row that fails is null"), PluginStatus.Broken, "no panel");
        One(check, "a service", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Given { public Given() => throw new Exception("no service"); }
            """, host => check.That(host.Context.Make<Panel>(host.Context.FindRow("acme.user.user")!) is null, "a row that asks for a service that fails"), PluginStatus.Broken, "no service");
        One(check, "work beside the window", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Run("indexing", async stop => { await Task.Yield(); throw new Exception("no index"); }); }
            [Service] public sealed class Given { }
            """, host => check.That(SpinWait.SpinUntil(() => host.Problems.Count > 0, TimeSpan.FromSeconds(10)), "a fault in work is told"), PluginStatus.Broken, "no index");
        One(check, "a class that is not there", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Given { }
            [Panel("one")] public sealed class One { }
            """, host => host.Context.Make<Panel>(host.Context.FindRow("acme.bad.one")!), PluginStatus.Broken, "Lost", change: folder =>
            {
                var card = Path.Combine(folder, PluginCard.FileName);
                File.WriteAllText(card, File.ReadAllText(card).Replace("\"type\": \"One\"", "\"type\": \"Lost\""));
            });
        One(check, "a DLL that is none", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) { } }
            [Service] public sealed class Given { }
            """, host => { }, PluginStatus.Broken, "", change: folder => File.WriteAllText(Path.Combine(folder, "Bad.dll"), "no DLL at all"));
        One(check, "a DLL that is gone", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) { } }
            [Service] public sealed class Given { }
            """, host => { }, PluginStatus.DllMissing, "Bad.dll", problems: 0, change: folder => File.Delete(Path.Combine(folder, "Bad.dll")));
        One(check, "a DLL that goes after the start", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Given { }
            """, host =>
            {
                File.Delete(Path.Combine(host.Order.Started.First(card => card.Id == "acme.bad").Folder, "Bad.dll"));
                host.Context.Make<Panel>(host.Context.FindRow("acme.user.user")!);
            }, PluginStatus.DllMissing, "Bad.dll");
        One(check, "a library of machine code that is gone", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { [System.Runtime.InteropServices.DllImport("speech")] public static extern void Speak(); }
            [Service] public sealed class Given { }
            """, host => { }, PluginStatus.DllMissing, "speech.dll", problems: 0, change: folder =>
            {
                var library = Path.Combine(folder, "speech.dll");
                File.WriteAllText(library, "");
                CardMaker.Make(Path.Combine(folder, "Bad.dll")).Write(Path.Combine(folder, PluginCard.FileName));
                File.Delete(library);
            });
        One(check, "an exception that throws itself", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => throw new Worse(); }
            public sealed class Worse : Exception { public override string Message => throw new Exception("no message"); public override string ToString() => throw new Exception("no text"); }
            [Service] public sealed class Given { }
            """, host => { }, PluginStatus.Broken, "Worse");
        LettingGo(check);
        Wrapping(check);
        TryAgain(check);
        Tangled(check);
        ReplacerFails(check);
        GiverMended(check);
        GiverNowhere(check);
        AskedWrongly(check);
        CommandOnBadService(check);
        UnreadableCard(check);
        TornWhileReloading(check);
        OnItsThread(check);
        BesideTheWindow(check);
        WhileItCloses(check);
    }

    /// <summary>Starts a plugin that fails beside one that needs it and one that does not.</summary>
    private static void One(Checks check, string where, string source, Action<PluginHost> ask, PluginStatus status, string message, string done = "", int problems = 1, Action<string>? change = null)
    {
        var folder = Path.Combine(Toys.Folder, "faults" + _folders++);
        var bad = Toys.Plugin("Bad", source, folder);
        Toys.Plugin("User", """
            [EditorPlugin("acme.user"), Needs("acme.bad", "1.0")] public sealed class Plugin : EditorPlugin { }
            [Panel("user")] public sealed class User(Given given) : Panel { public override string Draw() => "user"; }
            """, folder, bad);
        Toys.Plugin("Well", """
            [EditorPlugin("acme.well")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do("well"); }
            [Panel("well")] public sealed class Well : Panel { public override string Draw() => "well"; }
            """, folder);
        change?.Invoke(Path.GetDirectoryName(bad)!);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        ask(host);
        SpinWait.SpinUntil(() => host.Order.States["acme.bad"].Status != PluginStatus.On, TimeSpan.FromSeconds(10));
        var states = host.Order.States;
        check.Same(states["acme.bad"].Status, status, $"{where}: {states["acme.bad"].Reason}");
        check.That(states["acme.bad"].Reason.Contains(message), $"{where}: \"{states["acme.bad"].Reason}\" says {message}");
        check.Same($"{states["acme.user"].Status} {string.Join(' ', states["acme.user"].Because)}", "Waiting acme.bad", $"{where}: {states["acme.user"].Reason}");
        check.Same(string.Join(' ', host.Context.Rows<PanelAttribute>().Select(row => row.Card.Id)), "acme.well.well", $"{where}: the rows left");
        check.Same(host.Context.Make<Panel>(host.Context.FindRow("acme.well.well")!)!.Draw(), "well", $"{where}: the others run");
        check.Same(Editor.Take(), done.Length == 0 ? "well" : done.StartsWith("undone") ? "well undone" : done, $"{where}: what was done");
        check.That(host.Problems.Count == problems && host.Problems.All(problem => problem.PluginId == "acme.bad"), $"{where}: {string.Join("; ", host.Problems)}");
    }

    private static void LettingGo(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "letting-go");
        Toys.Plugin("Bad", """
            [EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin
            {
                public override void Start(IEditorContext editor)
                {
                    editor.Own(() => Editor.Do("first"));
                    editor.Own(() => throw new Exception("it sticks"));
                    editor.Own(() => Editor.Do("third"));
                    editor.Run("deaf", _ => { Editor.Do("deaf"); Thread.Sleep(2500); return Task.CompletedTask; });
                }
            }
            """, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        SpinWait.SpinUntil(() => Editor.Take() == "deaf", TimeSpan.FromSeconds(10));
        host.SwitchOff("acme.bad");
        check.Same(Editor.Take(), "third first", "one thing that throws while going does not keep the others");
        check.Same(string.Join(' ', host.Problems.Select(problem => problem.Doing)), "deaf letting go", "both faults are listed, and work that does not stop is not waited for for ever");
        check.Same(host.Order.States["acme.bad"].Status, PluginStatus.Off, "it is off, as was wished");
    }

    /// <summary>What wraps another plugin's row is left out where it fails, and the row stays.</summary>
    private static void Wrapping(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "wrapping");
        Toys.Plugin("Tree", """
            [EditorPlugin("acme.tree"), WorksWith("acme.well", "1.0")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do(editor.FindService<ISelection>()?.Name ?? "nobody"); }
            [Panel("tree")] public sealed class Tree : Panel { public override string Draw() => "tree"; }
            """, folder);
        static string Round(string id, string draw) => $$"""
            [EditorPlugin("{{id}}")] public sealed class Plugin : EditorPlugin { }
            [Panel("round"), Wraps("acme.tree.tree")] public sealed class Round : Panel { public Round(Panel inner) { {{draw}} } public override string Draw() => "round"; }
            [Service(typeof(ISelection))] public sealed class Picked : ISelection { public string Name => "{{id}}"; }
            """;
        Toys.Plugin("Bad", Round("acme.bad", "throw new Exception(\"no wrap\");"), folder);
        Toys.Plugin("Well", Round("acme.well", ""), folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)], Choices = new() { Off = new HashSet<string> { "acme.well" } } });
        var tree = host.Context.FindRow("acme.tree.tree")!;
        check.Same(host.Context.Make<Panel>(tree)!.Draw(), "tree", "a panel without what fails to wrap it");
        check.Same($"{host.Order.States["acme.bad"].Status} {host.Order.States["acme.tree"].Status} {Editor.Take()}", "Broken On acme.bad nobody", "only what wraps is off, and who held its service starts again without it");
        host.SwitchOn("acme.well");
        check.Same($"{host.Context.Make<Panel>(tree)!.Draw()} {Editor.Take()}", "round acme.well", "a plugin that works with one that comes on starts again with it");
        host.SwitchOn("acme.bad");
        check.That(host.Problems.Any(problem => problem.PluginId == "acme.well" && problem.Fault.Message.Contains("acme.bad gives")), "of two that give the same service the first is used, and it is said");
        Editor.Take();
    }

    private static void TryAgain(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "again");
        const string Bad = """[EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => throw new Exception("no start"); }""";
        Toys.Plugin("Bad", Bad, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        host.SwitchOn("acme.bad");
        host.Reload("acme.bad");
        check.That(host.Problems.Single() is { Doing: "starting", Times: 3 }, "the same fault again is counted");
        check.That(host.Problems[0].Fault.ToString().Contains("Bad.cs:line 1"), "it names its line: " + host.Problems[0].Fault);
        Toys.Plugin("Bad", Bad.Replace("throw new Exception(\"no start\")", "Editor.Do(\"mended\")"), folder);
        host.Reload("acme.bad");
        check.Same($"{host.Order.States["acme.bad"].Status} {Editor.Take()}", "On mended", "a plugin that was mended runs");
    }

    /// <summary>Services that need each other, and one that turns back to the plugin that is starting.</summary>
    private static void Tangled(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "tangled");
        Toys.Plugin("Knot", """
            [EditorPlugin("acme.knot")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Left(Right right) { }
            [Service] public sealed class Right(Left left) { }
            [Panel("knot")] public sealed class Knot(Left left) : Panel { public override string Draw() => ""; }
            """, folder);
        Toys.Plugin("Early", """
            [EditorPlugin("acme.a-shell")] public sealed class Plugin : EditorPlugin
            {
                public override void Start(IEditorContext editor)
                {
                    foreach (var row in editor.Rows<PanelAttribute>()) Editor.Do(editor.Make<Panel>(row)?.Draw() ?? row.Card.Id + "?");
                }
            }
            """, folder);
        Toys.Plugin("Late", """
            [EditorPlugin("acme.late")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do("late"); }
            [Panel("late")] public sealed class Late : Panel { public override string Draw() => "panel"; }
            """, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.Same(Editor.Take(), "acme.knot.knot? late panel", "a plugin may make the panels of those that start after it, and one that fails is not its own fault");
        check.Same(string.Join(' ', host.Order.States.OrderBy(state => state.Key).Select(state => state.Value.Status)), "On Broken On", "only the one that is knotted is off");
        check.That(host.Problems.Single().Fault.Message.Contains("acme.knot.left"), host.Problems[0].Fault.Message);
    }

    private const string Selects = """
        [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { }
        [Panel("tree")] public sealed class Tree : Panel { public override string Draw() => "tree"; }
        [Service(typeof(ISelection))] public sealed class Selected : ISelection { public string Name => "one"; [Command("run", "")] public void Run() => Editor.Do("run"); }
        """;

    private static string States(PluginHost host) => string.Join(' ', host.Order.States.OrderBy(state => state.Key).Select(state => $"{state.Key}:{state.Value.Status}"));

    /// <summary>What was to take the place of a service and fails gives it back, and nobody who uses it is off for that.</summary>
    private static void ReplacerFails(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "replacer");
        Toys.Plugin("A", Selects, folder);
        Toys.Plugin("D", """
            [EditorPlugin("d")] public sealed class Plugin : EditorPlugin { }
            [Service(typeof(ISelection)), Replaces("a.selected")] public sealed class Selected : ISelection { public Selected() => throw new Exception("no selection"); public string Name => "d"; }
            """, folder);
        Toys.Plugin("F", """[EditorPlugin("f"), Needs("a", "1.0")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do(editor.Service<ISelection>().Name); }""", folder);
        Toys.Plugin("G", """[EditorPlugin("g")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do(editor.FindService<ISelection>()?.Name ?? "nobody"); }""", folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)], Choices = new() { Off = new HashSet<string> { "d" } } });
        check.Same($"{States(host)} {Editor.Take()}", "a:On d:Off f:On g:On one one", "before it comes");
        host.SwitchOn("d");
        check.Same($"{States(host)} {Editor.Take()}", "a:On d:Broken f:On g:On one one", "only the one that failed is off");
        check.Same(string.Join(' ', host.Problems.Select(problem => problem.PluginId)), "d", "and only it has a problem");
    }

    /// <summary>One that asks for a service without saying whom it needs waits for it, and comes on with it.</summary>
    private static void GiverMended(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "giver");
        static string Giver(string making) => $$"""
            [EditorPlugin("a", Title = "Selecting")] public sealed class Plugin : EditorPlugin { }
            [Service(typeof(ISelection))] public sealed class Selected : ISelection { public Selected() { {{making}} } public string Name => "one"; }
            """;
        Toys.Plugin("A", Giver("throw new Exception(\"no selection\");"), folder);
        Toys.Plugin("F", """
            [EditorPlugin("f")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) { editor.Own(() => Editor.Do("undone")); Editor.Do(editor.Service<ISelection>().Name); } }
            """, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.Same($"{States(host)} {Editor.Take()}", "a:Broken f:Waiting undone", "one whose service failed");
        check.That(host.Order.States["f"] is { Because: ["a"] } waits && waits.Reason.Contains("ISelection") && waits.Reason.Contains("Selecting"), "it says for what it waits: " + host.Order.States["f"].Reason);
        Toys.Plugin("A", Giver(""), folder);
        host.Reload("a");
        check.Same($"{States(host)} {Editor.Take()}", "a:On f:On one", "both run once that is mended");
        host.SwitchOff("a");
        check.Same($"{States(host)} {Editor.Take()}", "a:Off f:Waiting undone undone", "it waits again when that goes");
        using (host.Context.Add("service", "selection", new Picked()))
            check.Same($"{States(host)} {Editor.Take()}", "a:Off f:On picked", "and takes the service from anybody who gives it");
        check.Same($"{States(host)} {Editor.Take()}", "a:Off f:Waiting undone undone", "until that is taken back");
        check.Same(host.Problems.Count, 0, "to wait is no problem, and what was wrong in one is over once that is switched off");
    }

    /// <summary>A service nobody here gives, as when the project has no such folder: the one that asks waits, and nothing is wrong.</summary>
    private static void GiverNowhere(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "giver-nowhere");
        Toys.Plugin("F", """[EditorPlugin("f")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => Editor.Do(editor.Service<ISelection>().Name); }""", folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.Same(States(host), "f:Waiting", "it waits");
        check.That(host.Order.States["f"].Reason.Contains("ISelection"), "it says for what it waits: " + host.Order.States["f"].Reason);
        check.Same(string.Join(' ', host.Problems.Select(problem => problem.PluginId)), "", "to wait for what nobody gives is no problem");
        using (host.Context.Add("service", "selection", new Picked()))
            check.Same($"{States(host)} {Editor.Take()}", "f:On picked", "it comes on with the first who gives it");
    }

    private sealed class Picked : Shared.ISelection
    {
        public string Name => "picked";
    }

    /// <summary>Who asks for a row as something it is not has made a mistake, and the row's plugin none.</summary>
    private static void AskedWrongly(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "wrongly");
        Toys.Plugin("A", Selects, folder);
        Toys.Plugin("B", """
            [EditorPlugin("b")] public sealed class Plugin : EditorPlugin
            {
                public override void Start(IEditorContext editor)
                {
                    foreach (var made in new object[] { editor.Make<IDisposable>(editor.FindRow("a.tree")), editor.Make<IDisposable>(editor.FindRow("a.selected")),
                        editor.Make<Action<int>>(editor.FindRow("a.run")), editor.Make<Panel>(editor.FindRow("a.run")), editor.Make<Delegate>(editor.FindRow("a.run")) })
                        Editor.Do(made is null ? "null" : "made");
                }
            }
            """, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.Same($"{States(host)} {Editor.Take()}", "a:On b:On null null null null null", "nobody is off for it");
        check.That(host.Problems.Count == 5 && host.Problems.All(problem => problem.PluginId == "b" && problem.Doing.StartsWith("making a.")), "each is a problem of the one that asked: " + string.Join("; ", host.Problems));
        var changes = 0;
        host.Changed += () => changes++;
        for (var time = 0; time < 2; time++) check.That(host.Context.Make<IDisposable>(host.Context.FindRow("a.tree")!) is null, "the program itself is told so too");
        check.Same(changes, 1, "once, as it may ask again whenever something changed");
        check.Same(host.Context.Make<Panel>(host.Context.FindRow("a.tree")!)?.Draw(), "tree", "and the row is there for all others");

        // A service that is not what its card says is its own plugin's mistake.
        Toys.Plugin("C", """[EditorPlugin("c")] public sealed class Plugin : EditorPlugin { } [Service(typeof(IComparable))] public sealed class Forgot { }""", folder);
        using var second = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.That(second.Context.FindService<IComparable>() is null, "a service that is not what it is given as");
        check.Same(States(second), "a:On b:On c:Broken", "puts off the plugin that gives it");
        Editor.Take();
    }

    private static void CommandOnBadService(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "bad-service");
        Toys.Plugin("A", """
            [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { }
            [Service] public sealed class Speaker { private int _said; public Speaker() => throw new Exception("no voice"); [Command("say", "")] public void Say() => Editor.Do("said" + _said); }
            """, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.That(host.Context.Make<Action>(host.Context.FindRow("a.say")!) is null, "a command on a service that fails is null");
        check.That(States(host) == "a:Broken" && host.Problems.Single().Fault.Message == "no voice", "and the service's fault is the one that is told");
    }

    private static void UnreadableCard(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "cards");
        string Write(string plugin, string card)
        {
            var into = Directory.CreateDirectory(Path.Combine(folder, plugin)).FullName;
            File.WriteAllText(Path.Combine(into, PluginCard.FileName), card);
            return into;
        }
        string[] torn = [Write("one/net10.0", "{ \"id\": "), Write("two/net10.0", "{ \"id\": "), Write("half", """{ "id": "acme.half", "title": "\ud800" }""")];
        Write("whole", """{ "id": "acme.whole" }""");
        Write("empty", """{ "id": "acme.empty", "rows": [ { "kind": "service" } ] }""");
        // Only Windows itself may look into this one.
        var closed = Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "System Volume Information");
        using var host = PluginHost.Start(new() { Folders = [new(closed, FromSource: false, Ours: true), new(folder, FromSource: false, Ours: true)] });
        foreach (var plugin in torn)
            check.That(host.Order.States.GetValueOrDefault(plugin) is { Status: PluginStatus.Broken } state && state.Reason.Contains(Path.Combine(plugin, PluginCard.FileName)), "a card that cannot be read is listed by its whole folder: " + plugin);
        check.Same(host.Order.States.GetValueOrDefault(closed)?.Status, PluginStatus.Broken, "so is a folder that may not be opened");
        check.Same(host.Order.States.Count, torn.Length + 3, "each one by itself");
        check.Same(host.Order.States["acme.whole"].Status, PluginStatus.On, "beside the others");
        Write("one/net10.0", """{ "id": "acme.torn" }""");
        host.Reload(torn[0]);
        check.Same(string.Join(' ', host.Order.Started.Select(card => card.Id)), "acme.torn acme.whole", "and is there once it is mended");
    }

    /// <summary>A build writes the card while the program reads it.</summary>
    private static void TornWhileReloading(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "tearing");
        var card = Path.Combine(Path.GetDirectoryName(Toys.Plugin("A", Selects, folder))!, PluginCard.FileName);
        Toys.Plugin("F", """[EditorPlugin("f"), Needs("a", "1.0")] public sealed class Plugin : EditorPlugin { }""", folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        var whole = File.ReadAllText(card);
        File.WriteAllText(card, "{");
        host.Reload("a");
        check.Same(States(host), "a:Broken f:Waiting", "a plugin whose card is torn keeps its id");
        check.That(host.Order.States["f"].Reason.Contains("a, which is broken"), host.Order.States["f"].Reason);
        File.WriteAllText(card, whole);
        host.Reload("a");
        check.Same(States(host), "a:On f:On", "and comes back by it");
    }

    /// <summary>A program with a window hears of a fault in work on the window's thread, when that comes to it.</summary>
    private static void OnItsThread(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "thread");
        Toys.Plugin("Bad", """[EditorPlugin("acme.bad")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Run("work", _ => throw new Exception("no work")); }""", folder);
        var window = new Window();
        SynchronizationContext.SetSynchronizationContext(window);
        try
        {
            using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
            check.That(window.Waits(1) && host.Order.States["acme.bad"].Status == PluginStatus.On, "nothing changes under the window's hands");
            window.DoAll();
            check.Same(host.Order.States["acme.bad"].Status, PluginStatus.Broken, "but when it looks");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }
    }

    /// <summary>Work beside the window asks for something that fails. What is closed for that is closed on the window's
    /// thread, and nobody waits for the work that is still asking.</summary>
    private static void BesideTheWindow(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "beside");
        const string Thread = "(Environment.CurrentManagedThreadId == Main ? \"window\" : \"other\")";
        Toys.Plugin("A", $$"""
            [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Run("work", async stop => { await Task.Yield(); Editor.Do(editor.Make<Panel>(editor.FindRow("b.bad")) is null ? "null" : "made"); }); }
            """, folder);
        Toys.Plugin("B", $$"""
            [EditorPlugin("b")] public sealed class Plugin : EditorPlugin, IDisposable
            {
                private static int Main;
                public override void Start(IEditorContext editor) => Main = Environment.CurrentManagedThreadId;
                public void Dispose() => Editor.Do("disposed-" + {{Thread}});
            }
            [Panel("bad")] public sealed class Bad : Panel { public Bad() => throw new Exception("no panel"); public override string Draw() => ""; }
            """, folder);
        var window = new Window();
        SynchronizationContext.SetSynchronizationContext(window);
        try
        {
            var main = Environment.CurrentManagedThreadId;
            using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
            host.Changed += () => Editor.Do(Environment.CurrentManagedThreadId == main ? "changed-window" : "changed-other");
            check.That(window.Waits(1), "the window is asked to put things right");
            SpinWait.SpinUntil(() => host.Problems.Count > 0, TimeSpan.FromSeconds(10));
            window.DoAll();
            // The work may still be on its last word.
            var done = "";
            SpinWait.SpinUntil(() => (done += " " + Editor.Take()).Contains("null"), TimeSpan.FromSeconds(10));
            check.That(done.Contains("disposed-window") && done.Contains("changed-window") && !done.Contains("other"), "what is closed for work beside the window is closed on its thread:" + done);
            check.Same(States(host), "a:On b:Broken", "and only the one that failed");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        // Without a window, and with a fault of the plugin whose work it is.
        folder = Path.Combine(Toys.Folder, "own");
        Toys.Plugin("A", """
            [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Run("work", async stop => { await Task.Yield(); editor.Make<Panel>(editor.FindRow("a.bad")); }); }
            [Panel("bad")] public sealed class Bad : Panel { public Bad() => throw new Exception("no panel"); public override string Draw() => ""; }
            """, folder);
        using var alone = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        check.That(SpinWait.SpinUntil(() => alone.Order.States["a"].Status == PluginStatus.Broken, TimeSpan.FromSeconds(10)), "a plugin whose own work meets its fault goes off");
        check.Same(string.Join("; ", alone.Problems.Select(problem => problem.Doing)), "making a.bad", "without waiting for the work that asked");
    }

    /// <summary>Work that asks the program for something while its plugin is closed is stopped, as the one that closes it
    /// waits for the work.</summary>
    private static void WhileItCloses(Checks check)
    {
        const int Times = 5;
        var folder = Path.Combine(Toys.Folder, "closing");
        Toys.Plugin("A", """
            [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Run("asking", _ => { Editor.Do("asks"); while (true) editor.FindRow("a.tree"); }); }
            """, folder);
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: true, Ours: false)] });
        for (var time = 0; time < Times; time++)
        {
            check.That(SpinWait.SpinUntil(() => Editor.Take() == "asks", TimeSpan.FromSeconds(10)), "the work asks and asks");
            host.Reload("a");
        }
        check.That(States(host) == "a:On" && !host.Problems.Any(problem => problem.Fault.Message.Contains("did not stop")), "it does not hold up the reload: " + string.Join("; ", host.Problems));
    }

    /// <summary>A window that does what it is handed when the test says so.</summary>
    private sealed class Window : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _posted = [];

        public override void Post(SendOrPostCallback act, object? state) => _posted.Enqueue(() => act(state));

        public bool Waits(int count) => SpinWait.SpinUntil(() => _posted.Count >= count, TimeSpan.FromSeconds(10));

        public void DoAll()
        {
            while (_posted.TryDequeue(out var act)) act();
        }
    }
}
