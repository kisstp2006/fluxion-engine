// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Text;
using Fluxion.Play;
using Fluxion.PlayJoin.Film;
using static Fluxion.Films.Tests.Program;

namespace Fluxion.Films.Tests;

/// <summary>What a film is written as, without a game.</summary>
internal static class FileTests
{
    /// <summary>Pictures are added as light is.</summary>
    public static void Light()
    {
        var exposed = new ExposedPicture(2, 1);
        var picture = new byte[8];
        exposed.Expose(new byte[] { 10, 20, 30, 0, 255, 128, 1, 255 });
        exposed.Develop(picture);
        Check(picture is [10, 20, 30, 255, 255, 128, 1, 255], "one alone stays as it is, and nothing shines through it");
        exposed.Expose(new byte[] { 0, 0, 0, 255, 255, 255, 255, 255 });
        exposed.Expose(new byte[] { 255, 255, 255, 255, 255, 255, 255, 255 });
        exposed.Develop(picture);
        // Half of the light is 188 of a screen's 255.
        Check(picture is [188, 188, 188, 255, 255, 255, 255, 255], "half the time dark and half bright is half the light: " + picture[0]);
        exposed.Expose(new byte[] { 5, 5, 5, 255, 7, 7, 7, 255 });
        exposed.Develop(picture);
        Check(picture[0] == 5 && picture[4] == 7, "the next begins in the dark");
    }

