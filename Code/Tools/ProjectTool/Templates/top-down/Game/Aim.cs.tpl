using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Knows where the player aims: at the mouse, or the way the right stick is pushed once a gamepad is used.</summary>
public sealed class Aim : Script
{
    /// <summary>The head of the machine, which turns there.</summary>
    [PointsAt(typeof(Facing))] public Entity Head;
    /// <summary>What the mouse looks like.</summary>
    [AssetFilter(".png")] public AssetId Crosshair;
    /// <summary>Whether the right stick shoots too, and not only the trigger.</summary>
    public bool StickShoots = true;
    /// <summary>How high over the ground the barrel is seen, for the shots to fly to the very middle of the crosshair.</summary>
    [Unit("px"), Range(0, 100)] public float Height = 12;

    /// <summary>The middle of the picture of the mouse.</summary>
    private static readonly Vector2 CrosshairMiddle = new(24);

    private Facing _head = null!;
    private Life _life = null!;

    /// <summary>With a length of 1.</summary>
    public Vector2 Way { get; private set; } = Vector2.UnitX;
    /// <summary>How far away the player aims, from 0 to 1 at the edge of what is seen.</summary>
    public float Far { get; private set; }
    public bool Shoots { get; private set; }

    /// <summary>Where shots begin, over the middle of the machine.</summary>
    public Vector2 Eye => Entity.Get<Transform2D>().Value.Position - new Vector2(0, Height);

    protected override void OnStart()
    {
        (_head, _life) = (Head.GetScript<Facing>()!, Entity.GetScript<Life>()!);
        Application.SetMouseCursor(Crosshair, CrosshairMiddle);
    }

    protected override void OnUpdate(float delta)
    {
        if (_life.IsOver)
        {
            Shoots = false;
            return;
        }
        var stick = InputAction.Vector(Input.Actions["aim_left"], Input.Actions["aim_right"], Input.Actions["aim_up"], Input.Actions["aim_down"]);
        var isStick = stick != Vector2.Zero;
        if (isStick) (Way, Far) = (Vector2.Normalize(stick), 1);
        else if (Input.LastDevice != InputDevice.Pad) AimAt(World.Module<Scene2D>().PointerInWorld);
        Shoots = Input.Actions["shoot"].IsDown || isStick && StickShoots;
        _head.Look(Way);
    }

    private void AimAt(Vector2 place)
    {
        var to = place - Eye;
        if (to.Length() < 1) return;
        var (left, top, right, bottom) = World.Module<Scene2D>().View.Bounds;
        (Way, Far) = (Vector2.Normalize(to), MathF.Min((to / new Vector2(right - left, bottom - top)).Length() * 2, 1));
    }
}
