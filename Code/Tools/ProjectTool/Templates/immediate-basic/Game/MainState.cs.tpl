using Key = Fluxion.Platform.Key;
using System.Numerics;
using Fluxion.Gui;
using Fluxion.Plugins.ImmediateUI;
using Im = Fluxion.Gui.Gui;
using static Fluxion.Gui.GuiColor;

namespace {{Namespace}};

public sealed class MainState : GameState
{
    protected override void OnActivated()
    {
        if (Application.MainScene is { } scene) LoadScene(scene);
        Application.Window?.SetSizeLimits(440, 320);
        Application.Plugins.Service<ToolInterface>().Draw += Draw;
    }

    protected override void OnDeactivated() => Application.Plugins.Service<ToolInterface>().Draw -= Draw;

    private const int Minimum = 1, Maximum = 999;
    private int _count = Minimum;
    private GuiFont? _digits;

    protected override void ProcessInput()
    {
        var keyboard = Application.Input.Keyboard;
        if (keyboard.JustPressed(Key.Left) && _count > Minimum) _count--;
        if (keyboard.JustPressed(Key.Right) && _count < Maximum) _count++;
    }

    private void Draw()
    {
        // The value lives in the state. Submit the controls afresh on every frame.
        _digits ??= Im.GetCurrentContext()!.FontAtlas.AddFontDefault(60);
        var display = Im.GetIO().DisplaySize;
        var top = Pack(36, 33, 65);
        var bottom = Pack(14, 19, 34);
        Im.GetBackgroundDrawList().AddRectFilledMultiColor(Vector2.Zero, display, top, top, bottom, bottom);

        var size = new Vector2(384, 260);
        Im.SetNextWindowPos((Im.GetIO().DisplaySize - size) / 2);
        Im.SetNextWindowSize(size);
        Im.PushStyleVar(GuiStyleVar.WindowPadding, new Vector2(24));
        Im.PushStyleVar(GuiStyleVar.WindowRounding, 14);
        Im.PushStyleVar(GuiStyleVar.FrameRounding, 10);
        Im.PushStyleColor(GuiCol.WindowBg, FromBytes(30, 34, 55));
        Im.PushStyleColor(GuiCol.Border, FromBytes(65, 68, 96));
        Im.PushStyleColor(GuiCol.Button, FromBytes(54, 59, 88));
        Im.PushStyleColor(GuiCol.ButtonHovered, FromBytes(94, 91, 150));
        Im.PushStyleColor(GuiCol.ButtonActive, FromBytes(72, 65, 133));
        if (Im.Begin("Counter", GuiWindowFlags.NoTitleBar | GuiWindowFlags.NoMove |
                                GuiWindowFlags.NoResize | GuiWindowFlags.NoSavedSettings))
        {
            Im.TextColored(FromBytes(189, 181, 255), "Q U A N T I T Y");
            Im.PushFont(Im.GetFrameCount() > 1 ? _digits : null, 60);
            var text = _count.ToString();
            Im.SetCursorPos(new((size.X - Im.CalcTextSize(text).X) / 2, 55));
            Im.TextUnformatted(text);
            Im.PopFont();

            Im.SetCursorPos(new(24, 146));
            var button = new Vector2(106, 42);
            Im.BeginDisabled(_count <= Minimum);
            if (Im.Button("-1", button)) _count--;
            Im.EndDisabled();
            Im.SameLine();
            if (Im.Button("Reset", button)) _count = Minimum;
            Im.SameLine();
            Im.PushStyleColor(GuiCol.Button, FromBytes(109, 87, 203));
            Im.BeginDisabled(_count >= Maximum);
            if (Im.Button("+1", button)) _count++;
            Im.EndDisabled();
            Im.PopStyleColor();
            const string hint = "Use the left and right arrow keys";
            Im.SetCursorPos(new((size.X - Im.CalcTextSize(hint).X) / 2, 212));
            Im.TextColored(FromBytes(169, 178, 205), hint);
        }
        Im.End();
        Im.PopStyleColor(5);
        Im.PopStyleVar(3);
    }
}
