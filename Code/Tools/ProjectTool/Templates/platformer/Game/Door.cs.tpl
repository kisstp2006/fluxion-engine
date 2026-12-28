using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The end of the level: it opens when the runner comes to it.</summary>
public sealed class Door : Script, IStartsAgain
{
    /// <summary>The runner is home.</summary>
    [Message] public readonly record struct Reached;

    public void StartAgain() => Entity.Get<AnimatedSprite2D>().Play("shut");

    /// <summary>What the runner's touch calls, by a connection in this scene.</summary>
    [Connectable]
    public void Open()
    {
        var runner = Entity.GetScript<Touch>()!.Runner;
        if (runner.IsDone) return;
        runner.IsDone = true;
        Entity.Get<AnimatedSprite2D>().Play("open");
        Send(new Reached());
    }
}
