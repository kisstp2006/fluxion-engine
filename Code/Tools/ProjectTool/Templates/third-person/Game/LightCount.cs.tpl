namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Plugins.UI;

/// <summary>The number on top of the screen: how many of the lost lights were found. What there is to do now is said by the
/// <see cref="Hints"/> beside it.</summary>
public sealed class LightCount : Script
{
    /// <summary>What the number is written on.</summary>
    public Component<Label> Number;
    /// <summary>What the number lies in, which jumps a little when it changes.</summary>
    public Component<Control> Pill;

    /// <summary>What there is to do. {0} is how many lights there are.</summary>
    [Category("Texts")] public string TaskText = "{0} lights are lost on this island. Bring them back to the tower!";
    /// <summary>What is said after the first light.</summary>
    [Category("Texts")] public string CarryText = "Your lights follow you. Take them to the foot of the tower.";
    /// <summary>What is said when the tower got one. {0} is how many it has, and {1} how many there are.</summary>
    [Category("Texts")] public string GotText = "The tower has {0} of {1}.";
    /// <summary>What is said after the last light.</summary>
    [Category("Texts")] public string LastText = "You found them all! Now to the tower.";

    private const float Jump = 0.28f, JumpEnds = 7;

    private int _all;
    private float _jump;

    protected override void OnStart()
    {
        _all = World.AllScripts<LostLight>().Count;
        Write(0);
        Say(string.Format(TaskText, _all), isNext: true);
    }

    /// <summary>In the scene, this is connected to the figure.</summary>
    [Connectable]
    public void ShowFound(int found)
    {
        Write(found);
        _jump = 1;
        if (found == _all) Say(LastText);
        else if (found == 1) Say(CarryText);
    }

    /// <summary>In the scene, this is connected to the tower.</summary>
    [Connectable]
    public void ShowBrought(int count)
    {
        if (count < _all) Say(string.Format(GotText, count, _all));
    }

    /// <summary>Whether it is there at all: the card needs its place.</summary>
    [Connectable]
    public void Appear(bool isThere) => Pill.Value.Visible = isThere;

    protected override void OnUpdate(float delta)
    {
        _jump *= 1 - Smooth.Share(JumpEnds, delta);
        Pill.Value.Scale = 1 + Jump * _jump;
    }

    private void Write(int found) => Number.Entity.SetUiText($"{found} / {_all}");

    private void Say(string text, bool isNext = false) => Entity.GetScript<Hints>()?.Say(text, isNext);
}
