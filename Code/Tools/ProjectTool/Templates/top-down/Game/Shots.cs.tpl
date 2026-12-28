using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>All shots of one kind. They are the copies of the pool beside it.</summary>
public sealed class Shots : Script, IStartsAgain
{
    /// <summary>One of them ended its flight here, at a wall or at somebody.</summary>
    [Message] public readonly record struct Landed(Vector2 Place, Vector2 Way);
    /// <summary>One of them hurt somebody.</summary>
    [Message] public readonly record struct Hit(Vector2 Place);

    private Pool _pool = null!;

    protected override void OnStart() => _pool = Entity.GetScript<Pool>()!;

    public void Fire(Vector2 from, Vector2 way, float ahead) => _pool.Take().GetScript<Shot>()!.Fly(from, way, ahead);

    public void StartAgain()
    {
        foreach (var shot in Entity.Children) shot.Enabled = false;
    }
}
