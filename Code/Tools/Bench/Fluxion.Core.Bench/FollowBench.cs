// SPDX-License-Identifier: MIT OR Apache-2.0
// Following a component while the world changes shape: twenty thousand transforms in three tables, where each frame one
// entity is switched on or off, and where one goes and another comes.
using System.Diagnostics;
using Fluxion.Core.Spatial;

[Component] internal struct Beside { public byte Nothing; }
[Component] internal struct Besides { public byte Nothing; }

internal static class FollowBench
{
    private const int EntityCount = 20_000, WarmUps = 200, Frames = 1_000;

    public static void Run()
    {
        using var world = new GameWorld();
        var things = new Entity[EntityCount];
        for (var at = 0; at < EntityCount; at++)
        {
            things[at] = world.Spawn(Transform3D.At(at, 0, 0));
            if (at % 3 == 1) things[at].Add(new Beside());
            if (at % 3 == 2) things[at].Add(new Besides());
        }
        var one = things[EntityCount / 2];
        Measure(world, "nothing at all", _ => { });
        Measure(world, "one switched on or off", _ => one.Enabled = !one.Enabled);
        Measure(world, "one gone and one come", frame =>
        {
            var at = frame * 7 % EntityCount;
            things[at].Despawn();
            things[at] = world.Spawn(Transform3D.At(at, 0, 0));
        });
    }

    private static void Measure(GameWorld world, string what, Action<int> change)
    {
        var changes = new ComponentChanges<Transform3D>();
        var took = new double[Frames];
        for (var frame = -WarmUps; frame < Frames; frame++)
        {
            change(frame + WarmUps);
            var started = Stopwatch.GetTimestamp();
            changes.Follow(world.Entities);
            if (frame >= 0) took[frame] = Stopwatch.GetElapsedTime(started).TotalMicroseconds;
        }
        Array.Sort(took);
        Console.WriteLine($"{EntityCount} transforms followed, {what}: fastest {took[0]:F1} us, median {took[Frames / 2]:F1} us");
    }
}
