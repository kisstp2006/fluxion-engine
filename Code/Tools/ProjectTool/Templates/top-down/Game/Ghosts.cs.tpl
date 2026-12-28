using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Leaves pictures of the machine behind that fade, while it dashes. They are the copies of the pool beside it.</summary>
public sealed class Ghosts : Script
{
    /// <summary>What dashes.</summary>
    [PointsAt(typeof(Machine))] public Entity Machine;
    /// <summary>The picture that is left behind.</summary>
    public Component<Sprite2D> Picture;
    /// <summary>How long it is from one to the next.</summary>
    [Unit("s"), Range(0.01, 1)] public float Every = 0.03f;

    private Machine _machine = null!;
    private Pool _pool = null!;
    private float _wait;

    protected override void OnStart() => (_machine, _pool) = (Machine.GetScript<Machine>()!, Entity.GetScript<Pool>()!);

    protected override void OnUpdate(float delta)
    {
        _wait -= delta;
        if (!_machine.IsDashing || _wait > 0) return;
        _wait = Every;
        var place = World.Module<Transforms2D>().Stepped(Machine.Id, Machine.Get<Transform2D>().Value, Time.Alpha);
        var ghost = _pool.Place(place.Position);
        ghost.Get<Sprite2D>().Value.Region = Picture.Value.Region;
    }
}
