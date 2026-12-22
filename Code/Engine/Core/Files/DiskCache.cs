// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Core.Files;

/// <summary>What is slow to make - a compiled shader, a compressed picture - kept on disk between runs, a file a key:
/// the key says everything that decides what is under it. A file is written whole beside its place and then moved there,
/// so that a process reading the folder never sees part of one. A file read is marked as written then, and once a
/// process, in the background, what no run has read or written for <see cref="KeptUnused"/> is deleted. Any thread calls
/// it; what cannot be read or written is only made again.</summary>
public sealed class DiskCache(string? folder)
{
    private const string Extension = ".bin";
    private const string PartExtension = ".part";

    /// <summary>How long a file no run reads or writes is kept, and how long one a process left half written.</summary>
    private static readonly TimeSpan KeptUnused = TimeSpan.FromDays(30), PartLeft = TimeSpan.FromDays(1);

    private int _trimmed;

    /// <summary>The folder it is in; null keeps nothing.</summary>
    public string? Folder { get; set; } = folder;

    /// <summary>Fluxion's folder of that name in the system's for programs' local data, which every program on the
    /// engine shares.</summary>
    public static string SharedFolder(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fluxion", name);

    private string? PathOf(ReadOnlySpan<byte> key) => Folder is { } folder ? Path.Combine(folder, Convert.ToHexString(key) + Extension) : null;

    /// <summary>What is kept under <paramref name="key"/>; null where there is nothing, or where another process is
    /// replacing it.</summary>
    public byte[]? Read(ReadOnlySpan<byte> key) => Read(key, static file =>
    {
        var bytes = GC.AllocateUninitializedArray<byte>((int)file.Length);
        file.ReadExactly(bytes);
        return bytes;
    });

    /// <summary>What <paramref name="read"/> makes of the file kept under <paramref name="key"/>; null where there is none,
    /// where it says null, and where the file ends too early.</summary>
    public T? Read<T>(ReadOnlySpan<byte> key, Func<FileStream, T?> read) where T : class
    {
        if (PathOf(key) is not { } path) return null;
        if (Interlocked.Exchange(ref _trimmed, 1) == 0) ThreadPool.QueueUserWorkItem(Trim, Folder!, preferLocal: false);
        if (!File.Exists(path)) return null;
        try
        {
            T? made;
            // Read in one go, or in a few large parts: a buffer between would only be copied through.
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, bufferSize: 0)) made = read(file);
            if (made is not null) MarkUsed(path);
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
            File.Move(partial, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(partial);
        }
    }

    /// <summary>Marks a file read as written now, so that <see cref="Trim"/> keeps it; one another process is
    /// replacing is new already.</summary>
    private static void MarkUsed(string path)
    {
        try
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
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
