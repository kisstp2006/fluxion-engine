using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Counts the points. Each hit makes the chain longer, and with a long chain a critter counts several times. Who does not hit for a while, or is hurt,
/// loses the chain.</summary>
public sealed class Score : Script, IStartsAgain
{
    /// <summary>Critters count so many times more from now on.</summary>
    [Message] public readonly record struct Raised(int Times);

    /// <summary>Shows the points.</summary>
    public Component<Label> PointsText;
    /// <summary>Shows how many times a critter counts.</summary>
    public Component<Label> TimesText;
    /// <summary>Shows how long there is still time for the next hit.</summary>
    public Component<ProgressBar> TimeLeft;
    /// <summary>Shows over a critter what it brought.</summary>
    [PointsAt(typeof(Pool))] public Entity Numbers;
    /// <summary>How long one may take from hit to hit.</summary>
    [Unit("s"), Range(0.1, 20)] public float ChainTime = 2;
    /// <summary>After how many hits critters count once more.</summary>
    [Range(1, 100)] public int HitsForMore = 12;
    /// <summary>How many times they count at most.</summary>
    [Range(1, 100)] public int MostTimes = 9;

    private Pool _numbers = null!;
    private Life _life = null!;
    private float _left;
    private int _hits;

    public int Points { get; private set; }
    public int Times => Math.Min(1 + _hits / HitsForMore, MostTimes);

    protected override void OnStart()
    {
        (_numbers, _life) = (Numbers.GetScript<Pool>()!, this.Need<Machine>().Entity.GetScript<Life>()!);
        StartAgain();
    }

    public void StartAgain()
    {
        Points = 0;
        Show();
        Break();
    }

    /// <summary>What a shot that hits calls, by a connection in the scene.</summary>
    [Connectable]
    public void CountHit()
    {
        // What still flies when the machine breaks counts no more.
        if (_life.IsOver) return;
        var before = Times;
        (_hits, _left) = (_hits + 1, ChainTime);
        TimeLeft.Entity.SetUiVisible(true);
        if (Times == before) return;
        ShowTimes();
        Send(new Raised(Times));
    }

    /// <summary>What a critter that falls apart calls.</summary>
    [Connectable]
    public void CountPoints(int points, Vector2 at)
    {
        if (_life.IsOver) return;
        Points += points * Times;
        Show();
        _numbers.Place(at).SetText($"{points * Times}");
    }

    /// <summary>The chain is lost: what happens too when the machine is hurt.</summary>
    [Connectable]
    public void Break()
    {
        (_hits, _left) = (0, 0);
        TimeLeft.Entity.SetUiVisible(false);
        ShowTimes();
    }

    protected override void OnUpdate(float delta)
    {
        if (_left <= 0) return;
        _left -= delta;
        TimeLeft.Value.Value = _left / ChainTime * TimeLeft.Value.Max;
        if (_left <= 0) Break();
    }

    private void Show() => PointsText.Entity.SetUiText($"{Points:N0}");

    private void ShowTimes() => TimesText.Entity.SetUiText(Times > 1 ? $"× {Times}" : "");
}
