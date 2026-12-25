// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Plugins.Kernel.Tests.Shared;

namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>What plugins give each other, and that all of it goes with them.</summary>
static class HostTests
{
    private const int Reloads = 50;

    public static void Run(Checks check)
    {
        Services(check);
        Handed(check);
        Rows(check);
        RoundWrappers(check);
        RoundCommands(check);
        WrappedService(check);
        SwitchedOff(check);
        Reloaded(check);
        Installed(check);
    }

    private static PluginHost Start(string folder, bool fromSource = true, PluginChoices? choices = null) =>
        PluginHost.Start(new() { Folders = [new(folder, fromSource, Ours: false)], Choices = choices ?? new() });

    private static string Folder(string name) => Path.Combine(Toys.Folder, name);

    private static string Ids<TKind>(PluginHost host) where TKind : RowAttribute => string.Join(' ', host.Context.Rows<TKind>().Select(row => row.Card.Id));

    private static string? Draw(PluginHost host, string row) => host.Context.FindRow(row) is { } found ? host.Context.Make<Panel>(found)?.Draw() : null;

    private static void AllWell(Checks check, PluginHost host)
    {
        foreach (var (id, state) in host.Order.States) check.Same(state.Status, PluginStatus.On, $"{id}, {state.Reason}");
        check.Same(string.Join("; ", host.Problems), "", "problems");
    }

    private static void Services(Checks check)
    {
        var folder = Folder("services");
        // One DLL uses a class of another's, a third the interface of a DLL that lies beside the second.
        var shapes = Toys.Compile("Shapes", "public interface IShape { string Name { get; } }", Folder("elsewhere"));
        var scene = Toys.Plugin("Scene", """
            [EditorPlugin("acme.scene")] public sealed class ScenePlugin : EditorPlugin { }
            [Service] public sealed class Scenes { public Scenes() => Editor.Do("scenes"); public string Open => "hall"; }
            [Service(typeof(IShape))] public sealed class Cube : IShape { public string Name => "cube"; }
            """, folder, shapes);
        File.Copy(shapes, Path.Combine(Path.GetDirectoryName(scene)!, "Shapes.dll"));
        Toys.Plugin("Tree", """
            [EditorPlugin("acme.tree"), Needs("acme.scene", "1.0")] public sealed class TreePlugin : EditorPlugin { }
            [Panel("tree", Order = 2)] public sealed class TreePanel(Scenes scenes, IShape shape, IEditorContext editor, IReadOnlyList<string> nobodys = null) : Panel
            {
                public override string Draw() => $"{scenes.Open} {shape.Name} {editor.PluginId} {nobodys is null}";
            }
            [Panel("first", Order = 1)] public sealed class FirstPanel : Panel { public override string Draw() => "first"; }
            [Service] public sealed class Branches
            {
                private int _times;
                [Command("fold", "Ctrl+F")] public void Fold() => Editor.Do("fold" + ++_times);
                [Command("count", "")] public static int Count(int more) => 40 + more;
            }
            """, folder, scene, shapes);
        using var host = Start(folder);
        AllWell(check, host);
        check.Same(Editor.Take(), "", "nothing of a plugin is made before it is asked for");
        check.Same(Ids<PanelAttribute>(host), "acme.tree.first acme.tree.tree", "the rows of a kind by their order");
        check.Same(Draw(host, "acme.tree.tree"), "hall cube acme.tree True", "a panel handed services of another plugin, its context, and nothing where nobody gives what it can do without");
        check.Same(Draw(host, "acme.tree.tree") + Editor.Take(), "hall cube acme.tree Truescenes", "a service is made once");
        check.That(host.Context.FindService<ISelection>() is null, "a service nobody gives");
        check.Throws<InvalidOperationException>(() => host.Context.Service<ISelection>(), "asking for it all the same", "ISelection");

        var fold = host.Context.FindRow("acme.tree.fold")!;
        host.Context.Make<Action>(fold)!();
        host.Context.Make<Action>(fold)!();
        check.Same(Editor.Take(), "fold1 fold2", "a row on a method of a service calls that service");
        check.Same(host.Context.Make<Func<int, int>>(host.Context.FindRow("acme.tree.count")!)!(2), 42, "one on a static method");

        var selection = new Selection("lamp");
        using (host.Context.Add("service", "selection", selection))
        {
            check.That(ReferenceEquals(host.Context.Service<ISelection>(), selection), "a service of the program itself");
            check.Throws<ArgumentException>(() => host.Context.Add("service", "selection", selection), "a second row of one id", "selection");
        }
        check.That(host.Context.FindService<ISelection>() is null, "which goes when it is disposed");
        AllWell(check, host);
    }

