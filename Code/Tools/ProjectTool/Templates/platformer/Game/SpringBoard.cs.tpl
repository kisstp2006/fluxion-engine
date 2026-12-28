using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Throws up who comes down on it.</summary>
public sealed class SpringBoard : Script
{
    /// <summary>It threw somebody.</summary>
    [Message] public readonly record struct Sprung(Vector2 Place);

    /// <summary>How high it throws the runner.</summary>
    [Unit("tiles"), Range(1, 20)] public float Height = 7.4f;

    private Touch _touch = null!;

    protected override void OnStart() => _touch = Entity.GetScript<Touch>()!;

    protected override void OnFixedUpdate(float delta)
    {
        // Who only runs against it is not thrown.
        if (!_touch.IsTouched || _touch.Runner.Body.Velocity.Y <= 0 || _touch.Runner.IsDone) return;
        _touch.Runner.Bounce(Height);
        var picture = Entity.Get<AnimatedSprite2D>();
        picture.Stop();
        picture.Play("spring");
        Send(new Sprung(Entity.Get<Transform2D>().Value.Position));
    }
}
