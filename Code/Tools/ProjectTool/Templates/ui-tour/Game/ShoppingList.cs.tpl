namespace {{Namespace}};

using Fluxion.Plugins.UI;

/// <summary>Adds rows to a list, each a copy of one scene. In the scene, the field and the button are connected to <see cref="Add"/>.
/// A row takes itself away: that is a connection in the scene of the row.</summary>
public sealed class ShoppingList : Script
{
    /// <summary>The scene that a row is a copy of.</summary>
    [AssetFilter(".json")] public AssetId Row;
    /// <summary>What the rows are in.</summary>
    public Entity Rows;
    /// <summary>The field for the text of a new row.</summary>
    public Component<LineEdit> NewItem;

    /// <summary>Puts a row with the text of the field at the top of the list, and empties the field.</summary>
    [Connectable]
    public void Add()
    {
        var text = NewItem.Entity.UiText().Trim();
        if (text.Length == 0) return;
        var row = Application.State!.Spawn(Row.ToString(), Rows);
        row.SetUiText(text);
        row.SiblingIndex = 0;
        NewItem.Entity.SetUiText("");
    }
}
