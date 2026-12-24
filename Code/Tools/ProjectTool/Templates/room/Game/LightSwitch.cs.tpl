namespace {{Namespace}};

using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Audio;

/// <summary>A switch on the wall. It knows no lamp: in the scene, <see cref="Flipped"/> is connected to each that it lights.</summary>
public sealed class LightSwitch : Script
{
    /// <summary>It is on or off now. Said once as the game begins too, so that the lamps are as the switch is.</summary>
    [Message] public readonly record struct Flipped(bool IsOn);

    /// <summary>Whether it is on as the game begins.</summary>
    public bool IsOn = true;
    /// <summary>What tilts as it is flipped.</summary>
    public Component<Transform3D> Rocker;
    /// <summary>How far the rocker tilts to either side.</summary>
    [Range(0, MathF.PI / 4), Unit("°")] public float Tilt = float.DegreesToRadians(9);
    public Component<AudioPlayer> ClickSound;

    protected override void OnStart() => Show();

    [Connectable]
    public void Flip()
    {
        IsOn = !IsOn;
        if (ClickSound.Exists) ClickSound.Value.Play();
        Show();
    }

    private void Show()
    {
        if (Rocker.Exists) Rocker.Value.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, IsOn ? Tilt : -Tilt);
        Send(new Flipped(IsOn));
    }
}
