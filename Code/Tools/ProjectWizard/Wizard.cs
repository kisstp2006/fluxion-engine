// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Project;
using Fluxion.Gui;
using Fluxion.Platform;

namespace Fluxion.ProjectWizard;

using Gui = Fluxion.Gui.Gui;

/// <summary>The window: the starters' groups on the left, the starters in the middle, the project's details on the
/// right and what will be made along the bottom.</summary>
internal sealed class Wizard : IDisposable
{
    /// <summary>The sidebar: where its templates begin, from one heading to its rows and one row to the next, and the
    /// height of the engine's part at its foot.</summary>
    private const float TemplatesTop = 88, SectionStep = 22, RowStep = 34, EngineHeight = 100;
    /// <summary>A card's picture: the CardWell it is in, its side, and the round tick on a chosen one.</summary>
    private const float CardWell = 112, PreviewSide = 80, TickRadius = 9, TickInset = 20, CardPadding = 14;
    /// <summary>The details: from a rule to what follows it, from a caption to its field, from a field to what follows it,
    /// and from one module to the next.</summary>
    private const float RuleStep = 18, CaptionStep = 20, FieldStep = 46, ModuleStep = 30, GroupGap = 10;
    private const float SearchWidth = 240, TitleRoom = 200, CreateWidth = 160, OpenWidth = 156, FolderWidth = 144, BrowseWidth = 140;
    /// <summary>The finished project's box: how wide it may be, half the height of all it shows, the round tick before its
    /// title, and its facts' inset, first column and lines.</summary>
    private const float CreatedWidth = 640, CreatedHalfHeight = 210, DoneRadius = 16, FactInset = 18, FactColumn = 110, FactLine = 28;
    private static readonly Vector2 TooltipPadding = new(12, 10);
    private const float SidebarWidth = 224, DetailsWidth = 336, HeaderHeight = 72, FooterHeight = 66, Margin = 20;
    private const float CardHeight = 184, CardGap = 14, CardMinimum = 160;
    private const string AllGroups = "All templates";

    private readonly GameApplication _app;
    private readonly Pictures _pictures;
    private readonly HashSet<string> _selected = [];
    private string _engine = ProjectCatalog.FindEngine();
    private string _parent = WizardMemory.ParentFolder();
    private string _title = "", _name = "", _search = "";
    private IReadOnlyList<ProjectModule> _enabled = [];
    private ProjectCatalog? _catalog;
    private ProjectStarter? _starter;
    private ProjectPlan? _plan;
    private string? _group, _error;
    private bool _customName, _customTitle, _created;
    private uint? _dialog;
    private bool _choosingEngine;

    public Wizard(GameApplication app)
    {
        _app = app;
        _pictures = new Pictures(app.Graphics);
        Refresh(reload: true);
    }

    private void SuggestTitle()
    {
        _customTitle = _customName = false;
        var title = _starter?.Title ?? "";
        var index = 1;
        do
        {
            _title = index == 1 ? title : $"{title} {index}";
            _name = ProjectTemplate.SuggestName(_title);
            index++;
        } while (Path.Exists(Path.Combine(_parent, _name)));
    }

    private void Select(ProjectStarter starter)
    {
        var suggest = !_customTitle && !_customName && starter.Title != _starter?.Title;
        _starter = starter;
        if (suggest) SuggestTitle();
        Refresh();
    }

