// SPDX-License-Identifier: MIT OR Apache-2.0
extern alias editor;
using System.Buffers.Binary;
using editor::Fluxion.Play;
using static Fluxion.Films.Tests.Program;

namespace Fluxion.Films.Tests;

/// <summary>Whole films, made by this program as a game of its own.</summary>
internal static class FilmTests
{
    private const int Width = 64, Height = 36, SampleBytes = 4, HeaderBytes = 44;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    /// <summary>A film and what was told while it was made.</summary>
    private sealed class Made : IDisposable
    {
        public string Folder { get; } = Directory.CreateTempSubdirectory("Fluxion film É ").FullName;
        public string Output => Path.Combine(Folder, "film");
        public List<FilmState> States { get; } = [];
        public List<PlayLine> Said { get; } = [];
        public PlayEnd? End { get; private set; }

        public async Task<Made> Of(FilmOrder order, Action<PlaySession, FilmState>? told = null)
        {
            using var play = new PlaySession(new PlayOptions
            {
                ProjectFolder = Folder, Program = typeof(FilmedGame).Assembly.Location, Film = order, Arguments = ["--user", Path.Combine(Folder, "user")], StopTime = Patience,
            });
            play.Said += Said.Add;
            play.FilmGoesOn += state =>
            {
                States.Add(state);
                told?.Invoke(play, state);
            };
            play.Start();
            End = await play.Completion.WaitAsync(Patience);
            return this;
        }

        public string[] Pictures => [.. Directory.GetFiles(Output, "*.png").Order(StringComparer.Ordinal)];
        /// <summary>How bright each picture is, from 0 to 1.</summary>
        public double[] Brightness => [.. Pictures.Select(static path => Fluxion.Image.Image.Decode(File.ReadAllBytes(path)).Pixels[0] / 255.0)];
        public string All => string.Join('\n', Said.Select(static line => line.Text));

        public void Dispose() => Directory.Delete(Folder, recursive: true);
    }

    private static FilmOrder Order(Made made) => new() { Output = made.Output, Form = FilmForm.Pictures, Width = Width, Height = Height, Rate = 10, To = 1 };

    /// <summary>One step for each picture: each shows the time it begins at.</summary>
    public static async Task Pictures()
    {
        using var made = new Made();
        await made.Of(Order(made) with { Preview = Path.Combine(made.Folder, "seen.png") });
        Check(made.End == new PlayEnd(PlayOutcome.Finished, 0), $"it ends by itself: {made.End}\n{made.All}");
        Check(made.Said.Any(static line => line.Text == "filmed: True, a window: False"), "the game knows that it is filmed, and has no window: " + made.All);
        Check(made.Pictures.Select(Path.GetFileName).SequenceEqual(Enumerable.Range(1, 10).Select(static number => $"{number:D4}.png")), "a second at ten pictures a second");
        var bright = made.Brightness;
        for (var picture = 0; picture < bright.Length; picture++) Near(bright[picture], FilmedGame.At(picture / 10.0), 0.006, $"picture {picture + 1}");
        Check(made.States is [{ Phase: FilmPhase.Preparing }, ..] && made.States[^1] is { Phase: FilmPhase.Done, Picture: 10, Count: 10, Fault: null }, "and all of it was told");
        Check(File.Exists(Path.Combine(made.Folder, "seen.png")) && made.States[^1].Previews > 0, "a small picture shows how far it is");
        var sound = File.ReadAllBytes(Path.Combine(made.Output, "sound.wav"));
        Check(sound.Length == HeaderBytes + 48000 * SampleBytes, $"a second of sound: {sound.Length}");
        for (var moment = 0; moment < 10; moment++)
        {
            var at = HeaderBytes + 4800 * moment * SampleBytes;
            Near(BinaryPrimitives.ReadInt16LittleEndian(sound.AsSpan(at)) / 32767.0, FilmedGame.At(moment / 10.0), 0.001, $"what is heard with picture {moment + 1}");
            Near(BinaryPrimitives.ReadInt16LittleEndian(sound.AsSpan(at + 2)) / 32767.0, -FilmedGame.At(moment / 10.0), 0.001, "on the other side");
        }
    }

