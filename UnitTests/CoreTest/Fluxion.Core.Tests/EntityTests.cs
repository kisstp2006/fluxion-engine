// SPDX-License-Identifier: MIT OR Apache-2.0
// Entities as handles: their components through Component<T>, the tree they
// hang in, names and paths, groups, UUIDs, switching off, death, and messages
// connected to one entity.
using Fluxion.Id;

[Component] internal struct Health { public int Points; }
[Component] internal struct Shield { public int Strength; }

internal static partial class Program
{
    /// <summary>Enough new names for the table of names to grow at least once.</summary>
    private const int GrowingNames = 40;

    /// <summary>Wherever a copy begins and however many it is to have, it has those a walk meets there.</summary>
    private static void CheckCopied(GameWorld world, EntityId parent, string what)
    {
        var all = new List<EntityId>();
        world.Tree.AddChildrenAhead(parent, all);
        all.Reverse();
        Check(all.Count > 0 && all.Count == world.Tree.ChildCountOf(parent), $"{what}: all are met");
        for (var from = 0; from <= all.Count + 1; from++)
            for (var wanted = 0; wanted <= all.Count + 1; wanted++)
            {
                var copied = new EntityId[wanted];
                var count = world.Tree.CopyChildren(parent, from, copied);
                if (!copied.AsSpan(0, count).SequenceEqual(all.Skip(from).Take(wanted).ToArray())) Check(false, $"{what}: {wanted} from {from} on are {count}");
            }
    }

    private static List<string> NamesOf(EntityChildren children)
    {
        var names = new List<string>();
        foreach (var child in children) names.Add(child.Name ?? child.Id.Index.ToString());
        return names;
    }

    private static void EntityHandles()
    {
        using var world = TestWorld();
        var player = world.Spawn(new Health { Points = 100 });
        var health = player.Get<Health>();
        health.Value.Points -= 10;
        Check(player.Get<Health>().Value.Points == 90, "a handle writes the data in place");
        player.Add(new Shield { Strength = 3 });
        Check(health.Value.Points == 90 && health.Exists, "a handle kept finds the component after the entity moved table");
        Check(player.Has<Shield>() && !player.Has<Position>() && !player.TryGet<Position>(out _), "has and try-get");
        Check(Throws<InvalidOperationException>(() => player.Get<Position>()), "getting what it has not throws");
        try
        {
            _ = player.Get<Position>();
        }
        catch (InvalidOperationException missing)
        {
            Check(missing.Message.Contains("has no Position"), "the throw says what is missing: " + missing.Message);
        }

        var shield = player.Get<Shield>();
        shield.Enabled = false;
        Check(!shield.Exists && !player.Has<Shield>() && !shield.Enabled, "a component switched off is as if not there");
        try
        {
            shield.Value.Strength++;
            Check(false, "a component switched off is not read");
        }
        catch (InvalidOperationException off)
        {
            Check(off.Message.Contains("switched off"), "the throw says it is switched off: " + off.Message);
        }
        shield.Enabled = true;
        Check(shield.Value.Strength == 3, "switched on again, as it was");
        Check(shield.Remove() && !shield.Remove() && !player.Has<Shield>(), "removed once");

        Check(world.EntityOf(player.Id) == player && player != Entity.None && new Entity(world, default) == Entity.None, "identity");
        Check(Entity.None.IsNone && !Entity.None.IsAlive && default(Entity).ToString() == "no entity", "no entity");
        player.Name = "player";
        Check(player.ToString() == $"player ({player.Id.Index}.{player.Id.Generation})", "said by its name: " + player);

        player.Despawn();
        Check(!player.IsAlive && !health.Exists, "a destroyed entity");
        try
        {
            health.Value.Points = 1;
            Check(false, "a handle to a dead entity throws");
        }
        catch (InvalidOperationException gone)
        {
            Check(gone.Message.Contains("is gone"), "the throw says it is gone: " + gone.Message);
        }
    }