    private void Refresh(bool reload = false)
    {
        _plan = null;
        _enabled = [];
        _error = null;
        try
        {
            if (reload)
            {
                _catalog = null;
                _catalog = new ProjectCatalog(_engine);
                _starter = _catalog.Starters.FirstOrDefault(s => s.Id == _starter?.Id) ?? _catalog.Starters[0];
                if (_catalog.Starters.All(s => s.Group != _group)) _group = null;
                _selected.RemoveWhere(id => _catalog.Modules.All(m => m.Id != id));
                if (_title.Length == 0) SuggestTitle();
            }
            if (_catalog is null || _starter is null) throw new ArgumentException("Choose the Fluxion engine folder.");
            _enabled = _catalog.Resolve(_starter, _selected);
            if (string.IsNullOrWhiteSpace(_parent)) throw new ArgumentException("Choose a location.");
            if (string.IsNullOrWhiteSpace(_title)) throw new ArgumentException("Enter a project name.");
            if (!ProjectTemplate.IsName(_name)) throw new ArgumentException("The namespace is not a valid C# name, or the engine already uses it.");
            _plan = ProjectTemplate.Plan(_catalog, Path.Combine(_parent, _name), _title, _starter.Id, _selected, _name);
        }
        catch (Exception problem) when (problem is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _error = problem.Message;
        }
    }

    private void Browse(bool engine)
    {
        if (_dialog is not null) return;
        try
        {
            _choosingEngine = engine;
            var folder = engine ? _engine : _parent;
            _dialog = _app.Context.OpenDialog(new DialogOptions
            {
                Folder = true, Title = engine ? "Fluxion engine folder" : "Where the project's folder goes",
                Window = _app.Window, InitialFolder = Directory.Exists(folder) ? folder : null,
            });
        }
        catch (PlatformException problem) { _error = problem.Message; }
    }

    public bool OnEvent(in Event e)
    {
        if (e.Kind != EventKind.FileDialog || e.Paths.Dialog != _dialog) return false;
        _dialog = null;
        if (e.Paths.Count > 0)
        {
            if (_choosingEngine) _engine = e.Paths[0];
            else _parent = e.Paths[0];
            Refresh(reload: _choosingEngine);
        }
        return true;
    }

    public void Draw()
    {
        if (!Look.Begin()) return;
        var size = Gui.GetIO().DisplaySize;
        Gui.SetNextWindowPos(Vector2.Zero);
        Gui.SetNextWindowSize(size);
        const GuiWindowFlags flags = GuiWindowFlags.NoTitleBar | GuiWindowFlags.NoResize | GuiWindowFlags.NoMove | GuiWindowFlags.NoScrollbar |
                                     GuiWindowFlags.NoSavedSettings | GuiWindowFlags.NoBringToFrontOnFocus;
        if (Gui.Begin("##project", flags))
        {
            Sidebar(size.Y);
            var main = new Vector2(SidebarWidth, 0);
            var room = size - main;
            if (_created) Created(main, room);
            else if (_catalog is null) NoEngine(main, room);
            else
            {
                Starters(main, new(room.X - DetailsWidth, room.Y - FooterHeight));
                Details(new(size.X - DetailsWidth, 0), new(DetailsWidth, room.Y - FooterHeight));
                Footer(new(SidebarWidth, size.Y - FooterHeight), new(room.X, FooterHeight));
            }
        }
        Gui.End();
    }

    private void Sidebar(float height)
    {
        var draw = Gui.GetWindowDrawList();
        draw.AddRectFilled(Vector2.Zero, new(SidebarWidth, height), Look.Panel);
        draw.AddRectFilled(new(SidebarWidth - 1, 0), new(SidebarWidth, height), Look.Line);
        if (!_pictures.Draw(Pictures.Logo, new(SidebarWidth / 2, 40), new(SidebarWidth - 64, 48)))
            Look.Title(new(Margin, 26), "Fluxion");

        const float edge = 12, width = SidebarWidth - 2 * edge;
        if (_catalog is not null)
        {
            var y = TemplatesTop;
            Look.Section(new(Margin, y), "Templates");
            y += SectionStep;
            // While a finished project is shown, choosing a group goes back to the templates.
            if (Look.NavigationRow(AllGroups, _catalog.Starters.Count, Icon.Grid, _group is null && !_created, new(edge, y), width)) Show(null);
            foreach (var group in _catalog.Starters.GroupBy(s => s.Group))
            {
                y += RowStep;
                if (Look.NavigationRow(group.Key, group.Count(), Icon.Folder, _group == group.Key && !_created, new(edge, y), width)) Show(group.Key);
            }
        }

        var bottom = height - EngineHeight;
        Look.Rule(new(edge, bottom), width);
        Look.Section(new(Margin, bottom + 14), "Engine");
        Look.Note(new(Margin, bottom + 32), Look.Shorten(_engine, SidebarWidth - 2 * Margin), Look.Dim);
        if (Look.Button("Change engine", new(edge, bottom + 56), width, icon: Icon.Engine, enabled: _dialog is null, height: Look.RowHeight)) Browse(engine: true);
    }

