namespace {{Namespace}};

using System.ComponentModel;
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Audio;

/// <summary>A door that turns on its hinge. It is on the hinge, and the leaf hangs below it.</summary>
public sealed class Door : Script
{
    [Message] public readonly record struct Opened;
    [Message] public readonly record struct Shut;

    /// <summary>How far it opens. Less than nought is the other way.</summary>
    [Range(-MathF.PI, MathF.PI), Unit("°")] public float OpenAngle = float.DegreesToRadians(100);
    /// <summary>How long it takes.</summary>
    [Range(0.05, 10), Unit("s")] public float Duration = 0.95f;
    /// <summary>Whether it is open, or on its way to it.</summary>
    public bool IsOpen;

    [Category("Sounds")] public Component<AudioPlayer> MovingSound;
    [Category("Sounds")] public Component<AudioPlayer> ShutSound;

    private Quaternion _shut;
    private float _open;

    protected override void OnStart()
    {
        _shut = Entity.Get<Transform3D>().Value.Rotation;
        _open = IsOpen ? 1 : 0;
        Turn();
    }

    [Connectable]
    public void Toggle() => Move(!IsOpen);

    [Connectable]
    public void Open() => Move(true);

    [Connectable]
    public void Close() => Move(false);

    private void Move(bool open)
    {
        if (IsOpen == open) return;
        IsOpen = open;
        if (MovingSound.Exists) MovingSound.Value.Play();
    }

    protected override void OnFixedUpdate(float delta)
    {
        var end = IsOpen ? 1 : 0;
        if (_open == end) return;
        var step = delta / Duration;
        _open = Math.Clamp(end, _open - step, _open + step);
        Turn();
        if (_open == 1) Send(new Opened());
        if (_open != 0) return;
        if (ShutSound.Exists) ShutSound.Value.Play();
        Send(new Shut());
    }

    /// <summary>Slowly at both ends and quickly between them.</summary>
    private void Turn()
    {
        var eased = _open * _open * (3 - 2 * _open);
        Entity.Get<Transform3D>().Value.Rotation = _shut * Quaternion.CreateFromAxisAngle(Vector3.UnitY, OpenAngle * eased);
    }
}