    public static void Colours()
    {
        foreach (var (red, green, blue, bright, first, second) in (ReadOnlySpan<(byte, byte, byte, int, int, int)>)
                 [(0, 0, 0, 16, 128, 128), (255, 255, 255, 235, 128, 128), (255, 0, 0, 63, 102, 240), (0, 255, 0, 173, 42, 26), (0, 0, 255, 32, 240, 118)])
        {
            var pixels = new byte[4 * 2 * 4];
            for (var at = 0; at < pixels.Length; at += 4) (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = (red, green, blue, 255);
            var video = new byte[VideoColours.SizeOf(4, 2)];
            VideoColours.Write(pixels, 4, 2, video);
            for (var at = 0; at < 8; at++) Near(video[at], bright, 1, $"how bright {red} {green} {blue} is");
            Near(video[8], first, 1, $"the first number of the colour {red} {green} {blue}");
            Near(video[9], second, 1, $"the second number of the colour {red} {green} {blue}");
            Check(video[10] == video[8] && video[11] == video[9], "all of one colour");
        }
    }

    public static void Small()
    {
        var pixels = new byte[4 * 2 * 4];
        for (var at = 0; at < pixels.Length; at++) pixels[at] = (byte)(at % 8 < 4 ? 100 : 200);
        var small = SmallPicture.Shrink(pixels, 4, 2, 2);
        Check(small.Length == 2 * 4 && small.All(value => value == 150), "each is the middle of four");
    }

    public static void Rates()
    {
        foreach (var (rate, count, seconds) in (ReadOnlySpan<(double, uint, uint)>)[(24, 24, 1), (60, 60, 1), (23.976, 24000, 1001), (29.97, 30000, 1001), (59.94, 60000, 1001), (12.5, 12500, 1000)])
            Check(Mp4File.RateOf(rate) == (count, seconds), $"{rate} pictures a second are {Mp4File.RateOf(rate)}");
        Check(new FilmOrder { Output = "", From = 1, To = 3, Rate = 24 }.Count == 48 && new FilmOrder { Output = "", From = 1, To = 1 }.Count == 1, "how many pictures a stretch has");
    }

    public static void Order()
    {
        var order = new FilmOrder { Output = "C:/films/a \"b\" é.mp4", Form = FilmForm.Pictures, Rate = 23.976, Steps = 8, Shutter = 180, From = 1.5, To = 9, Quality = "ultra", Begin = ["timeline.play x"] };
        var read = FilmWire.Read(FilmWire.Write(order));
        Check(read with { Begin = order.Begin } == order && read.Begin is ["timeline.play x"], "an order is what it was");
        var state = new FilmState(FilmPhase.Rendering, 3, 48, 2, 8, 1);
        Check(FilmWire.ReadState(FilmWire.Write(state)) == state, "and so is how far it is");
        Check(FilmWire.ReadState("{\"level\":\"info\"}") is null && FilmWire.ReadState("") is null && FilmWire.ReadState("{\"film\":nothing}") is null, "other lines are none");
        Check(FilmWire.UnfinishedOf("C:/films/a.mp4") == "C:/films/a.unfinished.mp4", "what is not finished has a name of its own");
    }

    public static void Sound()
    {
        var folder = Directory.CreateTempSubdirectory("Fluxion films ").FullName;
        try
        {
            using (var wave = new WaveFile(Path.Combine(folder, "a.wav")))
            {
                wave.Write([1, -1, 2, -2]);
                wave.Finish();
                wave.Write([3, -3]);
                wave.Finish();
            }
            var file = File.ReadAllBytes(Path.Combine(folder, "a.wav"));
            Check(Encoding.ASCII.GetString(file, 0, 4) == "RIFF" && Encoding.ASCII.GetString(file, 8, 8) == "WAVEfmt " && Encoding.ASCII.GetString(file, 36, 4) == "data", "its parts");
            Check(BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(4)) == file.Length - 8 && BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(40)) == 12, "their sizes");
            Check(BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(22)) == 2 && BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(24)) == 48000, "two channels, 48,000 times a second");
            Check(file.Length == 44 + 12 && BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(54)) == -3, "every sample");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>A second of a video with sound, by Windows' encoder.</summary>
    public static void Video()
    {
        const int Width = 320, Height = 180, Rate = 30;
        var folder = Directory.CreateTempSubdirectory("Fluxion films ").FullName;
        try
        {
            var order = new FilmOrder { Output = Path.Combine(folder, "deeper", "a.mp4"), Width = Width, Height = Height, Rate = Rate, To = 1 };
            var (pixels, sound) = (new byte[Width * Height * 4], new short[FilmFile.SoundRate / Rate * FilmFile.Channels]);
            using (var video = new Mp4File(order))
            {
                for (var picture = 0; picture < order.Count; picture++)
                {
                    Array.Fill(pixels, (byte)(picture * 8));
                    for (var at = 0; at < sound.Length; at++) sound[at] = (short)(at * 100);
                    video.Write(pixels, sound);
                    if (picture == 0) Check(File.Exists(FilmWire.UnfinishedOf(order.Output)) && !File.Exists(order.Output), "until it is there it has another name");
                }
                video.Finish();
            }
            Check(!File.Exists(FilmWire.UnfinishedOf(order.Output)), "which is gone then");
            var seen = VideoFacts.Of(order.Output);
            Check(seen.Pictures == order.Count && seen.HasSound, $"it has its pictures and a sound: {seen}");
            Near(seen.Seconds, 1, 0.1, "how long it lasts");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

/// <summary>What an MP4 says of itself.</summary>
internal readonly record struct VideoFacts(int Pictures, bool HasSound, double Seconds)
{
    /// <summary>An MP4 is boxes in boxes, each with its size and a name of four letters.</summary>
    public static VideoFacts Of(string path)
    {
        var file = File.ReadAllBytes(path);
        var (pictures, hasSound, seconds) = (0, false, 0.0);
        foreach (var movie in Within(file, 0, file.Length, "moov"))
        {
            foreach (var header in Within(file, movie.From, movie.To, "mvhd"))
            {
                // Its second version has longer times.
                var isLong = file[header.From] == 1;
                var at = header.From + 4 + (isLong ? 16 : 8);
                seconds = (isLong ? BinaryPrimitives.ReadUInt64BigEndian(file.AsSpan(at + 4)) : BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at + 4))) / (double)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at));
            }
            foreach (var track in Within(file, movie.From, movie.To, "trak"))
                foreach (var media in Within(file, track.From, track.To, "mdia"))
                {
                    var kind = Within(file, media.From, media.To, "hdlr").Select(handler => Encoding.ASCII.GetString(file, handler.From + 8, 4)).Single();
                    hasSound |= kind == "soun";
                    if (kind != "vide") continue;
                    foreach (var info in Within(file, media.From, media.To, "minf"))
                        foreach (var table in Within(file, info.From, info.To, "stbl"))
                            foreach (var sizes in Within(file, table.From, table.To, "stsz")) pictures = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(sizes.From + 8));
                }
        }
        return new(pictures, hasSound, seconds);
    }

    private static List<(int From, int To)> Within(byte[] file, int from, int to, string name)
    {
        var found = new List<(int, int)>();
        for (var at = from; at + 8 <= to;)
        {
            var (size, head) = ((long)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(at)), 8);
            if (size == 1) (size, head) = (BinaryPrimitives.ReadInt64BigEndian(file.AsSpan(at + 8)), 16);
            if (size < head) break;
            if (Encoding.ASCII.GetString(file, at + 4, 4) == name) found.Add((at + head, (int)(at + size)));
            at += (int)size;
        }
        return found;
    }
}