    private void Show(string? group)
    {
        if (_created) Another();
        _group = group;
    }

    private void Starters(Vector2 at, Vector2 size)
    {
        Look.Title(at + new Vector2(Margin, 22), "New project");
        var search = Math.Min(SearchWidth, size.X - TitleRoom);
        Look.Field("search", at + new Vector2(size.X - search - Margin, 19), search, ref _search, "Search templates", icon: Icon.Search);

        var found = _catalog!.Starters.Where(s => (_group is null || s.Group == _group) && Matches(s)).ToArray();
        Gui.SetCursorScreenPos(at + new Vector2(0, HeaderHeight));
        if (Gui.BeginChild("##starters", new Vector2(size.X, size.Y - HeaderHeight)))
        {
            var origin = Gui.GetCursorScreenPos();
            var width = size.X - 2 * Margin;
            var columns = Math.Max(1, (int)((width + CardGap) / (CardMinimum + CardGap)));
            var card = (width + CardGap) / columns - CardGap;
            for (int i = 0; i < found.Length; i++)
                if (Card(found[i], origin + new Vector2(Margin + i % columns * (card + CardGap), i / columns * (CardHeight + CardGap)), new(card, CardHeight)))
                    Select(found[i]);
            if (found.Length == 0) Look.Label(origin + new Vector2(Margin, 8), $"No template matches “{_search.Trim()}”.", Look.Dim);
            var rows = (found.Length + columns - 1) / columns;
            Gui.SetCursorScreenPos(origin);
            Gui.Dummy(new(1, rows * (CardHeight + CardGap) + Margin - CardGap));
        }
        Gui.EndChild();
    }

    private bool Matches(ProjectStarter starter) => _search.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .All(word => $"{starter.Name} {starter.Description} {starter.Group} {starter.Id}".Contains(word, StringComparison.CurrentCultureIgnoreCase));

    private bool Card(ProjectStarter starter, Vector2 at, Vector2 size)
    {
        var pressed = Look.Hit("##starter-" + starter.Id, at, size, out var hovered);
        var selected = starter == _starter;
        var draw = Gui.GetWindowDrawList();
        draw.AddRectFilled(at, at + size, selected ? Look.Selected : hovered ? Look.Raised : Look.Panel, Look.CardRounding);
        draw.AddRectFilled(at + Vector2.One, at + new Vector2(size.X - 1, CardWell), Look.Surface, Look.CardRounding - 1, GuiDrawFlags.RoundCornersTop);
        draw.AddRect(at, at + size, selected ? Look.Accent : hovered ? Look.Edge : Look.Line, Look.CardRounding, thickness: selected ? 2 : 1);
        _pictures.Draw(starter.Preview, at + new Vector2(size.X / 2, CardWell / 2), new(PreviewSide));
        if (selected)
        {
            var mark = at + new Vector2(size.X - TickInset, TickInset);
            draw.AddCircleFilled(mark, TickRadius, Look.Accent);
            Look.Draw(Icon.Check, mark, Look.Text);
        }
        Look.Label(at + new Vector2(CardPadding, CardWell + 13), starter.Name, Look.Text, Look.Strong);
        Look.Note(at + new Vector2(CardPadding, CardWell + 36), starter.Description, selected ? Look.Text : Look.Dim, size.X - 2 * CardPadding);
        return pressed;
    }

