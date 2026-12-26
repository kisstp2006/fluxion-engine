// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;

namespace Fluxion.Core.Assets;

/// <summary>Finds files inside files of a kind, so that whatever reads such a file finds it there as well: a picture in a model is
/// <c>res://robot.glb#image/1</c>, and a material of a MaterialX document <c>res://paint.mtlx#Red</c>, which is read as a <c>.mat3d</c>.
/// <see cref="GameFiles"/> hands out their bytes by these paths. A class that derives from it in the engine, a plugin or the game is found
/// as the code compiles, as every <see cref="FileFormat"/>.</summary>
public abstract class InnerFiles : FileFormat
{
    /// <summary>The ending of the files that <paramref name="part"/> is read as one of, <c>.mat3d</c>, told by its name alone; null for what is
    /// not read here. "" is the file as a whole, where all of it is read as another kind.</summary>
    public abstract string? EndingOf(string part);

    /// <summary>Opens the file at <paramref name="path"/>, on any thread. It is kept for a moment, for what else is asked of it.</summary>
    public abstract OpenedFile Open(GameFiles files, string path);

    /// <summary>The ending of the file at <paramref name="path"/>, one inside another too; null for a part that nothing reads.</summary>
    public static string? EndingAt(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var mark = path.IndexOf(AssetDatabase.PartSeparator);
        return mark < 0 ? Path.GetExtension(path) : FileFormats.Of<InnerFiles>(path[..mark])?.EndingOf(path[(mark + 1)..]);
    }

    /// <summary>Where <see cref="GameFiles"/> have the bytes of what is at <paramref name="path"/> as a file with one of
    /// <paramref name="endings"/>: at the path itself, or for a whole file that is read as another kind at its path and a <c>#</c>; null
    /// where it is none.</summary>
    public static string? PathAs(string path, IReadOnlyList<string> endings)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (EndingAt(path) is { } ending && endings.Contains(ending, StringComparer.OrdinalIgnoreCase)) return path;
        return !path.Contains(AssetDatabase.PartSeparator) && FileFormats.Of<InnerFiles>(path)?.EndingOf("") is { } whole
               && endings.Contains(whole, StringComparer.OrdinalIgnoreCase) ? path + AssetDatabase.PartSeparator : null;
    }
}

/// <summary>A file that <see cref="InnerFiles"/> opened: one thread at a time asks it for what is inside.</summary>
public abstract class OpenedFile : IDisposable
{
    /// <summary>The bytes of the file that <paramref name="part"/> is; null where there is none.</summary>
    public abstract byte[]? Read(string part);

    /// <summary>The project's other files that what is inside is made of, by their paths: it is another once one of them changes.</summary>
    public virtual IReadOnlyCollection<string> MadeOf => [];

    public virtual void Dispose() => GC.SuppressFinalize(this);
}
