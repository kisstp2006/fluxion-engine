// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Ecs;

namespace Fluxion.Core.World;

/// <summary>A parent's children in their order, or the roots: walked in the tree's own array, nothing copied.</summary>
public readonly struct EntityChildren
{
    private readonly EntityTree _tree;
    private readonly EntityId _parent;

    internal EntityChildren(EntityTree tree, EntityId parent)
    {
        _tree = tree;
        _parent = parent;
    }

    public int Count => _tree.ChildCountOf(_parent);

    /// <summary>The <paramref name="index"/>th child; none past the end.</summary>
    public Entity this[int index] => new(_tree.World, _tree.ChildAt(_parent, index));

    public Enumerator GetEnumerator() => new(_tree, _parent);

    /// <summary>Steps through the family's array as it stood when the walk began, over its holes: a child that leaves
    /// meanwhile is passed over, and one that joins or moves is met where it stood then, or not at all. An array is
    /// never moved within before the frame ends, so a walk never loses its place.</summary>
    public struct Enumerator
    {
        private readonly GameWorld _world;
        private EntityId[]? _members;
        // Native-sized, so a step needs no widening before it indexes.
        private nint _used;
        private nint _next;
        private EntityId _current;
        /// <summary>For a walk of the roots, the tree whose roots nobody placed come after the placed ones.</summary>
        private EntityTree? _unplacedNext;
        /// <summary>What a scene on its way has made, which is passed over; null while there is none.</summary>
        private readonly HashSet<EntityId>? _hidden;

        internal Enumerator(EntityTree tree, EntityId parent)
        {
            _world = tree.World;
            (_members, var used) = tree.SlotsOf(parent);
            _used = used;
            _next = 0;
            _current = default;
            _unplacedNext = parent.IsNone ? tree : null;
            _hidden = tree.HiddenFrom(parent);
        }

        public readonly Entity Current => Entity.Known(_world, _current);

        /// <summary>One method that calls next to nothing on the walk itself, so a foreach keeps the walk in registers.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext()
        {
            while (true)
            {
                var next = _next;
                if (next < _used)
                {
                    // Never past the end: an array is never smaller than the count taken with it, so no check.
                    var member = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(_members!), next);
                    _next = next + 1;
                    // A hole, left by one that went during the walk, is the rare way round.
                    if (!member.IsNone && (_hidden is null || !_hidden.Contains(member)))
                    {
                        _current = member;
                        return true;
                    }
                    continue;
                }
                if (_unplacedNext is null) return false;
                // The placed roots are done: the ones nobody placed follow.
                (_members, var unplaced) = _unplacedNext.UnplacedSlots();
                _used = unplaced;
                _unplacedNext = null;
                _next = 0;
            }
        }
    }
}
