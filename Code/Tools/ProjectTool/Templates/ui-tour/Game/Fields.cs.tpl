namespace {{Namespace}};

using Fluxion.Plugins.UI;

/// <summary>Shows what is in the fields of the page. In the scene, each field is connected to a method here.</summary>
public sealed class Fields : Script
{
    /// <summary>The field for a text.</summary>
    public Component<LineEdit> Words;
    /// <summary>The check box for capital letters.</summary>
    public Component<CheckBox> Capitals;
    /// <summary>Where the text is shown.</summary>
    public Component<Label> Shown;
    /// <summary>The bar that follows the slider.</summary>
    public Component<ProgressBar> Bar;

    /// <summary>Shows the text, in capital letters where the box is checked.</summary>
    [Connectable]
    public void ShowWords()
    {
        var words = Words.Entity.UiText();
        Shown.Entity.SetUiText(Capitals.Value.Checked ? words.ToUpper() : words);
    }

    /// <summary>Fills the bar as far as the slider says.</summary>
    [Connectable]
    public void ShowAmount(float amount) => Bar.Value.Value = amount;
}
