using Fluxion.Gui;

namespace {{Namespace}};

/// <summary>Things beside each other: on one line, in columns and as a group.</summary>
public sealed class PlacingPage : IPage
{
    private const int Loudest = 10;

    private int _level = 1;
    private int _volume = 5;
    private bool _music = true, _sounds = true, _fullScreen, _subtitles;

    public string Title => "Placing things";

    public void Draw()
    {
        Gui.TextWrapped("Each thing goes below the last one, unless you say otherwise.");

        Gui.SeparatorText("Same line");
        Gui.RadioButton("Easy", ref _level, 0);
        Gui.SameLine();
        Gui.RadioButton("Normal", ref _level, 1);
        Gui.SameLine();
        Gui.RadioButton("Hard", ref _level, 2);

        Gui.SeparatorText("Columns");
        if (Gui.BeginTable("Options", 2))
        {
            Gui.TableNextColumn();
            Gui.Checkbox("Music", ref _music);
            Gui.Checkbox("Sounds", ref _sounds);
            Gui.TableNextColumn();
            Gui.Checkbox("Full screen", ref _fullScreen);
            Gui.Checkbox("Subtitles", ref _subtitles);
            Gui.EndTable();
        }

        Gui.SeparatorText("Groups");
        Gui.BeginGroup();
        if (Gui.Button("Louder") && _volume < Loudest) _volume++;
        if (Gui.Button("Quieter") && _volume > 0) _volume--;
        Gui.EndGroup();
        Gui.SameLine();
        Gui.Text($"Volume: {_volume} of {Loudest}. The two buttons are a group, which is placed as one thing.");
    }
}