    private static void Tree()
    {
        using var world = TestWorld();
        var arm = world.Spawn();
        var hand = world.Spawn();
        var thumb = world.Spawn();
        Check(world.Roots.Count == 3 && world.Roots[0] == arm && world.Roots[2] == thumb, "roots nobody placed, in handle order");
        hand.SetParent(arm);
        thumb.SetParent(arm);
        Check(hand.Parent == arm && arm.Parent.IsNone && arm.Children.Count == 2 && arm.Children[1] == thumb, "children in the order they came");
        Check(world.Roots.Count == 1 && world.Roots[0] == arm, "children are no roots");
        Check(thumb.IsDescendantOf(arm) && !arm.IsDescendantOf(thumb), "descendants");
        thumb.SiblingIndex = 0;
        Check(arm.Children[0] == thumb && hand.SiblingIndex == 1, "a sibling index moves it");
        Check(Throws<InvalidOperationException>(() => arm.SetParent(thumb)), "no loops");
        Check(Throws<InvalidOperationException>(() => arm.SetParent(arm)), "no hanging from itself");

        var late = world.Spawn();
        var root = world.Spawn();
        root.SetParent(Entity.None);
        Check(world.Roots.Count == 3 && world.Roots[0] == arm && world.Roots[1] == late && world.Roots[2] == root,
              "a root placed places the ones before it first");
        var last = world.Spawn();
        Check(world.Roots[3] == last, "an unplaced root comes after the placed ones");
        last.SiblingIndex = 0;
        Check(world.Roots[0] == last && world.Roots[1] == arm && world.Roots.Count == 4, "a root moved to the front");
        hand.SetParent(Entity.None);
        Check(hand.Parent.IsNone && arm.Children.Count == 1 && world.Roots[4] == hand, "back among the roots, last");
    }

    /// <summary>Many children called one thing are numbered in turn, a number given back is given out again, and the thousandth
    /// costs what the second did: its own string.</summary>
    private static void NumberedNames(GameWorld world)
    {
        const int Copies = 2000;
        // A string of a name and four digits, and what the tables grow by.
        const long MostBytesEach = 600;
        var tree = world.Spawn();
        var copies = new Entity[Copies];
        for (var copy = 0; copy < Copies; copy++) (copies[copy] = world.Spawn()).SetParent(tree);
        var before = GC.GetAllocatedBytesForCurrentThread();
        foreach (var copy in copies) copy.Name = "Leaf";
        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / Copies;
        Check(copies[0].Name == "Leaf" && copies[1].Name == "Leaf 2" && copies[^1].Name == $"Leaf {Copies}" && each < MostBytesEach, $"names numbered in turn, {each} bytes each");
        copies[4].Name = "Twig";
        copies[2].Name = "Bud";
        var (first, second, third) = (world.Spawn(), world.Spawn(), world.Spawn());
        foreach (var late in (ReadOnlySpan<Entity>)[first, second, third])
        {
            late.SetParent(tree);
            late.Name = "Leaf";
        }
        Check(first.Name == "Leaf 3" && second.Name == "Leaf 5" && third.Name == $"Leaf {Copies + 1}", $"numbers given back are given out again ({first.Name}, {second.Name}, {third.Name})");
    }

