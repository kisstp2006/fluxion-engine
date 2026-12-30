// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Physics3D;

/// <summary>What is inside each <see cref="Area3D"/>: the sensor pairs the physics found, the messages that say one
/// began or ended, and the questions a game asks instead of listening. Every pair an area is in is kept whether it is
/// told or not, and what an area says is worked out again after each step: a mask changed, an area that stops and
/// starts monitoring, or one that becomes monitorable says what it should from then on.</summary>
public sealed partial class PhysicsWorld3D
{
    /// <summary>One area's collider, and the collider of what is in it.</summary>
    private readonly record struct ShapePair(EntityId Local, EntityId Other);

    /// <summary>What a shape pair is between, kept so that an end can be told even when the other side has died
    /// since, and told as the same kind it began as.</summary>
    private struct Between
    {
        public EntityId Area, Object;
        /// <summary>Whether the object is an area of its own: which messages it is.</summary>
        public bool IsArea;
        /// <summary>Whether the area has been told of it.</summary>
        public bool Told;
        /// <summary>How many of the physics' shape pairs between the two colliders overlap: one, but in the step a
        /// collider is made anew, whose new shape begins as its old one ends.</summary>
        public int Touching;
    }

    /// <summary>One area and one thing in it, however many of their shapes touch.</summary>
    private readonly record struct ObjectPair(EntityId Area, EntityId Object);

    private struct Inside
    {
        public int Shapes;
        public bool IsArea;
    }

    private readonly List<ShapePair> _pairKeys = [];
    private readonly List<Between> _pairs = [];
    private readonly Dictionary<ShapePair, int> _pairIndex = [];
    private readonly Dictionary<ObjectPair, Inside> _inside = [];

    /// <summary>What the last step's sensor pairs mean for each area, sent as messages.</summary>
    private void UpdateAreas()
    {
        foreach (var touch in _begunStep)
        {
            if (!touch.Sensor) continue;
            Found(touch.A, touch.B);
            Found(touch.B, touch.A);
        }
        // What began is told before what ended is let go, so a body crossing from one shape of an area to another in
        // one step never leaves it.
        TellAreas();
        foreach (var touch in _endedStep)
        {
            if (!touch.Sensor) continue;
            Lost(touch.A, touch.B);
            Lost(touch.B, touch.A);
        }
    }

    private void Found(EntityId local, EntityId other)
    {
        var area = ObjectOf(local);
        if (area.IsNone || !IsArea(area)) return;
        var found = ObjectOf(other);
        // Another of its own shapes, paired through a parent.
        if (found.IsNone || found == area) return;
        var key = new ShapePair(local, other);
        if (!_pairIndex.TryGetValue(key, out var at))
        {
            at = _pairs.Count;
            _pairIndex[key] = at;
            _pairKeys.Add(key);
            _pairs.Add(new Between { Area = area, Object = found, IsArea = IsArea(found) });
        }
        CollectionsMarshal.AsSpan(_pairs)[at].Touching++;
    }

    /// <summary>A pair the physics let go of, with the exits it was owed. A collider made anew let go of its old shape
    /// as its new one began, and the pair stays.</summary>
    private void Lost(EntityId local, EntityId other)
    {
        var key = new ShapePair(local, other);
        if (!_pairIndex.TryGetValue(key, out var at)) return;
        ref var pair = ref CollectionsMarshal.AsSpan(_pairs)[at];
        if (pair.Touching > 0) pair.Touching--;
        if (pair.Touching > 0) return;
        var gone = pair;
        RemovePairAt(at);
        if (gone.Told) Parted(gone, local, other);
    }

    private void RemovePairAt(int at)
    {
        var last = _pairs.Count - 1;
        _pairIndex.Remove(_pairKeys[at]);
        if (at != last)
        {
            _pairKeys[at] = _pairKeys[last];
            _pairs[at] = _pairs[last];
            _pairIndex[_pairKeys[at]] = at;
        }
        _pairKeys.RemoveAt(last);
        _pairs.RemoveAt(last);
    }

