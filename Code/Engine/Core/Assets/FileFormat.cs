// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Assets;

/// <summary>Reads one kind of files, known by their endings: a picture's (<see cref="Graphics.PictureFormat"/>), a sound's, or what else
/// a plugin asks <see cref="FileFormats"/> for. A class that derives from one in the engine, a plugin or the game is found as the code
/// compiles, and needs no other word: its public constructor takes nothing. Any thread may use it.</summary>
public abstract class FileFormat
{
    /// <summary>The files it reads: <c>.psd</c>.</summary>
    public abstract IReadOnlyList<string> Endings { get; }

    /// <summary>The <see cref="ImportSettingsAttribute"/> class its files are brought in by; null for none.</summary>
    public virtual Type? Import => null;

    /// <summary>To be raised when it makes something else of a file than it did: what is kept on disk of an earlier one is then made
    /// again.</summary>
    public virtual int Version => 0;
}

/// <summary>The file formats of every assembly of the game, handed in by the generated code as each loads. Of two that read files with
/// one ending, the one handed in last does: a game's goes before a plugin's, and a plugin's before the engine's.</summary>
public static class FileFormats
{
    private static readonly Lock Guard = new();
    /// <summary>Never changed, but exchanged for another: it is read without a lock.</summary>
    private static volatile FileFormat[] _all = [];

    public static void Add(FileFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        lock (Guard) _all = [.. _all, format];
        LoadedCode.WhenUnloaded(format.GetType().Assembly, Forget);
    }

    private static void Forget(System.Reflection.Assembly assembly)
    {
        lock (Guard) _all = [.. _all.Where(format => format.GetType().Assembly != assembly)];
    }

    /// <summary>What reads the file at <paramref name="path"/> as a <typeparamref name="T"/> does; null where nothing reads its ending.</summary>
    public static T? Of<T>(string path) where T : FileFormat
    {
        var ending = Path.GetExtension(path);
        var all = _all;
        for (var index = all.Length - 1; index >= 0; index--)
            if (all[index] is T format && format.Endings.Contains(ending, StringComparer.OrdinalIgnoreCase)) return format;
        return null;
    }

    /// <summary>The endings of all the files that are read as a <typeparamref name="T"/> does.</summary>
    public static IReadOnlyList<string> EndingsOf<T>() where T : FileFormat => EndingsOf(static format => format is T);

    /// <summary>The endings of the files brought in by the import settings of class <paramref name="settings"/>.</summary>
    internal static IReadOnlyList<string> EndingsBroughtInBy(Type settings) => EndingsOf(format => format.Import == settings);

    private static IReadOnlyList<string> EndingsOf(Func<FileFormat, bool> isAsked) =>
        [.. _all.Where(isAsked).SelectMany(static format => format.Endings).Distinct(StringComparer.OrdinalIgnoreCase)];
}
