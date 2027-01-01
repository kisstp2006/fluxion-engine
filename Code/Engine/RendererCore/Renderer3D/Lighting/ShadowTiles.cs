// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.Renderer3D;

/// <summary>The atlas's tiles, square and a power of two across, taken and given back as a quadtree: a tile is split
/// into four to make a smaller one, and four free beside each other are one again.</summary>
internal sealed class ShadowTiles
{
    /// <summary>The fewest tiles across the atlas's smallest is a part of, and the fewest texels it has.</summary>
    private const int SmallestPart = 64, SmallestSide = 16;

    private readonly List<(int X, int Y)>[] _free;

    public ShadowTiles(int side)
    {
        Side = side;
        Unit = Math.Max(side / SmallestPart, SmallestSide);
        Top = System.Numerics.BitOperations.Log2((uint)(side / Unit));
        _free = new List<(int X, int Y)>[Top + 1];
        for (var level = 0; level <= Top; level++) _free[level] = new List<(int X, int Y)>(16);
        _free[Top].Add((0, 0));
    }

    public int Side { get; }
    /// <summary>The smallest tile's side; a tile of level n is this times two to the n across.</summary>
    public int Unit { get; }
    /// <summary>The level of the whole atlas.</summary>
    public int Top { get; }

    public int SideOf(int level) => Unit << level;

    /// <summary>The level whose tiles are <paramref name="texels"/> across, or the nearest there is.</summary>
    public int LevelOf(int texels) => Math.Clamp(System.Numerics.BitOperations.Log2((uint)Math.Max(texels / Unit, 1)), 0, Top);

    public bool TryTake(int level, out (int X, int Y) at)
    {
        for (var from = level; from <= Top; from++)
        {
            var list = _free[from];
            if (list.Count == 0) continue;
            var block = list[^1];
            list.RemoveAt(list.Count - 1);
            while (from > level)
            {
                from--;
                var half = Unit << from;
                _free[from].Add((block.X + half, block.Y + half));
                _free[from].Add((block.X, block.Y + half));
                _free[from].Add((block.X + half, block.Y));
            }
            at = block;
            return true;
        }
        at = default;
        return false;
    }

    public void Give(int level, (int X, int Y) at)
    {
        while (level < Top)
        {
            var side = Unit << level;
            var parent = (X: at.X / (side * 2) * side * 2, Y: at.Y / (side * 2) * side * 2);
            var list = _free[level];
            var found = 0;
            for (var corner = 0; corner < 4; corner++)
            {
                var buddy = (parent.X + (corner & 1) * side, parent.Y + (corner >> 1) * side);
                if (buddy != at && list.Contains(buddy)) found++;
            }
            if (found < 3) break;
            for (var corner = 0; corner < 4; corner++)
            {
                var buddy = (parent.X + (corner & 1) * side, parent.Y + (corner >> 1) * side);
                if (buddy != at) list.Remove(buddy);
            }
            at = parent;
            level++;
        }
        _free[level].Add(at);
    }
}

/// <summary>A rectangle of a view's window, in its texels: left and top in, right and bottom out.</summary>
internal readonly record struct TexelRect(int Left, int Top, int Right, int Bottom)
{
    public static readonly TexelRect Empty = new(0, 0, 0, 0);
    public bool IsEmpty => Right <= Left || Bottom <= Top;
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public int Area => Width * Height;
    public static TexelRect Whole(int side) => new(0, 0, side, side);

    public bool Meets(TexelRect other) => Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom;
    public bool Holds(TexelRect other) => Left <= other.Left && Top <= other.Top && Right >= other.Right && Bottom >= other.Bottom;

    public TexelRect Union(TexelRect other) => IsEmpty ? other : other.IsEmpty ? this
        : new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));

    /// <summary>What is in both.</summary>
    public TexelRect Shared(TexelRect other) => new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));

    public TexelRect Within(int side) => Shared(Whole(side));
}
