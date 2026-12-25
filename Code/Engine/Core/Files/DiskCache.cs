// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.MemoryMappedFiles;

namespace Fluxion.Core.Files;

/// <summary>What is slow to make - a compiled shader, a compressed picture - kept on disk between runs, a file a key:
/// the key says everything that decides what is under it. A file is written whole beside its place and then moved there,
/// so that a process reading the folder never sees part of one. A file read is marked as written then, and once a
/// process, in the background, what no run has read or written for <see cref="KeptUnused"/> is deleted. Any thread calls
/// it; what cannot be read or written is only made again.</summary>
public sealed class DiskCache
{
    private const string Extension = ".bin";
    private const string PartExtension = ".part";

    /// <summary>How long a file no run reads or writes is kept, how long one a process left half written, and how old a file's mark may be
    /// when it is read before it gets another: a start reads hundreds of files, and to write to each of them would take longer.</summary>
    private static readonly TimeSpan KeptUnused = TimeSpan.FromDays(30), PartLeft = TimeSpan.FromDays(1), MarkedAnew = TimeSpan.FromDays(1);

    private int _trimmed;

    /// <summary>One in a folder of its own; null keeps nothing.</summary>
    public DiskCache(string? folder) => Folder = folder;

    private DiskCache(Func<string> folder) => _usualFolder = folder;

    /// <summary>The one every program on the engine shares under <paramref name="name"/>, in <see cref="Root"/>.</summary>
    public static DiskCache Shared(string name) => Shared(name, null);

    /// <param name="isForAll">Which files are of use on another computer; every one, where it is not said.</param>
    internal static DiskCache Shared(string name, Func<string, bool>? isForAll) => new(() => Path.Combine(Root, name)) { _name = name, _isForAll = isForAll };