    private static void NamesAndPaths()
    {
        using var world = TestWorld();
        var arm = world.Spawn();
        arm.Name = "Arm";
        var hand = world.Spawn();
        hand.Name = "Hand";
        hand.SetParent(arm);
        Check(arm.FindPath("Hand") == hand && world.FindPath("Arm/Hand") == hand && hand.FindPath("..") == arm, "paths down and up");
        Check(hand.FindPath("../Hand") == hand && hand.FindPath("/Arm") == arm && hand.FindPath("./.") == hand, "paths with dots and from the roots");
        Check(arm.FindPath("Hand/Nothing").IsNone && arm.FindPath("Nothing").IsNone, "a path that leads nowhere");

        var other = world.Spawn();
        other.SetParent(arm);
        other.Name = "Hand";
        Check(other.Name == "Hand 2" && !other.TryRename("Hand") && other.TryRename("Thumb"), "names are unique among siblings");
        Check(world.FindByName("Hand") == hand && world.FindByName("Thumb") == other, "found by name");
        var loose = world.Spawn();
        loose.Name = "Hand";
        Check(loose.Name == "Hand", "the same name elsewhere in the tree");
        loose.SetParent(arm);
        Check(loose.Name == "Hand 2", "a new parent renames what would be taken");
        NumberedNames(world);
        var finger = world.Spawn();
        finger.Name = "Tip";
        finger.SetParent(other);
        Check(arm.FindByName("Tip") == finger && world.Roots[0].FindByName("Hand") == hand, "found however far down");
        finger.Name = null;
        Check(finger.Name is null && world.FindByName("Tip").IsNone, "a name taken away");

        // The same string asked for again is found without hashing: never once the names have moved or gone.
        const string asked = "Wrist";
        finger.Name = asked;
        var foundFirst = world.FindByName(asked) == finger;
        for (var grown = 0; grown < GrowingNames; grown++) world.Spawn().Name = $"grown {grown}";
        var foundAfterGrowing = world.FindByName(asked) == finger;
        finger.Name = null;
        Check(foundFirst && foundAfterGrowing && world.FindByName(asked).IsNone, "the same string asked for again");
        // A model's parts have their names before the instance that brings them has its own.
        var (door, frame, leaf) = (world.Spawn(), world.Spawn(), world.Spawn());
        leaf.Name = "Door";
        leaf.SetParent(frame);
        frame.SetParent(door);
        door.Name = "Door";
        Check(world.FindByName("Door") == door && door.FindByName("Door") == leaf, "a thing before the part of it that is called so too");
        door.Despawn();

        // Two of one name, and two of one group: the first gone, the other stays found after the frame's sweep.
        var twins = new[] { world.Spawn(), world.Spawn() };
        twins[1].SetParent(arm);
        foreach (var twin in twins)
        {
            twin.Name = "Twin";
            twin.Groups.Add("twins");
        }
        twins[0].Despawn();
        world.Tree.Sweep();
        Check(world.FindByName("Twin") == twins[1] && world.Groups["twins"].Count == 1, "one of two that share a name and a group is gone");
    }

    private static void GroupsAndUuids()
    {
        using var world = TestWorld();
        var first = world.Spawn();
        var second = world.Spawn();
        first.Groups.Add("enemies");
        first.Groups.Add("enemies");
        second.Groups.Add("enemies");
        second.Groups.Add("loud");
        Check(world.Groups["enemies"].Count == 2 && first.Groups.Count == 1 && second.Groups.Contains("loud"), "groups");
        var members = new List<Entity>();
        foreach (var member in world.Groups["enemies"]) members.Add(member);
        Check(members.SequenceEqual([first, second]) && world.Groups["nobody"].Count == 0, "members in the order they joined");
        var hits = 0;
        world.Messages.Handle((Entity _, in Hit hit) => hits += hit.Damage);
        world.Groups["enemies"].Send(new Hit(2));
        world.Messages.Deliver(world);
        Check(hits == 4, "a message to a whole group");
        Check(first.Groups.Remove("enemies") && !first.Groups.Remove("enemies") && world.Groups["enemies"].Count == 1, "out of a group");

        Check(first.Uuid.IsNil, "no UUID until given one");
        var known = Uuid.Parse("0b8e3c1a-5f2d-4c6e-9a7b-1d2e3f4a5b6c");
        first.Uuid = known;
        Check(world.FindUuid(known) == first && first.Uuid == known, "found by UUID");
        Check(Throws<InvalidOperationException>(() => second.Uuid = known), "one living entity per UUID");
        var made = world.Tree.UuidOrNew(second.Id);
        Check(made.Version == 4 && world.FindUuid(made) == second && world.Tree.UuidOrNew(second.Id) == made, "a new UUID, kept");
        first.Despawn();
        Check(world.FindUuid(known).IsNone, "a dead entity's UUID is free");
        second.Uuid = known;
        Check(world.FindUuid(known) == second && world.FindUuid(made).IsNone, "given another");
    }

