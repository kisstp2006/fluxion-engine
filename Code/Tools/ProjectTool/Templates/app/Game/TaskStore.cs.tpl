using Fluxion.Core.Files;
using Fluxion.Vfs;

namespace {{Namespace}};

public sealed record Entry(string Text, bool Done);

public sealed class TaskStore
{
    private const string FileName = "user://tasks.txt";
    private readonly GameFiles _files;
    private readonly List<Entry> _items = [];

    public IReadOnlyList<Entry> Items => _items;
    public string? Error { get; private set; }
    public bool ReadOnly { get; }

    public TaskStore(GameFiles files)
    {
        _files = files;
        try
        {
            if (!_files.TryReadText(FileName, out var saved)) return;
            foreach (var line in saved.EnumerateLines())
            {
                if (line.IsEmpty) continue;
                if (!line.StartsWith("[x] ") && !line.StartsWith("[ ] ")) throw new InvalidDataException();
                _items.Add(new Entry(line[4..].ToString(), line[1] == 'x'));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or VfsException or InvalidDataException)
        {
            ReadOnly = true;
            Error = "Could not read tasks.txt. Editing is disabled to protect the file.";
        }
    }

    public void Add(string text)
    {
        if (ReadOnly || string.IsNullOrWhiteSpace(text)) return;
        _items.Add(new Entry(text.Trim().ReplaceLineEndings(" "), false));
        Save();
    }

    public void Toggle(int index)
    {
        if (ReadOnly) return;
        var item = _items[index];
        _items[index] = item with { Done = !item.Done };
        Save();
    }

    public void ClearCompleted()
    {
        if (ReadOnly) return;
        _items.RemoveAll(item => item.Done);
        Save();
    }

    private void Save()
    {
        try
        {
            var lines = _items.Select(item => (item.Done ? "[x] " : "[ ] ") + item.Text);
            _files.WriteText(FileName, string.Join(Environment.NewLine, lines));
            Error = null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or VfsException)
        {
            Error = "Could not save your changes. Check write access to tasks.txt.";
        }
    }
}
