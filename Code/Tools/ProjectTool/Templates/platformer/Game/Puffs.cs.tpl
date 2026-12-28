using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Shows a puff of dust or sparks wherever it is asked to. Its children are the puffs, and take turns.</summary>
public sealed class Puffs : Script
{
    /// <summary>Which animation of theirs they play.</summary>
    public string Animation = "dust";

    private Entity[] _puffs = [];
    private int _next;

    protected override void OnStart() => _puffs = [.. Entity.Children];

    [Connectable]
    public void Show(Vector2 at)
    {
        if (_puffs.Length == 0) return;
        var puff = _puffs[_next];
        _next = (_next + 1) % _puffs.Length;
        puff.Get<Transform2D>().Value.Position = at;
        var picture = puff.Get<AnimatedSprite2D>();
        picture.Stop();
        picture.Play(Animation);
    }
}