    private static void SwitchedOff()
    {
        using var world = TestWorld();
        var top = world.Spawn(new Position());
        var middle = world.Spawn(new Position());
        var bottom = world.Spawn(new Position());
        middle.SetParent(top);
        bottom.SetParent(middle);
        top.Enabled = false;
        Check(!top.IsActive && !middle.IsActive && !bottom.IsActive && middle.Enabled && !top.Enabled, "off with its ancestor");
        Check(world.Entities.Query<Position>().Count() == 0, "queries pass over all of it");
        middle.Enabled = false;
        top.Enabled = true;
        Check(top.IsActive && !middle.IsActive && !bottom.IsActive, "what was switched off itself stays off");
        middle.Enabled = true;
        Check(middle.IsActive && bottom.IsActive && world.Entities.Query<Position>().Count() == 3, "all back on");
        var off = world.Spawn();
        off.Enabled = false;
        bottom.SetParent(off);
        Check(!bottom.IsActive && bottom.Enabled, "hung from one switched off, it is off");
        bottom.SetParent(middle);
        Check(bottom.IsActive, "and on again under one switched on");
    }

    private static void Death()
    {
        using var world = TestWorld();
        var tank = world.Spawn();
        tank.Name = "tank";
        var turret = world.Spawn();
        turret.Name = "turret";
        turret.SetParent(tank);
        var barrel = world.Spawn();
        barrel.SetParent(turret);
        tank.Despawn();
        Check(!tank.IsAlive && !turret.IsAlive && !barrel.IsAlive && world.FindByName("turret").IsNone, "a branch destroyed at once");
        tank.Despawn();

        var raw = world.Spawn();
        raw.Name = "raw";
        var child = world.Spawn();
        child.SetParent(raw);
        world.Entities.Despawn(raw.Id);
        Check(child.IsAlive, "despawned straight in the entities, what hung from it waits for the frame's end");
        world.Step();
        Check(!child.IsAlive && world.FindByName("raw").IsNone, "and goes then, its name with it");
        var reused = world.Spawn();
        Check(reused.Name is null && reused.Parent.IsNone && reused.Children.Count == 0, "a slot used again holds nothing of the dead");
    }

    private static void Connections()
    {
        using var world = TestWorld();
        var door = world.Spawn();
        var window = world.Spawn();
        var heard = new List<string>();
        world.Messages.Handle((Entity about, in Hit hit) => heard.Add($"any {hit.Damage}"));
        MessageHandler<Hit> onDoor = (Entity about, in Hit hit) => heard.Add($"door {hit.Damage} {about == door}");
        door.Connect(onDoor);
        door.Send(new Hit(1));
        window.Send(new Hit(2));
        world.Messages.Deliver(world);
        Check(heard.SequenceEqual(["any 1", "any 2", "door 1 True"]), "a connection hears only its entity, after every handler: " + string.Join(", ", heard));
        heard.Clear();
        Check(door.Disconnect(onDoor) && !door.Disconnect(onDoor), "disconnected once");
        door.Send(new Hit(3));
        world.Messages.Deliver(world);
        Check(heard.SequenceEqual(["any 3"]), "disconnected, not heard");

        var count = 0;
        window.Connect((Entity _, in Hit _) => count++);
        window.Despawn();
        world.Messages.Send(window.Id, new Hit(4));
        world.Messages.Deliver(world);
        Check(count == 0, "a dead entity's connections are dropped");
    }

