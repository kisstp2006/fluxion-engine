// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Assets;
using Fluxion.Vfs;

namespace Fluxion.Core.Files;

/// <summary>A game's files, by the names it gives them, over one virtual file system:
/// <list type="bullet">
/// <item><c>res://</c>, the project's: its folder while it is worked on, its pack once it ships;</item>
/// <item><c>user://</c>, the player's own folder, where saves and settings go, made when first written to;</item>
/// <item><c>program://</c>, beside the running program: what a launcher put there, only read;</item>
/// <item><c>uid://</c>, an asset by its id, wherever its file is now.</item>
/// </list>
/// What is inside a file is read by its path, a <c>#</c> and its name, where something knows such files (<see cref="InnerFiles"/>):
/// <c>res://robot.glb#image/1</c>.
/// Any other path is the system's own. Which source answers a name is the mount table's business, so a shipped game,
/// a patched one and one being worked on read with the same calls. Any thread may call it: the mount table is used by
/// one at a time.
/// <code>
/// var text = files.ReadText("res://dialogue/intro.txt");
/// files.WriteText("user://saves/one.json", save);
/// </code></summary>
public sealed class GameFiles : IDisposable
{
    public const string ProjectScheme = "res://";
    public const string UserScheme = "user://";
    public const string ProgramScheme = "program://";

    // The mounts behind the schemes: a virtual path takes no colon, so "res://a" is "res/a" inside.
    private const string ProjectMount = "res";
    private const string UserMount = "user";
    private const string ProgramMount = "program";

    /// <summary>What a file is called while it is being written.</summary>
    private const string PartExtension = ".part";

    private readonly VirtualFileSystem _files = new();
    /// <summary>The mount table is used from one thread at a time; loading threads read through it too.</summary>
    private readonly Lock _guard = new();
    private bool _userMounted;
    /// <summary>What is read in the place of the files on the disk, by their <c>res://</c> paths.</summary>
    private readonly Dictionary<string, byte[]> _laid = new(StringComparer.Ordinal);
    private readonly OpenedFiles _opened;

    /// <summary>The project at <paramref name="projectRoot"/>, the player's files under <paramref name="userRoot"/>,
    /// and the program's folder, the running program's own when none is given. The project is written to only when
    /// <paramref name="projectWritable"/>: by an editor, never by a shipped game. The files under
    /// <paramref name="overlayRoot"/> are read before the project's: see <see cref="Application.GameApplicationOptions.OverlayRoot"/>.</summary>
    public GameFiles(string projectRoot, string userRoot, string? programRoot = null, bool projectWritable = false, string? overlayRoot = null)
    {
        ProjectRoot = Path.GetFullPath(projectRoot);
        UserRoot = Path.GetFullPath(userRoot);
        ProgramRoot = Path.GetFullPath(programRoot ?? AppContext.BaseDirectory);
        Assets = new AssetDatabase(ProjectRoot, overlayRoot);
        _opened = new OpenedFiles(this);
        try
        {
            _files.MountDirectory(ProjectMount, ProjectRoot, projectWritable);
            if (Directory.Exists(overlayRoot)) _files.MountDirectory(ProjectMount, Path.GetFullPath(overlayRoot));
            _files.MountDirectory(ProgramMount, ProgramRoot);
            if (Directory.Exists(UserRoot)) MountUser();
        }
        catch
        {
            _opened.Dispose();
            _files.Dispose();
            throw;
        }
    }

    public string ProjectRoot { get; }
    public string UserRoot { get; }
    public string ProgramRoot { get; }
    /// <summary>The project's assets by id, which <c>uid://</c> paths are found through.</summary>
    public AssetDatabase Assets { get; }

