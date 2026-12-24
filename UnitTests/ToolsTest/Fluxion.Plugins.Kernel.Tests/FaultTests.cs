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
        LettingGo(check);
        Wrapping(check);
        TryAgain(check);
        Tangled(check);
        UnreadableCard(check);
        OnItsThread(check);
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

    private static void UnreadableCard(Checks check)
    {
        var folder = Path.Combine(Toys.Folder, "cards");
        var file = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "torn")).FullName, PluginCard.FileName);
        File.WriteAllText(file, "{ \"id\": ");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "whole")).FullName, PluginCard.FileName), """{ "id": "acme.whole" }""");
        using var host = PluginHost.Start(new() { Folders = [new(folder, FromSource: false, Ours: true)] });
        check.That(host.Order.States["torn"] is { Status: PluginStatus.Broken } state && state.Reason.Contains(PluginCard.FileName), "a card that cannot be read is listed by its folder");
        check.Same(host.Order.States["acme.whole"].Status, PluginStatus.On, "beside the others");
        File.WriteAllText(file, """{ "id": "acme.torn" }""");
        host.Reload("torn");
        check.Same(string.Join(' ', host.Order.Started.Select(card => card.Id)), "acme.torn acme.whole", "and is there once it is mended");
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
            check.That(window.Posted.Wait(TimeSpan.FromSeconds(10)) && host.Order.States["acme.bad"].Status == PluginStatus.On, "nothing changes under the window's hands");
            window.Do!();
            check.Same(host.Order.States["acme.bad"].Status, PluginStatus.Broken, "but when it looks");
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }
    }

    private sealed class Window : SynchronizationContext
    {
        public ManualResetEventSlim Posted { get; } = new();
        public Action? Do { get; private set; }

        public override void Post(SendOrPostCallback act, object? state)
        {
            Do = () => act(state);
            Posted.Set();
        }
    }
}