    private void Details(Vector2 at, Vector2 size)
    {
        var draw = Gui.GetWindowDrawList();
        draw.AddRectFilled(at, at + size, Look.Surface);
        draw.AddRectFilled(at, at + new Vector2(1, size.Y), Look.Line);
        Gui.SetCursorScreenPos(at);
        if (Gui.BeginChild("##details", size))
        {
            var origin = Gui.GetCursorScreenPos();
            var x = origin.X + Margin;
            var y = origin.Y + 24;
            var width = size.X - 2 * Margin;
            Look.Heading(new(x, y), _starter!.Name);
            y += 26;
            Look.Note(new(x, y), _starter.Controls, Look.Dim, width);
            y += Look.NoteHeight(_starter.Controls, width) + RuleStep;

            Look.Rule(new(x, y), width);
            y += RuleStep;
            Caption("Project name", ref y);
            if (Look.Field("title", new(x, y), width, ref _title, wrong: string.IsNullOrWhiteSpace(_title)))
            {
                _customTitle = true;
                if (!_customName) _name = ProjectTemplate.SuggestName(_title);
                Refresh();
            }
            y += FieldStep;
            Caption("C# namespace and folder", ref y);
            if (Look.Field("namespace", new(x, y), width, ref _name, wrong: !ProjectTemplate.IsName(_name)))
            {
                _customName = _name.Length > 0 && _name != ProjectTemplate.SuggestName(_title);
                Refresh();
            }
            y += FieldStep;
            Caption("Location", ref y);
            var field = Gui.GetFrameHeight();
            if (Look.Field("parent", new(x, y), width - field - 6, ref _parent, wrong: string.IsNullOrWhiteSpace(_parent))) Refresh();
            if (Look.Button("", new(x + width - field, y), field, icon: Icon.Folder, enabled: _dialog is null, height: field)) Browse(engine: false);
            y += FieldStep + 6;

            Look.Rule(new(x, y), width);
            y += RuleStep;
            foreach (var group in _catalog!.Modules.GroupBy(m => m.Group))
            {
                Look.Section(new(x, y), group.Key);
                y += CaptionStep;
                foreach (var module in group)
                {
                    var chosen = _selected.Contains(module.Id);
                    var required = !chosen && _enabled.Contains(module);
                    if (Look.Toggle(module.Id, module.Name, new(x - 8, y), width + 16, chosen || required, required))
                    {
                        if (!_selected.Remove(module.Id)) _selected.Add(module.Id);
                        Refresh();
                    }
                    if (Gui.IsItemHovered(GuiHoveredFlags.ForTooltip)) Explain(module);
                    y += ModuleStep;
                }
                y += GroupGap;
            }
            Gui.SetCursorScreenPos(origin);
            Gui.Dummy(new(1, y - origin.Y + 8));

            void Caption(string text, ref float line)
            {
                Look.Note(new(x, line), text, Look.Dim);
                line += CaptionStep;
            }
        }
        Gui.EndChild();
    }

    private void Explain(ProjectModule module)
    {
        var needs = module.Requires.Select(id => _catalog!.Modules.First(m => m.Id == id).Name).ToArray();
        Gui.PushStyleVar(GuiStyleVar.WindowPadding, TooltipPadding);
        Gui.SetTooltip(needs.Length == 0 ? module.Summary : $"{module.Summary}\nBrings {string.Join(", ", needs)} with it.");
        Gui.PopStyleVar();
    }

    private void Footer(Vector2 at, Vector2 size)
    {
        Gui.GetWindowDrawList().AddRectFilled(at, at + size, Look.Panel);
        Look.Rule(at, size.X);
        var room = size.X - CreateWidth - 3 * Margin;
        if (_error is not null) Look.Note(at + new Vector2(Margin, (size.Y - Look.NoteHeight(_error, room)) / 2), _error, Look.Bad, room);
        else if (_plan is not null)
        {
            Look.Label(at + new Vector2(Margin, 14), Look.Shorten(_plan.Folder, room, 14), Look.Text);
            var modules = _enabled.Count switch { 0 => "no modules", 1 => "1 module", var count => $"{count} modules" };
            Look.Note(at + new Vector2(Margin, 36), $"The folder will be made with {_plan.Files.Count} files and {modules}.", Look.Good);
        }
        if (!Look.Button("Create project", at + new Vector2(size.X - CreateWidth - Margin, 15), CreateWidth, ButtonKind.Primary, Icon.Plus,
                enabled: _plan is not null && _dialog is null, height: Look.LargeButtonHeight)) return;
        // The click may have been the one that ended an edit: what is made is what is shown.
        if (_plan is null) return;
        try
        {
            _plan.Create();
            WizardMemory.Keep(_parent);
            _created = true;
        }
        catch (Exception problem) when (problem is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _error = problem.Message;
        }
    }

