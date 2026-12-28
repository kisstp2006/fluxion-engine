namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.Physics3D;

/// <summary>Moves the parts of the figure by what its body does, without an animation made before: the legs and arms swing by how far it
/// went, it leans into turns, gives way as it lands, and breathes and looks round while it stands.</summary>
public sealed class Gait : Script
{
    /// <summary>A foot comes down. In the scene, these are connected to the sounds of the figure.</summary>
    [Message] public readonly record struct Stepped;
    /// <summary>It left the ground by itself.</summary>
    [Message] public readonly record struct Jumped;
    /// <summary>It came down, so many metres a second fast.</summary>
    [Message] public readonly record struct Landed(float Speed);

    /// <summary>What it moves the parts by.</summary>
    public Component<CharacterBody3D> Walker;
    /// <summary>What goes up and down with each step, and the head on it.</summary>
    [Category("Parts")] public Component<Transform3D> Body, Head;
    /// <summary>The joints that the limbs hang from.</summary>
    [Category("Parts")] public Component<Transform3D> LeftLeg, RightLeg, LeftArm, RightArm;

    /// <summary>How far it goes in two steps.</summary>
    [Category("Running"), Range(0.2, 5), Unit("m")] public float Stride = 1.75f;
    /// <summary>As fast as this, its limbs swing all the way.</summary>
    [Category("Running"), Range(0.5, 15), Unit("m/s")] public float FullSpeed = 5.8f;
    /// <summary>How far the limbs swing to each side.</summary>
    [Category("Running"), Range(0, 1.5), Unit("°")] public float LegSwing = float.DegreesToRadians(50), ArmSwing = float.DegreesToRadians(55);
    /// <summary>How far it goes up and down with each step.</summary>
    [Category("Running"), Range(0, 0.3), Unit("m")] public float Bounce = 0.06f;
    /// <summary>How far it leans forward at full speed.</summary>
    [Category("Running"), Range(0, 0.7), Unit("°")] public float LeanForward = float.DegreesToRadians(11);
    /// <summary>How far it leans inward for how fast it turns.</summary>
    [Category("Running"), Range(0, 0.3)] public float LeanInTurns = 0.06f;

    /// <summary>How flat a landing presses it, for each metre a second of the fall.</summary>
    [Category("Springiness"), Range(0, 0.1)] public float Squash = 0.03f;
    /// <summary>How stiffly it springs back.</summary>
    [Category("Springiness"), Range(10, 1000)] public float Stiffness = 260;
    /// <summary>How soon it is still again.</summary>
    [Category("Springiness"), Range(1, 60)] public float Damping = 17;

    /// <summary>How far it turns its head to look round while it stands.</summary>
    [Category("Standing"), Range(0, 1.5), Unit("°")] public float LooksRound = float.DegreesToRadians(40);
    /// <summary>How deep its breath is.</summary>
    [Category("Standing"), Range(0, 0.05), Unit("m")] public float Breath = 0.012f;

    private const float Softness = 12, FastestTurn = 6, StandsBefore = 1.2f, StandsStill = 0.2f;
    // In the air, one leg is drawn up and the other hangs back, and the arms go up.
    private const float LegTuck = 0.7f, LegBack = -0.42f, ArmsUp = 2.1f;
    // How flat it can get, how much of that goes to its sides, and how a jump stretches it.
    private const float Flattest = 0.42f, Widens = 0.5f, Stretch = 4;
    // How fast it breathes, and two slow swings of the head that seldom meet, so that it looks here and there and not to and fro.
    private const float BreathSpeed = 1.9f, LookSpeed = 0.7f, OtherLookSpeed = 0.31f, LookSoftness = 3, HeadNod = 0.05f, HeadUp = 0.18f, HeadTilt = 0.2f;

    private Vector3 _bodyPlace, _lastAhead;
    private float _steps, _run, _air, _rising, _lean, _squash, _squashSpeed, _stood, _look;
    private bool _wasOnFloor = true;

    protected override void OnStart() => (_bodyPlace, _lastAhead) = (Body.Value.Position, Walker.Entity.Get<Transform3D>().Value.Forward);

