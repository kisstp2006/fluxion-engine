namespace {{Namespace}};

using Fluxion.Plugins.UI;

/// <summary>Changes the look of the whole window. A control gives its theme to all that is in it, so the one at the top is enough.</summary>
public sealed class ThemeSwitch : Script
{
    /// <summary>The file with the light look.</summary>
    [AssetFilter(".json")] public AssetId Light;
    /// <summary>The file with the dark look.</summary>
    [AssetFilter(".json")] public AssetId Dark;

    /// <summary>Takes the dark theme, or the light one.</summary>
    [Connectable]
    public void ShowDark(bool dark)
    {
        var top = Entity;
        while (!top.Parent.IsNone) top = top.Parent;
        top.SetUiTheme((dark ? Dark : Light).ToString());
    }
}
