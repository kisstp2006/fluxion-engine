using Fluxion.Gui;
using Im = Fluxion.Gui.Gui;
using static {{Namespace}}.Appearance;
using static Fluxion.Gui.GuiColor;

namespace {{Namespace}};

public sealed class Dashboard(ProjectStore store)
{
    private const float Sidebar = 208, Margin = 32, RowHeight = 54;
    private const float Left = Sidebar + Margin;
    private static readonly Stage?[] Views = [null, Stage.Active, Stage.Planned, Stage.Completed];
    private GuiFont? _heading, _medium;
    private Stage? _filter;
    private string _search = "";
    private int _page;
    private bool _editing;
    private WorkItem? _original;
    private string _name = "", _owner = "";
    private int _progress;

    public void Draw()
    {
        var atlas = Im.GetCurrentContext()!.FontAtlas;
        _heading ??= atlas.AddFontDefault(32);
        _medium ??= atlas.AddFontDefault(21);
        var size = Im.GetIO().DisplaySize;
        Apply();
        Im.SetNextWindowPos(default);
        Im.SetNextWindowSize(size);
        if (Im.Begin("##workspace", GuiWindowFlags.NoDecoration | GuiWindowFlags.NoMove | GuiWindowFlags.NoSavedSettings))
        {
            var width = Math.Max(640, size.X - Left - Margin);
            var height = Math.Max(600, size.Y);
            if (_editing) Editor(width);
            else Overview(width, height);
            Navigation(height);
            if (store.Error is { } problem) Text(Left, height - 23, problem, Pack(171, 45, 54));
        }
        Im.End();
    }

    private void Navigation(float height)
    {
        Rect(0, 0, Sidebar, height, Rail);
        Rect(22, 30, 34, 34, Accent, 10);
        Rect(30, 39, 7, 16, Paper, 2);
        Rect(41, 39, 7, 7, Paper, 2);
        Rect(41, 49, 7, 6, Pack(85, 228, 198), 2);
        Text(68, 36, "Workspace", Paper, _medium, 21);
        var muted = Pack(158, 171, 202);
        Text(24, 110, "PROJECTS", muted);
        for (var i = 0; i < Views.Length; i++)
        {
            var stage = Views[i];
            var y = 142 + i * 48;
            var selected = _filter == stage;
            Im.SetCursorPos(new(14, y));
            if (Im.InvisibleButton($"##nav{i}", new(Sidebar - 28, 42), GuiButtonFlags.AllowWhenBlockedByActiveItem))
            {
                _filter = stage;
                _page = 0;
                _search = "";
                _editing = false;
            }
            if (selected || Im.IsItemHovered()) Rect(14, y, Sidebar - 28, 42, selected ? Accent : Ink, 9);
            Text(30, y + 13, stage?.ToString() ?? "All projects", selected ? Paper : Pack(222, 227, 247));
            var count = store.Projects.Count(row => stage is null || row.Status == stage);
            Text(Sidebar - 51, y + 13, count.ToString(), selected ? Paper : muted);
        }
        Rect(22, height - 75, Sidebar - 44, 1, Pack(56, 64, 92));
        Im.GetWindowDrawList().AddCircleFilled(new(29, height - 39), 4, Pack(82, 214, 174));
        Text(42, height - 47, "Local workspace", muted);
    }

