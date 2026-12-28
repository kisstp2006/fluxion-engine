namespace {{Namespace}};

using Fluxion.Plugins.XR;

/// <summary>What the monitor has for who plays without a headset: the line with the keys, and Escape, which ends the game.</summary>
public sealed class MonitorScreen : Script
{
    /// <summary>What is seen only while there is no headset.</summary>
    public Entity Help;

    protected override void OnUpdate(float delta)
    {
        Help.Enabled = !World.ModuleOrAdd<XrTracking3D>().HeadsetOpen;
        if (Input.Actions["quit"].JustPressed) Application.RequestQuit();
    }
}
