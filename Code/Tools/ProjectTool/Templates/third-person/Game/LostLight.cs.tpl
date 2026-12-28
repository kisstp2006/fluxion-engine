namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.Audio;

/// <summary>A light that got lost: it waits where it is until somebody touches it who can carry it, goes behind that one, and at last
/// flies to its place on the tower. Copy one in the editor for one more: the tower needs one more seat then.</summary>
public sealed class LostLight : Script
{
    /// <summary>It is in its place. In the scene, this is connected to a sound.</summary>
    [Message] public readonly record struct Seated;

    /// <summary>What is seen of it, which gets larger for a moment when something happens to it.</summary>
    public Component<Transform3D> Crystal;
    /// <summary>The sound of being found: with each more that is found it is one step higher up the scale.</summary>
    public Component<AudioPlayer> FoundSound;

    /// <summary>How long it keeps behind the one before it.</summary>
    [Category("Going along"), Range(0, 3), Unit("m")] public float Gap = 0.6f;
    /// <summary>How quickly it follows.</summary>
    [Category("Going along"), Range(1, 30)] public float Closeness = 9;
    /// <summary>How large it is while it is carried, of how large it was.</summary>
    [Category("Going along"), Range(0.1, 2)] public float CarriedSize = 0.62f;
    /// <summary>How long it flies to the tower.</summary>
    [Category("Flying"), Range(0.1, 5), Unit("s")] public float FlightTime = 1.3f;
    /// <summary>How high over a straight line it flies.</summary>
    [Category("Flying"), Range(0, 10), Unit("m")] public float FlightHeight = 2.5f;

    // The steps of a major scale, in twelfths of an octave.
    private static readonly int[] Scale = [0, 2, 4, 5, 7, 9, 11, 12];
    private const int Octave = 12;
    // How much larger it gets for a moment, and how soon that is over.
    private const float Pop = 0.45f, PopEnds = 5;

    private Component<Transform3D> _ahead, _seat;
    private Vector3 _aside, _flewFrom;
    private float _flown, _pop, _size = 1;

    private bool IsFound => _ahead.Exists;
    private bool IsFlying => _seat.Exists && _flown < 1;

    /// <summary>In the scene, this is connected to its space: whoever came into it takes it if it can.</summary>
    [Connectable]
    public void Touch(Entity body)
    {
        if (!IsFound && body.GetScript<LightBearer>() is { } bearer) bearer.Take(this);
    }

    /// <summary>Goes behind another thing from now on, so far from its middle.</summary>
    /// <param name="number">Which of the lights that were found it is, from nought.</param>
    public void Follow(Component<Transform3D> ahead, Vector3 aside, int number)
    {
        (_ahead, _aside, _pop) = (ahead, aside, 1);
        LeaveParent();
        if (!FoundSound.Exists) return;
        ref var sound = ref FoundSound.Value;
        sound.Pitch = MathF.Pow(2, Scale[number % Scale.Length] / (float)Octave);
        sound.Play();
    }

    /// <summary>Flies to a place, and stays there.</summary>
    public void FlyTo(Component<Transform3D> seat) => (_seat, _flewFrom) = (seat, Entity.WorldPosition);

    protected override void OnUpdate(float delta)
    {
        ref var place = ref Entity.Get<Transform3D>().Value;
        if (_seat.Exists) Fly(ref place, delta);
        else if (IsFound) Trail(ref place, delta);

        if (!Crystal.Exists) return;
        _pop *= 1 - Smooth.Share(PopEnds, delta);
        _size = float.Lerp(_size, IsFound && !_seat.Exists ? CarriedSize : 1, Smooth.Share(PopEnds, delta));
        Crystal.Value.Scale = new(_size + _pop * Pop);
    }

    /// <summary>What it hung from, such as a raft, is not to take it along any longer: it stays where it is in the world.</summary>
    private void LeaveParent()
    {
        var place = Entity.WorldPlace;
        Entity.SetParent(default);
        Entity.Get<Transform3D>().Value = place;
    }

    /// <summary>Like a chain: it is only pulled where the one before it gets too far.</summary>
    private void Trail(ref Transform3D place, float delta)
    {
        var ahead = _ahead.PlaceDrawn() + _aside;
        var behind = place.Position - ahead;
        if (behind.Length() <= Gap) return;
        var wanted = ahead + Vector3.Normalize(behind) * Gap;
        place.Position = Vector3.Lerp(place.Position, wanted, Smooth.Share(Closeness, delta));
    }

    private void Fly(ref Transform3D place, float delta)
    {
        var wasFlying = IsFlying;
        _flown = MathF.Min(_flown + delta / FlightTime, 1);
        var share = Smooth.Step(_flown);
        place.Position = Vector3.Lerp(_flewFrom, _seat.PlaceDrawn(), share) + FlightHeight * 4 * share * (1 - share) * Vector3.UnitY;
        if (!wasFlying || IsFlying) return;
        _pop = 1;
        Send(new Seated());
    }
}
