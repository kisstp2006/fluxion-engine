using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Shows the pictures under it the way they shall look. Their sheet has the thing drawn from above and turned round step by step, so that the light on it
/// is always right; for what lies between two steps the picture is turned a little.</summary>
public sealed class Facing : Script
{
    /// <summary>How many pictures are in a row of the sheet.</summary>
    [Range(1, 64)] public int Columns = 8;
    /// <summary>How many rows it has.</summary>
    [Range(1, 64)] public int Rows = 3;
    /// <summary>About how long it takes to turn.</summary>
    [Unit("s"), Range(0, 2)] public float TurnTime = 0.08f;
    /// <summary>What turns along with it, such as the light of a lamp. With none only the picture turns.</summary>
    [PointsAt(typeof(Transform2D))] public Entity TurnsAlong;

    private float _angle;

    /// <summary>Where it shall look. With no length it stays as it is.</summary>
    public Vector2 Way { get; private set; }
    /// <summary>Where it looks now, with a length of 1.</summary>
    public Vector2 Now => new(MathF.Cos(_angle), MathF.Sin(_angle));

    public void Look(Vector2 way) => Way = way;

    protected override void OnUpdate(float delta)
    {
        if (Way != Vector2.Zero)
        {
            var left = MathF.IEEERemainder(MathF.Atan2(Way.Y, Way.X) - _angle, MathF.Tau);
            _angle += TurnTime == 0 ? left : left * (1 - MathF.Exp(-delta / TurnTime));
        }
        var count = Columns * Rows;
        var step = MathF.Tau / count;
        var nearest = MathF.Round(_angle / step);
        var region = Region.Cell((uint)(((int)nearest % count + count) % count), (uint)Columns, (uint)Rows);
        foreach (var picture in Entity.Children)
            if (picture.TryGet<Sprite2D>(out var sprite)) sprite.Value.Region = region;
        Entity.Get<Transform2D>().Value.Rotation = _angle - nearest * step;
        if (!TurnsAlong.IsNone) TurnsAlong.Get<Transform2D>().Value.Rotation = _angle;
    }
}