    public static async Task TwiceTheSame()
    {
        using var first = new Made();
        using var second = new Made();
        await first.Of(Order(first) with { Steps = 3 });
        await second.Of(Order(second) with { Steps = 3 });
        foreach (var name in Directory.GetFiles(first.Output).Select(Path.GetFileName))
            Check(File.ReadAllBytes(Path.Combine(first.Output, name!)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(second.Output, name!))), $"{name} is the same to the last bit");
    }

    /// <summary>Four steps for each picture, the shutter open for two of them: the light of those together.</summary>
    public static async Task Steps()
    {
        static double Light(double screen) => screen <= 0.04045 ? screen / 12.92 : Math.Pow((screen + 0.055) / 1.055, 2.4);
        static double Screen(double light) => light <= 0.0031308 ? light * 12.92 : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
        using var made = new Made();
        await made.Of(Order(made) with { Steps = 4, Shutter = 180, HasSound = false });
        var bright = made.Brightness;
        Check(bright.Length == 10 && !File.Exists(Path.Combine(made.Output, "sound.wav")), "as many pictures, and no sound where none is asked for");
        for (var picture = 0; picture < bright.Length; picture++)
            Near(bright[picture], Screen((Light(FilmedGame.At(picture / 10.0)) + Light(FilmedGame.At(picture / 10.0 + 0.025))) / 2), 0.008, $"picture {picture + 1}");
        Check(made.States.Any(static state => state is { Phase: FilmPhase.Rendering, Step: 3, Steps: 4 }), "each step is told");
        var begun = made.Said.Select(static line => line.Text).Where(static text => text.StartsWith("step ", StringComparison.Ordinal));
        Check(begun.SequenceEqual(["step 0 of 2", "step 1 of 2", "step 2 of 2", "step 3 of 2", "step 0 of 2"]), "and what draws knows which of them is next: " + string.Join(", ", begun));
    }

    /// <summary>From the middle on: the game ran up to there, unseen at first.</summary>
    public static async Task Stretch()
    {
        using var made = new Made();
        await made.Of(Order(made) with { From = 2.5, To = 3 });
        var bright = made.Brightness;
        Check(bright.Length == 5, $"half a second: {bright.Length}");
        for (var picture = 0; picture < bright.Length; picture++) Near(bright[picture], FilmedGame.At(2.5 + picture / 10.0), 0.006, $"picture {picture + 1}");
        var sound = File.ReadAllBytes(Path.Combine(made.Output, "sound.wav"));
        Check(sound.Length == HeaderBytes + 24000 * SampleBytes, "and its sound");
        Near(BinaryPrimitives.ReadInt16LittleEndian(sound.AsSpan(HeaderBytes)) / 32767.0, FilmedGame.At(2.5), 0.001, "from the same time on");
    }

    /// <summary>What there is of it is a film.</summary>
    public static async Task Stopped()
    {
        using var made = new Made();
        Task? stopping = null;
        await made.Of(Order(made) with { To = 3600 }, (play, state) => stopping ??= state is { Phase: FilmPhase.Rendering, Picture: > 5 } ? play.StopAsync() : null);
        Check(made.End is { Outcome: PlayOutcome.Stopped, ExitCode: 0 } && made.States[^1].Phase == FilmPhase.Done, $"it ends where it is: {made.End}");
        Check(made.Pictures.Length is > 4 and < 3600 && File.Exists(Path.Combine(made.Output, "sound.wav")), $"with {made.Pictures.Length} pictures");
    }

    public static async Task Paused()
    {
        using var made = new Made();
        var (paused, isPaused) = (TimeSpan.Zero, false);
        var watch = new System.Diagnostics.Stopwatch();
        await made.Of(Order(made), (play, state) =>
        {
            if (watch.IsRunning && paused == TimeSpan.Zero) paused = watch.Elapsed;
            if (isPaused || state is not { Phase: FilmPhase.Rendering, Picture: 4 }) return;
            isPaused = play.PauseFilm(true);
            _ = Task.Run(async () =>
            {
                await Task.Delay(500);
                watch.Start();
                await Task.Delay(700);
                play.PauseFilm(false);
            });
        });
        Check(isPaused && paused.TotalMilliseconds > 500, $"it stands still for as long as it is told to: {paused}");
        var bright = made.Brightness;
        Check(bright.Length == 10, "and goes on to the end");
        for (var picture = 0; picture < bright.Length; picture++) Near(bright[picture], FilmedGame.At(picture / 10.0), 0.006, $"picture {picture + 1}, as though nothing had been");
    }

    public static async Task WholeVideo()
    {
        using var made = new Made();
        var film = Path.Combine(made.Folder, "film.mp4");
        await made.Of(Order(made) with { Form = FilmForm.Mp4, Output = film, Width = 320, Height = 180, Rate = 30, To = 2 });
        Check(made.End?.Outcome == PlayOutcome.Finished && File.Exists(film), $"{made.End}\n{made.All}");
        var seen = VideoFacts.Of(film);
        Check(seen is { Pictures: 60, HasSound: true }, seen.ToString());
        Near(seen.Seconds, 2, 0.1, "how long it lasts");
    }

    /// <summary>Why there is none is said in words.</summary>
    public static async Task NoPlace()
    {
        using var made = new Made();
        File.WriteAllText(made.Output, "a file where the folder was to be");
        await made.Of(Order(made));
        Check(made.States[^1] is { Phase: FilmPhase.Failed, Fault.Length: > 0 }, "a film that cannot be written has failed");
        Check(made.Said.Any(static line => line.Level == PlayLevel.Error), "and the log says so");
    }
}
