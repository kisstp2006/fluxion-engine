namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Brings the figure back when it fell from the island, or is wedged somewhere: to the last place where it stood safely, while the picture is
/// dark.</summary>
public sealed class SafeGround : Script
{
    /// <summary>It fell too deep. In the scene, this darkens the picture.</summary>
    [Message] public readonly record struct Fell;
    /// <summary>It stands again. In the scene, this makes the picture clear, and the camera goes behind it.</summary>
    [Message] public readonly record struct CameBack;

    /// <summary>Below this it fell.</summary>
    [Range(-100, 0), Unit("m")] public float Lowest = -9;
    /// <summary>How often it remembers where it stands. It is put back to the place before the last, which was not yet at the edge.</summary>
    [Range(0.05, 3), Unit("s")] public float Remembers = 0.35f;
    /// <summary>How long after its fall it is put back: until then the picture has to be dark.</summary>
    [Range(0, 3), Unit("s")] public float BackAfter = 0.45f;

    /// <summary>Who falls for so long and stays where they are is wedged between two things.</summary>
    [Range(0.2, 10), Unit("s")] public float WedgedAfter = 1.2f;

    // Slower than this, nobody falls.
    private const float Still = 0.2f;

    private Transform3D _safe, _next;
    private Vector3 _before;
    private float _stood, _wedged;
    private bool _isFalling;

    protected override void OnStart() => _safe = _next = Entity.Get<Transform3D>().Value;

    protected override void OnFixedUpdate(float delta)
    {
        if (_isFalling) return;
        var place = Entity.Get<Transform3D>().Value;
        var body = Entity.Get<CharacterBody3D>().Value;
        _wedged = body.OnFloor || Vector3.Distance(place.Position, _before) > Still * delta ? 0 : _wedged + delta;
        _before = place.Position;
        if (place.Position.Y < Lowest || _wedged > WedgedAfter)
        {
            ComeBack();
            return;
        }
        // What has a body of its own moves, and may be elsewhere later.
        var isSafe = body.OnFloor && !World.EntityOf(body.Floor).Has<RigidBody3D>();
        _stood = isSafe ? _stood + delta : 0;
        if (_stood < Remembers) return;
        (_safe, _next, _stood) = (_next, place, 0);
    }

    private async void ComeBack()
    {
        _isFalling = true;
        Send(new Fell());
        await Wait(BackAfter);
        // It ran toward the edge: turned round, it sees the island again.
        var place = _next = _safe;
        place.Rotation *= Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI);
        Entity.Get<Transform3D>().Value = place;
        Entity.Get<CharacterBody3D>().Value.Velocity = Vector3.Zero;
        (_isFalling, _wedged) = (false, 0);
        Send(new CameBack());
    }
}
