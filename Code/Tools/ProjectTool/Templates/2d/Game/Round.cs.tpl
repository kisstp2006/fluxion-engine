namespace {{Namespace}};

using Fluxion.Platform;
using Fluxion.Renderer2D;

/// <summary>Counts the collected stars, says when they are all there, and begins again when the player asks for it.</summary>
public sealed class Round : Script
{
    /// <summary>Sent when a new round begins. In the scene this is connected to the balloon, which goes back to its start.</summary>
    [Message] public readonly record struct Restarted;

    /// <summary>The line at the bottom. What it says while stars are left stands on that text itself.</summary>
    public Component<Text2D> Hint;
    /// <summary>What it says once every star is collected.</summary>
    [Multiline] public string Won = "All stars collected!     Press R to fly again";
    /// <summary>The key that begins a new round.</summary>
    public Key RestartKey = Key.R;

    private int _collected;
    private string _hint = "";

    protected override void OnStart()
    {
        if (Hint.Exists) _hint = Hint.Entity.Text().ToString();
    }

    /// <summary>One more star is collected.</summary>
    [Connectable]
    public void Count()
    {
        _collected++;
        // However many stars the scene has.
        if (_collected == World.AllScripts<Star>().Count) Say(Won);
    }

    // What the player does is heard before anything moves in the frame, so all of it starts again at once.
    protected override void OnInput(InputEvent input)
    {
        if (input is not KeyEvent { Pressed: true, Echo: false } pressed || pressed.Key != RestartKey) return;
        _collected = 0;
        foreach (var star in World.AllScripts<Star>()) star.Restart();
        Send(new Restarted());
        Say(_hint);
    }

    private void Say(string text)
    {
        if (Hint.Exists) Hint.Entity.SetText(text);
    }
}
