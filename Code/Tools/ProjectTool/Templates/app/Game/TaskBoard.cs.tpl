using System.Numerics;
using Fluxion.Gui;
using Im = Fluxion.Gui.Gui;
using static Fluxion.Gui.GuiColor;

namespace {{Namespace}};

public sealed class TaskBoard(TaskStore store)
{
    private enum Filter { All, Open, Done }
    private Filter _filter;
    private string _draft = "";
    private GuiFont? _heading;
    private static readonly Vector4 Mint = FromBytes(103, 232, 199);
    private static readonly Vector4 Muted = FromBytes(158, 177, 201);

    public void Draw()
    {
        _heading ??= Im.GetCurrentContext()!.FontAtlas.AddFontDefault(32);
        var size = Im.GetIO().DisplaySize;
        var padding = Math.Max(32, (size.X - 720) / 2);
        Im.SetNextWindowPos(Vector2.Zero);
        Im.SetNextWindowSize(size);
        var style = Im.GetStyle();
        style.WindowPadding = new(padding, 32);
        style.WindowBorderSize = style.WindowRounding = 0;
        style.FramePadding = new(14, 11);
        style.FrameRounding = 9;
        style.ItemSpacing = new(10, 14);
        var colors = style.Colors;
        colors[(int)GuiCol.WindowBg] = FromBytes(15, 23, 36);
        colors[(int)GuiCol.FrameBg] = FromBytes(31, 45, 63);
        colors[(int)GuiCol.TextDisabled] = Muted;
        colors[(int)GuiCol.Button] = FromBytes(36, 50, 70);
        colors[(int)GuiCol.ButtonHovered] = FromBytes(52, 72, 96);
        colors[(int)GuiCol.ButtonActive] = FromBytes(30, 96, 95);
        colors[(int)GuiCol.CheckMark] = colors[(int)GuiCol.PlotHistogram] = Mint;
        if (Im.Begin("##tasks", GuiWindowFlags.NoTitleBar | GuiWindowFlags.NoResize |
                               GuiWindowFlags.NoMove | GuiWindowFlags.NoSavedSettings))
        {
            var done = store.Items.Count(item => item.Done);
            var total = store.Items.Count;
            Im.PushFont(Im.GetFrameCount() > 1 ? _heading : null, 32);
            Im.TextUnformatted("My tasks");
            Im.PopFont();
            var summary = $"{done} of {total} complete";
            Im.SameLine(size.X - padding - Im.CalcTextSize(summary).X);
            Im.AlignTextToFramePadding();
            Im.TextColored(Mint, summary);
            Im.ProgressBar(total == 0 ? 0 : (float)done / total, new(-1, 6), "");

            Im.BeginDisabled(store.ReadOnly);
            Composer();
            Filters(done);
            List();
            Im.EndDisabled();
            if (store.Error is { } error) Im.TextColored(FromBytes(255, 164, 146), error);
        }
        Im.End();
    }

    private void Composer()
    {
        Im.SetNextItemWidth(Math.Max(1, Im.GetContentRegionAvail().X - 106));
        var enter = Im.InputTextWithHint("##task", "Add a new task...", ref _draft, 120, GuiInputTextFlags.EnterReturnsTrue);
        Im.SetItemAllowOverlap();
        Im.SameLine();
        Im.PushStyleColor(GuiCol.Button, Mint);
        Im.PushStyleColor(GuiCol.ButtonHovered, FromBytes(147, 245, 220));
        Im.PushStyleColor(GuiCol.ButtonActive, FromBytes(73, 203, 172));
        Im.PushStyleColor(GuiCol.Text, FromBytes(12, 38, 42));
        if ((Im.Button("+  Add", new(96, Im.GetFrameHeight())) || enter) && !string.IsNullOrWhiteSpace(_draft))
        {
            store.Add(_draft);
            _draft = "";
            _filter = Filter.All;
        }
        Im.PopStyleColor(4);
    }

    private void Filters(int done)
    {
        foreach (var filter in Enum.GetValues<Filter>())
        {
            if (filter != Filter.All) Im.SameLine();
            var active = filter == _filter;
            if (active)
            {
                Im.PushStyleColor(GuiCol.Text, Mint);
                Im.PushStyleColor(GuiCol.Button, FromBytes(25, 68, 69));
            }
            if (Im.Button(filter.ToString(), new(76, 34))) _filter = filter;
            if (active) Im.PopStyleColor(2);
        }
        Im.SameLine(Im.GetWindowWidth() - Im.GetStyle().WindowPadding.X - 152);
        Im.BeginDisabled(done == 0);
        if (Im.Button("Clear completed", new(152, 34))) store.ClearCompleted();
        Im.EndDisabled();
    }

    private void List()
    {
        var height = Math.Max(1, Im.GetContentRegionAvail().Y - (store.Error is null ? 0 : 42));
        if (Im.BeginChild("##list", new(0, height)))
        {
            var visible = 0;
            Im.PushStyleVar(GuiStyleVar.FramePadding, new Vector2(4));
            for (var i = 0; i < store.Items.Count; i++)
            {
                var item = store.Items[i];
                if (_filter != Filter.All && item.Done != (_filter == Filter.Done)) continue;
                visible++;
                var done = item.Done;
                if (Im.Checkbox($"##task{i}", ref done)) store.Toggle(i);
                Im.SameLine();
                Im.AlignTextToFramePadding();
                if (done) Im.PushStyleColor(GuiCol.Text, Muted);
                Im.TextWrapped(item.Text);
                if (done) Im.PopStyleColor();
                Im.Separator();
            }
            Im.PopStyleVar();
            if (visible == 0)
            {
                var message = store.Items.Count == 0 ? "Type a task above and press Enter to get started."
                    : _filter == Filter.Open ? "All caught up!" : "No completed tasks yet.";
                var center = Im.GetContentRegionAvail() / 2;
                var point = Im.GetCursorScreenPos() + center - new Vector2(0, 20);
                var draw = Im.GetWindowDrawList();
                draw.AddCircleFilled(point, 30, Pack(25, 54, 63));
                draw.AddCircle(point, 19, Pack(Mint), thickness: 2);
                draw.AddPolyline([point + new Vector2(-9, 0), point + new Vector2(-3, 6), point + new Vector2(9, -6)],
                    Pack(Mint), GuiDrawFlags.None, 3);
                Im.SetCursorPos(center + new Vector2(-Im.CalcTextSize(message).X / 2, 28));
                Im.TextColored(Muted, message);
            }
        }
        Im.EndChild();
    }
}
