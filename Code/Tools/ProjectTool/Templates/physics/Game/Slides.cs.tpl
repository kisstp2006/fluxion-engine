namespace {{Namespace}};

using Fluxion.Plugins.Physics3D;

/// <summary>Something that slides out of the way and back: a gate, or a flag up its pole.
/// A gate is on a kinematic body, which nothing stops.</summary>
public sealed class Slides : Script
{
    /// <summary>How far it goes when it opens, and which way.</summary>
    [Unit("m")] public Vector3 Way = new(0, 0.5f, 0);
    /// <summary>How long that takes.</summary>
    [Range(0.05, 5), Unit("s")] public float Takes = 0.35f;

    /// <summary>It began to open.</summary>
    [Message] public readonly record struct Opened;

    private Vector3 _closed;
    private float _share;

    public bool IsOpen { get; private set; }

    protected override void OnStart() => _closed = Entity.Get<Transform3D>().Value.Position;

    [Connectable]
    public void Open()
    {
        if (IsOpen) return;
        IsOpen = true;
        Send(new Opened());
    }

    [Connectable] public void Close() => IsOpen = false;

    /// <summary>Is closed at once, wherever it was.</summary>
    [Connectable]
    public void Shut()
    {
        (IsOpen, _share) = (false, 0);
        Entity.Get<Transform3D>().Value.Position = _closed;
    }

    protected override void OnFixedUpdate(float delta)
    {
        var share = Math.Clamp(_share + (IsOpen ? delta : -delta) / Takes, 0, 1);
        if (share == _share) return;
        _share = share;
        Entity.Get<Transform3D>().Value.Position = _closed + Way * (share * share * (3 - 2 * share));
    }
}
