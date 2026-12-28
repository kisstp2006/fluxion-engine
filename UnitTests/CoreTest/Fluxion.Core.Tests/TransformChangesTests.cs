// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;

internal static partial class Program
{
    /// <summary>Every kind of change that moves a 3D thing, at random: whatever stands elsewhere than before must be named,
    /// by a tracker that never looks at where things are in the world itself.</summary>
    private static void TransformChanges()
    {
        const int Things = 60, Rounds = 600;
        const uint Seed = 7;
        using var world = TestWorld();
        world.AddSystem(new SnapshotTransforms3D());
        var transforms = world.ModuleOrAdd<Transforms3D>();
        using var changes = new TransformChanges3D(world);
        var random = new Random((int)Seed);
        var things = new List<Entity>();
        Vector3 Somewhere() => new(random.NextSingle() * 10, random.NextSingle() * 10, random.NextSingle() * 10);
        Entity Thing(bool interpolated = false) => world.Spawn(Transform3D.At(Somewhere()) with { Interpolate = interpolated });
        for (var at = 0; at < Things; at++) things.Add(Thing(at % 7 == 0));

        var before = new Dictionary<EntityId, Transform3D?>();
        var quiet = 0;
        for (var round = 0; round < Rounds; round++)
        {
            var one = things[random.Next(things.Count)];
            var other = things[random.Next(things.Count)];
            switch (random.Next(10))
            {
                case 0 when one.Has<Transform3D>(): one.Get<Transform3D>().Value.Position = Somewhere(); break;
                case 1 when one.Has<Transform3D>(): one.Get<Transform3D>().Value.RotateY(random.NextSingle()); break;
                case 2 when one != other && !other.IsDescendantOf(one): one.SetParent(other); break;
                case 3: one.SetParent(Entity.None); break;
                case 4: one.Enabled = !one.Enabled; break;
                case 5 when one.Has<Transform3D>(): one.Remove<Transform3D>(); break;
                case 5: one.Add(Transform3D.At(Somewhere())); break;
                case 6:
                    one.Despawn();
                    things.RemoveAll(thing => !thing.IsAlive);
                    while (things.Count < Things) things.Add(Thing());
                    break;
                case 7: world.Step(); break;
                case 8: transforms.Jumped(one.Id); break;
                // Nothing at all: nothing but what is between two steps may be named.
                default: break;
            }
            var alpha = random.NextSingle();
            changes.Follow(alpha);
            var named = changes.Moved.ToHashSet();
            Check(named.Count == changes.Moved.Count, "each is named once");
            foreach (var thing in things)
            {
                Transform3D? now = thing.Has<Transform3D>() && transforms.TryResolve(thing.Id, thing.Get<Transform3D>().Value, alpha, out var placed) ? placed : null;
                var moved = !before.TryGetValue(thing.Id, out var was) || !now.Equals(was);
                Check(!moved || now is null || named.Contains(thing.Id), $"round {round}: {thing} moved and was not named");
                before[thing.Id] = now;
            }
            if (named.Count == 0) quiet++;
        }
        Check(quiet > Rounds / 10, $"rounds in which nothing changed name nothing: {quiet} of {Rounds}");

        // What is switched on again, or another thing's component, moves nothing.
        changes.Follow(1);
        var switched = things[0];
        switched.Enabled = !switched.Enabled;
        things[1].Add(new Position());
        changes.Follow(1);
        Check(changes.Moved.Count == 0 && changes.Gone.Count == 0, "a switch and another component name nothing");
    }
}
