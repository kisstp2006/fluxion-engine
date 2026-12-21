using Fluxion.Core.Graphics;
using Fluxion.Plugins.UI;

namespace {{Namespace}};

public sealed class MainState : GameState
{
    private Entity _preview, _excerpt, _size, _label, _dark;

    protected override void OnActivated()
    {
        Application.Window?.SetSizeLimits(540, 520);
        var screen = LoadScene(Application.MainScene!)[0];
        _preview = screen.FindDescendant("Preview");
        _excerpt = screen.FindDescendant("Excerpt");
        _size = screen.FindDescendant("Size");
        _label = screen.FindDescendant("SizeLabel");
        _dark = screen.FindDescendant("Dark");

        // Take defaults from the scene so the editor and Reset stay in sync.
        var initialSize = _size.Get<Slider>().Value.Value;
        var initialDark = _dark.Get<CheckBox>().Value.Checked;
        _size.Connect((Entity _, in UiValueChanged _) => Refresh());
        _dark.Connect((Entity _, in UiToggled _) => Refresh());
        screen.FindDescendant("Reset").Connect((Entity _, in UiPressed _) =>
        {
            _size.Get<Slider>().Value.Value = initialSize;
            _dark.Get<CheckBox>().Value.Checked = initialDark;
            Refresh();
        });
        Refresh();
    }

    private void Refresh()
    {
        var dark = _dark.Get<CheckBox>().Value.Checked;
        var size = (ushort)_size.Get<Slider>().Value.Value;
        _label.SetUiText($"Text size    {size} px");
        _preview.Get<ThemeOverride>().Value.Background = Color.Hex(dark ? 0x0C1722u : 0xFFF9EDu);
        ref var text = ref _excerpt.Get<ThemeOverride>().Value;
        text.FontSize = size;
        text.FontColor = Color.Hex(dark ? 0xDAEDEAu : 0x283642u);
    }
}