    private sealed record Selection(string Name) : ISelection;

    /// <summary>What constructors and methods are handed and called as.</summary>
    private static void Handed(Checks check)
    {
        var folder = Folder("handed");
        Toys.Plugin("A", """
            public interface IGives<TThing> { }
            public sealed class Thing { }
            [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { }
            [Service(typeof(IGives<Dictionary<string, Thing[]>>))] public sealed class Generic : IGives<Dictionary<string, Thing[]>> { }
            [Panel("sizes")] public sealed class Sizes(IGives<Dictionary<string, Thing[]>> gives, int size = 5, string name = "five", Place place = Place.Bottom, Thing thing = null) : Panel
            {
                public override string Draw() => $"{gives is not null} {size} {name} {place} {thing is null}";
            }
            public sealed class Checking : IDisposable
            {
                public void Check(int times) => Editor.Do("wrong");
                [Command("check", "")] public void Check() => Editor.Do("check");
                [Command("twice", "")] public void Check(string word) => Editor.Do(word + word);
                public void Dispose() => Editor.Do("disposed");
            }
            """, folder);
        using var host = Start(folder);
        check.Same(Draw(host, "a.sizes"), "True 5 five Bottom True", "a service given as a generic interface over a class of the plugin, and values that nobody gives");
        var once = host.Context.Make<Action>(host.Context.FindRow("a.check")!)!;
        once();
        host.Context.Make<Action<string>>(host.Context.FindRow("a.twice")!)!("ha");
        check.Same(Editor.Take(), "check haha", "of several methods of one name each row calls its own");
        AllWell(check, host);
        host.SwitchOff("a");
        check.Same(Editor.Take(), "disposed disposed", "what was made for a method goes with its plugin");
        GC.KeepAlive(once);
    }

    private static void Rows(Checks check)
    {
        var folder = Folder("rows");
        Toys.Plugin("A", """
            [EditorPlugin("a")] public sealed class APlugin : EditorPlugin { }
            [Panel("tree")] public sealed class Tree : Panel { public override string Draw() => "tree"; }
            [Panel("news")] public sealed class News : Panel { public override string Draw() => "news"; }
            [Service(typeof(ISelection))] public sealed class Selected : ISelection { public string Name => "one"; }
            """, folder);
        static string Round(string id) => $$"""
            [EditorPlugin("{{id}}")] public sealed class Plugin : EditorPlugin { }
            [Panel("notes"), Wraps("a.tree")] public sealed class Notes(Panel inner) : Panel { public override string Draw() => "{{id}}(" + inner.Draw() + ")"; }
            [Service(typeof(ISelection)), Wraps("a.selected")] public sealed class Selected(ISelection inner) : ISelection { public string Name => "{{id}}(" + inner.Name + ")"; }
            """;
        Toys.Plugin("B", Round("b"), folder);
        Toys.Plugin("C", Round("c"), folder);
        static string Better(string id) => $$"""
            [EditorPlugin("{{id}}"), Hides("a.news")] public sealed class Plugin : EditorPlugin { }
            [Panel("better"), Replaces("a.tree")] public sealed class Better : Panel { public override string Draw() => "{{id}}"; }
            [Service(typeof(ISelection)), Replaces("a.selected")] public sealed class Selected : ISelection { public string Name => "{{id}}"; }
            """;
        Toys.Plugin("D", Better("d"), folder);
        Toys.Plugin("E", Better("e"), folder);
        Toys.Plugin("F", """
            [EditorPlugin("f")] public sealed class Plugin : EditorPlugin { }
            [Command("odd", ""), Replaces("a.news")] public sealed class Odd { }
            [Service] public sealed class Holder(ISelection held) { public string Name => held.Name; }
            [Panel("held")] public sealed class Held(Holder holder) : Panel { public override string Draw() => holder.Name; }
            """, folder);
        using var host = Start(folder, choices: new() { Off = new HashSet<string> { "b", "c", "d", "e", "f" } });
        check.Same($"{Ids<PanelAttribute>(host)} {Draw(host, "a.tree")} {host.Context.Service<ISelection>().Name}", "a.tree a.news tree one", "rows as they are");
        host.SwitchOn("b");
        host.SwitchOn("c");
        host.SwitchOn("f");
        check.Same($"{Draw(host, "a.tree")} {Draw(host, "b.notes")} {host.Context.Service<ISelection>().Name}", "c(b(tree)) c(b(tree)) c(b(one))", "wrapped twice, by either id");
        check.Same(Draw(host, "f.held"), "c(b(one))", "and so for a plugin that holds it");
        check.Same(Ids<PanelAttribute>(host), "a.tree a.news f.held", "what wraps is no row of its own");
        check.That(host.Problems.Single() is { PluginId: "f" } odd && odd.Fault.Message.Contains("f.odd"), "a command cannot take the place of a panel");

        host.SwitchOn("d");
        check.Same($"{Draw(host, "a.tree")} {Draw(host, "d.better")} {host.Context.Service<ISelection>().Name}", "c(b(d)) c(b(d)) c(b(d))", "replaced, and what was round the old is round the new");
        check.Same(Ids<PanelAttribute>(host), "d.better f.held", "the replaced and the hidden are gone from the list");
        check.Same(host.Context.FindRow("a.tree")!.Card.Id, "d.better", "the old id leads to the new row");
        check.That(host.Context.FindRow("a.news") is null, "the hidden one to none");
        check.Same(Draw(host, "f.held"), "c(b(d))", "a plugin that held the replaced service is started again with the new one");

        host.SwitchOn("e");
        check.Same($"{Ids<PanelAttribute>(host)} {Draw(host, "e.better")}", "d.better f.held c(b(d))", "of two replacements the first stays");
        check.That(host.Problems.Count(problem => problem.PluginId == "e" && problem.Fault.Message.Contains("d.better")) == 1 && host.Problems.All(problem => problem.Times == 1), "which is said, once");
        host.SwitchOff("d");
        check.Same($"{Draw(host, "a.tree")} {Draw(host, "f.held")}", "c(b(e)) c(b(e))", "and the second takes over when it goes");
        host.SwitchOff("e");
        host.SwitchOff("b");
        check.Same($"{Ids<PanelAttribute>(host)} {Draw(host, "a.tree")} {Draw(host, "f.held")}", "a.tree a.news f.held c(tree) c(one)", "and all is as it was");
        foreach (var (id, state) in host.Order.States) check.That(state.Status is PluginStatus.On or PluginStatus.Off, $"{id}, {state.Reason}");
    }

