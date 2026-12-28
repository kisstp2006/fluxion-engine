namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.UI;

/// <summary>The row on the screen with the slider: it moves what the stand that is looked at gives into the player's hand, and is away where
/// there is nothing. In the scene, the slider is connected to <see cref="Move"/>.</summary>
public sealed class Slides : Script
{
    public Component<Slider> Slider;
    /// <summary>The words that say what is moved, and what it is now.</summary>
    public Component<Label> Name, Number;
    /// <summary>How long the actions less and more take from one end to the other.</summary>
    [Range(0.2, 20), Unit("s")] public float Seconds = 2.5f;

    private TourCamera? _tour;
    private ValueByHand? _hand;
    private float _at, _shown;

    protected override void OnStart()
    {
        _tour = World.FindScript<TourCamera>();
        Entity.Get<Control>().Value.Visible = false;
    }

    protected override void OnUpdate(float delta)
    {
        var hand = _tour?.Seen?.Entity.GetScript<ValueByHand>();
        if (hand != _hand && (hand is null || hand.Described is not null)) Take(hand);
        if (_hand is null) return;
        ref var slider = ref Slider.Value;
        var way = Input.Actions["more"].Strength - Input.Actions["less"].Strength;
        if (way == 0) _at = _hand.Now;
        else Move(_at = Math.Clamp(_at + way * (slider.Max - slider.Min) * delta / Seconds, slider.Min, slider.Max));
        slider.Value = _hand.Now;
        if (_shown != slider.Value) Number.Entity.SetUiText($"{_shown = slider.Value:0.##} {_hand.Described?.Hints.Get<UnitAttribute>()?.Unit}");
    }

    [Connectable]
    public void Move(float value)
    {
        var step = Slider.Value.Step;
        _hand?.Give(step > 0 ? MathF.Round(value / step) * step : value);
    }

    private void Take(ValueByHand? hand)
    {
        _hand = hand;
        Entity.Get<Control>().Value.Visible = hand is not null;
        if (hand?.Described is not { } value) return;
        var range = value.Hints.Get<RangeAttribute>() ?? new RangeAttribute(0, 1);
        ref var slider = ref Slider.Value;
        (slider.Min, slider.Max, slider.Step) = ((float)range.Minimum, (float)range.Maximum, (float)range.Step);
        _shown = float.NaN;
        Name.Entity.SetUiText(value.Hints.Get<DisplayNameAttribute>()?.DisplayName ?? value.Name);
    }
}