    private void Overview(float width, float height)
    {
        Text(Left, 30, _filter is { } stage ? $"{stage} projects" : "Project overview", Ink, _heading, 32);
        Text(Left, 73, "Track progress and open any project to edit its details.", Muted);
        Im.BeginDisabled(store.ReadOnly);
        if (Action(Left + width - 156, 37, 156, "+   New project", true)) Edit(null);
        Im.EndDisabled();

        var cardWidth = (width - 32) / 3;
        for (var i = 1; i < Views.Length; i++)
        {
            var status = Views[i]!.Value;
            var count = store.Projects.Count(item => item.Status == status);
            var x = Left + (i - 1) * (cardWidth + 16);
            var (color, tint) = Badge(status);
            Rect(x, 116, cardWidth, 110, Paper, 15);
            Text(x + 20, 132, status.ToString(), Muted);
            Text(x + 20, 157, count.ToString(), Ink, _heading, 32);
            var fraction = (float)count / Math.Max(1, store.Projects.Count);
            Rect(x + 20, 202, cardWidth - 40, 6, tint, 3);
            Rect(x + 20, 202, (cardWidth - 40) * fraction, 6, color, 3);
            Text(x + cardWidth - 62, 167, $"{fraction * 100:0}%", color);
        }

        const int rowsTop = 354;
        var pageSize = Math.Max(1, (int)((height - rowsTop - 94) / RowHeight));
        var footer = rowsTop + pageSize * RowHeight;
        Rect(Left, 248, width, footer - 248 + 64, Paper, 16);
        Text(Left + 22, 273, "Project list", Ink, _medium, 21);
        Im.SetCursorPos(new(Left + width - 322, 264));
        Im.SetNextItemWidth(300);
        if (Im.InputTextWithHint("##search", "Search projects or people...", ref _search, 80)) _page = 0;
        Im.SetItemAllowOverlap();

        Rect(Left, 318, width, 36, Canvas);
        Text(Left + 22, 328, "Project", Muted);
        Text(Left + width * 0.34f, 328, "Owner", Muted);
        Text(Left + width * 0.56f, 328, "Status", Muted);
        Text(Left + width * 0.76f, 328, "Progress", Muted);

        var matches = store.Find(_filter, _search.Trim()).ToArray();
        var pages = Math.Max(1, (matches.Length + pageSize - 1) / pageSize);
        _page = Math.Min(_page, pages - 1);
        var first = _page * pageSize;
        var end = Math.Min(first + pageSize, matches.Length);
        for (var i = first; i < end; i++)
            Row(matches[i], i, rowsTop + (i - first) * RowHeight, width);
        if (end == 0) Text(Left + 22, rowsTop + 26, "No matching projects. Try another name or filter.", Muted);
        Text(Left + 22, footer + 24, $"{matches.Length} projects     /     Page {_page + 1} of {pages}", Muted);
        Im.BeginDisabled(_page == 0);
        if (Action(Left + width - 222, footer + 13, 102, "Previous")) _page--;
        Im.EndDisabled();
        Im.BeginDisabled(_page + 1 >= pages);
        if (Action(Left + width - 110, footer + 13, 88, "Next")) _page++;
        Im.EndDisabled();
    }

    private void Row(WorkItem item, int index, float y, float width)
    {
        Im.SetCursorPos(new(Left, y));
        if (Im.InvisibleButton($"##row{index}", new(width, RowHeight)) && !store.ReadOnly) Edit(item);
        if (Im.IsItemHovered()) Rect(Left, y, width, RowHeight, Soft);
        var (color, tint) = Badge(item.Status);
        Rect(Left + 22, y + 12, 30, 30, tint, 9);
        Text(Left + 32, y + 19, item.Name[..1], color);
        Fit(Left + 64, y + 19, width * 0.34f - 64, item.Name);
        Fit(Left + width * 0.34f, y + 19, width * 0.22f, item.Owner);
        var badge = Left + width * 0.56f;
        Rect(badge, y + 13, 110, 28, tint, 14);
        Im.GetWindowDrawList().AddCircleFilled(new(badge + 14, y + 27), 3, color);
        Text(badge + 24, y + 19, item.Status.ToString(), color);
        var bar = Left + width * 0.76f;
        var length = width * 0.24f - 86;
        Rect(bar, y + 24, length, 6, Line, 3);
        if (item.Progress > 0) Rect(bar, y + 24, length * item.Progress / 100, 6, color, 3);
        Text(bar + length + 12, y + 19, $"{item.Progress}%", Ink);
        Rect(Left + 22, y + RowHeight - 1, width - 44, 1, Line);
    }

    private void Edit(WorkItem? project)
    {
        _original = project;
        _name = project?.Name ?? "";
        _owner = project?.Owner ?? "";
        _progress = project?.Progress ?? 0;
        _editing = true;
    }

    private void Editor(float width)
    {
        Text(Left, 32, _original is null ? "New project" : "Project details", Ink, _heading, 32);
        Text(Left, 78, "Changes stay in your local workspace.", Muted);
        Rect(Left, 124, width, 402, Paper, 16);
        var x = Left + 30;
        var field = width - 60;
        Text(x, 150, "Project name", Ink);
        Im.SetCursorPos(new(x, 178));
        Im.SetNextItemWidth(field);
        Im.InputTextWithHint("##name", "Project name", ref _name, 80);
        Im.SetItemAllowOverlap();
        Text(x, 240, "Owner", Ink);
        Im.SetCursorPos(new(x, 268));
        Im.SetNextItemWidth(field);
        Im.InputTextWithHint("##owner", "Team member", ref _owner, 64);
        Im.SetItemAllowOverlap();
        Text(x, 330, $"Progress    {_progress}%", Ink);
        Im.SetCursorPos(new(x, 358));
        Im.SetNextItemWidth(field);
        Im.SliderInt("##progress", ref _progress, 0, 100);
        Im.BeginDisabled(string.IsNullOrWhiteSpace(_name) || string.IsNullOrWhiteSpace(_owner));
        if (Action(x, 448, 160, "Save project", true) && store.Save(_original, _name, _owner, _progress))
        {
            _editing = false;
            _filter = null;
            _search = "";
            _page = 0;
        }
        Im.EndDisabled();
        if (Action(x + 172, 448, 110, "Cancel")) _editing = false;
    }
}
