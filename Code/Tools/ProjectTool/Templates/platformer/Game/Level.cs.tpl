using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Counts the coins and the time, says when the runner is home, and lets the level begin again.</summary>
public sealed class Level : Script
{
    /// <summary>One more coin was found.</summary>
    [Message] public readonly record struct CoinTaken(Vector2 Place);
    /// <summary>The runner is at the door, with so many coins of all there are, and after so many seconds.</summary>
    [Message] public readonly record struct Finished(int Coins, int All, float Seconds);

    /// <summary>Who has to get to the door.</summary>
    [PointsAt(typeof(Runner))] public Entity Runner;
    /// <summary>Shows how many coins were found, all the while.</summary>
    public Component<Label> CoinsText;
    /// <summary>Shows the time, all the while.</summary>
    public Component<Label> TimeText;

    private const int TenthsInASecond = 10;

    private Runner _runner = null!;
    private Ground _ground = null!;
    private float _start, _time;
    private int _all, _taken, _shownTenths = -1;
    private bool _isRunning;

    /// <summary>How much of the level lies behind the runner, from 0 to 1. It does not get less when the runner goes back.</summary>
    public float WayDone { get; private set; }

    protected override void OnStart()
    {
        _runner = Runner.GetScript<Runner>()!;
        _ground = this.Need<Ground>();
        _start = Runner.Get<Transform2D>().Value.X;
        foreach (var coin in World.AllScripts<Coin>())
        {
            _all++;
            coin.Entity.Connect((Entity _, in Coin.Taken taken) => Count(taken.Place));
        }
        foreach (var door in World.AllScripts<Door>())
            door.Entity.Connect((Entity _, in Door.Reached _) => Send(new Finished(_taken, _all, _time)));
        ShowCoins();
    }

    protected override void OnUpdate(float delta)
    {
        if (Input.Actions["again"].JustPressed) StartAgain();
        // The clock waits for the first step.
        _isRunning |= _runner.Wanted != 0 || !_runner.Body.IsOnFloor;
        if (_isRunning && !_runner.IsDone) _time += delta;
        ShowTime();
        var end = (_ground.Cells.X + _ground.Cells.Width) * _ground.TileSize;
        WayDone = Math.Clamp((Runner.Get<Transform2D>().Value.X - _start) / (end - _start), WayDone, 1);
    }

    /// <summary>Everything goes back to its beginning: what the button on the card calls too, by a connection in the scene.</summary>
    [Connectable]
    public void StartAgain()
    {
        (_time, _taken, _isRunning, WayDone) = (0, 0, false, 0);
        ShowCoins();
        foreach (var script in World.AllScripts<Script>())
            if (script is IStartsAgain thing) thing.StartAgain();
    }

    /// <summary>Minutes, seconds and tenths of a second.</summary>
    public static string InWords(float seconds) => TimeSpan.FromSeconds(seconds).ToString(@"m\:ss\.f");

    private void Count(Vector2 place)
    {
        _taken++;
        ShowCoins();
        Send(new CoinTaken(place));
    }

    private void ShowCoins() => CoinsText.Entity.SetUiText($"{_taken} / {_all}");

    private void ShowTime()
    {
        // The words are made anew only when there is something new to read.
        var tenths = (int)(_time * TenthsInASecond);
        if (tenths == _shownTenths) return;
        _shownTenths = tenths;
        TimeText.Entity.SetUiText(InWords(_time));
    }
}