    private const string Trees = """
        [EditorPlugin("a")] public sealed class Plugin : EditorPlugin { }
        [Panel("tree")] public sealed class Tree : Panel { public override string Draw() => "tree"; }
        [Service(typeof(ISelection))] public sealed class Selected : ISelection, IDisposable { private string _name = "one"; public string Name => _name; public void Dispose() => _name = "disposed"; }
        public sealed class Runs { [Command("run", "")] public void Run() => Editor.Do("run"); }
        """;

    /// <summary>A row that wraps another can be replaced and hidden itself.</summary>
    private static void RoundWrappers(Checks check)
    {
        var folder = Folder("wrappers");
        Toys.Plugin("A", Trees, folder);
        static string Round(string id) => $$"""
            [EditorPlugin("{{id}}")] public sealed class Plugin : EditorPlugin { }
            [Panel("notes"), Wraps("a.tree")] public sealed class Notes(Panel inner) : Panel { public override string Draw() => "{{id}}(" + inner.Draw() + ")"; }
            """;
        Toys.Plugin("B", Round("b"), folder);
        Toys.Plugin("C", Round("c"), folder);
        Toys.Plugin("D", """
            [EditorPlugin("d")] public sealed class Plugin : EditorPlugin { }
            [Panel("better"), Replaces("b.notes")] public sealed class Better(Panel inner) : Panel { public override string Draw() => "d[" + inner.Draw() + "]"; }
            """, folder);
        Toys.Plugin("E", """[EditorPlugin("e"), Hides("b.notes")] public sealed class Plugin : EditorPlugin { }""", folder);
        Toys.Plugin("F", """
            [EditorPlugin("f")] public sealed class Plugin : EditorPlugin { }
            [Panel("alone"), Replaces("b.notes")] public sealed class Alone : Panel { public override string Draw() => "f"; }
            """, folder);
        using var host = Start(folder, choices: new() { Off = new HashSet<string> { "d", "e", "f" } });
        string All() => $"{Ids<PanelAttribute>(host)}: {Draw(host, "a.tree")} {Draw(host, "b.notes")}";
        check.Same(All(), "a.tree: c(b(tree)) c(b(tree))", "wrapped twice");
        host.SwitchOn("d");
        check.Same($"{All()} {Draw(host, "d.better")}", "a.tree: c(d[tree]) c(d[tree]) c(d[tree])", "what replaces one that wraps has its place, and is handed the same");
        host.SwitchOn("e");
        check.Same(All(), "a.tree: c(tree) ", "one that wraps and is hidden leaves what is in it, also where it was replaced");
        host.SwitchOff("d");
        check.Same(All(), "a.tree: c(tree) ", "or was not");
        host.SwitchOff("e");
        host.SwitchOff("c");
        host.SwitchOn("f");
        check.Same(All(), "a.tree: f f", "one that replaces does not have to ask for what is in it");
        NobodyFails(check, host);
    }

