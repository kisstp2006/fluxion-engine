// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Image;

/// <summary>Pictures written as a side's length and the letter of their one colour: a format of a game's own.</summary>
public sealed class LetterPictures : PictureFormat
{
    /// <summary>How many it decoded.</summary>
    public static int Decoded;

    public override IReadOnlyList<string> Endings => [".letter", ".LTR"];

    public override DecodedImage Decode(ReadOnlySpan<byte> file)
    {
        Interlocked.Increment(ref Decoded);
        var words = Encoding.UTF8.GetString(file).Split(' ');
        var (side, brightness) = (int.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture), (byte)words[1][0]);
        var pixels = new byte[side * side * 4];
        Array.Fill(pixels, brightness);
        return new DecodedImage(side, side, pixels);
    }
}

/// <summary>Reads one of the endings that another format has too, and is handed in after it.</summary>
public sealed class NewerLetterPictures : PictureFormat
{
    public override IReadOnlyList<string> Endings => [".ltr"];
    public override int Version => 3;
    public override DecodedImage Decode(ReadOnlySpan<byte> file) => new(1, 2, new byte[8]);
}

internal static partial class Program
{
    /// <summary>Files of a kind that only the game knows, read wherever the engine reads its own.</summary>
    private static void FormatsRead()
    {
        using var files = ProjectOf("formats", ("one.letter", "4 A"), ("bad.letter", "four A"), ("two.ltr", ""), ("named.png", "neither"));
        var picture = PictureFormats.Read(files, "res://one.letter");
        Check((picture.Width, picture.Height, picture.Kind) == (4, 4, ImageKind.None) && picture.Pixels.All(value => value == 'A'), "a picture of the game's own kind");
        Check(PictureFormats.Read(files, files.Assets.EnsureId("res://one.letter").ToString()).Width == 4, "found by its id too");
        Check(PictureFormats.SizeOf("res://one.letter", "7 B"u8) == (7, 7), "its size where the format has no quicker way to it");
        Check(PictureFormats.Read(files, "res://two.ltr").Height == 2 && FileFormats.Of<PictureFormat>("res://two.LTR") is NewerLetterPictures, "of two that read an ending, the one handed in last does");
        Check(PictureFormats.Endings.SequenceEqual([".png", ".jpg", ".jpeg", ".tga", ".bmp", ".qoi", ".hdr", ".letter", ".LTR"]), "all the endings, each once: " + string.Join(' ', PictureFormats.Endings));
        Check(ImportSettingsCatalog.For("res://one.LETTER").Single() == ImportSettingsCatalog.For("res://hero.png").Single(), "it is brought in by the settings of every picture");
        Check(PictureFormats.MarkOf("one.letter") == " by LetterPictures 0" && PictureFormats.MarkOf("two.ltr") == " by NewerLetterPictures 3" && PictureFormats.MarkOf("hero.png") == "",
              "what is kept on disk of it is kept as made by it: " + PictureFormats.MarkOf("one.letter"));

        string? Said(string path)
        {
            try
            {
                PictureFormats.Read(files, path);
                return null;
            }
            catch (Exception problem) when (problem is IOException or ImageException)
            {
                return problem.Message;
            }
        }
        Check(Said("res://bad.letter") is { } wrong && wrong.Contains("res://bad.letter") && wrong.Contains(nameof(LetterPictures)), "one it cannot read is said with its file: " + Said("res://bad.letter"));
        Check(Said("res://named.png") is not null, "and one of the engine's kinds as it was");
        Check(PictureFormats.Decode("no ending", Image.EncodePng(new byte[16], 2, 2)).Kind == ImageKind.Png, "what has no ending is read by what is in it");
        try
        {
            _ = new DecodedImage(2, 2, new byte[15]);
            Check(false, "a picture has as many texels as it says");
        }
        catch (ArgumentException)
        {
        }
    }
}
