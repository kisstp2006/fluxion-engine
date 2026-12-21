// SPDX-License-Identifier: MIT OR Apache-2.0
// The tree as tools/Bench/core_bench.zig measures it in the Zig engine: a
// hundred named roots with ninety-nine named children each, built, walked,
// looked up by path and by name, read by entity, hung elsewhere and despawned.
using System.Diagnostics;
using System.Runtime.CompilerServices;

// Laid out as the Zig engine's Transform2D, which its side reads; only X is written, the rest is size.
#pragma warning disable CS0649
[Component] internal struct Placement { public float X, Y, Rotation, ScaleX, ScaleY; public bool InheritRotation, InheritScale, Interpolate; }
#pragma warning restore CS0649

internal static class TreeBench
{
    private const int ParentCount = 100, ChildrenEach = 99, EntityCount = ParentCount * (ChildrenEach + 1);
    private const int Runs = 5, Lookups = 100_000, Walks = 1_000, Moves = 100;

    private sealed class Tree
    {
        public readonly Entity[] Roots = new Entity[ParentCount];
        public readonly Entity[] Children = new Entity[ParentCount * ChildrenEach];
    }

    private static double Since(long started) => Stopwatch.GetElapsedTime(started).TotalNanoseconds;

    private static Tree Build(GameWorld world)
    {
        var tree = new Tree();
        for (var parent = 0; parent < ParentCount; parent++)
        {
            var root = world.Spawn(new Placement());
            root.Name = $"group {parent}";
            tree.Roots[parent] = root;
            for (var child = 0; child < ChildrenEach; child++)
            {
                var made = world.Spawn(new Placement { X = 1 });
                made.SetParent(root);
                made.Name = $"child {child}";
                tree.Children[parent * ChildrenEach + child] = made;
            }
        }
        return tree;
    }

    /// <summary>Every child of every root touched: its index added up, so none is skipped.</summary>
    private static long WalkAll(Tree tree)
    {
        long seen = 0;
        foreach (var root in tree.Roots)
            foreach (var child in root.Children) seen += child.Id.Index;
        return seen;
    }

    /// <summary>Every entity's X added up, found through the world by its id, as the Zig engine's bench reads: its
    /// own method, as a system's would be, not a loop in a long one.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float ReadAll(Fluxion.Ecs.World entities, EntityId[] ids)
    {
        var sum = 0f;
        foreach (var id in ids) sum += entities.Find<Placement>(id).X;
        return sum;
    }

    /// <summary>The same through handles, each holding its world and checking that the component is still there.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float ReadAll(Component<Placement>[] handles)
    {
        var sum = 0f;
        foreach (var handle in handles) sum += handle.Value.X;
        return sum;
    }

    public static void Run()
    {
        double bestBuild = double.MaxValue, bestDestroy = double.MaxValue;
        for (var run = 0; run < Runs; run++)
        {
            using var world = new GameWorld();
            var started = Stopwatch.GetTimestamp();
            var built = Build(world);
            bestBuild = Math.Min(bestBuild, Since(started) / EntityCount);
            started = Stopwatch.GetTimestamp();
            foreach (var root in built.Roots) root.Destroy();
            bestDestroy = Math.Min(bestDestroy, Since(started) / EntityCount);
            if (world.Entities.Count != 0) throw new InvalidOperationException("not everything despawned");
        }
        Console.WriteLine($"a tree built, named and hung, each:        {bestBuild,8:F1} ns");
        Console.WriteLine($"its branches despawned, each:              {bestDestroy,8:F1} ns");

        using var kept = new GameWorld();
        var tree = Build(kept);
        double bestWalk = double.MaxValue, bestChanged = double.MaxValue;
        long seen = 0;
        for (var run = 0; run < Runs; run++)
        {
            var started = Stopwatch.GetTimestamp();
            for (var walk = 0; walk < Walks; walk++) seen += WalkAll(tree);
            bestWalk = Math.Min(bestWalk, Since(started) / ((double)Walks * ParentCount * ChildrenEach));
            started = Stopwatch.GetTimestamp();
            for (var walk = 0; walk < Walks / 10; walk++)
            {
                // The world changes shape, as a spawn somewhere does.
                kept.Entities.Despawn(kept.Entities.Spawn());
                seen += WalkAll(tree);
            }
            bestChanged = Math.Min(bestChanged, Since(started) / (Walks / 10));
        }
        Console.WriteLine($"children walked, each:                     {bestWalk,8:F2} ns");
        Console.WriteLine($"every family walked after a spawn:         {bestChanged,8:F1} ns  ({seen} seen)");

        double bestPath = double.MaxValue, bestName = double.MaxValue;
        var found = 0;
        for (var run = 0; run < Runs; run++)
        {
            var started = Stopwatch.GetTimestamp();
            for (var lookup = 0; lookup < Lookups; lookup++)
                if (!kept.FindPath("group 50/child 42").IsNone) found++;
            bestPath = Math.Min(bestPath, Since(started) / Lookups);
            started = Stopwatch.GetTimestamp();
            for (var lookup = 0; lookup < Lookups; lookup++)
                if (!kept.Find("group 77").IsNone) found++;
            bestName = Math.Min(bestName, Since(started) / Lookups);
        }
        Console.WriteLine($"a path of two names found:                 {bestPath,8:F1} ns");
        Console.WriteLine($"an entity found by name:                   {bestName,8:F1} ns  ({found} found)");

        var ids = new EntityId[tree.Children.Length];
        var handles = new Component<Placement>[tree.Children.Length];
        for (var at = 0; at < handles.Length; at++)
        {
            ids[at] = tree.Children[at].Id;
            handles[at] = tree.Children[at].Get<Placement>();
        }
        var entities = kept.Entities;
        double bestRead = double.MaxValue, bestHandle = double.MaxValue;
        var sum = 0f;
        for (var run = 0; run < Runs; run++)
        {
            var started = Stopwatch.GetTimestamp();
            for (var pass = 0; pass < Walks / 10; pass++) sum += ReadAll(entities, ids);
            bestRead = Math.Min(bestRead, Since(started) / ((double)Walks / 10 * ids.Length));
            started = Stopwatch.GetTimestamp();
            for (var pass = 0; pass < Walks / 10; pass++) sum += ReadAll(handles);
            bestHandle = Math.Min(bestHandle, Since(started) / ((double)Walks / 10 * handles.Length));
        }
        Console.WriteLine($"a component read by entity:                {bestRead,8:F2} ns  ({sum})");
        Console.WriteLine($"a component read by handle:                {bestHandle,8:F2} ns");

        var bestMove = double.MaxValue;
        for (var run = 0; run < Runs; run++)
        {
            var started = Stopwatch.GetTimestamp();
            for (var at = 0; at < Moves; at++) tree.Children[at].SetParent(tree.Roots[ParentCount - 1]);
            for (var at = 0; at < Moves; at++) tree.Children[at].SetParent(tree.Roots[at / ChildrenEach]);
            bestMove = Math.Min(bestMove, Since(started) / (2 * Moves));
        }
        Console.WriteLine($"an entity hung from another parent:        {bestMove,8:F1} ns");
    }
}
