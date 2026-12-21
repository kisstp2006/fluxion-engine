// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Project;
using Fluxion.Gui;
using Fluxion.Platform;

namespace Fluxion.ProjectWizard;

using Gui = Fluxion.Gui.Gui;

internal sealed class Wizard : IDisposable
{
    private readonly GameApplication _app;
    private readonly WizardArt _art;
    private readonly HashSet<string> _selected = [];
    private string _engine = ProjectCatalog.FindEngine();
    private string _parent = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Fluxion Projects");
    private string _title = "", _name = "";
    private IReadOnlyList<ProjectModule> _enabled = [];
    private ProjectCatalog? _catalog;
    private Dictionary<string, ProjectStarter[]> _groups = [];
    private ProjectStarter? _starter;
    private ProjectPlan? _plan;
    private GuiFont? _heading;
    private string? _error;
    private bool _showEngine, _customName, _customTitle, _created;
    private uint? _dialog;
    private bool _choosingEngine;

    public Wizard(GameApplication app)
    {
        _app = app;
        _art = new WizardArt(app.Graphics);
        SuggestTitle();
        Refresh(reload: true);
        _showEngine = _catalog is null;
    }

    private void SuggestTitle()
    {
        _customTitle = false;
        _customName = false;
        var index = 1;
        do
        {
            var title = _starter?.Application == true ? "My App" : "My Game";
            _title = index == 1 ? title : $"{title} {index}";
            _name = ProjectTemplate.SuggestName(_title);
            index++;
        } while (Path.Exists(Path.Combine(_parent, _name)));
    }

