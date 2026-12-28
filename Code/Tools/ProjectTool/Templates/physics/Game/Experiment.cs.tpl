namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Something to try, as often as one likes: it remembers how every body below it in the scene's tree stood, and takes them all
/// back there. What starting it does is connected to <see cref="Started"/> in the scene.</summary>
public sealed class Experiment : Script
{
    /// <summary>What starting it does, in a few words: said beside the key.</summary>
    public string Does = "Start";
    /// <summary>What the keys that steer do there, if anything does.</summary>
    public string Steers = "";
    /// <summary>It begins only once, until it is set up again.</summary>
    public bool OnlyOnce;
    /// <summary>How long the bodies are on their way back.</summary>
    [Range(0, 3), Unit("s")] public float Takes = 0.7f;
    /// <summary>How high they are lifted on it.</summary>
    [Range(0, 2), Unit("m")] public float Lift = 0.25f;

    /// <summary>It begins.</summary>
    [Message] public readonly record struct Started;
    /// <summary>All of it is about to go back: whatever pushes is to stop.</summary>
    [Message] public readonly record struct GoesBack;
    /// <summary>All of it stands as it did at first.</summary>
    [Message] public readonly record struct WasSetUp;

    private readonly record struct Thing(Entity Entity, Transform3D Place, RigidBody3D? Body);

    // So long they are held where they were set up before they are let go, in seconds: what a joint felt on the way is forgotten.
    private const float Held = 0.1f;

    private readonly List<Thing> _things = [];
    private readonly List<Transform3D> _from = [];
    private float _left;
    private bool _hasBegun;

    /// <summary>The bodies are on their way back.</summary>
    public bool IsGoingBack => _left > 0;

    protected override void OnStart() => Remember(Entity);

    private void Remember(Entity parent)
    {
        foreach (var child in parent.Children)
        {
            if (child.TryGet<RigidBody3D>(out var body) && body.Value.Kind != BodyKind3D.Static)
                _things.Add(new(child, child.Get<Transform3D>().Value, body.Value));
            else if (child.Has<CharacterBody3D>()) _things.Add(new(child, child.Get<Transform3D>().Value, null));
            Remember(child);
        }
    }

    [Connectable]
    public void Begin()
    {
        if (IsGoingBack || OnlyOnce && _hasBegun) return;
        _hasBegun = true;
        Send(new Started());
    }

    [Connectable]
    public void SetUp()
    {
        if (IsGoingBack) return;
        Send(new GoesBack());
        (_left, _hasBegun) = (Takes + Held, false);
        _from.Clear();
        foreach (var thing in _things)
        {
            _from.Add(thing.Entity.Get<Transform3D>().Value);
            // Nothing stops a kinematic body, and it does not fall.
            if (thing.Body is { } body)
                thing.Entity.Get<RigidBody3D>().Value = body with { Kind = BodyKind3D.Kinematic, LinearVelocity = default, AngularVelocity = default };
        }
    }

    protected override void OnFixedUpdate(float delta)
    {
        if (!IsGoingBack) return;
        _left -= delta;
        var share = Math.Clamp(1 - (_left - Held) / Takes, 0, 1);
        var soft = share * share * (3 - 2 * share);
        for (var index = 0; index < _things.Count; index++)
        {
            var (thing, from) = (_things[index], _from[index]);
            ref var place = ref thing.Entity.Get<Transform3D>().Value;
            place.Position = Vector3.Lerp(from.Position, thing.Place.Position, soft) + Vector3.UnitY * Lift * MathF.Sin(MathF.PI * share);
            place.Rotation = Quaternion.Slerp(from.Rotation, thing.Place.Rotation, soft);
            if (IsGoingBack) continue;
            place = thing.Place;
            if (thing.Body is { } body) thing.Entity.Get<RigidBody3D>().Value = body;
        }
        if (!IsGoingBack) Send(new WasSetUp());
    }
}
