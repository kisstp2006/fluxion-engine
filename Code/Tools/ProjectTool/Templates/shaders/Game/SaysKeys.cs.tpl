namespace {{Namespace}};

using Fluxion.Core.Input;
using Fluxion.Plugins.UI;

/// <summary>Says in one line of words what can be done just now, by the keys, or by the controller while that is used.</summary>
public sealed class SaysKeys : Script
{
    /// <summary>What stands between two of them.</summary>
    public string Between = "          ";

    private TourCamera? _tour;
    private (Stand? Stand, InputDevice Device)? _told;

    protected override void OnStart() => _tour = World.FindScript<TourCamera>();

    protected override void OnUpdate(float delta)
    {
        if (_tour is null) return;
        var now = (_tour.Seen, Input.LastDevice);
        if (_told == now) return;
        _told = now;
        Entity.SetUiText(string.Join(Between, _tour.Seen is { } stand ? AtStand(stand) : InTheHall()));
    }

    private bool HasMouse => Input.LastDevice == InputDevice.Keyboard;

    private IEnumerable<string> InTheHall()
    {
        if (HasMouse) yield return "Click   Go to the one you point at";
        yield return $"{Key("quit")}   Quit";
    }

    private IEnumerable<string> AtStand(Stand stand)
    {
        yield return HasMouse ? "Drag   Look round it" : "Right stick   Look round it";
        yield return HasMouse ? "Wheel   Nearer" : "Right trigger   Nearer";
        if (stand.Entity.GetScript<ValueByHand>() is not null) yield return $"{Key("less")}, {Key("more")}   Less and more";
        if (stand.Entity.GetScript<WrittenOrNodes>() is not null) yield return $"{Key("graph")}   Of nodes or written";
        yield return $"{Key("overview")}   All of them";
    }

    private string Key(string action) => Input.Actions[action].Describe();
}
