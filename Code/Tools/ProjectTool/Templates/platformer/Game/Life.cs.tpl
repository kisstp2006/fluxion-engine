using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>What happens when the runner is hurt: it is held where it is for a moment, and then it is back at its last flag. Beetles hurt it by
/// themselves; spikes and falling out of the level are looked for here.</summary>
public sealed class Life : Script, IStartsAgain
{
    /// <summary>Spikes, a beetle or a fall caught it.</summary>
    [Message] public readonly record struct Hurt(Vector2 Place);
    /// <summary>It is back at its last flag.</summary>
    [Message] public readonly record struct Returned(Vector2 Place);

    /// <summary>How long it is held where it was hurt.</summary>
    [Unit("s"), Range(0, 3)] public float HurtTime = 0.65f;
    /// <summary>How deep it has to be in spikes: who only comes near them is not hurt.</summary>
    [Unit("tiles"), Range(0, 0.6)] public float Deep = 0.4f;

    private Runner _runner = null!;
    private Ground _ground = null!;
    private Vector2 _start, _flag;
    /// <summary>Counts the times it was put back, so that what still waits for an earlier one is let go.</summary>
    private int _returns;

    /// <summary>It is held where it was hurt, and soon back at its flag.</summary>
    public bool IsHurt { get; private set; }

    private Body Body => _runner.Body;
    private Vector2 Position => Entity.Get<Transform2D>().Value.Position;

    protected override void OnStart()
    {
        _runner = Entity.GetScript<Runner>()!;
        _ground = this.Need<Ground>();
        if (Enabled) _start = _flag = Body.Place;
    }

    public void StartAgain()
    {
        _flag = _start;
        Return();
    }

    /// <summary>From now on it comes back to this place.</summary>
    public void SetFlag(Vector2 place) => _flag = place;

    protected override void OnFixedUpdate(float delta)
    {
        if (IsInSpikes() || Body.Place.Y > _ground.Bottom + 1) BeHurt();
    }

    /// <summary>Stops it for a moment, and then it is back at its last flag.</summary>
    public async void BeHurt()
    {
        if (IsHurt || _runner.IsDone) return;
        var returns = _returns;
        IsHurt = true;
        Send(new Hurt(Position));
        await Wait(HurtTime);
        // The level may have begun again since.
        if (returns == _returns) Return();
    }

    private void Return()
    {
        _returns++;
        IsHurt = false;
        Body.Stop(_flag);
        Send(new Returned(Position));
    }

    private bool IsInSpikes()
    {
        var (place, half) = (Body.Place, Body.Size.X / 4);
        var row = (int)MathF.Floor(place.Y - Deep);
        return _ground.Hurts((int)MathF.Floor(place.X - half), row) || _ground.Hurts((int)MathF.Floor(place.X + half), row);
    }
}
