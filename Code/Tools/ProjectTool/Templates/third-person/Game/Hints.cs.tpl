namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.UI;

/// <summary>The line of help at the foot of the screen: each text is there for a while. The first says how to play, for the keyboard or for
/// the gamepad, whichever was used last.</summary>
public sealed class Hints : Script
{
    /// <summary>What the texts are written on.</summary>
    public Component<Label> Text;
    /// <summary>What the text lies in, which comes and goes with it.</summary>
    public Component<Control> Pill;

    /// <summary>How to play, by keys. {0} to {3} are the keys to run, and {4} is the one to jump.</summary>
    [Category("Texts")] public string ForKeys = "{0} {1} {2} {3}: run     Mouse: look round     {4}: jump";
    /// <summary>How to play with a gamepad. {4} is the button to jump.</summary>
    [Category("Texts")] public string ForPad = "Left stick: run     Right stick: look round     {4}: jump";
    /// <summary>What is said once the card is put away. {0} is the key.</summary>
    [Category("Texts")] public string AgainText = "{0}: play again";
    /// <summary>How long a text is there.</summary>
    [Category("Texts"), Range(1, 30), Unit("s")] public float Lasts = 6;

    private const float ComesIn = 9, Smallest = 0.02f;
    private static readonly string[] Playing = ["forward", "left", "back", "right", "jump"];

    private readonly Queue<string> _next = [];
    private float _left, _seen;
    private InputDevice _device;
    private bool _tellsHowToPlay;

    protected override void OnStart()
    {
        TellHowToPlay();
    }

    /// <summary>Says something: at once, or as soon as what is there now was there long enough.</summary>
    public void Say(string text, bool isNext = false)
    {
        if (isNext) _next.Enqueue(text);
        else
        {
            _next.Clear();
            Show(text);
        }
    }

    /// <summary>In the scene, this is connected to the end of the card.</summary>
    [Connectable]
    public void TellHowToBeginAgain() => Say(string.Format(AgainText, KeyOf("restart")));

    protected override void OnUpdate(float delta)
    {
        if (_tellsHowToPlay && Input.LastDevice != _device) TellHowToPlay();
        _left -= delta;
        // The next one comes once the last is gone.
        if (_left <= 0 && _seen < Smallest && _next.TryDequeue(out var text)) Show(text);
        _seen = float.Lerp(_seen, _left > 0 ? 1 : 0, Smooth.Share(ComesIn, delta));
        Pill.Value.Scale = _seen;
        Pill.Value.Visible = _seen > Smallest;
    }

    private void Show(string text)
    {
        Text.Entity.SetUiText(text);
        (_left, _tellsHowToPlay) = (Lasts, false);
    }

    private void TellHowToPlay()
    {
        _device = Input.LastDevice;
        object[] keys = [.. Playing.Select(KeyOf)];
        Show(string.Format(_device == InputDevice.Pad ? ForPad : ForKeys, keys));
        _tellsHowToPlay = true;
    }

    private string KeyOf(string action) => Input.Actions[action].Describe();
}
