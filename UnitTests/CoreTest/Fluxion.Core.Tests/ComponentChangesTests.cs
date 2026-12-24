// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

[Component] internal struct Followed { public int Number, Count; }
[Component] internal struct Beside { public byte Nothing; }

internal static partial class Program
{
    /// <summary>A world that changes shape at random: what came, was written and went is named as by going through
    /// everything and looking each up among what there was.</summary>
    private static void FollowedComponents()
    {
        const int Many = 400, Few = 5;
        foreach (var switchedOffToo in (bool[])[false, true])
        {
            FollowAtRandom(switchedOffToo, Many);
            // The store's tables now empty and now not.
            FollowAtRandom(switchedOffToo, Few);
        }
    }

    private static void FollowAtRandom(bool switchedOffToo, int count)
    {
        const int Rounds = 1500, Seed = 11, MostAtOnce = 5;
        using var world = TestWorld();
        var changes = new ComponentChanges<Followed>(switchedOffToo);
        var random = new Random(Seed);
        var things = new List<Entity>();
        Entity Come()
        {
            var thing = world.Spawn(new Followed { Number = random.Next() });
            if (random.Next(3) == 0) thing.Add(new Beside());
            return thing;
        }
        for (var at = 0; at < count; at++) things.Add(Come());
        // The values in the store's order, as last seen.
        var before = new List<(EntityId Entity, Followed Value)>();
        for (var round = 0; round < Rounds; round++)
        {
            for (var change = random.Next(MostAtOnce); change > 0; change--)
            {
                var at = random.Next(things.Count);
                var one = things[at];
                switch (random.Next(8))
                {
                    case 0 or 1 when one.Has<Followed>(): one.Get<Followed>().Value.Count++; break;
                    case 2:
                        one.Despawn();
                        things[at] = Come();
                        break;
                    case 3: one.Enabled = !one.Enabled; break;
                    case 4 when one.Has<Followed>(): one.Remove<Followed>(); break;
                    case 4: one.Add(new Followed { Number = random.Next(), Count = 1 }); break;
                    case 5 when one.Has<Beside>(): one.Remove<Beside>(); break;
                    case 5: one.Add(new Beside()); break;
                    case 6 when things.Count > count / 2:
                        one.Despawn();
                        things.RemoveAt(at);
                        break;
                    case 7: things.Add(Come()); break;
                    default: break;
                }
            }
            changes.Follow(world.Entities);
            var now = new List<(EntityId Entity, Followed Value)>();
            foreach (var chunk in world.Entities.Query<Followed>(switchedOffToo))
                for (var row = 0; row < chunk.Entities.Length; row++) now.Add((chunk.Entities[row], chunk.Column<Followed>(0)[row]));
            var known = before.ToDictionary(kept => kept.Entity, kept => kept.Value);
            var changed = now.Where(one => !known.TryGetValue(one.Entity, out var was) || (was.Number, was.Count) != (one.Value.Number, one.Value.Count)).Select(one => one.Entity);
            Check(changes.Changed.SequenceEqual(changed), $"round {round}: what came or was written is named, in order");
            var here = now.Select(one => one.Entity).ToHashSet();
            var gone = before.Select(kept => kept.Entity).Where(entity => !here.Contains(entity)).ToHashSet();
            Check(changes.Gone.Count == gone.Count && gone.SetEquals(changes.Gone), $"round {round}: what went is named, each once");
            Check(things.All(thing => changes.Has(thing.Id) == here.Contains(thing.Id)), $"round {round}: it has what there is and nothing else");
            before = now;
        }
    }
}
