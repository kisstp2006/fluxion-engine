namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Physics3D;

/// <summary>A figure that the player walks about, and that pushes what stands in its way. A character's body goes where its script says and
/// is stopped by what it meets, so that pushing is the script's work too.</summary>
public sealed class Pusher : Script
{
    /// <summary>What is seen of it, which leans and hops as it goes.</summary>
    public Component<Transform3D> Figure;
    [Range(0, 10), Unit("m/s")] public float Speed = 1.9f;
    /// <summary>How soon it is as fast as it is to be, and turned where it goes: how much is left after a second is e to the minus this.</summary>
    [Range(1, 40)] public float Quickness = 11;
    /// <summary>How fast it pushes a thing, as a share of its own speed.</summary>
    [Range(0, 1)] public float Push = 0.75f;
    /// <summary>How long one of its hops is.</summary>
    [Category("Looks"), Range(0.1, 2), Unit("m")] public float HopLength = 0.42f;
    /// <summary>How high it hops.</summary>
    [Category("Looks"), Range(0, 0.5), Unit("m")] public float HopHeight = 0.07f;
    /// <summary>How far it leans ahead at full speed.</summary>
    [Category("Looks"), Range(0, 1), Unit("°")] public float Lean = 0.16f;

    private float _walked;

    protected override void OnFixedUpdate(float delta)
    {
        var character = Entity.Get<CharacterBody3D>();
        ref var body = ref character.Value;
        var part = 1 - MathF.Exp(-Quickness * delta);
        var wanted = Wanted() * Speed;
        var level = Vector3.Lerp(body.Velocity with { Y = 0 }, wanted, part);
        var falling = body.OnFloor ? 0 : body.Velocity.Y + World.Module<PhysicsWorld3D>().Gravity.Y * delta;
        body.Velocity = level with { Y = falling };
        character.MoveAndSlide();
        PushAside(character, wanted);
        if (wanted.Length() > 0.1f)
        {
            ref var place = ref Entity.Get<Transform3D>().Value;
            var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.Atan2(-wanted.X, -wanted.Z));
            place.Rotation = Quaternion.Slerp(place.Rotation, facing, part);
        }
        Hop((character.Value.Velocity with { Y = 0 }).Length() * delta, level.Length() / Speed);
    }

    /// <summary>Which way the keys say, as it is seen from the camera; nowhere while the camera is at another stand.</summary>
    private Vector3 Wanted()
    {
        if (Entity.Parent.GetScript<Stand>() is not { IsSeen: true }) return default;
        var actions = Input.Actions;
        var way = InputAction.Vector(actions["steer_left"], actions["steer_right"], actions["steer_forward"], actions["steer_back"]);
        var ahead = World.FindScript<TourCamera>()!.Entity.Get<Transform3D>().Value.Forward with { Y = 0 };
        ahead = Vector3.Normalize(ahead);
        return ahead * -way.Y + Vector3.Cross(ahead, Vector3.UnitY) * way.X;
    }

    private void PushAside(Component<CharacterBody3D> character, Vector3 wanted)
    {
        foreach (var hit in character.SlideCollisions)
        {
            if (!new Entity(World, hit.Body).TryGet<RigidBody3D>(out var other) || other.Value.Kind != BodyKind3D.Dynamic) continue;
            var way = -hit.Normal with { Y = 0 };
            var missing = Vector3.Dot(wanted * Push - other.Value.LinearVelocity, way);
            if (missing > 0) other.Value.LinearVelocity += way * missing;
        }
    }

    private void Hop(float went, float share)
    {
        _walked = share < 0.05f ? 0 : _walked + went;
        var hop = MathF.Abs(MathF.Sin(MathF.PI * _walked / HopLength));
        ref var figure = ref Figure.Value;
        figure.Position = new(0, HopHeight * hop, 0);
        figure.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, -Lean * MathF.Min(share, 1));
        // It is a little squashed where it lands.
        figure.Scale = new(1 + 0.05f * share * (1 - hop), 1 - 0.07f * share * (1 - hop), 1 + 0.05f * share * (1 - hop));
    }
}
