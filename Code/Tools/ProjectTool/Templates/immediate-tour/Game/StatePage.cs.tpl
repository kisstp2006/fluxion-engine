using Fluxion.Gui;

namespace {{Namespace}};

/// <summary>Values that stand in fields of this class, each with something to change it by.</summary>
public sealed class StatePage : IPage
{
    private const string FirstName = "Robin";
    private const float FirstSpeed = 4;
    private static readonly string[] Animals = ["Fox", "Owl", "Beetle"];

    private string _name = FirstName;
    private int _animal;
    private float _speed = FirstSpeed;
    private bool _canFly;
    private Vector4 _color = new(1, 0.7f, 0.3f, 1);

    public string Title => "Your state";

    public void Draw()
    {
        Gui.TextWrapped("The values are yours: ordinary fields, which each line shows and changes.");

        Gui.InputText("Name", ref _name);
        Gui.Combo("Animal", ref _animal, Animals);
        Gui.SliderFloat("Speed", ref _speed, 0, 10, "%.1f m/s");
        Gui.Checkbox("Can fly", ref _canFly);
        Gui.ColorEdit3("Color", ref _color);
        Gui.TextColored(_color, $"{_name} the {Animals[_animal]} {(_canFly ? "flies" : "walks")} at {_speed:0.0} m/s.");

        Gui.Separator();
        Gui.TextWrapped("One Reset is for the speed, one for the name: what follows ## tells them apart and is not shown.");
        if (Gui.Button("Reset##Speed")) _speed = FirstSpeed;
        Gui.SameLine();
        if (Gui.Button("Reset##Name")) _name = FirstName;
    }
}