    private static void WalksWhileTheTreeChanges()
    {
        using var world = TestWorld();
        var box = world.Spawn();
        var shelf = world.Spawn();
        var items = new List<Entity>();
        for (var made = 0; made < 10; made++)
        {
            var item = world.Spawn();
            item.Name = $"item {made}";
            item.SetParent(box);
            items.Add(item);
        }
        items[3].SetParent(shelf);
        items[5].Despawn();
        Check(box.Children.Count == 8 && box.Children[3] == items[4] && items[6].SiblingIndex == 4, "a family with holes in it");
        Check(NamesOf(box.Children).SequenceEqual(["item 0", "item 1", "item 2", "item 4", "item 6", "item 7", "item 8", "item 9"]),
              "walked over its holes: " + string.Join(", ", NamesOf(box.Children)));
        CheckCopied(world, box.Id, "a family with holes in it");
        world.Step();
        Check(box.Children.Count == 8 && box.Children[7] == items[9] && box.FindPath("item 9") == items[9], "closed up at the frame's end");
        CheckCopied(world, box.Id, "a closed family");
        CheckCopied(world, default, "the roots, of which none has a place");
        shelf.SiblingIndex = 0;
        world.Spawn().Name = "the last";
        CheckCopied(world, default, "the roots, of which some have a place");

        var walked = 0;
        foreach (var item in box.Children)
        {
            walked++;
            item.SetParent(shelf);
        }
        Check(walked == 8 && box.Children.Count == 0 && shelf.Children.Count == 9 && shelf.Children[1] == items[0], "each moved elsewhere as it was walked");
        var met = new List<Entity>();
        var moved = shelf.Children[8];
        foreach (var item in shelf.Children)
        {
            met.Add(item);
            if (met.Count == 2) moved.SiblingIndex = 0;
            if (met.Count == 3) for (var more = 0; more < 20; more++) world.Spawn().SetParent(shelf);
        }
        // The walk goes through the family as it stood: the one moved left its place there, and the new ones had none.
        Check(met.Distinct().Count() == met.Count && !met.Contains(moved) && met.Count == 8 && shelf.Children.Count == 29,
              $"members moved and the family grown while walked: {met.Count} met, none twice");
        Check(shelf.Children[0] == moved && shelf.Children[1] == met[0], "and the family in its new order after");
        foreach (var item in shelf.Children) item.Despawn();
        Check(shelf.Children.Count == 0 && items.TrueForAll(item => !item.IsAlive), "each destroyed as it was walked");

        // A child made and destroyed every frame: the family's array is used again, and the frame allocates nothing.
        void Frame()
        {
            var spark = world.Spawn();
            spark.SetParent(shelf);
            world.Spawn().SetParent(spark);
            spark.Despawn();
            world.Step();
        }
        for (var warm = 0; warm < 100; warm++) Frame();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 1000; frame++) Frame();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && shelf.Children.Count == 0, $"children made and destroyed each frame allocate nothing ({allocated} bytes)");
    }

    private static void HandlesAllocateNothing()
    {
        using var world = TestWorld();
        var arm = world.Spawn(new Health { Points = 1 });
        arm.Name = "Arm";
        var hand = world.Spawn(new Health());
        hand.Name = "Hand";
        hand.SetParent(arm);
        var health = hand.Get<Health>();
        void Work()
        {
            health.Value.Points++;
            _ = arm.FindPath("Hand").Has<Health>() && hand.Parent == arm;
            foreach (var child in arm.Children) child.Get<Health>().Value.Points++;
            foreach (var root in world.Roots) _ = root.Name;
            _ = world.FindByName("Hand");
        }
        Work();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var pass = 0; pass < 1000; pass++) Work();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && health.Value.Points == 2002, $"handles, paths and the tree allocate nothing ({allocated} bytes)");
    }
}
