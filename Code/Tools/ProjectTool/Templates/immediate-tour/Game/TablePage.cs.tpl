using Fluxion.Gui;

namespace {{Namespace}};

/// <summary>The same animals in a table and in a tree. Choose one in either.</summary>
public sealed class TablePage : IPage
{
    private readonly record struct Animal(string Name, string Home, int Legs);

    private static readonly Animal[] Animals = [new("Fox", "Forest", 4), new("Owl", "Forest", 2), new("Beetle", "Meadow", 6)];
    private static readonly ILookup<string, Animal> ByHome = Animals.ToLookup(animal => animal.Home);

    private Animal _chosen = Animals[0];

    public string Title => "Table and tree";

    public void Draw()
    {
        Gui.TextWrapped("A table is filled cell by cell. What is in a branch of a tree runs only while the branch is open.");

        if (Gui.BeginTable("Animals", 3, GuiTableFlags.Borders | GuiTableFlags.RowBg))
        {
            Gui.TableSetupColumn("Name");
            Gui.TableSetupColumn("Home");
            Gui.TableSetupColumn("Legs");
            Gui.TableHeadersRow();
            foreach (var animal in Animals)
            {
                Gui.TableNextColumn();
                if (Gui.Selectable(animal.Name, animal == _chosen)) _chosen = animal;
                Gui.TableNextColumn();
                Gui.Text(animal.Home);
                Gui.TableNextColumn();
                Gui.Text($"{animal.Legs}");
            }
            Gui.EndTable();
        }

        foreach (var home in ByHome)
        {
            if (!Gui.TreeNodeEx(home.Key, GuiTreeNodeFlags.DefaultOpen)) continue;
            foreach (var animal in home)
                if (Gui.Selectable(animal.Name, animal == _chosen)) _chosen = animal;
            Gui.TreePop();
        }
    }
}