    private void SelectStarter(ProjectStarter starter)
    {
        var suggest = !_customTitle && !_customName && starter.Application != _starter?.Application;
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
                _groups = _catalog.Starters.GroupBy(s => s.Group).ToDictionary(g => g.Key, g => g.ToArray());
                _starter = _catalog.Starters.FirstOrDefault(s => s.Id == _starter?.Id) ?? _catalog.Starters[0];
                _selected.RemoveWhere(id => !_catalog.Modules.Any(m => m.Id == id));
            }
            if (_catalog is null || _starter is null) throw new ArgumentException("Select the Fluxion engine folder.");
            _enabled = _catalog.Resolve(_starter, _selected);
            if (string.IsNullOrWhiteSpace(_parent)) throw new ArgumentException("Choose a parent folder.");
            if (string.IsNullOrWhiteSpace(_title)) throw new ArgumentException("Enter a project title.");
            if (!ProjectTemplate.IsName(_name)) throw new ArgumentException("Use a valid C# namespace, starting with a letter.");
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
                Folder = true, Title = engine ? "Fluxion engine folder" : "Choose the parent folder",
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
        var size = Gui.GetIO().DisplaySize;
        // Add the heading at its actual size. The next frame uploads the expanded font atlas.
        _heading ??= Gui.GetCurrentContext()!.FontAtlas.AddFontDefault(26);
        WizardArt.Style();
        Gui.SetNextWindowPos(Vector2.Zero);
        Gui.SetNextWindowSize(size);
        var flags = GuiWindowFlags.NoTitleBar | GuiWindowFlags.NoResize | GuiWindowFlags.NoMove |
                    GuiWindowFlags.NoSavedSettings | GuiWindowFlags.NoBringToFrontOnFocus;
        if (Gui.Begin("##project", flags))
        {
            var width = Math.Clamp(size.X - 88, 350, 1040);
            var left = (size.X - width) / 2;
            At(left, 37);
            _art.Logo();
            if (_created) Success(left, width);
            else Form(left, width);
        }
        Gui.End();
    }

    private void Form(float left, float width)
    {
        float right = left + width;
        var y = 74f;
        if (_showEngine)
        {
            if (Folder("Engine folder", left, y, width, ref _engine, engine: true)) Refresh(reload: true);
            y += 84;
        }
        Heading(left, y, "Create a project");
        var groupsY = y - 3;
        if (_catalog is not null && _starter is not null)
        {
            y += 45;
            var starters = _groups[_starter.Group];
            var columns = Math.Clamp((int)((width + 16) / 148), 1, starters.Length);
            var cardWidth = Math.Min(260, (width + 16) / columns - 16);
            for (int i = 0; i < starters.Length; i++)
            {
                var item = starters[i];
                At(left + i % columns * (cardWidth + 16), y + i / columns * 150);
                if (!_art.Card(_catalog, item, item == _starter, cardWidth)) continue;
                SelectStarter(item);
            }
            y += ((starters.Length + columns - 1) / columns) * 150 + 10;
        }
        else y += 45;

        var field = (width - 18) / 2;
        if (Input("Project title", left, y, field, ref _title))
        {
            _customTitle = true;
            if (!_customName) _name = ProjectTemplate.SuggestName(_title);
            Refresh();
        }
        if (Input("C# namespace", left + field + 18, y, field, ref _name))
        {
            _customName = _name.Length > 0 && _name != ProjectTemplate.SuggestName(_title);
            Refresh();
        }
        y += 74;
        if (Folder("Parent folder", left, y, width, ref _parent)) Refresh();
        y += 83;
        At(left, y);
        Gui.TextUnformatted("Engine modules");
        At(left + 143, y);
        Gui.TextColored(WizardArt.Muted, "Required modules are selected automatically.");
        y += 32;
        if (_catalog is not null)
        {
            Gui.PushStyleVar(GuiStyleVar.FramePadding, new Vector2(3, 3));
            for (int i = 0; i < _catalog.Modules.Count; i++)
            {
                var item = _catalog.Modules[i];
                At(left + i % 4 * (width / 4), y + i / 4 * 34);
                var value = _selected.Contains(item.Id);
                var required = !value && _enabled.Contains(item);
                value |= required;
                Gui.BeginDisabled(required);
                if (Gui.Checkbox(item.Name, ref value))
                {
                    if (value) _selected.Add(item.Id);
                    else _selected.Remove(item.Id);
                    Refresh();
                }
                Gui.EndDisabled();
                if (Gui.IsItemHovered() && item.Requires.Length > 0)
                    Gui.SetTooltip("Requires " + string.Join(", ", item.Requires));
            }
            Gui.PopStyleVar();
            y += (_catalog.Modules.Count + 3) / 4 * 34;
        }
        y += 13;
        At(left, y);
        var line = Gui.GetCursorScreenPos();
        Gui.GetWindowDrawList().AddLine(line, line + new Vector2(width, 0), Gui.GetColorU32(GuiCol.Separator));
        y += 18;
        At(left, y);
        Gui.TextColored(WizardArt.Muted, "Project location");
        At(left, y + 22);
        Gui.PushTextWrapPos(left + width - 210);
        Gui.PushStyleColor(GuiCol.Text, _error is null ? WizardArt.Text : WizardArt.Error);
        Gui.TextWrapped(_error ?? _plan?.Folder ?? "");
        Gui.PopStyleColor();
        Gui.PopTextWrapPos();
        At(right - 180, y + 3);
        Gui.BeginDisabled(_plan is null || _dialog is not null);
        if (Primary("Create project") && _plan is not null)
        {
            try
            {
                _plan.Create();
                _created = true;
                _error = null;
                Gui.SetScrollY(0);
            }
            catch (Exception problem) when (problem is IOException or ArgumentException or UnauthorizedAccessException)
            {
                _error = problem.Message;
            }
        }
        Gui.EndDisabled();
        Gui.Dummy(new(1, 15));

        // Submit after the inputs so a click also commits the active field.
        if (_catalog is not null && _starter is not null && _groups.Count > 1)
        {
            var x = right - _groups.Count * 124 + 8;
            foreach (var (group, items) in _groups)
            {
                At(x, groupsY);
                var active = _starter.Group == group;
                if (active)
                {
                    Gui.PushStyleColor(GuiCol.Text, WizardArt.Accent);
                    Gui.PushStyleColor(GuiCol.Button, GuiColor.FromBytes(24, 61, 63));
                }
                if (Gui.Button(group, new(116, 32)) && !active) SelectStarter(items[0]);
                if (active) Gui.PopStyleColor(2);
                x += 124;
            }
        }
        At(right - 140, 21);
        if (Gui.Button(_showEngine ? "Hide engine path" : "Engine path", new(140, 32))) _showEngine = !_showEngine;
        if (Gui.IsItemHovered()) Gui.SetTooltip(_engine);
    }

    private void Success(float left, float width)
    {
        var plan = _plan!;
        Heading(left, 116, "Project created");
        At(left, 172);
        Gui.TextWrapped(plan.Solution);
        At(left, 230);
        Gui.TextColored(WizardArt.Muted, $"{plan.Starter.Name}    /    {plan.Files.Count} files");
        At(left, 262);
        Gui.TextWrapped(plan.Starter.Controls);
        At(left, 322);
        if (Primary("Open solution")) Open(plan.Solution);
        Gui.SameLine();
        if (Gui.Button("Open folder", new(148, 42))) Open(plan.Folder);
        At(left + width - 178, 322);
        if (Gui.Button("Another project", new(178, 42)))
        {
            _created = false;
            SuggestTitle();
            Refresh();
        }
        if (_error is not null) Gui.TextWrapped(_error);
    }

    private void Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            _error = error.Message;
        }
    }

    private static void At(float x, float y) => Gui.SetCursorPos(new(x, y));

    public void Dispose() => _art.Dispose();

    private void Heading(float x, float y, string title)
    {
        At(x, y);
        Gui.PushFont(Gui.GetFrameCount() > 1 ? _heading : null, 26);
        Gui.TextUnformatted(title);
        Gui.PopFont();
    }

    private static bool Primary(string text)
    {
        Gui.PushStyleColor(GuiCol.Button, WizardArt.Accent);
        Gui.PushStyleColor(GuiCol.ButtonHovered, GuiColor.FromBytes(157, 241, 220));
        Gui.PushStyleColor(GuiCol.ButtonActive, GuiColor.FromBytes(83, 192, 174));
        Gui.PushStyleColor(GuiCol.Text, GuiColor.FromBytes(15, 32, 38));
        var pressed = Gui.Button(text, new(180, 42));
        Gui.PopStyleColor(4);
        return pressed;
    }

    private static bool Input(string label, float x, float y, float width, ref string value)
    {
        At(x, y);
        Gui.TextUnformatted(label);
        At(x, y + 24);
        Gui.SetNextItemWidth(width);
        var changed = Gui.InputText("##" + label, ref value);
        // An earlier widget must be able to take focus in one click on the next frame.
        Gui.SetItemAllowOverlap();
        return changed;
    }

    private bool Folder(string label, float x, float y, float width, ref string value, bool engine = false)
    {
        var changed = Input(label, x, y, width - 116, ref value);
        At(x + width - 104, y + 24);
        if (Gui.Button("Browse...##" + label, new(104, Gui.GetFrameHeight()))) Browse(engine);
        return changed;
    }
}
