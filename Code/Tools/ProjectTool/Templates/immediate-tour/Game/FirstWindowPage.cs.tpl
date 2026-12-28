using Fluxion.Gui;

namespace {{Namespace}};

/// <summary>A window of its own, with a text, two buttons and a number that they change.</summary>
public sealed class FirstWindowPage : IPage
{
    private int _coins;

    public string Title => "First window";

    public void Draw()
    {
        Gui.TextWrapped("Draw, in the file below, runs once in each frame and says all there is to see. A button gives true in the " +
            "frame it is clicked, so there is nothing to connect: what it does stands right beside it.");

        Gui.SetNextWindowPos(Gui.GetCursorScreenPos() + new Vector2(20, 20), GuiCond.Appearing);
        if (Gui.Begin("My first window", GuiWindowFlags.AlwaysAutoResize))
        {
            Gui.Text("Hello! Drag me by my title.");
            Gui.Text($"Coins: {_coins}");
            if (Gui.Button("Take a coin")) _coins++;
            Gui.SameLine();
            if (Gui.Button("Give all back")) _coins = 0;
        }
        Gui.End();
    }
}
