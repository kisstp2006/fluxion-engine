using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Draws a thing before all that stands farther up the picture, with everything that is on it.</summary>
public sealed class Depth : Script
{
    /// <summary>It stays where it is, so it is enough to look once.</summary>
    public bool StandsStill;

    private readonly List<(Component<Sprite2D> Sprite, float Order)> _sprites = [];

    protected override void OnStart()
    {
        // What its own pictures say of their order still holds among themselves.
        Collect(Entity);
        Sort();
    }

    protected override void OnUpdate(float delta)
    {
        if (!StandsStill) Sort();
    }

    private void Collect(Entity thing)
    {
        if (thing.TryGet<Sprite2D>(out var sprite)) _sprites.Add((sprite, sprite.Value.SortOrder));
        foreach (var child in thing.Children) Collect(child);
    }

    private void Sort()
    {
        var place = World.Module<Transforms2D>().Stepped(Entity.Id, Entity.Get<Transform2D>().Value, Time.Alpha);
        foreach (var (sprite, order) in _sprites) sprite.Value.SortOrder = place.Y + order;
    }
}
