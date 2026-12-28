using Fluxion.Gui;

namespace {{Namespace}};

/// <summary>A basket with a menu to fill it, a button with a tip, and a popup that asks before it is emptied.</summary>
public sealed class MenusPage : IPage
{
    private const float BasketHeight = 120;
    private static readonly string[] Fruits = ["Apple", "Pear", "Plum"];

    private readonly List<string> _basket = ["Apple", "Plum"];

    public string Title => "Menus and popups";

    public void Draw()
    {
        Gui.TextWrapped("What is in a menu or a popup runs only while it is open. Rest on the button to see its tip.");

        if (Gui.BeginChild("Basket", new(0, BasketHeight), border: true, GuiWindowFlags.MenuBar))
        {
            if (Gui.BeginMenuBar())
            {
                if (Gui.BeginMenu("Add"))
                {
                    foreach (var fruit in Fruits)
                        if (Gui.MenuItem(fruit)) _basket.Add(fruit);
                    Gui.EndMenu();
                }
                Gui.EndMenuBar();
            }
            Gui.TextWrapped(_basket.Count == 0 ? "The basket is empty." : string.Join(", ", _basket));
        }
        Gui.EndChild();

        if (Gui.Button("Empty the basket")) Gui.OpenPopup("Ask first");
        Gui.SetItemTooltip("Takes everything out, once you have said yes.");
        if (Gui.BeginPopup("Ask first"))
        {
            Gui.Text("Take everything out?");
            if (Gui.Selectable("Yes")) _basket.Clear();
            Gui.Selectable("No");
            Gui.EndPopup();
        }
    }
}
