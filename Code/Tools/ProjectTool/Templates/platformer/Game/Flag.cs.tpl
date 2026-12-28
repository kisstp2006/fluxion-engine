using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Goes up when the runner comes by. From then on that is where the runner comes back to.</summary>
public sealed class Flag : Script, IStartsAgain
{
    /// <summary>It went up. The place is that of its cloth.</summary>
    [Message] public readonly record struct Raised(Vector2 Place);

    /// <summary>Its cloth, in the middle, for the sparks.</summary>
    [Unit("px")] public Vector2 Cloth = new(40, -160);

    public bool IsUp { get; private set; }

    public void StartAgain()
    {
        IsUp = false;
        Entity.Get<AnimatedSprite2D>().Play("down");
    }

    /// <summary>What the runner's touch calls, by a connection in this scene.</summary>
    [Connectable]
    public void Raise()
    {
        if (IsUp) return;
        IsUp = true;
        Entity.GetScript<Touch>()!.Runner.Life.SetFlag(World.FindScript<Ground>()!.PlaceOf(Entity));
        Entity.Get<AnimatedSprite2D>().Play("up");
        Send(new Raised(Entity.Get<Transform2D>().Value.Position + Cloth));
    }
}
