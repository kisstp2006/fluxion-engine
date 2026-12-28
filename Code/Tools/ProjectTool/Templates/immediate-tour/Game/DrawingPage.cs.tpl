using Fluxion.Gui;

namespace {{Namespace}};

/// <summary>A wave drawn by hand, with a dot that runs along it.</summary>
public sealed class DrawingPage : IPage
{
    private const float LineThickness = 3, DotRadius = 7, PointsPerSecond = 40;
    // How far the wave goes up and down, as a share of the height there is.
    private const float Swing = 0.4f;
    private static readonly Vector2 BesideTheAxis = new(8, 0);
    private static readonly uint AxisColor = GuiColor.Pack(120, 130, 145), WaveColor = GuiColor.Pack(90, 180, 250);

    private readonly Vector2[] _points = new Vector2[200];
    private float _waves = 2;

    public string Title => "Drawing by hand";

    public void Draw()
    {
        Gui.TextWrapped("A draw list takes lines, circles and texts at places of the screen. Dummy keeps a place free for them.");
        Gui.SliderFloat("Waves", ref _waves, 0.5f, 6, "%.1f");

        var corner = Gui.GetCursorScreenPos();
        var size = Gui.GetContentRegionAvail();
        Gui.Dummy(size);

        for (var at = 0; at < _points.Length; at++)
        {
            var across = at / (_points.Length - 1f);
            // The screen counts from its top down, so what is high is taken away.
            var down = 0.5f - Swing * MathF.Sin(across * _waves * MathF.Tau);
            _points[at] = corner + size * new Vector2(across, down);
        }

        var middle = corner + new Vector2(0, size.Y / 2);
        var list = Gui.GetWindowDrawList();
        list.AddLine(corner, corner + new Vector2(0, size.Y), AxisColor);
        list.AddLine(middle, middle + new Vector2(size.X, 0), AxisColor);
        list.AddText(corner + BesideTheAxis, AxisColor, "Height");
        list.AddPolyline(_points, WaveColor, GuiDrawFlags.None, LineThickness);
        list.AddCircleFilled(_points[(int)(Gui.GetTime() * PointsPerSecond) % _points.Length], DotRadius, GuiColor.White);
    }
}
