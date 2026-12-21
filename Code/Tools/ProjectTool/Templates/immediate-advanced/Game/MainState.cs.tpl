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
        Application.Window?.SetSizeLimits(620, 510);
        Application.Plugins.Service<ToolInterface>().Draw += Draw;
    }

    protected override void OnDeactivated() => Application.Plugins.Service<ToolInterface>().Draw -= Draw;

    private GuiFont? _heading;
    private Quote _quote = new();
    private string? _copied;

    private void Draw()
    {
        _heading ??= Im.GetCurrentContext()!.FontAtlas.AddFontDefault(28);
        var display = Im.GetIO().DisplaySize;
        var top = Pack(16, 40, 50);
        var bottom = Pack(10, 15, 29);
        Im.GetBackgroundDrawList().AddRectFilledMultiColor(Vector2.Zero, display, top, top, bottom, bottom);
        var size = new Vector2(540, 406);
        Im.SetNextWindowPos((Im.GetIO().DisplaySize - size) / 2);
        Im.SetNextWindowSize(size);
        Im.PushStyleVar(GuiStyleVar.WindowPadding, new Vector2(24));
        Im.PushStyleVar(GuiStyleVar.WindowRounding, 14);
        Im.PushStyleVar(GuiStyleVar.FrameRounding, 8);
        var colors = Im.GetStyle().Colors;
        colors[(int)GuiCol.WindowBg] = FromBytes(20, 32, 48);
        colors[(int)GuiCol.Border] = FromBytes(49, 72, 86);
        colors[(int)GuiCol.Button] = colors[(int)GuiCol.FrameBg] = FromBytes(38, 55, 75);
        colors[(int)GuiCol.ButtonHovered] = FromBytes(52, 83, 101);
        colors[(int)GuiCol.ButtonActive] = FromBytes(26, 96, 93);
        colors[(int)GuiCol.SliderGrab] = FromBytes(100, 222, 197);
        Im.PushStyleVar(GuiStyleVar.FramePadding, new Vector2(10, 7));
        Im.PushStyleVar(GuiStyleVar.ItemSpacing, new Vector2(10, 12));
        if (Im.Begin("Quote", GuiWindowFlags.NoTitleBar | GuiWindowFlags.NoResize |
                              GuiWindowFlags.NoMove | GuiWindowFlags.NoSavedSettings))
        {
            Heading("Project estimate");
            Im.TextColored(FromBytes(161, 185, 210), "Enter your hours and rate to prepare a quote.");
            Im.Separator();
            Im.SetNextItemWidth(310);
            Im.InputInt("Hours", ref _quote.Hours);
            Im.SetNextItemWidth(310);
            Im.InputInt("Hourly rate (USD)", ref _quote.Rate, 5);
            Im.SetNextItemWidth(310);
            Im.SliderInt("Discount (%)", ref _quote.Discount, 0, 100);
            _quote.Validate();

            Im.TextUnformatted($"Subtotal     ${_quote.Subtotal:N2}");
            Im.TextColored(FromBytes(128, 222, 209), $"Savings     ${_quote.Savings:N2}");
            Im.Separator();
            Heading($"Total     ${_quote.Total:N2}");
            Im.PushStyleColor(GuiCol.Button, FromBytes(24, 112, 103));
            if (Im.Button("Copy quote", new(150, 40)))
            {
                Im.SetClipboardText(_quote.Summary);
                _copied = _quote.Summary;
            }
            Im.PopStyleColor();
            Im.SameLine();
            if (Im.Button("Reset", new(110, 40)))
            {
                _quote = new Quote();
                _copied = null;
            }
            if (_copied == _quote.Summary)
            {
                Im.SameLine();
                Im.AlignTextToFramePadding();
                Im.TextColored(FromBytes(108, 236, 201), "Copied");
            }
        }
        Im.End();
        Im.PopStyleVar(5);
    }

    private void Heading(string text)
    {
        Im.PushFont(Im.GetFrameCount() > 1 ? _heading : null, 28);
        Im.TextUnformatted(text);
        Im.PopFont();
    }
}
