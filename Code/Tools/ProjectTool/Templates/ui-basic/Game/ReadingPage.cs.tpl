namespace {{Namespace}};

using System.ComponentModel;
using Fluxion.Core.Graphics;
using Fluxion.Plugins.UI;

/// <summary>Shows a page as the controls of the screen say. In the scene, the slider, the check box and the button are connected to
/// the methods here.</summary>
public sealed class ReadingPage : Script
{
    /// <summary>The slider of the text's size.</summary>
    [Category("Controls")] public Component<Slider> Size;
    /// <summary>The text over the slider.</summary>
    [Category("Controls")] public Component<Label> SizeLabel;
    /// <summary>The check box for dark paper.</summary>
    [Category("Controls")] public Component<CheckBox> Dark;
    /// <summary>The page.</summary>
    [Category("Page")] public Component<ThemeOverride> Paper;
    /// <summary>The text on the page.</summary>
    [Category("Page")] public Component<ThemeOverride> Excerpt;
    [Category("Colours")] public Color LightPaper = Color.Hex(0xFFF9ED);
    [Category("Colours")] public Color LightInk = Color.Hex(0x283642);
    [Category("Colours")] public Color DarkPaper = Color.Hex(0x0C1722);
    [Category("Colours")] public Color DarkInk = Color.Hex(0xDAEDEA);

    private float _initialSize;
    private bool _initialDark;

    protected override void OnStart()
    {
        // Take defaults from the scene so the editor and Reset stay in sync.
        _initialSize = Size.Value.Value;
        _initialDark = Dark.Value.Checked;
        Reset();
    }

    /// <summary>Puts the controls back to what the scene has.</summary>
    [Connectable]
    public void Reset()
    {
        Size.Value.Value = _initialSize;
        Dark.Value.Checked = _initialDark;
        ShowSize(_initialSize);
        ShowDark(_initialDark);
    }

    /// <summary>Shows the text at a size in pixels.</summary>
    [Connectable]
    public void ShowSize(float size)
    {
        Excerpt.Value.FontSize = (ushort)size;
        SizeLabel.Entity.SetUiText($"Text size    {size:N0} px");
    }

    /// <summary>Shows the page on dark or on light paper.</summary>
    [Connectable]
    public void ShowDark(bool dark)
    {
        Paper.Value.Background = dark ? DarkPaper : LightPaper;
        Excerpt.Value.FontColor = dark ? DarkInk : LightInk;
    }
}
