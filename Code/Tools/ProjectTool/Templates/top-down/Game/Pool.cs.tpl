using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Keeps copies of a scene ready that take turns, so that nothing has to be made in the middle of the game: shots, bits, smoke.</summary>
public sealed class Pool : Script
{
    /// <summary>What there are copies of.</summary>
    [AssetFilter(".json")] public AssetId CopyOf;
    /// <summary>How many there are. With too few the oldest is taken away while it is still seen.</summary>
    [Range(1, 200)] public int Count = 16;

    private readonly List<Entity> _copies = [];
    private int _next;

    protected override void OnStart() => Fill();

    private void Fill()
    {
        while (_copies.Count < Count)
        {
            var copy = Application.State!.Spawn(CopyOf.ToString(), Entity);
            copy.Enabled = false;
            _copies.Add(copy);
        }
    }

    /// <summary>The one whose turn it is, switched on.</summary>
    public Entity Take()
    {
        Fill();
        var copy = _copies[_next];
        _next = (_next + 1) % Count;
        copy.Enabled = true;
        return copy;
    }

    /// <summary>Puts the next one there and has it seen.</summary>
    public Entity Place(Vector2 at, float turned = 0)
    {
        var copy = Take();
        ref var place = ref copy.Get<Transform2D>().Value;
        (place.Position, place.Rotation) = (at, turned);
        copy.GetScript<Passing>()?.Begin();
        return copy;
    }

    /// <summary>The same for a connection in the scene.</summary>
    [Connectable]
    public void Show(Vector2 at) => Place(at);

    /// <summary>The same, turned to look this way.</summary>
    [Connectable]
    public void ShowTowards(Vector2 at, Vector2 way) => Place(at, MathF.Atan2(way.Y, way.X));
}
