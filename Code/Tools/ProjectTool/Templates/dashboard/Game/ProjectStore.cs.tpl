using Fluxion.Core.Files;
using Fluxion.Vfs;

namespace {{Namespace}};

public enum Stage { Planned, Active, Completed }

public sealed record WorkItem(string Name, string Owner, int Progress)
{
    public Stage Status => Progress switch { 0 => Stage.Planned, 100 => Stage.Completed, _ => Stage.Active };
}

public sealed class ProjectStore
{
    private const string SaveFile = "user://projects.tsv";
    private readonly GameFiles _files;
    private readonly List<WorkItem> _projects = [];
    public IReadOnlyList<WorkItem> Projects => _projects;
    public string? Error { get; private set; }
    public bool ReadOnly { get; }

    public ProjectStore(GameFiles files)
    {
        _files = files;
        try
        {
            var data = files.TryReadText(SaveFile, out var saved) ? saved : files.ReadText(GameAssets.Assets.Projects.ToString());
            foreach (var line in data.EnumerateLines())
            {
                if (line.IsWhiteSpace()) continue;
                var columns = line.ToString().Split('\t');
                if (columns.Length != 3 || string.IsNullOrWhiteSpace(columns[0]) || string.IsNullOrWhiteSpace(columns[1])
                    || !int.TryParse(columns[2], out var progress) || progress is < 0 or > 100)
                    throw new InvalidDataException();
                _projects.Add(new WorkItem(columns[0], columns[1], progress));
            }
        }
        catch (Exception problem) when (problem is InvalidDataException or VfsException or IOException or UnauthorizedAccessException)
        {
            ReadOnly = true;
            Error = "Cannot read the project list. Check the TSV file before editing.";
        }
    }

    public IEnumerable<WorkItem> Find(Stage? filter, string search) =>
        _projects.Where(item => (filter is null || item.Status == filter)
            && (item.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
                || item.Owner.Contains(search, StringComparison.OrdinalIgnoreCase)));

    public bool Save(WorkItem? original, string name, string owner, int progress)
    {
        static string Clean(string text) => text.Trim().ReplaceLineEndings(" ").Replace('\t', ' ');
        if (ReadOnly || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(owner)) return false;
        var updated = new WorkItem(Clean(name), Clean(owner), Math.Clamp(progress, 0, 100));
        var index = original is null ? 0 : _projects.FindIndex(row => ReferenceEquals(row, original));
        if (original is null) _projects.Insert(0, updated);
        else _projects[index] = updated;

        try
        {
            var rows = _projects.Select(row => $"{row.Name}\t{row.Owner}\t{row.Progress}");
            _files.WriteText(SaveFile, string.Join(Environment.NewLine, rows));
            Error = null;
            return true;
        }
        catch (Exception problem) when (problem is VfsException or IOException or UnauthorizedAccessException)
        {
            if (original is null) _projects.RemoveAt(0);
            else _projects[index] = original;
            Error = "Could not save your edits. Check write access and try again.";
            return false;
        }
    }
}
