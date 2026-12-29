namespace {{Namespace}};

using Fluxion.Plugins.Timeline;

/// <summary>Has the stars below it come out one after another. The timeline tells it when: its event track has a mark called "night", and one called
/// "day" that takes them in again.</summary>
public sealed class Stars : Script, IHears<TimelinePlayer.MarkReached>
{
    /// <summary>How long it is from one star to the next.</summary>
    [Range(0, 2), Unit("s")] public float BetweenStars = 0.15f;

    private bool _isNight;
    private float _sinceMark;

    public void OnMessage(in TimelinePlayer.MarkReached mark)
    {
        _isNight = mark.Is("night");
        _sinceMark = 0;
    }

    protected override void OnUpdate(float delta)
    {
        _sinceMark += delta;
        var comesAt = 0f;
        foreach (var star in Entity.Children)
        {
            star.Enabled = _isNight && _sinceMark >= comesAt;
            comesAt += BetweenStars;
        }
    }
}
