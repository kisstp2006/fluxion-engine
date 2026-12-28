using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Bobs in the air until the runner takes it, and then flies up and is gone.</summary>
public sealed class Coin : Script, IStartsAgain
{
    /// <summary>The runner has it.</summary>
    [Message] public readonly record struct Taken(Vector2 Place);

    /// <summary>What is seen of it.</summary>
    public Component<Sprite2D> Picture;
    /// <summary>How far it bobs up and down.</summary>
    [Unit("px"), Range(0, 100)] public float Bob = 6;
    /// <summary>How often it bobs.</summary>
    [Unit("1/s"), Range(0, 10)] public float BobsASecond = 0.6f;
    /// <summary>Coins beside each other turn and bob one after the other, like a wave. So far away from each other they do it together.</summary>
    [Unit("px"), Range(100, 5000)] public float WaveLength = 768;
    /// <summary>How far it flies up when it is taken.</summary>
    [Unit("px"), Range(0, 1000)] public float FlyHeight = 130;
    /// <summary>How long it flies.</summary>
    [Unit("s"), Range(0.05, 2)] public float FlyTime = 0.32f;

    /// <summary>How many frames its turning has.</summary>
    private const int Turns = 8;

    private float _flying;

    public bool IsTaken { get; private set; }

    /// <summary>Which part of the wave it is, in whole waves.</summary>
    private float Wave => Entity.Get<Transform2D>().Value.X / WaveLength;

    protected override void OnStart() => Picture.Entity.Get<AnimatedSprite2D>().Value.Frame = (int)(Wave * Turns) % Turns;

    public void StartAgain()
    {
        (IsTaken, _flying) = (false, 0);
        Picture.Value.Visible = true;
    }

    /// <summary>What the runner's touch calls, by a connection in this scene.</summary>
    [Connectable]
    public void Take()
    {
        if (IsTaken) return;
        IsTaken = true;
        Send(new Taken(Entity.Get<Transform2D>().Value.Position));
    }

    protected override void OnUpdate(float delta)
    {
        if (!Picture.Value.Visible) return;
        ref var transform = ref Picture.Entity.Get<Transform2D>().Value;
        if (IsTaken) _flying = MathF.Min(_flying + delta / FlyTime, 1);
        var left = 1 - _flying;
        transform.Y = Bob * left * MathF.Sin(MathF.Tau * (BobsASecond * (float)Time.Elapsed - Wave)) - FlyHeight * (1 - left * left);
        // It gets small only in the last third of its way.
        transform.ScaleX = transform.ScaleY = MathF.Min(1, 3 * left);
        Picture.Value.Visible = left > 0;
    }
}
