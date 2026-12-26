// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Files;
using Fluxion.Image;

namespace Fluxion.Core.Graphics;

/// <summary>Reads a kind of picture files, in 2D, in 3D, in the interface and for the window. A plugin or a game adds a kind by a class:
/// <code>
/// public sealed class LayeredPictures : PictureFormat
/// {
///     public override IReadOnlyList&lt;string&gt; Endings =&gt; [".psd"];
///     public override DecodedImage Decode(ReadOnlySpan&lt;byte&gt; file) { … return new DecodedImage(width, height, pixels); }
/// }
/// </code></summary>
public abstract class PictureFormat : FileFormat
{
    public override Type Import => typeof(PictureImport);

    /// <summary>The picture a file holds; what it throws is said in the log with the file's path.</summary>
    public abstract DecodedImage Decode(ReadOnlySpan<byte> file);

    /// <summary>Whether the file holds light as it is, linear and past one where it is brighter than white, as a picture of a real sky does.
    /// <see cref="DecodeLight"/> reads it then; what <see cref="Decode"/> gives of it ends at white.</summary>
    public virtual bool HoldsLight(ReadOnlySpan<byte> file) => false;

    /// <summary>The light of a file that holds it.</summary>
    public virtual DecodedFloatImage DecodeLight(ReadOnlySpan<byte> file) => throw new NotSupportedException($"{GetType().Name} says it holds light, and does not read it");

    /// <summary>How large the picture is, asked where it may not be decoded at all: worth a way of its own where the file says it at its
    /// start.</summary>
    public virtual (int Width, int Height) SizeOf(ReadOnlySpan<byte> file)
    {
        var picture = Decode(file);
        return (picture.Width, picture.Height);
    }
}

/// <summary>The kinds the engine's own library reads, whichever of them a file is, whatever its ending says.</summary>
internal sealed class LibraryPictures : PictureFormat
{
    public static readonly LibraryPictures Shared = new();

    public override IReadOnlyList<string> Endings { get; } = [".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi", ".hdr"];
    public override DecodedImage Decode(ReadOnlySpan<byte> file) => Image.Image.Decode(file);
    public override bool HoldsLight(ReadOnlySpan<byte> file) => Image.Image.KindOf(file) == ImageKind.Hdr;
    public override DecodedFloatImage DecodeLight(ReadOnlySpan<byte> file) => Image.Image.DecodeFloat(file);
    public override (int Width, int Height) SizeOf(ReadOnlySpan<byte> file) => Image.Image.SizeOf(file);
}

/// <summary>Reads pictures of every kind there is a <see cref="PictureFormat"/> for. Any thread may call it.</summary>
public static class PictureFormats
{
    public static IReadOnlyList<string> Endings => FileFormats.EndingsOf<PictureFormat>();

    /// <summary>The picture at <paramref name="path"/> in the game's files.</summary>
    public static DecodedImage Read(GameFiles files, string path) => Decode(files.Assets.PathOf(path) ?? path, files.ReadBytes(path));

    /// <summary>The picture in <paramref name="file"/>, the bytes of what is at <paramref name="path"/>. Throws an
    /// <see cref="ImageException"/> or an <see cref="IOException"/> where it is none.</summary>
    public static DecodedImage Decode(string path, ReadOnlySpan<byte> file) => Asked(path, file, static (format, file) => format.Decode(file));

    /// <summary>Whether that picture holds light past white; throws as <see cref="Decode"/> does.</summary>
    public static bool HoldsLight(string path, ReadOnlySpan<byte> file) => Asked(path, file, static (format, file) => format.HoldsLight(file));

    /// <summary>The light of a picture that holds it; throws as <see cref="Decode"/> does.</summary>
    public static DecodedFloatImage DecodeLight(string path, ReadOnlySpan<byte> file) => Asked(path, file, static (format, file) => format.DecodeLight(file));

    /// <summary>How large that picture is; throws as <see cref="Decode"/> does.</summary>
    public static (int Width, int Height) SizeOf(string path, ReadOnlySpan<byte> file) => Asked(path, file, static (format, file) => format.SizeOf(file));

    private delegate TAnswer Question<out TAnswer>(PictureFormat format, ReadOnlySpan<byte> file);

    private static TAnswer Asked<TAnswer>(string path, ReadOnlySpan<byte> file, Question<TAnswer> question)
    {
        var format = Of(path);
        try
        {
            return question(format, file);
        }
        catch (Exception problem) when (problem is not (ImageException or IOException))
        {
            throw Unread(path, format, problem);
        }
    }

    /// <summary>Whether the engine's own library reads the file at <paramref name="path"/>, and no plugin's or game's format does.</summary>
    public static bool IsReadByLibrary(string path) => Of(path) is LibraryPictures;

    /// <summary>What says, beside its bytes, what is made of a file, for what is kept on disk of it: nothing for the engine's own kinds.</summary>
    public static string MarkOf(string path) => Of(path) is var format and not LibraryPictures ? $" by {format.GetType().FullName} {format.Version}" : "";

    /// <summary>A file of any other ending is left to the engine's library too, which goes by what is in it.</summary>
    private static PictureFormat Of(string path) => FileFormats.Of<PictureFormat>(path) ?? LibraryPictures.Shared;

    private static IOException Unread(string path, PictureFormat format, Exception problem) => new($"{path}: {format.GetType().Name} cannot read it: {problem.Message}", problem);
}
