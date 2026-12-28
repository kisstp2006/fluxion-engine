namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.XR;

/// <summary>A thing that is used while it is held: each pull of the trigger lights it, or puts it out. In its scene, what a thing hears as it
/// is picked up and let go (<c>XrGrabbable3D.Grabbed</c> and <c>Released</c>) is connected to this.</summary>
public sealed class Torch : Script
{
    /// <summary>What is there only while it shines: the light, and the glass that glows.</summary>
    public Entity Glow;
    /// <summary>How far the trigger is pulled when it counts.</summary>
    [Range(0.1, 1)] public float PulledAt = 0.6f;

    private Entity _hand;
    private bool _wasPulled;

    /// <summary>From now on it minds the trigger of this hand, once that is let go if it is pulled already.</summary>
    [Connectable]
    public void PickUp(Entity hand) => (_hand, _wasPulled) = (hand, true);

    /// <summary>From now on it minds no trigger, and stays as it is.</summary>
    [Connectable]
    public void LetGo() => _hand = default;

    protected override void OnUpdate(float delta)
    {
        if (!_hand.IsAlive) return;
        var isPulled = IsTriggerPulled();
        if (isPulled && !_wasPulled) Glow.Enabled = !Glow.Enabled;
        _wasPulled = isPulled;
    }

    /// <summary>A hand in the headset has a trigger of its own, and the one without a headset has the action "use".</summary>
    private bool IsTriggerPulled() => _hand.TryGet<XrController3D>(out var controller)
        ? World.ModuleOrAdd<XrTracking3D>().Trigger(controller.Value.Hand) >= PulledAt
        : Input.Actions["use"].IsDown;
}
