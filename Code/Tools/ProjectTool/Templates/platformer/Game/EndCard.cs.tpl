using System.Text.Json.Serialization;
using Fluxion.Core.Files;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>The card that is shown when the runner is home. It keeps the best time, also when the game is closed.</summary>
public sealed class EndCard : Script, IStartsAgain
{
    private const string BestSlot = "best";

    /// <summary>The line with the coins and the time.</summary>
    public Component<Label> Result;
    /// <summary>The line with the best time.</summary>
    public Component<Label> BestText;
    /// <summary>The button. The keys and the gamepad begin at it.</summary>
    public Component<Button> AgainButton;
    /// <summary>How long the runner is seen at the open door before the card comes.</summary>
    [Unit("s"), Range(0, 5)] public float CardWait = 1.1f;
    /// <summary>The words of the result: {0} is how many coins were found, {1} how many there are, and {2} the time.</summary>
    public string ResultWords = "{0} of {1} coins in {2}";
    /// <summary>What stands below when an earlier time was better. {0} is that time.</summary>
    public string BestWords = "Best time: {0}";
    /// <summary>What stands below when no time was better.</summary>
    public string NewBestWords = "That is your best time!";

    private SaveSlots<Record> _saves = null!;
    private Record _record = new();
    /// <summary>Counts how often the level began, so that a card of an earlier time does not come.</summary>
    private int _games;

    protected override void OnStart()
    {
        _saves = new SaveSlots<Record>(World.Module<Scene2D>().Library!.Resources.Files, BestTimeJson.Default.Record);
        if (_saves.TryRead(BestSlot, out var record)) _record = record;
    }

    public void StartAgain()
    {
        _games++;
        Entity.Get<Popup>().Value.Open = false;
    }

    /// <summary>What the end of the level calls, by a connection in the scene.</summary>
    [Connectable]
    public async void Show(int coins, int all, float seconds)
    {
        var isBest = _record.Seconds == 0 || seconds < _record.Seconds;
        if (isBest)
        {
            _record.Seconds = seconds;
            _saves.Write(BestSlot, _record);
        }
        Result.Entity.SetUiText(string.Format(ResultWords, coins, all, Level.InWords(seconds)));
        BestText.Entity.SetUiText(isBest ? NewBestWords : string.Format(BestWords, Level.InWords(_record.Seconds)));
        var game = _games;
        await Wait(CardWait);
        if (game != _games) return;
        Entity.Get<Popup>().Value.Open = true;
        // It has to be shown before the keys and the gamepad can go on from its button.
        await NextFrame();
        AgainButton.Entity.FocusUi();
    }
}

/// <summary>What is kept when the game is closed.</summary>
public sealed class Record
{
    /// <summary>The best time, or 0 while there is none.</summary>
    public float Seconds { get; set; }
}

[JsonSerializable(typeof(Record))]
internal sealed partial class BestTimeJson : JsonSerializerContext;