    private void NoEngine(Vector2 at, Vector2 size)
    {
        var x = at.X + Margin * 2;
        Look.Title(new(x, 88), "Choose the Fluxion engine");
        Look.Label(new(x, 128), "The templates and modules come from the engine a game is built against.", Look.Dim);
        if (_error is not null) Look.Note(new(x, 158), _error, Look.Bad, size.X - 4 * Margin);
        if (Look.Button("Browse", new(x, 210), BrowseWidth, ButtonKind.Primary, Icon.Folder, _dialog is null, Look.LargeButtonHeight)) Browse(engine: true);
    }

    private void Created(Vector2 at, Vector2 size)
    {
        var plan = _plan!;
        var width = Math.Min(size.X - 4 * Margin, CreatedWidth);
        var x = at.X + (size.X - width) / 2;
        var y = Math.Max(48, size.Y / 2 - CreatedHalfHeight);
        var draw = Gui.GetWindowDrawList();
        draw.AddCircleFilled(new(x + DoneRadius, y + 14), DoneRadius, Look.Good);
        Look.Draw(Icon.Check, new(x + DoneRadius, y + 14), Look.Text);
        Look.Title(new(x + 46, y), $"{_title.Trim()} is ready");
        y += 54;

        var fact = y;
        var controls = plan.Starter.Controls;
        var controlsHeight = Look.NoteHeight(controls, width - 2 * FactInset - FactColumn);
        var height = 2 * FactInset + 4 * FactLine + controlsHeight;
        draw.AddRectFilled(new(x, y), new(x + width, y + height), Look.Panel, Look.CardRounding);
        draw.AddRect(new(x, y), new(x + width, y + height), Look.Line, Look.CardRounding);
        fact += FactInset;
        var modules = plan.Modules.Count == 0 ? "None" : string.Join(", ", plan.Modules.Select(m => m.Name));
        foreach (var (name, value) in (ReadOnlySpan<(string, string)>)[("Location", plan.Folder), ("Template", plan.Starter.Name),
                     ("Namespace", plan.Name), ("Modules", modules)])
        {
            Look.Note(new(x + FactInset, fact), name, Look.Faint);
            Look.Note(new(x + FactInset + FactColumn, fact), Look.Shorten(value, width - 2 * FactInset - FactColumn), Look.Text);
            fact += FactLine;
        }
        Look.Note(new(x + FactInset, fact), "Using it", Look.Faint);
        Look.Note(new(x + FactInset + FactColumn, fact), controls, Look.Text, width - 2 * FactInset - FactColumn);
        y += height + 22;

        if (Look.Button("Open solution", new(x, y), OpenWidth, ButtonKind.Primary, Icon.Code, height: Look.LargeButtonHeight)) Open(plan.Solution);
        if (Look.Button("Open folder", new(x + OpenWidth + 12, y), FolderWidth, icon: Icon.Folder, height: Look.LargeButtonHeight)) Open(plan.Folder);
        if (Look.Button("Another project", new(x + width - OpenWidth, y), OpenWidth, ButtonKind.Quiet, Icon.Plus, height: Look.LargeButtonHeight)) Another();
        if (_error is not null) Look.Note(new(x, y + 50), _error, Look.Bad, width);
    }

    private void Another()
    {
        _created = false;
        SuggestTitle();
        Refresh();
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _error = error.Message;
        }
    }

    public void Dispose() => _pictures.Dispose();
}
