using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Leaves something behind now and then where a critter fell apart.</summary>
public sealed class Drops : Script, IStartsAgain
{
    /// <summary>A heart, which is left behind only if one is missing.</summary>
    [AssetFilter(".json")] public AssetId Heart;
    /// <summary>What makes the shots stronger for a while.</summary>
    [AssetFilter(".json")] public AssetId Bolt;
    /// <summary>How often a heart is left: once in so many critters, about.</summary>
    [Range(1, 200)] public int HeartOnceIn = 14;
    /// <summary>How often a bolt is left.</summary>
    [Range(1, 200)] public int BoltOnceIn = 18;
    /// <summary>After so many critters that left nothing, the next one does for sure.</summary>
    [Range(1, 200)] public int NoLongerThan = 16;

    private Life _life = null!;
    private int _sinceLast;

    protected override void OnStart() => _life = this.Need<Machine>().Entity.GetScript<Life>()!;

    public void StartAgain()
    {
        _sinceLast = 0;
        Entity[] things = [.. Entity.Children];
        foreach (var thing in things) thing.Despawn();
    }

    /// <summary>What a critter that falls apart calls, by a connection in the scene.</summary>
    [Connectable]
    public void MayLeaveAt(Vector2 at)
    {
        _sinceLast++;
        var needsHeart = _life.Left < _life.Most;
        var isDue = _sinceLast >= NoLongerThan;
        if (needsHeart && (isDue || Randomness.Chance(1f / HeartOnceIn))) Leave(Heart, at);
        else if (isDue || Randomness.Chance(1f / BoltOnceIn)) Leave(Bolt, at);
    }

    private void Leave(AssetId what, Vector2 at)
    {
        _sinceLast = 0;
        Application.State!.Spawn(what.ToString(), Entity).Get<Transform2D>().Value.Position = at;
    }
}
