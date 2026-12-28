using System.Text.Json.Serialization;
using Fluxion.Core.Files;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The card that is shown when the round is over. It keeps the most points there ever were, also when the game is closed.</summary>
public sealed class EndCard : Script, IStartsAgain
{
    private const string BestSlot = "best";

    /// <summary>The points of this round, large.</summary>
    public Component<Label> PointsText;
    /// <summary>The line with the wave and the time.</summary>
    public Component<Label> Result;
    /// <summary>The line with the best round.</summary>
    public Component<Label> BestText;
    /// <summary>The button. The keys and the gamepad begin at it.</summary>
    public Component<Button> AgainButton;
    /// <summary>How long the broken machine is seen before the card comes, in the game's time, which goes slowly at first.</summary>
    [Unit("s"), Range(0, 5)] public float CardWait = 1.2f;
    /// <summary>The words of the result: {0} is the wave that was reached, {1} the time.</summary>
    public string ResultWords = "Wave {0} after {1}";
    /// <summary>What stands below when an earlier round had more. {0} is how many.</summary>
    public string BestWords = "Your best: {0:N0}";
    /// <summary>What stands below when no round had more.</summary>
    public string NewBestWords = "That is your best round!";

    private SaveSlots<Record> _saves = null!;
    private Record _record = new();
    /// <summary>Counts how often a round began, so that a card of an earlier one does not come.</summary>
    private int _rounds;
    private bool _isShown;

    protected override void OnStart()
    {
        _saves = new SaveSlots<Record>(World.Module<Scene2D>().Library!.Resources.Files, BestRoundJson.Default.Record);
        if (_saves.TryRead(BestSlot, out var record)) _record = record;
    }

    public void StartAgain()
    {
        _rounds++;
        Entity.Get<Popup>().Value.Open = _isShown = false;
    }

    protected override void OnUpdate(float delta)
    {
        // Esc, or B on a gamepad, closes what pops up. This one stays until a new round begins.
        if (_isShown) Entity.Get<Popup>().Value.Open = true;
    }

    /// <summary>What the end of the round calls, by a connection in the scene.</summary>
    [Connectable]
    public async void Show(int points, int wave, float seconds)
    {
        var isBest = points > _record.Points;
        if (isBest)
        {
            _record.Points = points;
            _saves.Write(BestSlot, _record);
        }
        PointsText.Entity.SetUiText($"{points:N0}");
        Result.Entity.SetUiText(string.Format(ResultWords, wave, TimeSpan.FromSeconds(seconds).ToString(@"m\:ss")));
        BestText.Entity.SetUiText(isBest ? NewBestWords : string.Format(BestWords, _record.Points));
        var round = _rounds;
        await Wait(CardWait);
        if (round != _rounds) return;
        Entity.Get<Popup>().Value.Open = _isShown = true;
        // It has to be shown before the keys and the gamepad can go on from its button.
        await NextFrame();
        AgainButton.Entity.FocusUi();
    }
}

/// <summary>What is kept when the game is closed.</summary>
public sealed class Record
{
    /// <summary>The most points there ever were.</summary>
    public int Points { get; set; }
}

[JsonSerializable(typeof(Record))]
internal sealed partial class BestRoundJson : JsonSerializerContext;
