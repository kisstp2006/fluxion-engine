namespace {{Namespace}};

using Fluxion.Plugins.UI;

/// <summary>Shows one page at a time. In the scene, each button of the menu is connected to <see cref="Show"/>, and the connection
/// names the page: for one page more, copy a button and name another page there.</summary>
public sealed class PageMenu : Script
{
    /// <summary>The page that is open at first. The others are switched off in the scene.</summary>
    public Entity OpenPage;
    /// <summary>The button of that page.</summary>
    public Component<Button> OpenButton;

    /// <summary>Opens a page in place of the one that is open, and marks its button.</summary>
    [Connectable]
    public void Show(Entity page, Entity button)
    {
        OpenPage.Enabled = false;
        OpenButton.Value.Checked = false;
        OpenPage = page;
        OpenButton = button.Get<Button>();
        OpenPage.Enabled = true;
        OpenButton.Value.Checked = true;
    }
}
