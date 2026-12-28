using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A box that the ground stops. It lands on boards and platforms only from above. Another script sets its speed and asks it to move.</summary>
public sealed class Body : Script
{
    /// <summary>What is nearer than this to an edge lies on it, in tiles.</summary>
    private const float Near = 0.01f;

    /// <summary>How wide and how high it is. It stands in the middle of its lower edge.</summary>
    [Unit("tiles")] public Vector2 Size = new(0.66f, 0.85f);

    /// <summary>In tiles a second, to the right and down.</summary>
    [NonSerialized] public Vector2 Velocity;

    private Ground _ground = null!;
    private float _drift;

    public bool IsOnFloor { get; private set; }
    public bool HitsWall { get; private set; }
    public Platform? StandsOn { get; private set; }

    /// <summary>Where it stands, in tiles.</summary>
    public Vector2 Place
    {
        get => _ground.PlaceOf(Entity);
        set => _ground.Put(Entity, value);
    }

    /// <summary>Where it is seen, in pixels: there are more pictures than steps of the game, and in most of them it is between two steps.</summary>
    public Vector2 Seen => World.Module<Transforms2D>().Stepped(Entity.Id, Entity.Get<Transform2D>().Value, Time.Alpha).Position;

    private float Left => Place.X - Size.X / 2;
    private float Right => Place.X + Size.X / 2;

    protected override void OnStart()
    {
        _ground = this.Need<Ground>();
        if (Enabled) IsOnFloor = FloorBelow(Near).Height < float.MaxValue;
    }

    public void Move(float delta)
    {
        Entity.Get<Transform2D>().Value.Interpolate = true;
        // Who jumps off a platform keeps its speed until the next floor.
        if (IsOnFloor) _drift = StandsOn?.Velocity.X ?? 0;
        var isRiding = StandsOn is not null;
        HitsWall = !MoveAcross((Velocity.X + (isRiding ? 0 : _drift)) * delta);
        (IsOnFloor, StandsOn) = (false, null);
        if (Velocity.Y < 0) MoveUp(Velocity.Y * delta);
        else MoveDown(Velocity.Y * delta);
    }

    /// <summary>What it stands on takes it along.</summary>
    public void Carry(Vector2 step)
    {
        MoveAcross(step.X);
        Place += new Vector2(0, step.Y);
    }

    /// <summary>Lets it fall through the board or the platform it stands on. Solid ground holds it all the same.</summary>
    public void DropThrough()
    {
        if (StandsOn is null && _ground.IsFloor((int)MathF.Round(Place.Y), Left + Near, Right - Near, withBoards: false)) return;
        // Once it is a little lower than the board's edge, that edge is behind it.
        Place += new Vector2(0, 2 * Near);
        (IsOnFloor, StandsOn) = (false, null);
    }

    /// <summary>Puts it somewhere else, at rest. It is seen there at once, and not on the way between two steps.</summary>
    public void Stop(Vector2 place)
    {
        Entity.Get<Transform2D>().Value.Interpolate = false;
        (Place, Velocity, _drift, HitsWall) = (place, Vector2.Zero, 0, false);
        (var floor, StandsOn) = FloorBelow(Near);
        IsOnFloor = floor < float.MaxValue;
    }

    /// <summary>Whether it touches a box.</summary>
    public bool Touches(Vector2 middle, Vector2 size)
    {
        var apart = Vector2.Abs(Place - new Vector2(0, Size.Y / 2) - middle);
        return apart.X < (Size.X + size.X) / 2 && apart.Y < (Size.Y + size.Y) / 2;
    }

    /// <summary>What it would come down on, and how high that is. Where there is nothing so near below it, the height is
    /// <see cref="float.MaxValue"/>.</summary>
    public (float Height, Platform? Platform) FloorBelow(float nearerThan)
    {
        var (from, to) = (Place.Y - Near, Place.Y + nearerThan);
        var (height, found) = (float.MaxValue, (Platform?)null);
        for (var row = (int)MathF.Ceiling(from); row <= to && height == float.MaxValue; row++)
            if (_ground.IsFloor(row, Left + Near, Right - Near, withBoards: true)) height = row;
        foreach (var platform in World.AllScripts<Platform>())
            if (platform.Top >= from && platform.Top <= to && platform.Top < height && platform.Left < Right && platform.Right > Left)
                (height, found) = (platform.Top, platform);
        return (height, found);
    }

    /// <summary>Goes to a side as far as it can. False when a wall stopped it.</summary>
    private bool MoveAcross(float step)
    {
        if (step == 0) return true;
        var way = MathF.Sign(step);
        var side = way > 0 ? Right : Left;
        // The next edge between two tiles on that side, and the column behind it.
        var edge = way > 0 ? MathF.Ceiling(side - Near) : MathF.Floor(side + Near);
        var column = (int)edge - (way > 0 ? 0 : 1);
        var isWall = way * (side + step - edge) > 0 && _ground.IsWall(column, Place.Y - Size.Y + Near, Place.Y - Near);
        Place = Place with { X = isWall ? edge - way * Size.X / 2 : Place.X + step };
        if (isWall) (Velocity.X, _drift) = (0, 0);
        return !isWall;
    }

    private void MoveUp(float step)
    {
        var head = Place.Y - Size.Y;
        var edge = MathF.Floor(head + Near);
        var isCeiling = head + step < edge && _ground.IsFloor((int)edge - 1, Left + Near, Right - Near, withBoards: false);
        Place = Place with { Y = isCeiling ? edge + Size.Y : Place.Y + step };
        if (isCeiling) Velocity.Y = 0;
    }

    private void MoveDown(float step)
    {
        (var floor, StandsOn) = FloorBelow(step);
        IsOnFloor = floor < float.MaxValue;
        Place = Place with { Y = IsOnFloor ? floor : Place.Y + step };
        if (IsOnFloor) Velocity.Y = 0;
    }
}