    /// <summary>Whether an area is to be told of one pair as things stand now: it is monitoring, an area in it is
    /// monitorable, and either side's mask has the other's layer.</summary>
    private bool Reportable(ShapePair pair, ref Between between)
    {
        ref var looking = ref _entities.Find<Area3D>(between.Area, _areaId);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref looking) || !looking.Monitoring) return false;
        if (_entities.IsAlive(between.Object)) between.IsArea = IsArea(between.Object);
        if (between.IsArea)
        {
            ref var seen = ref _entities.Find<Area3D>(between.Object, _areaId);
            if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref seen) || !seen.Monitorable) return false;
        }
        ref var mine = ref _entities.Find<Collider3D>(pair.Local, _colliderId);
        ref var theirs = ref _entities.Find<Collider3D>(pair.Other, _colliderId);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref mine) || System.Runtime.CompilerServices.Unsafe.IsNullRef(ref theirs)) return false;
        return (mine.CollisionMask & theirs.CollisionLayer) != 0 || (theirs.CollisionMask & mine.CollisionLayer) != 0;
    }

    /// <summary>Every pair looked at again, and the messages of the ones that changed.</summary>
    private void TellAreas()
    {
        for (var at = 0; at < _pairs.Count; at++)
        {
            var key = _pairKeys[at];
            ref var between = ref CollectionsMarshal.AsSpan(_pairs)[at];
            var should = Reportable(key, ref between);
            if (should == between.Told) continue;
            between.Told = should;
            var held = between;
            if (should) Joined(held, key.Local, key.Other);
            else Parted(held, key.Local, key.Other);
        }
    }

    /// <summary>What one shape pair's beginning says - the object first, at its first shape, then the shape.</summary>
    private void Joined(in Between between, EntityId local, EntityId other)
    {
        ref var inside = ref CollectionsMarshal.GetValueRefOrAddDefault(_inside, new ObjectPair(between.Area, between.Object), out _);
        inside.IsArea = between.IsArea;
        var first = ++inside.Shapes == 1;
        if (!_entities.IsAlive(between.Area)) return;
        var messages = World.Messages;
        if (between.IsArea)
        {
            if (first) messages.Send(between.Area, new Area3D.AreaEntered(between.Object));
            messages.Send(between.Area, new Area3D.AreaColliderEntered(between.Object, other, local));
        }
        else
        {
            if (first) messages.Send(between.Area, new Area3D.BodyEntered(between.Object));
            messages.Send(between.Area, new Area3D.BodyColliderEntered(between.Object, other, local));
        }
    }

    /// <summary>What one shape pair's end says - the shape first, then the object at its last shape.</summary>
    private void Parted(in Between between, EntityId local, EntityId other)
    {
        var key = new ObjectPair(between.Area, between.Object);
        var last = true;
        ref var inside = ref CollectionsMarshal.GetValueRefOrNullRef(_inside, key);
        if (!System.Runtime.CompilerServices.Unsafe.IsNullRef(ref inside)) last = --inside.Shapes <= 0;
        if (last) _inside.Remove(key);
        if (!_entities.IsAlive(between.Area)) return;
        var messages = World.Messages;
        if (between.IsArea)
        {
            messages.Send(between.Area, new Area3D.AreaColliderExited(between.Object, other, local));
            if (last) messages.Send(between.Area, new Area3D.AreaExited(between.Object));
        }
        else
        {
            messages.Send(between.Area, new Area3D.BodyColliderExited(between.Object, other, local));
            if (last) messages.Send(between.Area, new Area3D.BodyExited(between.Object));
        }
    }

    /// <summary>What is in <paramref name="area"/> now: the bodies, or with <paramref name="areas"/> the other areas,
    /// as many as <paramref name="found"/> holds.</summary>
    public int Overlapping(EntityId area, Span<EntityId> found, bool areas = false)
    {
        if (!Watching(area)) return 0;
        var count = 0;
        foreach (var (pair, inside) in _inside)
        {
            if (count == found.Length) break;
            if (pair.Area != area || inside.IsArea != areas) continue;
            found[count++] = pair.Object;
        }
        return count;
    }

    /// <summary>All the bodies in <paramref name="area"/>, added to a list.</summary>
    internal void AddOverlapping(EntityId area, ScriptList<Entity> into)
    {
        if (!Watching(area)) return;
        foreach (var (pair, inside) in _inside)
            if (pair.Area == area && !inside.IsArea) into.Add(World.EntityOf(pair.Object));
    }

    /// <summary>Whether anything is in <paramref name="area"/>: a body, or with <paramref name="areas"/> an area.</summary>
    public bool HasOverlapping(EntityId area, bool areas = false)
    {
        Span<EntityId> one = stackalloc EntityId[1];
        return Overlapping(area, one, areas) != 0;
    }

    /// <summary>Whether <paramref name="found"/> is in <paramref name="area"/>.</summary>
    public bool Overlaps(EntityId area, EntityId found) => Watching(area) && _inside.ContainsKey(new ObjectPair(area, found));

    /// <summary>Whether an area answers questions at all, with a word, once, about one that does not.</summary>
    private bool Watching(EntityId area)
    {
        ref var held = ref _entities.Find<Area3D>(area, _areaId);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref held)) return false;
        if (held.Monitoring) return true;
        if (WarnsFirst(area, out var thing)) Log.Warning($"{thing}: The overlaps of an Area3D were requested while its monitoring is disabled. The result is empty.", thing);
        return false;
    }
}
