// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Plugins.Kernel.Tests.Shared;

namespace Fluxion.Plugins.Kernel.Tests;

/// <summary>Fifty plugins, each with code that is loaded and started.</summary>
static class SpeedTests
{
    private const int Plugins = 50, MostMilliseconds = 1000;

    public static void Run(Checks check)
    {
        var dll = Toys.Compile("One", """
            [EditorPlugin("one")] public sealed class Plugin : EditorPlugin { public override void Start(IEditorContext editor) => editor.Own(() => { }); }
            [Panel("panel")] public sealed class Lines : Panel { public override string Draw() => "lines"; }
            """, Path.Combine(Toys.Folder, "compiled"));
        var card = CardMaker.Make(dll);
        var all = Path.Combine(Toys.Folder, "all");
        for (var index = 0; index < Plugins; index++)
        {
            // The same code fifty times, each loaded for itself; each plugin needs one of those before it, so that there is an
            // order to find.
            var folder = Directory.CreateDirectory(Path.Combine(all, Name(index))).FullName;
            File.Copy(dll, Path.Combine(folder, Path.GetFileName(dll)));
            var needs = new Dictionary<string, PluginVersion>();
            if (index > 0) needs[Name(index / 2)] = card.Version;
            (card with { Id = Name(index), Needs = needs, Rows = [card.Rows[0] with { Id = Name(index) + ".panel" }] }).Write(Path.Combine(folder, PluginCard.FileName));
        }
        // Windows looks at each new DLL that is loaded from its file, so they are loaded as those being written are.
        PluginHostOptions options = new() { Folders = [new(all, FromSource: true, Ours: true)] };
        PluginHost.Start(options).Dispose();
        var watch = Stopwatch.StartNew();
        using var host = PluginHost.Start(options);
        var took = watch.Elapsed.TotalMilliseconds;
        Console.WriteLine($"  {Plugins} plugins found, ordered, loaded and started in {took:0} ms");
        check.Same(host.Order.Started.Count, Plugins, "the plugins that are on");
        check.That(took < MostMilliseconds, $"they start in {took:0} ms, and not over {MostMilliseconds}");
        check.Same(host.Context.Rows<PanelAttribute>().Count(), Plugins, "their panels");
        check.Same(host.Problems.Count, 0, "problems");

        static string Name(int index) => $"p{index:00}";
    }
}
