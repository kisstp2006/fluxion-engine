namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.Physics3D;
using Fluxion.Renderer3D;

/// <summary>The camera on a long arm behind the figure: it goes round it by the mouse and the right stick, comes nearer by itself before it
/// would go into a wall, and softly goes out again.</summary>
public sealed class CameraArm : Script
{
    /// <summary>What it looks at.</summary>
    public Component<Transform3D> Target;
    /// <summary>How high over the target's foot it looks.</summary>
    [Range(0, 5), Unit("m")] public float Middle = 1.25f;

    /// <summary>How far away it is, to begin with. The wheel changes that.</summary>
    [Category("Distance"), Range(1, 30), Unit("m")] public float Distance = 6.4f;
    /// <summary>How near and how far the wheel can bring it.</summary>
    [Category("Distance"), Range(1, 30), Unit("m")] public float Nearest = 3, Farthest = 11;
    /// <summary>How thick the camera is taken to be where it looks for walls.</summary>
    [Category("Distance"), Range(0.05, 1), Unit("m")] public float Thickness = 0.28f;
    /// <summary>What stops it, by the layers of the colliders: small things are on another, and it goes through them.</summary>
    [Category("Distance")] public uint StoppedBy = 1;
    /// <summary>Nearer than this it does not draw the figure, which would fill the screen.</summary>
    [Category("Distance"), Range(0, 5), Unit("m")] public float HidesNearer = 1.3f;
    /// <summary>The layer that the figure is drawn on.</summary>
    [Category("Distance")] public uint FigureLayer = 2;

    /// <summary>How far one dot of the mouse turns it.</summary>
    [Category("Turning"), Range(0, MathF.PI / 180), Unit("°")] public float MouseSpeed = float.DegreesToRadians(0.14f);
    /// <summary>How fast the stick of a gamepad turns it.</summary>
    [Category("Turning"), Range(0, 3 * MathF.PI), Unit("°/s")] public float StickSpeed = float.DegreesToRadians(170);
    /// <summary>How far it looks up from below, and down from above.</summary>
    [Category("Turning"), Range(-MathF.PI / 2, MathF.PI / 2), Unit("°")] public float Lowest = float.DegreesToRadians(-28), Highest = float.DegreesToRadians(72);
    /// <summary>How far it turns by itself for each metre the figure runs to a side, so that its way comes into sight.</summary>
    [Category("Turning"), Range(0, 0.3), Unit("°")] public float TurnsAlong = float.DegreesToRadians(3);

    /// <summary>How closely it follows. Less is a longer lag.</summary>
    [Category("Softness"), Range(1, 60)] public float Follows = 13;
    /// <summary>How closely it follows up and down: less, so that a jump does not shake the world.</summary>
    [Category("Softness"), Range(1, 60)] public float FollowsUp = 5;
    /// <summary>How soon it is far away again after a wall.</summary>
    [Category("Softness"), Range(0.5, 30)] public float GoesOut = 3;

    private const float WheelStep = 0.9f, StepsPerSecond = 8, FarthestBehind = 2.5f, Nothing = 0.001f;

    private Vector3 _middle, _lastSeen;
    private float _turn, _climb, _far;

    protected override void OnStart()
    {
        // The scene says which way it looks first.
        var ahead = Entity.Get<Transform3D>().Value.Forward;
        (_turn, _climb, _far) = (MathF.Atan2(-ahead.X, -ahead.Z), MathF.Asin(-ahead.Y), Distance);
        _middle = _lastSeen = MiddleSeen();
        LockMouse(true);
    }

    protected override void OnStop() => LockMouse(false);

    /// <summary>Keeps the mouse for the camera, or lets the player have it, as for a button.</summary>
    [Connectable]
    public void LockMouse(bool isLocked) => Input.Mouse.Locked = isLocked;

    /// <summary>Goes behind the figure at once, as after it was put elsewhere.</summary>
    [Connectable]
    public void GoBehind()
    {
        var ahead = Target.Value.Forward;
        _turn = MathF.Atan2(-ahead.X, -ahead.Z);
        _middle = _lastSeen = Target.Value.Position + Middle * Vector3.UnitY;
    }

    /// <summary>Draws the figure, or leaves it out.</summary>
    public void ShowFigure(bool isShown)
    {
        ref var lens = ref Entity.Get<Camera3D>().Value;
        lens.CullMask = isShown ? lens.CullMask | FigureLayer : lens.CullMask & ~FigureLayer;
    }

    protected override void OnUpdate(float delta)
    {
        var seen = MiddleSeen();
        Turn(seen - _lastSeen, delta);
        _lastSeen = seen;
        TrailBehind(seen, delta);

        ref var camera = ref Entity.Get<Transform3D>().Value;
        camera.Rotation = Quaternion.CreateFromYawPitchRoll(_turn, -_climb, 0);
        var free = Distance * FreeShare(_middle, camera.Back * Distance);
        _far = MathF.Min(free, float.Lerp(_far, Distance, Smooth.Share(GoesOut, delta)));
        // Lagging behind has it look from beside the figure, where a wall may stand between the two.
        var arm = _middle + camera.Back * _far - seen;
        arm *= FreeShare(seen, arm);
        camera.Position = seen + arm;
        ShowFigure(arm.Length() > HidesNearer);
    }

    /// <summary>What it looks at follows the figure, but is never far behind it, nor through a wall.</summary>
    private void TrailBehind(Vector3 seen, float delta)
    {
        // The farther below the figure is, the faster it follows: a jump leaves the world still, and a fall stays in the picture.
        var above = _middle.Y - seen.Y;
        var height = float.Lerp(_middle.Y, seen.Y, Smooth.Share(FollowsUp * (1 + above * above), delta));
        _middle = Vector3.Lerp(_middle, seen, Smooth.Share(Follows, delta)) with { Y = height };
        var behind = _middle - seen;
        if (behind.Length() > FarthestBehind) behind = Vector3.Normalize(behind) * FarthestBehind;
        _middle = seen + behind * FreeShare(seen, behind);
    }

    private void Turn(Vector3 went, float delta)
    {
        var actions = Input.Actions;
        var stick = InputAction.Vector(actions["look_left"], actions["look_right"], actions["look_up"], actions["look_down"]);
        var turned = (Input.Mouse.Locked ? Input.Mouse.Delta * MouseSpeed : Vector2.Zero) + stick * StickSpeed * delta;
        var aside = Vector3.Dot(went, Entity.Get<Transform3D>().Value.Right);
        _turn -= turned.X + aside * TurnsAlong;
        _climb = Math.Clamp(_climb + turned.Y, Lowest, Highest);
        var nearer = Input.Mouse.Wheel.Y + InputAction.Axis(actions["farther"], actions["nearer"]) * StepsPerSecond * delta;
        Distance = Math.Clamp(Distance * MathF.Pow(WheelStep, nearer), Nearest, Farthest);
    }

    private Vector3 MiddleSeen() => Target.PlaceDrawn() + Middle * Vector3.UnitY;

    /// <summary>How much of a way a ball as thick as the camera can go before it meets something.</summary>
    private float FreeShare(Vector3 from, Vector3 way)
    {
        if (way.Length() < Nothing) return 1;
        var ball = new Collider3D { Shape = ColliderShape3D.Sphere, Radius = Thickness };
        return World.Module<PhysicsWorld3D>().CastShape(ball, from, Quaternion.Identity, way, StoppedBy)?.Fraction ?? 1;
    }
}