    /// <summary>The folder all shared ones are in, Fluxion's in the system's for programs' local data unless a program says another
    /// (<see cref="Application.GameApplicationOptions.CacheRoot"/>) before anything is read of them.</summary>
    public static string Root { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fluxion");

    /// <summary>The folder an exported game has beside its program with what was made ahead for it, a folder in it for each shared
    /// cache. It is looked in where a player's computer has not kept something itself, and never written in.</summary>
    public const string MadeFolder = "made";
    /// <summary>That folder's place; null looks in none.</summary>
    internal static string? MadeRoot { get; set; } = Path.Combine(AppContext.BaseDirectory, MadeFolder);
    /// <summary>Where a copy goes of all that is read of the shared ones and written to them from here on, for an export; null
    /// copies nothing.</summary>
    internal static string? CopyUsedTo { get; set; }
    private string? _name;
    private Func<string, bool>? _isForAll;
    private readonly Func<string>? _usualFolder;
    private string? _folder;
    private bool _hasOwnFolder;

    /// <summary>The folder it is in; null keeps nothing.</summary>
    public string? Folder
    {
        get => _hasOwnFolder ? _folder : _usualFolder!();
        set => (_folder, _hasOwnFolder) = (value, true);
    }

    private string? PathOf(ReadOnlySpan<byte> key) => Folder is { } folder ? Path.Combine(folder, Convert.ToHexString(key) + Extension) : null;

    /// <summary>What is kept under <paramref name="key"/>; null where there is nothing, or where another process is
    /// replacing it.</summary>
    public byte[]? Read(ReadOnlySpan<byte> key) => Read(key, static file =>
    {
        var bytes = GC.AllocateUninitializedArray<byte>((int)file.Length);
        file.ReadExactly(bytes);
        return bytes;
    });

    /// <summary>The file kept under <paramref name="key"/> as memory, of which only what is looked at is read; null where there is none,
    /// and where it has fewer than <paramref name="least"/> bytes. Something newer can be kept under the key meanwhile.</summary>
    public MappedFile? Map(ReadOnlySpan<byte> key, long least) => Read(key, file => file.Length >= least ? new MappedFile(file) : null);

    /// <summary>What <paramref name="read"/> makes of the file kept under <paramref name="key"/>; null where there is none,
    /// where it says null, and where the file ends too early.</summary>
    public T? Read<T>(ReadOnlySpan<byte> key, Func<FileStream, T?> read) where T : class
    {
        if (PathOf(key) is not { } path) return null;
        if (Interlocked.Exchange(ref _trimmed, 1) == 0) ThreadPool.QueueUserWorkItem(Trim, Folder!, preferLocal: false);
        var isMade = false;
        if (!File.Exists(path))
        {
            if (_name is null || _hasOwnFolder || MadeRoot is null) return null;
            path = Path.Combine(MadeRoot, _name, Path.GetFileName(path));
            if (!File.Exists(path)) return null;
            isMade = true;
        }
        try
        {
            T? made;
            // Read in one go, or in a few large parts: a buffer between would only be copied through.
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 0)) made = read(file);
            if (made is null) return null;
            if (!isMade) MarkUsed(path);
            CopyUsed(path);
            return made;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Keeps <paramref name="bytes"/> under <paramref name="key"/>, in place of any there before.</summary>
    public void Write(ReadOnlySpan<byte> key, byte[] bytes) => Write(key, file => file.Write(bytes));

    /// <summary>Keeps what <paramref name="write"/> writes under <paramref name="key"/>, in place of any there before.</summary>
    public void Write(ReadOnlySpan<byte> key, Action<FileStream> write)
    {
        if (PathOf(key) is not { } path) return;
        var partial = $"{path}.{Environment.ProcessId}.{Environment.CurrentManagedThreadId}{PartExtension}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using (var file = File.Create(partial)) write(file);
            Replace(path, partial);
            CopyUsed(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(partial);
        }
    }

    private void CopyUsed(string path)
    {
        if (CopyUsedTo is not { } folder || _name is null || _hasOwnFolder || _isForAll?.Invoke(path) == false) return;
        var copy = Path.Combine(folder, _name, Path.GetFileName(path));
        if (File.Exists(copy)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(path, copy);
        }
        catch (IOException) when (File.Exists(copy))
        {
            // Another thread read the same and copies it.
        }
    }

    /// <summary>Puts a file whole in place of another, which a process may hold as memory: it is then moved aside and deleted, and lasts for
    /// that process until it lets go.</summary>
    private static void Replace(string path, string with)
    {
        try
        {
            File.Move(with, path, overwrite: true);
        }
        catch (UnauthorizedAccessException) when (File.Exists(path))
        {
            var aside = with + PartExtension;
            File.Move(path, aside);
            File.Move(with, path, overwrite: true);
            TryDelete(aside);
        }
    }

    /// <summary>Marks a file read as written now, unless it was lately, so that <see cref="Trim"/> keeps it; one another process is
    /// replacing is new already.</summary>
    private static void MarkUsed(string path)
    {
        try
        {
            var now = DateTime.UtcNow;
            if (now - File.GetLastWriteTimeUtc(path) >= MarkedAnew) File.SetLastWriteTimeUtc(path, now);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>Deletes the files no run has read or written for <see cref="KeptUnused"/>, and those a process stopped
    /// writing more than <see cref="PartLeft"/> ago. One another process is using is left for a later run.</summary>
    internal static void Trim(string folder)
    {
        try
        {
            var now = DateTime.UtcNow;
            foreach (var file in new DirectoryInfo(folder).EnumerateFiles())
            {
                var kept = file.Extension switch { Extension => KeptUnused, PartExtension => PartLeft, _ => TimeSpan.MaxValue };
                if (kept != TimeSpan.MaxValue && now - file.LastWriteTimeUtc >= kept) TryDelete(file.FullName);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>A file on disk as memory to read.</summary>
public sealed unsafe class MappedFile : IDisposable
{
    private readonly MemoryMappedFile _file;
    private readonly MemoryMappedViewAccessor _view;

    /// <summary>The whole of an open file, which may be closed after.</summary>
    public MappedFile(FileStream file)
    {
        Length = file.Length;
        _file = MemoryMappedFile.CreateFromFile(file, mapName: null, capacity: 0, MemoryMappedFileAccess.Read, HandleInheritability.None, leaveOpen: true);
        _view = _file.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
        byte* start = null;
        _view.SafeMemoryMappedViewHandle.AcquirePointer(ref start);
        Start = start;
    }

    public byte* Start { get; }
    public long Length { get; }

    /// <summary>The memory is gone after this.</summary>
    public void Dispose()
    {
        _view.SafeMemoryMappedViewHandle.ReleasePointer();
        _view.Dispose();
        _file.Dispose();
    }
}
