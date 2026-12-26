// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Assets;

namespace Fluxion.Core.Files;

/// <summary>The files something inside which was asked for (<see cref="InnerFiles"/>), each kept open for a moment: whoever reads a model's
/// material reads its pictures next.</summary>
internal sealed class OpenedFiles : IDisposable
{
    private static readonly TimeSpan KeptOpen = TimeSpan.FromSeconds(2);

    /// <summary>One file, used by who holds its lock.</summary>
    private sealed class Opened
    {
        public OpenedFile? File;
        public long LastUsed;
        /// <summary>No longer among the open ones: who still has it asks for it again.</summary>
        public bool IsClosed;
    }

    private readonly GameFiles _files;
    private readonly Dictionary<string, Opened> _opened = new(StringComparer.Ordinal);
    private readonly Timer _closing;

    public OpenedFiles(GameFiles files) => (_files, _closing) = (files, new Timer(_ => Close(static opened => Stopwatch.GetElapsedTime(opened.LastUsed) >= KeptOpen)));

    /// <summary>The bytes of a file inside another by its path, <c>res://robot.glb#image/1</c>; null where there is none.</summary>
    public byte[]? Read(string path)
    {
        var mark = path.IndexOf(AssetDatabase.PartSeparator);
        if (mark < 0 || FileFormats.Of<InnerFiles>(path[..mark]) is not { } format) return null;
        var (file, part) = (path[..mark], path[(mark + 1)..]);
        return format.EndingOf(part) is null || !_files.Exists(file) ? null : Ask(format, file, opened => opened.Read(part));
    }

    /// <summary>The other files that what is inside one is made of.</summary>
    public IReadOnlyCollection<string> MadeOf(string file) => FileFormats.Of<InnerFiles>(file) is { } format && _files.Exists(file) ? Ask(format, file, static opened => opened.MadeOf) : [];

    private T Ask<T>(InnerFiles format, string file, Func<OpenedFile, T> what)
    {
        while (true)
        {
            Opened? opened;
            lock (_opened)
                if (!_opened.TryGetValue(file, out opened))
                {
                    _opened.Add(file, opened = new Opened { LastUsed = Stopwatch.GetTimestamp() });
                    if (_opened.Count == 1) _closing.Change(KeptOpen, KeptOpen);
                }
            lock (opened)
            {
                if (opened.IsClosed) continue;
                try
                {
                    return what(opened.File ??= format.Open(_files, file));
                }
                catch (Exception problem) when (problem is not IOException)
                {
                    // Whatever a format throws of a file that is not what it should be, to be told as every file that cannot be read.
                    throw new IOException($"{file} cannot be looked into: {problem.Message}", problem);
                }
                finally
                {
                    opened.LastUsed = Stopwatch.GetTimestamp();
                }
            }
        }
    }

    /// <summary>Has the file at <paramref name="path"/> opened anew by who asks next: it is another now.</summary>
    public void Forget(string path)
    {
        Opened? opened;
        lock (_opened)
            if (!_opened.Remove(path, out opened)) return;
        Close(opened);
    }

    private void Close(Func<Opened, bool> which)
    {
        List<Opened> closed = [];
        lock (_opened)
        {
            foreach (var (path, opened) in _opened)
                if (which(opened) && _opened.Remove(path)) closed.Add(opened);
            if (_opened.Count == 0) _closing.Change(Timeout.Infinite, Timeout.Infinite);
        }
        closed.ForEach(Close);
    }

    private static void Close(Opened opened)
    {
        lock (opened)
        {
            opened.IsClosed = true;
            opened.File?.Dispose();
            opened.File = null;
        }
    }

    public void Dispose()
    {
        Close(static _ => true);
        _closing.Dispose();
    }
}
