using Fluxion.Gui;
using Fluxion.Plugins.ImmediateUI;

namespace {{Namespace}};

/// <summary>Fills the game with a list of pages, the page that is open, and below it the file that draws it.</summary>
public sealed class TourWindow : Script
{
    private const GuiWindowFlags FillsTheGame = GuiWindowFlags.NoDecoration | GuiWindowFlags.NoMove |
        GuiWindowFlags.NoScrollWithMouse | GuiWindowFlags.NoSavedSettings | GuiWindowFlags.NoBringToFrontOnFocus;

    /// <summary>How wide the list of pages is.</summary>
    [Range(150, 400), Unit("px")] public float ListWidth = 220;

    /// <summary>The page's share of the height. Its code has the rest.</summary>
    [Range(0.2, 0.8)] public float PageShare = 0.42f;

    /// <summary>All pages, in the order of the list. A new page is added here.</summary>
    public IPage[] Pages { get; } =
    [
        new FirstWindowPage(), new StatePage(), new PlacingPage(), new TablePage(), new MenusPage(), new DrawingPage(),
    ];

    /// <summary>The page that is open.</summary>
    public IPage Page { get; private set; } = null!;

    /// <summary>The file of the page that is open.</summary>
    public string Code { get; private set; } = "";

    protected override void OnStart()
    {
        Open(Pages[0]);
        Application.Plugins.Service<ToolInterface>().Draw += Draw;
    }

    protected override void OnStop() => Application.Plugins.Service<ToolInterface>().Draw -= Draw;

    private void Open(IPage page)
    {
        Page = page;
        // The build puts the file into the program: see Directory.Build.targets.
        using var file = page.GetType().Assembly.GetManifestResourceStream(page.GetType().Name + ".cs");
        Code = file is null ? "Build the game again to see this file." : new StreamReader(file).ReadToEnd();
    }

    private void Draw()
    {
        Gui.SetNextWindowPos(Vector2.Zero);
        Gui.SetNextWindowSize(Gui.GetIO().DisplaySize);
        if (Gui.Begin("Tour", FillsTheGame))
        {
            DrawList();
            Gui.SameLine();
            Gui.BeginGroup();
            DrawPage();
            DrawCode();
            Gui.EndGroup();
        }
        Gui.End();
    }

    private void DrawList()
    {
        if (Gui.BeginChild("Pages", new(ListWidth, 0), border: true))
            foreach (var page in Pages)
                if (Gui.Selectable(page.Title, page == Page)) Open(page);
        Gui.EndChild();
    }

    private void DrawPage()
    {
        // The title in its name gives each page a place of its own, which remembers how far it was scrolled.
        if (Gui.BeginChild("Page " + Page.Title, new(0, Gui.GetContentRegionAvail().Y * PageShare), border: true)) Page.Draw();
        Gui.EndChild();
    }

    private void DrawCode()
    {
        Gui.TextDisabled($"Game/{Page.GetType().Name}.cs");
        if (Gui.BeginChild("Code of " + Page.Title, default, border: true, GuiWindowFlags.HorizontalScrollbar)) Gui.TextUnformatted(Code);
        Gui.EndChild();
    }
}
