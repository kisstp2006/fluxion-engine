namespace {{Namespace}};

using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Physics3D;

/// <summary>Is heard when it hits something, the louder the harder it was stopped. In the scene, the message that its collider touches
/// another is connected to <see cref="Knock"/>, and the sound is the player beside it.</summary>
public sealed class Knocks : Script
{
    /// <summary>What changes its speed by less than this is not heard.</summary>
    [Range(0, 5), Unit("m/s")] public float Quietest = 0.35f;
    /// <summary>What changes it by this is as loud as the sound is.</summary>
    [Range(0.1, 20), Unit("m/s")] public float Loudest = 5;
    /// <summary>How much quieter the quietest knock is.</summary>
    [Range(0, 60), Unit("dB")] public float QuieterBy = 26;
    /// <summary>How much higher a soft knock sounds than a hard one.</summary>
    [Range(0, 1)] public float Higher = 0.25f;

    /// <summary>It hit something: how hard, from 0, which is hardly heard, to 1, and what that did to its speed.</summary>
    [Message] public readonly record struct Knocked(float Force, Vector3 Push);

    private Vector3 _before;
    private float _volume, _pitch;

    protected override void OnStart()
    {
        if (!Entity.TryGet<AudioPlayer>(out var sound)) return;
        (_volume, _pitch) = (sound.Value.VolumeDb, sound.Value.Pitch);
    }

    // How fast it is before the physics goes on; once it is told of a knock, its speed is what the knock has left.
    protected override void OnFixedUpdate(float delta) => _before = Entity.Get<RigidBody3D>().Value.LinearVelocity;

    [Connectable]
    public void Knock()
    {
        var body = Entity.Get<RigidBody3D>().Value;
        var push = body.LinearVelocity - _before;
        if (body.Kind != BodyKind3D.Dynamic || push.Length() < Quietest) return;
        _before = body.LinearVelocity;
        var force = Math.Clamp((push.Length() - Quietest) / (Loudest - Quietest), 0, 1);
        Send(new Knocked(force, push));
        if (!Entity.TryGet<AudioPlayer>(out var sound)) return;
        sound.Value.VolumeDb = _volume - QuieterBy * (1 - MathF.Sqrt(force));
        sound.Value.Pitch = _pitch * (1 + Higher * (1 - force));
        sound.Value.Play();
    }
}
