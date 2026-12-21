// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using FluxionGui = Fluxion.Gui.Gui;

namespace Fluxion.Plugins.ImmediateUI.Scripting;

/// <summary>
/// The tool interface's immediate-mode calls for scripts of other languages, a graph's above all: drawn over the game
/// in the frame the tool interface has open while the world updates, after its own windows. Frames keep coming while a
/// script draws; until one is open a call draws nothing and gives what it was given. A window begun is ended by
/// <see cref="End"/>, and one a script leaves open is ended before the frame is drawn. C# draws with Fluxion GUI
/// itself, through <see cref="ToolInterface.Draw"/>.
/// <code>
/// if (Gui.Begin("Score")) Gui.Text("Coins: 3");
/// Gui.End();
/// </code>
/// </summary>
[ScriptApi]
public static class Gui
{
    /// <summary>How many labels are kept as strings, which Fluxion GUI takes, before they are made again.</summary>
    private const int MostLabels = 1024;

    private static readonly Dictionary<string, string> Labels = [];
    private static readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> LabelsByText = Labels.GetAlternateLookup<ReadOnlySpan<char>>();
    private static int _open;

    /// <summary>Begins a window titled <paramref name="title"/>, whose widgets follow: whether its insides are shown.
    /// End it with <see cref="End"/> either way.</summary>
    public static bool Begin(ReadOnlySpan<char> title)
    {
        if (!Drawing()) return false;
        _open++;
        return FluxionGui.Begin(Label(title));
    }

    /// <summary>Ends the window begun last.</summary>
    public static void End()
    {
        if (_open == 0 || !Drawing()) return;
        _open--;
        FluxionGui.End();
    }

    /// <summary>A line of text.</summary>
    public static void Text(ReadOnlySpan<char> text)
    {
        if (Drawing()) FluxionGui.TextUnformatted(text);
    }

    /// <summary>A button: whether it was pressed this frame.</summary>
    public static bool Button(ReadOnlySpan<char> label) => Drawing() && FluxionGui.Button(Label(label));

    /// <summary>A box ticked by <paramref name="value"/>: what it is after this frame's click.</summary>
    public static bool Checkbox(ReadOnlySpan<char> label, bool value)
    {
        if (Drawing()) FluxionGui.Checkbox(Label(label), ref value);
        return value;
    }

    /// <summary>A slider of <paramref name="value"/> from <paramref name="min"/> to <paramref name="max"/>: what it is
    /// after this frame's drag.</summary>
    public static float Slider(ReadOnlySpan<char> label, float value, float min = 0, float max = 1)
    {
        if (Drawing()) FluxionGui.SliderFloat(Label(label), ref value, min, max);
        return value;
    }

    /// <summary>The next widget on the line of the last.</summary>
    public static void SameLine()
    {
        if (Drawing()) FluxionGui.SameLine();
    }

    /// <summary>A line across the window.</summary>
    public static void Separator()
    {
        if (Drawing()) FluxionGui.Separator();
    }

    /// <summary>Ends what a script began and did not end: before the frame is drawn.</summary>
    internal static void EndLeftOpen()
    {
        for (; _open > 0; _open--) FluxionGui.End();
    }

    private static bool Drawing() => ToolInterface.Running is { } tools && tools.ScriptDraws();

    /// <summary>The label as the string Fluxion GUI takes, made once for each text a script gives.</summary>
    private static string Label(ReadOnlySpan<char> text)
    {
        if (LabelsByText.TryGetValue(text, out var label)) return label;
        if (Labels.Count >= MostLabels) Labels.Clear();
        label = new string(text);
        Labels[label] = label;
        return label;
    }
}