    /// <summary>Where a game called <paramref name="gameName"/> keeps the player's files when nothing says otherwise:
    /// a folder of that name in the one the system keeps for programs' data. <c>Studio/Game</c> is a folder in another.</summary>
    public static string DefaultUserRoot(string gameName)
    {
        static string Folder(string name) => string.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        var name = Path.Combine([.. gameName.Split('/').Select(Folder).Where(folder => folder.Length > 0)]);
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), name.Length > 0 ? name : "fluxion");
    }

    private void MountUser()
    {
        _files.MountDirectory(UserMount, UserRoot, writable: true);
        _userMounted = true;
    }

    /// <summary>The player's folder ready for a <c>user://</c> path: made and mounted when it is to be written to,
    /// mounted when another program made it meanwhile.</summary>
    private bool UserReady(bool writing)
    {
        if (_userMounted) return true;
        if (writing) Directory.CreateDirectory(UserRoot);
        else if (!Directory.Exists(UserRoot)) return false;
        MountUser();
        return true;
    }

    /// <summary>The name inside the mount table for a scheme path; null for the system's own path, and for a
    /// <c>user://</c> path before the player's folder exists, when only reading.</summary>
    private string? Inside(string path, bool writing, out bool system)
    {
        system = false;
        if (path.StartsWith(ProjectScheme, StringComparison.Ordinal)) return Under(ProjectMount, path, ProjectScheme);
        if (path.StartsWith(UserScheme, StringComparison.Ordinal))
            return UserReady(writing) ? Under(UserMount, path, UserScheme) : null;
        if (path.StartsWith(ProgramScheme, StringComparison.Ordinal)) return Under(ProgramMount, path, ProgramScheme);
        if (path.StartsWith(AssetId.Scheme, StringComparison.Ordinal))
            return AssetId.TryParse(path, out var id) && Assets.PathOf(id) is { } found ? Inside(found, writing, out system) : null;
        system = true;
        return null;
    }

    private static string Under(string mount, string path, string scheme) =>
        path.Length == scheme.Length ? mount : string.Concat(mount, "/", path.AsSpan(scheme.Length));

    /// <summary>Whether there is a file or a folder at the path. A folder in the mount table is one with something
    /// in it, as a pack has no empty folders.</summary>
    public bool Exists(string path)
    {
        lock (_guard)
        {
            var inside = Inside(path, writing: false, out var system);
            if (IsLaid(path, out _)) return true;
            if (system) return File.Exists(path) || Directory.Exists(path);
            return inside is not null && (_files.Exists(inside) || _files.List(inside + "/*").Length > 0);
        }
    }

    /// <summary>Has <paramref name="bytes"/> read in the place of the project's file at <paramref name="path"/>, <c>res://</c> or
    /// <c>uid://</c>, whether there is one on the disk or not: what an editor holds and has not saved. Null takes it away, and
    /// the disk's is read again. Writing to the file and listing its folder go to the disk as before. What was read already
    /// is read again by <see cref="Resources.ResourceManager.Reload"/>.</summary>
    public void Lay(string path, byte[]? bytes)
    {
        var file = Assets.PathOf(path) ?? path;
        if (!file.StartsWith(ProjectScheme, StringComparison.Ordinal)) throw new ArgumentException($"{path} is no file of the project", nameof(path));
        lock (_guard)
        {
            if (bytes is null) _laid.Remove(file);
            else _laid[file] = [.. bytes];
        }
        ForgetInside(file);
        Laid?.Invoke(file);
    }

    /// <summary>Something else is read in the place of a file from now on, or the file itself again (<see cref="Lay"/>): its <c>res://</c> path, on the thread that laid it.</summary>
    public event Action<string>? Laid;

    /// <summary>Whether something else is read in the place of the project's file at <paramref name="path"/> (<see cref="Lay"/>).</summary>
    public bool IsLaid(string path)
    {
        lock (_guard) return IsLaid(path, out _);
    }

    /// <summary>The other files that what is inside the file at <paramref name="path"/> is made of (<see cref="OpenedFile.MadeOf"/>).</summary>
    internal IReadOnlyCollection<string> MadeOfInside(string path) => _opened.MadeOf(AssetDatabase.FileOf(path));

    /// <summary>Has what is inside the file at <paramref name="path"/> looked for anew, as the file changed, or how it is brought in.</summary>
    internal void ForgetInside(string path) =>
        _opened.Forget(path.EndsWith(ImportFile.Extension, StringComparison.OrdinalIgnoreCase) ? path[..^ImportFile.Extension.Length] : path);

    private bool IsLaid(string path, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out byte[]? bytes)
    {
        bytes = null;
        return _laid.Count > 0 && _laid.TryGetValue(Assets.PathOf(path) ?? path, out bytes);
    }

    /// <summary>The whole file; <see cref="FileNotFoundException"/> when there is none.</summary>
    public byte[] ReadBytes(string path)
    {
        if (TryReadBytes(path, out var bytes)) return bytes;
        throw new FileNotFoundException($"no file at {path}", path);
    }

    /// <summary>The whole file; false when there is none.</summary>
    public bool TryReadBytes(string path, out byte[] bytes)
    {
        if (TryReadFile(path, out bytes)) return true;
        if (!path.Contains(AssetDatabase.PartSeparator) || _opened.Read(Assets.PathOf(path) ?? path) is not { } found) return false;
        bytes = found;
        return true;
    }

    private bool TryReadFile(string path, out byte[] bytes)
    {
        string? inside;
        bool system;
        lock (_guard)
        {
            if (IsLaid(path, out var laid))
            {
                bytes = [.. laid];
                return true;
            }
            inside = Inside(path, writing: false, out system);
            if (!system)
                try
                {
                    bytes = inside is not null ? _files.Read(inside) : [];
                    return inside is not null;
                }
                catch (VfsException missing) when (missing.Status == VfsStatus.NotFound)
                {
                    bytes = [];
                    return false;
                }
        }
        var found = File.Exists(path);
        bytes = found ? File.ReadAllBytes(path) : [];
        return found;
    }

    public string ReadText(string path) => Encoding.UTF8.GetString(ReadBytes(path));

    public bool TryReadText(string path, out string text)
    {
        var found = TryReadBytes(path, out var bytes);
        text = found ? Encoding.UTF8.GetString(bytes) : "";
        return found;
    }

    /// <summary>Over what the file held, its folders made. Only <c>user://</c>, a writable project, and the system's
    /// own paths take it. The file holds what it held or all of <paramref name="bytes"/>, never a part of them: a save
    /// that a crash or a power cut stops leaves the older one whole.</summary>
    public void WriteBytes(string path, ReadOnlySpan<byte> bytes)
    {
        lock (_guard)
        {
            var inside = Inside(path, writing: true, out var system);
            if (!system)
            {
                if (inside is null) throw new FileNotFoundException($"{path} names no asset to write to", path);
                _files.Write(inside, bytes);
                return;
            }
        }
        if (Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder) Directory.CreateDirectory(folder);
        var part = path + PartExtension;
        try
        {
            using (var file = File.Create(part))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(part, path, overwrite: true);
        }
        catch
        {
            File.Delete(part);
            throw;
        }
    }

    /// <summary>The names of the files in a folder, not those in folders within it, sorted: none where there is no such
    /// folder.</summary>
    public IReadOnlyList<string> ListFiles(string folder)
    {
        folder = folder.TrimEnd('/') is var trimmed && trimmed.EndsWith(':') ? folder : trimmed;
        lock (_guard)
        {
            var inside = Inside(folder, writing: false, out var system);
            var found = system ? Directory.Exists(folder) ? Directory.GetFiles(folder) : []
                : inside is null ? [] : _files.List(inside + "/*");
            return [.. found.Select(file => Path.GetFileName(file)).Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>Takes the file away, for good; false where there is none. What can be written can be deleted.</summary>
    public bool Delete(string path)
    {
        lock (_guard)
        {
            var inside = Inside(path, writing: false, out var system);
            if (system ? !File.Exists(path) : inside is null || !_files.Exists(inside)) return false;
            if (system) File.Delete(path);
            else _files.Remove(inside!);
            return true;
        }
    }

    public void WriteText(string path, string text) => WriteBytes(path, Encoding.UTF8.GetBytes(text));

    public void Dispose()
    {
        _opened.Dispose();
        lock (_guard) _files.Dispose();
    }
}
