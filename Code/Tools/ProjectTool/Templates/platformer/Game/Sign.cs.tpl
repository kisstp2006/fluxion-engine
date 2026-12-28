using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>A board with a word of help: for the keyboard, or for the gamepad once that is used.</summary>
public sealed class Sign : Script
{
    /// <summary>The words on the board.</summary>
    public Component<Text2D> Text;
    /// <summary>The actions from the project's settings that it tells of, with a space between them.</summary>
    public string Actions = "jump";
    /// <summary>What it says to who plays with keys. {0} is the key of the first action, {1} that of the second, and so on.</summary>
    [Multiline] public string ForKeys = "{0}";
    /// <summary>What it says to who plays with a gamepad. {0} is the button of the first action, and so on.</summary>
    [Multiline] public string ForPad = "{0}";

    private InputDevice? _device;

    protected override void OnUpdate(float delta)
    {
        if (Input.LastDevice == _device) return;
        _device = Input.LastDevice;
        var words = _device == InputDevice.Pad ? ForPad : ForKeys;
        object[] keys = [.. Actions.Split(' ').Select(action => Input.Actions[action].Describe())];
        Text.Entity.SetText(string.Format(words, keys));
    }
}