    /// <summary>Commands are wrapped as all else is.</summary>
    private static void RoundCommands(Checks check)
    {
        var folder = Folder("commands");
        Toys.Plugin("A", Trees, folder);
        Toys.Plugin("B", """
            [EditorPlugin("b")] public sealed class Plugin : EditorPlugin { }
            public sealed class Logged(Action inner) { [Command("log", ""), Wraps("a.run")] public void Log() { Editor.Do("before"); inner(); Editor.Do("after"); } }
            """, folder);
        Toys.Plugin("C", """
            [EditorPlugin("c")] public sealed class Plugin : EditorPlugin { }
            public sealed class Deaf { [Command("log", ""), Wraps("a.run")] public void Log() => Editor.Do("instead"); }
            """, folder);
        using var host = Start(folder);
        check.Same(string.Join(' ', host.Context.Rows<CommandAttribute>().Select(row => row.Card.Id)), "a.run", "a method that wraps is no row of its own");
        host.Context.Make<Action>(host.Context.FindRow("a.run")!)!();
        check.Same(Editor.Take(), "before run after", "a command round another");
        check.That(host.Order.States["c"] is { Status: PluginStatus.Broken } state && state.Reason.Contains("c.log wraps a.run"), $"one that would swallow it is left out, and it is said: {host.Order.States["c"].Reason}");
        check.That(host.Problems.Single().PluginId == "c", "and nobody else is off");
    }

    /// <summary>A service that wraps one, however it is first asked for.</summary>
    private static void WrappedService(Checks check)
    {
        var folder = Folder("wrapped-service");
        Toys.Plugin("A", Trees, folder);
        Toys.Plugin("B", """
            [EditorPlugin("b")] public sealed class Plugin : EditorPlugin { }
            [Service(typeof(ISelection)), Wraps("a.selected")] public sealed class Selected(ISelection inner) : ISelection
            {
                public string Name => "b(" + inner.Name + ")";
                [Command("say", "")] public void Say() => Editor.Do(Name);
            }
            """, folder);
        using (var host = Start(folder))
        {
            host.Context.Make<Action>(host.Context.FindRow("b.say")!)!();
            check.Same($"{Editor.Take()} {host.Context.Service<ISelection>().Name}", "b(one) b(one)", "by a command on it");
            AllWell(check, host);
        }
        using (var host = Start(folder))
        {
            check.That(IsMade(host, "a.selected"), "by its row, as any object");
            host.Reload("a");
            check.Same(host.Context.Service<ISelection>().Name, "b(one)", "it does not keep what it wrapped after that was reloaded");
            AllWell(check, host);
            Forget(host);
            check.Same(host.OldCodeHeld, 0, "nor its code");
        }
        // A service in the place of one that is asked for by something else would leave that one's users with nothing.
        Toys.Plugin("D", """
            [EditorPlugin("d")] public sealed class Plugin : EditorPlugin { }
            [Service, Replaces("a.selected")] public sealed class Selected : ISelection { public string Name => "d"; }
            """, folder);
        using (var host = Start(folder))
        {
            check.Same(host.Context.FindService<ISelection>()?.Name, "b(one)", "a service stays that another cannot do for");
            check.That(host.Problems.Single() is { PluginId: "d" } problem && problem.Fault.Message.Contains("a.selected gives"), "which is said of the one that wanted its place: " + string.Join("; ", host.Problems));
        }
    }

    /// <summary>Makes something and lets go of it, so that no frame of a test still holds it.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool IsMade(PluginHost host, string row) => host.Context.Make<object>(host.Context.FindRow(row)!) is not null;

