using System.Text.Json.Serialization;
using Fluxion.Core.Files;
using Fluxion.Core.Messages;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Deals the cards and keeps the rules: two are turned at a time, and those that are a pair stay open.</summary>
public sealed class Board : Script
{
    private const string BestSlot = "best";

    /// <summary>Two cards of a pair were found.</summary>
    [Message] public readonly record struct Paired;

    /// <summary>Two cards were turned that are no pair.</summary>
    [Message] public readonly record struct Missed;

    /// <summary>All pairs were found.</summary>
    [Message] public readonly record struct Won(int Tries);

    /// <summary>The thing that holds the cards. There may be any even number of them.</summary>
    public Entity Cards;
    public Component<Label> Tries, Best, Result;
    /// <summary>What is shown when all pairs are found, and its button.</summary>
    public Component<Popup> WonPanel;
    public Component<Button> AgainButton;
    /// <summary>How many different faces there are.</summary>
    public int Faces = 8;
    /// <summary>How long two cards that are no pair can be looked at.</summary>
    [Unit("s"), Range(0, 5)] public float LookTime = 0.8f;
    public string TriesText = "Tries: {0}", BestText = "Best: {0}", NoBestText = "Best: none yet";
    public string ResultText = "You found all pairs in {0} tries.", NewBestText = "{0} tries. That is your best!";

    private readonly List<Card> _cards = [];
    private SaveSlots<Record> _saves = null!;
    private Record _record = new();
    private Card? _first;
    private int _tries, _pairs, _deal;
    private bool _isLooking;

    protected override void OnStart()
    {
        _saves = new SaveSlots<Record>(World.Module<Scene2D>().Library!.Resources.Files, RecordJson.Default.Record);
        if (_saves.TryRead(BestSlot, out var record)) _record = record;
        foreach (var child in Cards.Children)
            if (child.GetScript<Card>() is { } card)
            {
                _cards.Add(card);
                child.Connect((Entity _, in Card.Chosen _) => Choose(card));
            }
        Restart();
    }

    /// <summary>Turns all cards and deals them anew: what the buttons call, by connections in the scene.</summary>
    [Connectable]
    public void Restart()
    {
        // What still waits belongs to the deal before.
        _deal++;
        (_first, _tries, _pairs, _isLooking) = (null, 0, 0, false);
        WonPanel.Value.Open = false;
        var faces = new int[_cards.Count];
        for (var at = 0; at < faces.Length; at++)
        {
            // Each face goes to a place among those before it, and what was there goes to the end.
            var place = Randomness.Int(0, at + 1);
            (faces[at], faces[place]) = (faces[place], at / 2 % Faces);
        }
        for (var at = 0; at < faces.Length; at++)
        {
            _cards[at].Turn(open: false);
            _cards[at].Face = faces[at];
        }
        ShowNumbers();
        Focus(_cards[0].Entity);
    }

    /// <summary>The keys and the gamepad go on from this control. It has to be shown first, which a frame does.</summary>
    private async void Focus(Entity control)
    {
        await NextFrame();
        control.FocusUi();
    }

    private void Choose(Card card)
    {
        if (_isLooking || card.IsOpen) return;
        card.Turn(open: true);
        if (_first is not { } first)
        {
            _first = card;
            return;
        }
        _first = null;
        _tries++;
        ShowNumbers();
        Compare(first, card);
    }

    private async void Compare(Card first, Card second)
    {
        var deal = _deal;
        _isLooking = true;
        await Wait(second.TurnTime);
        if (deal != _deal) return;
        if (first.Face == second.Face)
        {
            _isLooking = false;
            _pairs++;
            if (_pairs * 2 == _cards.Count) Win();
            else Send(new Paired());
            return;
        }
        Send(new Missed());
        await Wait(LookTime);
        if (deal != _deal) return;
        first.Turn(open: false);
        second.Turn(open: false);
        _isLooking = false;
    }

    private void Win()
    {
        var isBest = _record.Tries == 0 || _tries < _record.Tries;
        if (isBest)
        {
            _record.Tries = _tries;
            _saves.Write(BestSlot, _record);
        }
        ShowNumbers();
        Result.Entity.SetUiText(string.Format(isBest ? NewBestText : ResultText, _tries));
        WonPanel.Value.Open = true;
        Send(new Won(_tries));
        Focus(AgainButton.Entity);
    }

    private void ShowNumbers()
    {
        Tries.Entity.SetUiText(string.Format(TriesText, _tries));
        Best.Entity.SetUiText(_record.Tries == 0 ? NoBestText : string.Format(BestText, _record.Tries));
    }
}

/// <summary>What is kept when the game is closed.</summary>
public sealed class Record
{
    /// <summary>The least tries that all pairs were found in; nought while none were.</summary>
    public int Tries { get; set; }
}

[JsonSerializable(typeof(Record))]
internal sealed partial class RecordJson : JsonSerializerContext;
