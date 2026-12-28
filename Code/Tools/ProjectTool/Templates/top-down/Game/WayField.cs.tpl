using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Knows the way to the machine from every tile, for all critters at once. It begins at the machine and goes from tile to tile outwards, and notes at
/// each how far it is from there. Who wants to get to the machine looks at the tiles around and goes to the one with the smallest number. All of it is worked out
/// anew only when the machine comes to another tile.</summary>
public sealed class WayField : Script
{
    /// <summary>Where all ways lead to.</summary>
    [PointsAt(typeof(Machine))] public Entity Goal;

    /// <summary>How long a step is to a tile beside, and to one aslant.</summary>
    private const float Straight = 1, Aslant = 1.4142135f;

    private readonly Dictionary<(int Column, int Row), float> _lengths = [];
    /// <summary>The tiles whose neighbours are still to be looked at, the nearest first.</summary>
    private readonly PriorityQueue<(int Column, int Row), float> _next = new();
    private Arena _arena = null!;
    private (int Column, int Row) _goal = (int.MinValue, 0);

    /// <summary>How often it was worked out.</summary>
    public int TimesWorkedOut { get; private set; }

    private Vector2 GoalPlace => Goal.Get<Transform2D>().Value.Position;

    protected override void OnStart()
    {
        _arena = this.Need<Arena>();
        if (Enabled) WorkOut(_arena.CellOf(GoalPlace));
    }

    protected override void OnFixedUpdate(float delta)
    {
        var goal = _arena.CellOf(GoalPlace);
        if (goal != _goal) WorkOut(goal);
    }

    /// <summary>How long the way is from a tile, in tiles; without end where none leads.</summary>
    public float LengthFrom((int Column, int Row) tile) => _lengths.GetValueOrDefault(tile, float.PositiveInfinity);

    public float LengthFrom(Vector2 place) => LengthFrom(_arena.CellOf(place));

    /// <summary>Which way to go on from a place, with a length of 1.</summary>
    public Vector2 WayFrom(Vector2 place)
    {
        var best = _arena.CellOf(place);
        foreach (var (tile, _) in Around(best))
            if (LengthFrom(tile) < LengthFrom(best)) best = tile;
        var to = best == _goal ? GoalPlace : _arena.MiddleOf(best.Column, best.Row);
        return to == place ? Vector2.Zero : Vector2.Normalize(to - place);
    }

    private void WorkOut((int Column, int Row) goal)
    {
        (_goal, TimesWorkedOut) = (goal, TimesWorkedOut + 1);
        _lengths.Clear();
        Note(goal, 0);
        while (_next.TryDequeue(out var tile, out var length))
            foreach (var (beside, step) in Around(tile))
                if (length + step < LengthFrom(beside)) Note(beside, length + step);
    }

    private void Note((int Column, int Row) tile, float length)
    {
        _lengths[tile] = length;
        _next.Enqueue(tile, length);
    }

    /// <summary>The free tiles around one, and how long the step to each is. Aslant one goes only where both tiles beside that step are free too, or one would run
    /// into a corner.</summary>
    private IEnumerable<((int Column, int Row) Tile, float Step)> Around((int Column, int Row) tile)
    {
        for (var down = -1; down <= 1; down++)
            for (var right = -1; right <= 1; right++)
            {
                if (right == 0 && down == 0 || !_arena.IsFree(tile.Column + right, tile.Row + down)) continue;
                var isAslant = right != 0 && down != 0;
                if (isAslant && !(_arena.IsFree(tile.Column + right, tile.Row) && _arena.IsFree(tile.Column, tile.Row + down))) continue;
                yield return ((tile.Column + right, tile.Row + down), isAslant ? Aslant : Straight);
            }
    }
}