    protected override void OnUpdate(float delta)
    {
        if (delta <= 0) return;
        var walker = Walker.Value;
        var speed = (walker.Velocity with { Y = 0 }).Length();
        var soft = Smooth.Share(Softness, delta);
        _run = float.Lerp(_run, MathF.Min(speed / FullSpeed, 1), soft);
        _air = float.Lerp(_air, walker.OnFloor ? 0 : 1, soft);
        LeaveOrLand(walker);
        SwingLimbs(speed * delta, walker.OnFloor);
        LeanAndSpring(delta, soft);
        StandAndLook(delta, speed < StandsStill && walker.OnFloor);
    }

    private void LeaveOrLand(in CharacterBody3D walker)
    {
        if (_wasOnFloor && !walker.OnFloor && walker.Velocity.Y > 0)
        {
            _squashSpeed += Stretch;
            Send(new Jumped());
        }
        else if (!_wasOnFloor && walker.OnFloor && _rising < 0)
        {
            _squashSpeed += _rising * Squash * MathF.Sqrt(Stiffness);
            Send(new Landed(-_rising));
        }
        _wasOnFloor = walker.OnFloor;
        _rising = walker.Velocity.Y;
    }

    private void SwingLimbs(float went, bool isOnFloor)
    {
        var before = MathF.Floor(_steps);
        if (isOnFloor) _steps += went / Stride * 2;
        if (MathF.Floor(_steps) != before) Send(new Stepped());
        // A leg comes forward with one step, and goes back with the next.
        var swing = MathF.Sin(MathF.PI * _steps) * _run * (1 - _air);
        Swing(LeftLeg, swing * LegSwing + _air * LegTuck);
        Swing(RightLeg, -swing * LegSwing + _air * LegBack);
        Swing(LeftArm, -swing * ArmSwing + _air * ArmsUp);
        Swing(RightArm, swing * ArmSwing + _air * ArmsUp);
    }

    private static void Swing(Component<Transform3D> limb, float angle)
    {
        if (limb.Exists) limb.Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
    }

    private void LeanAndSpring(float delta, float soft)
    {
        // How fast it turns, to the left above nought.
        var ahead = Walker.Entity.Get<Transform3D>().Value.Forward;
        var turned = MathF.Asin(Math.Clamp(Vector3.Cross(_lastAhead, ahead).Y, -1, 1)) / delta;
        _lastAhead = ahead;
        _lean = float.Lerp(_lean, Math.Clamp(turned, -FastestTurn, FastestTurn) * LeanInTurns * _run, soft / 2);

        _squashSpeed += (-_squash * Stiffness - _squashSpeed * Damping) * delta;
        _squash = Math.Clamp(_squash + _squashSpeed * delta, -Flattest, Flattest);

        ref var looks = ref Entity.Get<Transform3D>().Value;
        looks.Rotation = Quaternion.CreateFromYawPitchRoll(0, -LeanForward * _run * (1 - _air), _lean);
        // What gets lower gets wider.
        var wide = 1 - _squash * Widens;
        looks.Scale = new Vector3(wide, 1 + _squash, wide);
    }

    private void StandAndLook(float delta, bool stands)
    {
        _stood = stands ? _stood + delta : 0;
        var time = (float)Time.Elapsed;
        var breath = Breath * MathF.Sin(BreathSpeed * time) * (1 - _run);
        var bounce = Bounce * _run * (1 - _air) * MathF.Abs(MathF.Sin(MathF.PI * _steps));
        Body.Value.Position = _bodyPlace + new Vector3(0, breath + bounce, 0);

        if (!Head.Exists) return;
        var wanted = _stood > StandsBefore ? LooksRound * MathF.Sin(LookSpeed * time) * MathF.Sin(OtherLookSpeed * time + 1) : 0;
        _look = float.Lerp(_look, wanted, Smooth.Share(LookSoftness, delta));
        Head.Value.Rotation = Quaternion.CreateFromYawPitchRoll(_look, HeadNod * MathF.Sin(MathF.Tau * _steps) * _run + HeadUp * _air, -HeadTilt * _look);
    }
}