    private static void NobodyFails(Checks check, PluginHost host)
    {
        foreach (var (id, state) in host.Order.States) check.That(state.Status is PluginStatus.On or PluginStatus.Off, $"{id}, {state.Reason}");
        check.Same(string.Join("; ", host.Problems), "", "problems");
    }

    private const string Busy = """
        [EditorPlugin("acme.busy")] public sealed class BusyPlugin : EditorPlugin, IDisposable
        {
            public override void Start(IEditorContext editor)
            {
                Editor.Do("start");
                Action heard = () => Editor.Do("tick");
                Editor.Ticked += heard;
                editor.Own(() => { Editor.Ticked -= heard; Editor.Do("unheard"); });
                editor.Own(new Thing("first"));
                editor.Own(new Thing("second")).Dispose();
                editor.Own(new Thing("third"));
                editor.Add("panel", "running", new Quick());
                editor.Run("counting", async stop => { try { await Task.Delay(Timeout.Infinite, stop); } finally { Editor.Do("stopped"); } });
                Editor.Do(System.Text.Json.JsonSerializer.Serialize(new Saved { Size = 3 }));
            }
            public void Dispose() => Editor.Do("plugin");
        }
        public sealed class Saved { public int Size { get; set; } }
        public sealed class Thing(string name) : IDisposable { public void Dispose() => Editor.Do(name); }
        public sealed class Quick : Panel { public override string Draw() => "quick"; }
        [Panel("lines")] public sealed class Lines(Counter counter) : Panel, IDisposable { public override string Draw() => "lines" + counter.Next(); public void Dispose() => Editor.Do("lines"); }
        [Service] public sealed class Counter : IDisposable { private int _count; public int Next() => ++_count; public void Dispose() => Editor.Do("counter"); }
        """;

    private static void SwitchedOff(Checks check)
    {
        var folder = Folder("off");
        Toys.Plugin("Busy", Busy, folder);
        using var host = Start(folder);
        var changes = 0;
        host.Changed += () => changes++;
        AllWell(check, host);
        check.Same(Editor.Take(), "start second {\"Size\":3}", "a plugin with something to do is started, and may let go of a thing early");
        Editor.Tick();
        check.Same(Editor.Take(), "tick", "it hears what it asked to hear");
        check.Same($"{Ids<PanelAttribute>(host)} {Draw(host, "acme.busy.running")}", "acme.busy.lines acme.busy.running quick", "a row added while running");
        var lines = host.Context.Make<Panel>(host.Context.FindRow("acme.busy.lines")!)!;
        check.Same(lines.Draw(), "lines1", "a panel of it");
        var words = host.Words;
        host.Together(() =>
        {
            for (var count = 0; count < 3; count++) host.Context.Add("panel", $"program-{count}", new object()).Dispose();
        });
        check.That(changes == 1 && host.Words == words, "several rows added together are told of once, and bring no other words");
        changes = 0;

        host.SwitchOff("acme.busy");
        check.Same(Editor.Take(), "stopped lines counter third first unheard plugin", "all of it goes, the work first and then the newest before the older");
        check.Same($"{Ids<PanelAttribute>(host)}{Editor.Listeners} {changes}", "0 1", "no row and no listener is left, and the program was told once");
        check.Same(host.Order.States["acme.busy"].Status, PluginStatus.Off, "it is off");
        Editor.Tick();
        check.Same(Editor.Take(), "", "it hears no more");
        for (var time = 0; time < Reloads; time++)
        {
            host.SwitchOn("acme.busy");
            host.SwitchOff("acme.busy");
        }
        check.Same($"{Ids<PanelAttribute>(host)}{Editor.Listeners}", "0", "nor is anything after fifty times on and off");
        host.SwitchOn("acme.busy");
        Editor.Take();
        host.Dispose();
        check.Same($"{Editor.Take()} {Editor.Listeners}", "stopped third first unheard plugin 0", "and with the program all goes too");
        GC.KeepAlive(lines);
    }

