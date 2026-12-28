using Fluxion.Plugins.UI;

namespace {{Namespace}};

/// <summary>Says at the beginning how to play: for the keys and the mouse, or for the gamepad once that is used.</summary>
public sealed class Hint : Script
{
    /// <summary>Where the words are shown.</summary>
    public Component<Label> Text;
    /// <summary>The actions from the project's settings that it tells of, with a space between them.</summary>
    public string Actions = "up left down right shoot dash";
    /// <summary>What it says to who plays with keys. {0} is the key of the first action, {1} that of the second, and so on.</summary>
    [Multiline] public string ForKeys = "{0} {1} {2} {3} to move   ·   aim with the mouse, {4} to shoot   ·   {5} to dash";
    /// <summary>What it says to who plays with a gamepad.</summary>
    [Multiline] public string ForPad = "Left stick to move   ·   right stick to aim and shoot   ·   {5} to dash";
    /// <summary>How long it is seen.</summary>
    [Unit("s"), Range(1, 120)] public float SeenTime = 9;
    /// <summary>How long it takes to fade.</summary>
    [Unit("s"), Range(0.05, 10)] public float FadeTime = 0.8f;

    private InputDevice? _device;
    private float _age;

    protected override void OnUpdate(float delta)
    {
        _age += delta;
        Entity.Get<UiAppearance>().Value.Tint.A = Math.Clamp((SeenTime + FadeTime - _age) / FadeTime, 0, 1);
        if (_age > SeenTime + FadeTime) Entity.SetUiVisible(false);
        if (Input.LastDevice == _device) return;
        _device = Input.LastDevice;
        object[] keys = [.. Actions.Split(' ').Select(action => Input.Actions[action].Describe())];
        Text.Entity.SetUiText(string.Format(_device == InputDevice.Pad ? ForPad : ForKeys, keys));
    }
}
