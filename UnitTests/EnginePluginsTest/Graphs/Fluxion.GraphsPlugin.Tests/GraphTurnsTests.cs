// SPDX-License-Identifier: MIT OR Apache-2.0
// Whose turn it is in a frame of many graphs, which are run in as few calls as they can be: one after another in the order they were added, and none that
// something before it in the same frame switched off or took away.
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;
using Fluxion.Graph.Compiler;
using Fluxion.Plugins.Scripting;
using Fluxion.Scripting;

namespace Fluxion.GraphsPlugin.Tests;

/// <summary>What the graphs of these tests call in their turn.</summary>
public static class Turns
{
    /// <summary>The names of those that had one, in order.</summary>
    internal static string Had = "";
    /// <summary>What is to happen in somebody's next turn, by the name.</summary>
    internal static readonly Dictionary<string, Action> Then = [];

    [Fluxion.Core.Scripting.ScriptApi]
    public static void Take(Entity thing)
    {
        var name = thing.Name ?? "";
        Had += name;
        if (Then.Remove(name, out var act)) act();
    }
}

internal static class GraphTurnsTests
{
    private const float FrameSeconds = 1f / 60;

    /// <summary>A C# script among them.</summary>
    private sealed class Plain : Script
    {
        protected override void OnUpdate(float delta) => Turns.Take(Entity);
    }

    /// <summary>A game's world with one graph on several things, each called by one letter.</summary>
    private sealed class Row : IDisposable
    {
        public readonly GraphHost Host = new();
        public readonly GameWorld World = new(new FrameTime(FrameSeconds));
        public readonly Plugins.Scripting.Graph Taker;

        public Row(string names, string hook = Graphs.UpdateHook)
        {
            Host.Graphs.Attach(World);
            Taker = Host.Graphs.Load("res://taker.fxgraph", Taking(hook));
            foreach (var name in names) Add(name, Taker);
            Turns.Then.Clear();
            Frame();
        }

        public GraphScript Add(char name, Plugins.Scripting.Graph graph) => Thing(name).AddGraph(graph);

        public Entity Thing(char name)
        {
            var thing = World.Spawn();
            thing.Name = name.ToString();
            return thing;
        }

        public Entity this[char name] => World.EntityOf(World.Tree.Find(name.ToString()));

        public void Switch(char name, bool on)
        {
            var thing = this[name];
            thing.Enabled = on;
        }

        /// <summary>Who had a turn in the next frame, where <paramref name="act"/> happens in the turn of <paramref name="of"/>.</summary>
        public string Frame(char of = '-', Action? act = null)
        {
            if (act is not null) Turns.Then[of.ToString()] = act;
            Turns.Had = "";
            World.Step();
            return Turns.Had;
        }

        public void Dispose()
        {
            World.Dispose();
            Host.Dispose();
        }
    }

    /// <summary>A graph that takes its turn in a hook, and then as often again as <paramref name="more"/> says.</summary>
    private static string Taking(string hook, int more = 0, double wait = 0)
    {
        var graph = new GraphFile { Name = "taker" };
        var function = GraphGame.Hook(graph, hook, out var last);
        for (var turn = 0; turn <= more; turn++)
        {
            if (turn > 0 && wait > 0) last = Then(function, last, GraphGame.Node(function, "flow.wait").Set("seconds", wait));
            var take = GraphGame.Node(function, "call", "Turns.Take");
            function.Link(GraphGame.Node(function, "self"), "value", take, "thing");
            last = Then(function, last, take);
        }
        return graph.Write();
    }

    private static Node Then(Function function, Node last, Node next)
    {
        function.Link(last, "then", next, "in");
        return next;
    }