    private static void Reloaded(Checks check)
    {
        var folder = Folder("reloaded");
        var busy = Toys.Plugin("Busy", Busy, folder);
        Toys.Plugin("User", """
            [EditorPlugin("acme.user"), Needs("acme.busy", "1.0")] public sealed class UserPlugin : EditorPlugin
            {
                public override void Start(IEditorContext editor) => Editor.Do("user" + editor.Service<Counter>().Next());
            }
            [Panel("both")] public sealed class Both(Counter counter) : Panel { public override string Draw() => "both" + counter.Next(); }
            """, folder, busy);
        using var host = Start(folder);
        Editor.Take();
        for (var time = 0; time < Reloads; time++)
        {
            if (time % 2 == 0) check.Same(Draw(host, "acme.user.both"), "both2", "a panel of each copy");
            host.Reload("acme.busy");
        }
        AllWell(check, host);
        var done = Editor.Take();
        check.Same($"{done.Split("user1").Length - 1} {Editor.Listeners}", $"{Reloads} 1", "what is built on a reloaded plugin is started again with it");
        Forget(host);
        check.Same(host.OldCodeHeld, 0, $"of {Reloads} old copies, with work, an event and JSON, none is held");

        // Newer code, written over the older while that runs.
        Toys.Plugin("Busy", Busy.Replace("\"lines\" + counter", "\"new lines\" + counter"), folder);
        host.Reload("acme.busy");
        check.Same(Draw(host, "acme.busy.lines"), "new lines2", "the newer code is what runs");
        check.Throws<ArgumentException>(() => host.Reload("acme.gone"), "a plugin that is not there", "acme.gone");
        Editor.Take();
    }

    /// <summary>Collects what is no longer held. Code goes only when all that it made has.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Forget(PluginHost host)
    {
        const int MostTimes = 40, RestMilliseconds = 10;
        for (var time = 0; time < MostTimes && host.OldCodeHeld > 0; time++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Thread.Sleep(RestMilliseconds);
        }
    }

    private static void Installed(Checks check)
    {
        // Two versions of one plugin side by side, as an installer unpacks them, and one being written with the same id.
        static string Named(string version, string api) => $$"""
            [EditorPlugin("acme.named", Version = "{{version}}", EditorApi = "{{api}}")] public sealed class Plugin : EditorPlugin { }
            [Panel("name")] public sealed class Name : Panel { public override string Draw() => "{{version}}"; }
            """;
        // Their DLLs are held until this program ends, so they lie beside it, where the next run writes over them.
        var installed = Path.Combine(AppContext.BaseDirectory, "installed");
        foreach (var (version, api) in new[] { ("1.2.0", "1.0"), ("1.10.0", "1.0"), ("2.0.0", "2.0") })
            Toys.Plugin("Named", Named(version, api), Path.Combine(installed, version));
        var written = Folder("written");
        Toys.Plugin("Named", Named("0.1.0", "1.0"), written);
        PluginHostOptions options = new() { Folders = [new(installed, FromSource: false, Ours: false)], Choices = new() { EditorApi = new(1, 4, 0) } };
        using (var host = PluginHost.Start(options))
        {
            static bool IsLoaded() => System.Runtime.Loader.AssemblyLoadContext.All.Any(code => code.Name == "acme.named" && code.Assemblies.Any());
            check.That(!IsLoaded(), "a DLL is loaded when it is asked for");
            host.LoadAhead().GetAwaiter().GetResult();
            check.That(IsLoaded(), "or ahead of that, beside the window");
            check.Same(Draw(host, "acme.named.name"), "1.10.0", "the newest version that this program can serve");
            check.Same(CodeFile(host), Path.Combine(installed, "1.10.0", "Named", "Named.dll"), "it is loaded from its file, so that Windows' own checks hold and code compiled ahead of time is used");
            host.Reload("acme.named");
            host.SwitchOff("acme.named");
            host.SwitchOn("acme.named");
            check.Same($"{Draw(host, "acme.named.name")} {host.OldCodeHeld}", "1.10.0 0", "installed code stays and is used again");
            check.That(host.Order.States["acme.named"].Reason.Contains("1.2.0"), "the others are named");
            AllWell(check, host);
        }
        using (var host = PluginHost.Start(options with { Folders = [new(written, FromSource: true, Ours: false), .. options.Folders, new(Folder("nowhere"), false, false)] }))
        {
            check.Same(Draw(host, "acme.named.name"), "0.1.0", "an earlier place wins, and one that is not there is no fault");
            check.Same(CodeFile(host), "", "one being written is loaded from memory, so that no build finds its file held");
        }
        var order = PluginHost.Look(options);
        check.Same(order.Started.Single().Version.ToString(), "1.10.0", "the same can be looked at with nothing run");

        static string CodeFile(PluginHost host) => host.Context.Make<Panel>(host.Context.FindRow("acme.named.name")!)!.GetType().Assembly.Location;
    }
}
