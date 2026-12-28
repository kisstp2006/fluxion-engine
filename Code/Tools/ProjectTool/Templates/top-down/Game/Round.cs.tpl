using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Knows how long the round goes on, says when it is over, and begins it again.</summary>
public sealed class Round : Script
{
    /// <summary>The machine is broken: this is what came of the round.</summary>
    [Message] public readonly record struct Over(int Points, int Wave, float Seconds);

    /// <summary>How slowly all goes on for a moment when the machine breaks.</summary>
    [Range(0.05, 1)] public float SlowDown = 0.25f;
    /// <summary>How long that moment is.</summary>
    [Unit("s"), Range(0, 5)] public float SlowTime = 1.4f;

    private Life _life = null!;

    /// <summary>How long it has been going on.</summary>
    public float Seconds { get; private set; }

    protected override void OnStart()
    {
        _life = this.Need<Machine>().Entity.GetScript<Life>()!;
        _life.Entity.Connect((Entity _, in Life.Ended _) => End());
    }

    protected override void OnUpdate(float delta)
    {
        if (!_life.IsOver) Seconds += delta;
        else if (Input.Actions["again"].JustPressed) StartAgain();
    }

    /// <summary>All goes back to its beginning: what the button on the card calls too, by a connection in the scene.</summary>
    [Connectable]
    public void StartAgain()
    {
        Seconds = 0;
        Time.Scale = 1;
        foreach (var script in World.AllScripts<Script>().ToArray())
            if (script is IStartsAgain thing) thing.StartAgain();
    }

    private async void End()
    {
        Send(new Over(World.FindScript<Score>()!.Points, World.FindScript<Waves>()!.Number, Seconds));
        Time.Scale = SlowDown;
        // It waits in the game's time, which goes slowly now.
        await Wait(SlowTime * SlowDown);
        Time.Scale = 1;
    }
}
