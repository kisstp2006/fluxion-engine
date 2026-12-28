namespace {{Namespace}};

using Fluxion.Core.Application;
using Fluxion.Plugins.UI;

/// <summary>The game as a whole: its end, beginning again, and leaving.</summary>
public sealed class Journey : Script
{
    /// <summary>The card came up. In the scene, the player gets the mouse for its buttons.</summary>
    [Message] public readonly record struct CardOpened;
    /// <summary>The card was put away. In the scene, the camera and the figure go on.</summary>
    [Message] public readonly record struct CardClosed;
    /// <summary>It is about to begin again. In the scene, this darkens the picture.</summary>
    [Message] public readonly record struct Ending;

    /// <summary>What comes up when the tower shines.</summary>
    public Component<Popup> Card;
    /// <summary>What says how long it took.</summary>
    public Component<Label> TimeLabel;
    /// <summary>What it says. {0} is the time.</summary>
    public string TimeText = "It took you {0}.";
    /// <summary>The button that is chosen first, for whoever plays without a mouse.</summary>
    public Component<Button> FirstButton;
    /// <summary>How long one looks at the tower before the card comes.</summary>
    [Range(0, 60), Unit("s")] public float CardAfter = 9.5f;
    /// <summary>How long the keys must be left alone before the button is chosen: whoever still jumps for joy does not press it.</summary>
    [Range(0, 5), Unit("s")] public float QuietBefore = 0.8f;
    /// <summary>How long it gets dark before it begins again.</summary>
    [Range(0, 3), Unit("s")] public float DarkFor = 0.45f;

    private bool _isEnding;

    protected override void OnUpdate(float delta)
    {
        if (Input.Actions["quit"].JustPressed) Application.RequestQuit();
        else if (Input.Actions["restart"].JustPressed) BeginAgain();
    }

    /// <summary>In the scene, this is connected to the tower.</summary>
    [Connectable]
    public async void Finish()
    {
        TimeLabel.Entity.SetUiText(string.Format(TimeText, TimeSpan.FromSeconds(Time.Elapsed).ToString(@"m\:ss")));
        await Wait(CardAfter);
        Card.Value.Open = true;
        Send(new CardOpened());
        var quietFor = 0f;
        while (quietFor <= QuietBefore)
        {
            await NextFrame();
            if (!Card.Value.Open) return;
            var isPressing = Input.Actions["jump"].IsDown || Input.Actions["ui_accept"].IsDown;
            quietFor = isPressing ? 0 : quietFor + Time.Delta;
        }
        FirstButton.Entity.FocusUi();
    }

    /// <summary>Puts the card away, to look round in the evening.</summary>
    [Connectable]
    public void Stay()
    {
        Card.Value.Open = false;
        Send(new CardClosed());
    }

    /// <summary>Has it get dark, and begins from the beginning.</summary>
    [Connectable]
    public async void BeginAgain()
    {
        if (_isEnding) return;
        _isEnding = true;
        Send(new Ending());
        await Wait(DarkFor);
        Application.SetState(new Beginning());
    }

    /// <summary>The project's first scene, as it is in its file.</summary>
    private sealed class Beginning : GameState
    {
        protected override void OnActivated() => LoadScene(Application.MainScene!);
    }
}
