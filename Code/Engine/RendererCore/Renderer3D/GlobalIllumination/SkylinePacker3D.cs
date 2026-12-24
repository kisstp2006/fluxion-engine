// SPDX-License-Identifier: MIT OR Apache-2.0

namespace Fluxion.Renderer3D;

/// <summary>A box of the atlases a field was given, in texels.</summary>
internal readonly record struct AtlasBox(uint X, uint Y, uint Z, uint Width, uint Height, uint Depth);

/// <summary>Boxes placed in a 3D atlas of a fixed width and height over a grid of columns, each box where the
/// columns under its footprint are lowest and those columns then as deep as its back: a shallow box beside deep
/// ones leaves no slab of room behind it unused, as rows and slabs would.</summary>
internal sealed class SkylinePacker3D(uint width, uint height)
{
    /// <summary>A column's side, in texels.</summary>
    private const uint Cell = 4;
    private readonly uint _across = width / Cell, _down = height / Cell;
    private readonly uint[] _backs = new uint[width / Cell * (height / Cell)];
    /// <summary>Boxes given back that others still lie in front of.</summary>
    private readonly List<AtlasBox> _free = [];
    /// <summary>What lies before the columns' ends, taken or not.</summary>
    public long Voxels => _backs.Sum(back => (long)back) * Cell * Cell;

    /// <summary>The box is free again: its columns end where it began if nothing lies in front of it, and so do
    /// those of the free boxes behind it.</summary>
    public void GiveBack(AtlasBox box)
    {
        _free.Add(box);
        for (var at = _free.Count - 1; at >= 0; at--)
        {
            var free = _free[at];
            if (Farthest(free) > free.Z + free.Depth) continue;
            SetBacks(free, free.Z);
            _free.RemoveAt(at);
            at = _free.Count;
        }
    }

    private uint Farthest(in AtlasBox box)
    {
        var farthest = 0u;
        for (var row = box.Y / Cell; row * Cell < box.Y + box.Height; row++)
            for (var column = box.X / Cell; column * Cell < box.X + box.Width; column++)
                farthest = Math.Max(farthest, _backs[row * _across + column]);
        return farthest;
    }

    private void SetBacks(in AtlasBox box, uint back)
    {
        for (var row = box.Y / Cell; row * Cell < box.Y + box.Height; row++)
            for (var column = box.X / Cell; column * Cell < box.X + box.Width; column++)
                _backs[row * _across + column] = back;
    }

    public bool TryPlace(uint boxWidth, uint boxHeight, uint boxDepth, uint depth, out AtlasBox place)
    {
        var free = _free.FindIndex(box => box.Width >= boxWidth && box.Height >= boxHeight && box.Depth >= boxDepth);
        place = free < 0 ? default : _free[free];
        if (free >= 0)
        {
            _free.RemoveAt(free);
            return true;
        }
        var (cellsAcross, cellsDown) = (ThreadGroups.For(boxWidth, Cell), ThreadGroups.For(boxHeight, Cell));
        if (cellsAcross > _across || cellsDown > _down) return false;
        var (lowest, lowestX, lowestY) = (uint.MaxValue, 0u, 0u);
        for (var y = 0u; y + cellsDown <= _down; y++)
            for (var x = 0u; x + cellsAcross <= _across; x++)
            {
                var back = 0u;
                for (var row = y; row < y + cellsDown && back < lowest; row++)
                    for (var column = x; column < x + cellsAcross && back < lowest; column++)
                        back = Math.Max(back, _backs[row * _across + column]);
                if (back < lowest) (lowest, lowestX, lowestY) = (back, x, y);
            }
        if (lowest + boxDepth > depth) return false;
        place = new AtlasBox(lowestX * Cell, lowestY * Cell, lowest, boxWidth, boxHeight, boxDepth);
        SetBacks(place, lowest + boxDepth);
        return true;
    }
}