    public static void Run(Action<bool, string> check)
    {
        var failed = new List<string>();
        void Same(string had, string expected, string what)
        {
            if (had == expected) check(true, what);
            else failed.Add($"{what}: {had}, and not {expected}");
        }

        foreach (var hook in (string[])[Graphs.UpdateHook, Graphs.FixedUpdateHook])
        {
            using var row = new Row("abcdef", hook);
            Same(row.Frame(), "abcdef", $"{hook}: each has its turn in the order they were added");
            Same(row.Frame('b', () => row['d'].Scripts[0].Enabled = false), "abcef", "a script that is switched off by one before it has no turn");
            Same(row.Frame('e', () => row['d'].Scripts[0].Enabled = true), "abcef", "one that is switched on by one behind it waits for the next frame");
            Same(row.Frame(), "abcdef", "in which it has its turn");
            row['e'].Scripts[0].Enabled = false;
            Same(row.Frame('b', () => row['e'].Scripts[0].Enabled = true), "abcdef", "one that is switched on by one before it has its turn at once");
            Same(row.Frame('b', () => row['b'].Scripts[0].Enabled = false), "abcdef", "one that switches itself off ends its turn");
            Same(row.Frame(), "acdef", "and has no other");
            row['b'].Scripts[0].Enabled = true;

            row['e'].SetParent(row['d']);
            Same(row.Frame('b', () => row.Switch('d', false)), "abcf", "a thing that is switched off has no turn, and what hangs on it none");
            Same(row.Frame('b', () => row.Switch('d', true)), "abcdef", "and they have theirs at once as it is switched on");
            Same(row.Frame('b', () => {
                row.Switch('d', false);
                row.Switch('d', true);
            }), "abcdef", "off and on again is as if nothing was");
            row.Switch('d', false);
            Same(row.Frame('c', () => row['e'].SetParent(default)), "abcef", "nor is it off once it hangs on nothing that is");
            Same(row.Frame('c', () => row['e'].SetParent(row['d'])), "abcf", "but where it is hung on something that is off");
            row.Switch('d', true);

            Same(row.Frame('b', () => row['d'].Scripts[0].Pause = PauseBehavior.WhenPaused), "abcef", "one that runs only in a pause from now on has no turn");
            row.World.Paused = true;
            Same(row.Frame(), "d", "a pause has only the turns of those that run in it");
            row.World.Paused = false;
            row['d'].Scripts[0].Pause = PauseBehavior.Pausable;
            Same(row.Frame(), "abcdef", "and after it all have theirs");

            Same(row.Frame('b', () => row.Add('g', row.Taker)), "abcdef", "one that is added meanwhile waits for the next frame");
            Same(row.Frame('b', () => row['c'].Scripts[0].Remove()), "abdefg", "a script that is taken off has no turn");
            Same(row.Frame('b', () => row['d'].Despawn()), "abfg", "nor a thing that is gone, nor what hung on it");
            Same(row.Frame('b', () => row['b'].Despawn()), "abfg", "one may end its own thing");
            Same(row.Frame(), "afg", "and is gone in the next frame");
            Same(row.Frame('a', () =>
            {
                row['f'].Despawn();
                row.Add('h', row.Taker);
                row['g'].Scripts[0].Enabled = false;
            }), "a", "all of it in one turn");
            Same(row.Frame(), "ah", "leaves those that are left");
        }

        using (var row = new Row("abcde"))
        {
            // More than a few are called together, fewer each by itself, and what a script between them does makes no difference.
            var other = row.Host.Graphs.Load("res://other.fxgraph", Taking(Graphs.UpdateHook));
            foreach (var name in "fghij") row.Add(name, other);
            foreach (var name in "klm") row.Add(name, row.Taker);
            row.Thing('n').AddScript(new Plain());
            foreach (var name in "opqrst") row.Add(name, row.Taker);
            Same(row.Frame(), "abcdefghijklmnopqrst", "many and few of each");
            Same(row.Frame('a', () =>
            {
                foreach (var name in "bgkns") row.Switch(name, false);
                foreach (var name in "hq") row[name].Despawn();
            }), "acdefijlmoprt", "from the first thing on into each of them");
            Same(row.Frame('e', () =>
            {
                foreach (var name in "bgkns") row.Switch(name, true);
            }), "acdefgijklmnoprst", "and back");
            Same(row.Frame(), "abcdefgijklmnoprst", "whatever stands where it did not");
        }

        using (var row = new Row("ab"))
        {
            var other = row.Host.Graphs.Load("res://other.fxgraph", Taking(Graphs.UpdateHook, more: 1));
            row.Thing('c').AddScript(new Plain());
            row.Add('d', other);
            row.Add('e', other);
            row.Add('f', row.Taker);
            row.Thing('g').AddScript(new Plain());
            row.Thing('h').AddScript(new Plain());
            row.Add('i', row.Taker);
            Same(row.Frame(), "abcddeefghi", "scripts and graphs run among one another as they were added");
            void SwitchThree(bool on)
            {
                row['c'].Scripts[0].Enabled = row['i'].Scripts[0].Enabled = on;
                row.Switch('e', on);
            }
            Same(row.Frame('a', () => SwitchThree(false)), "abddfgh", "and are switched off by one another");
            Same(row.Frame('g', () => SwitchThree(true)), "abddfghi", "and on");
            Same(row.Frame(), "abcddeefghi", "as before");
            check(row.Host.Graphs.Reload(row.Taker, Taking(Graphs.UpdateHook, more: 1)), "a graph that takes two turns");
            Same(row.Frame(), "aabbcddeeffghii", "runs so in all its things from the next frame on");
            check(row.Host.Graphs.Reload(row.Taker, Taking(Graphs.StartHook)), "and one without an update");
            Same(row.Frame(), "cddeegh", "has no turn any more");
            check(row.Host.Graphs.Reload(row.Taker, Taking(Graphs.UpdateHook)), "until it has one");
            Same(row.Frame(), "abcddeefghi", "again");
        }

        foreach (var names in (string[])["abcdef", "abc"])
        {
            using var row = new Row(names);
            Same(row.Frame('b', () => row.Host.Graphs.Reload(row.Taker, Taking(Graphs.UpdateHook, more: 1))), names == "abc" ? "abcc" : "abccddeeff", "a graph that is loaded anew by one of its things ends there, and the next run the newer code");
            Same(row.Frame('b', () => row.Host.Graphs.Reload(row.Taker, Taking(Graphs.StartHook))), "aab", "which may have no update any more");
            Same(row.Frame(), "", "then there are no turns");
            row.Host.Graphs.Reload(row.Taker, Taking(Graphs.UpdateHook));
            Same(row.Frame(), names, "until there are again");
            Same(string.Join("; ", row.Host.Host.Diagnostics(row.Taker.Module).Select(one => one.Message)), "", "and nothing of it is an error");
        }

        using (var row = new Row("abcd"))
        {
            row.Frame('b', () => throw new InvalidOperationException("the bell is broken"));
            Same(Turns.Had, "abcd", "a call that fails ends its own turn, and not those behind it");
            var said = row.Host.Host.Diagnostics(row.Taker.Module);
            Same(string.Join("; ", said.Select(one => $"{one.Severity} at node {(one.Line == 0 ? "none" : "one")}: {one.Message.Contains("the bell is broken")}")), "Error at node one: True", "and is said once, at its node");
            void Fail() => throw new InvalidOperationException("broken as well");
            foreach (var name in "abcd") Turns.Then[name.ToString()] = Fail;
            Same(row.Frame(), "abcd", "so where all of them fail");
            Same(row.Host.Host.Diagnostics(row.Taker.Module).Count(one => one.Message.Contains("broken as well")).ToString(), "4", "each is said");
            Same(row.World.ModuleOrAdd<Scripts>().Failures.ToString(), "0", "no script of the engine's failed by it");
        }

        using (var row = new Row("a"))
        {
            var waiter = row.Host.Graphs.Load("res://waiter.fxgraph", Taking(Graphs.UpdateHook, more: 1, wait: FrameSeconds * 1.5));
            foreach (var name in "bc") row.Add(name, waiter);
            row.Add('d', row.Taker);
            Same(row.Frame(), "abcd", "calls that wait let the next have their turns");
            row.Frame();
            Same(Turns.Had.Replace("bc", ""), "ad", "in each frame");
            Same(row.Frame() + row.Frame(), "bcabcdbcabcd", "and go on when they have waited, before the turns of that frame");
        }

        using (var row = new Row("abc"))
        {
            using var other = new GameWorld(new FrameTime(FrameSeconds));
            row.Host.Graphs.Attach(other);
            foreach (var name in "xyz")
            {
                var thing = other.Spawn();
                thing.Name = name.ToString();
                thing.AddGraph(row.Taker);
            }
            Turns.Had = "";
            other.Step();
            Same(Turns.Had, "xyz", "a second world with the same graph has its own turns");
            Turns.Then["b"] = other.Step;
            Same(row.Frame(), "abxyzc", "even in the middle of the first one's");
        }
        check(failed.Count == 0, string.Join("\n  ", failed));
    }
}
