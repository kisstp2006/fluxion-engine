namespace {{Namespace}};

/// <summary>Takes the lights from whoever brings them, one after the other, and shines once it has them all.</summary>
public sealed class LampTower : Script
{
    /// <summary>One more light is in its place.</summary>
    [Message] public readonly record struct Got(int Count);
    /// <summary>All of them are there. In the scene, this is what the evening and the end of the journey are connected to.</summary>
    [Message] public readonly record struct Lit;

    /// <summary>The places for the lights: each thing below this is one.</summary>
    public Entity Seats;
    /// <summary>How long it waits between two lights.</summary>
    [Range(0, 3), Unit("s")] public float Between = 0.28f;

    private LightBearer? _bearer;
    private float _waits;
    private int _taken, _count, _needed;

    protected override void OnStart() => _needed = Math.Min(Seats.Children.Count, World.AllScripts<LostLight>().Count);

    /// <summary>In the scene, this is connected to the space round the tower.</summary>
    [Connectable]
    public void Welcome(Entity body) => _bearer = body.GetScript<LightBearer>() ?? _bearer;

    /// <summary>Whoever goes away again keeps the lights that are left.</summary>
    [Connectable]
    public void Leave(Entity body)
    {
        if (body.GetScript<LightBearer>() == _bearer) _bearer = null;
    }

    protected override void OnUpdate(float delta)
    {
        _waits -= delta;
        if (_waits > 0 || _taken == _needed || _bearer?.GiveOne() is not { } light) return;
        _waits = Between;
        Seat(light, Seats.Children[_taken++].Get<Transform3D>());
    }

    private async void Seat(LostLight light, Component<Transform3D> seat)
    {
        light.FlyTo(seat);
        await Wait(light.FlightTime);
        _count++;
        Send(new Got(_count));
        if (_count == _needed) Send(new Lit());
    }
}
