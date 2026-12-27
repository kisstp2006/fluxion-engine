// SPDX-License-Identifier: MIT OR Apache-2.0
// The words of sounds through a whole application with no window, its sound mixed here: lines as their sounds come to
// them, held, sought and stopped, the loudest first, what the player chose, and a picture of them. With an argument the
// picture is kept there.
using System.Text;
using Fluxion.Audio;
using Fluxion.Core.Application;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Subtitles;
using Fluxion.Plugins.UI;

const uint SampleRate = 8000, Width = 1280, Height = 720;
const int SoundSeconds = 4;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);
string Fault(string text)
{
    try { SoundWords.Read(Bytes(text), "a.words"); }
    catch (InvalidDataException fault) { return fault.Message; }
    return "";
}

// ---- The file

var read = SoundWords.Read(Bytes("""
    { "fluxion_words": 1, "lines": [ { "from": 2, "to": 3, "text": "second", "sound": true }, { "from": 0, "to": 1.5, "speaker": "Guard", "text": "first", "key": "one" } ] }
    """), "a.words");
Check(read.Lines is [{ From: 0, To: 1.5f, Speaker: "Guard", Text: "first", Key: "one", IsSound: false }, { Text: "second", IsSound: true, Speaker: "" }], "read, in the order they are said");
Check(Fault("{}").Contains("no words file"), "a file of something else is refused");
Check(Fault("""{ "fluxion_words": 2 }""").Contains("newer"), "and a newer one");
Check(Fault("""{ "fluxion_words": 1, "lines": [ { "from": 1, "to": 1 } ] }""").Contains("line 1"), "a line that never shows is said by its number");

// ---- Heard

var folder = Path.Combine(Path.GetTempPath(), "fluxion-subtitles-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);
File.WriteAllText(Path.Combine(folder, "project.fluxion"), """
    { "fluxion_project": 2, "subtitles": { "most_lines": 2, "speakers": [ { "name": "Guard", "color": "#ff0000" } ] } }
    """);
var wave = Wav.Write<float>(new float[SampleRate * SoundSeconds], WavEncoding.F32, 1, SampleRate);
foreach (var name in new[] { "guard", "visitor", "far", "wordless" }) File.WriteAllBytes(Path.Combine(folder, name + ".wav"), wave);
File.WriteAllText(Path.Combine(folder, "guard.words"), """
    { "fluxion_words": 1, "lines": [
      { "from": 0, "to": 1, "speaker": "Guard", "text": "Who is there?", "key": "guard_who" },
      { "from": 2, "to": 3, "speaker": "Guard", "text": "Nobody, then. The door was open when I came, and I did not hear anyone go down the stairs to the cellar." },
      { "from": 2.5, "to": 3, "text": "a door slams", "sound": true } ] }
    """);
File.WriteAllText(Path.Combine(folder, "visitor.words"), """{ "fluxion_words": 1, "lines": [ { "from": 0, "to": 4, "speaker": "Visitor", "text": "Only me." } ] }""");
File.WriteAllText(Path.Combine(folder, "far.words"), """{ "fluxion_words": 1, "lines": [ { "from": 0, "to": 4, "speaker": "Somebody", "text": "Far away." } ] }""");

var picture = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(folder, "subtitles.png");
GameApplication NewApplication(params string[] plugins) => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = Width, Height = Height, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = plugins, FixedFrameSeconds = 1f / 60, CapturePath = picture, ShowConsole = false,
});

using (var application = NewApplication("Renderer2D", "UI"))
{
    // Not black, for the lines' dark back to be seen.
    if (application.Graphics is { } made) made.ClearColor = new(0.35f, 0.45f, 0.5f, 1);
    var sounds = Sounds.On(application, Backend.Mixer);
    var mixed = new float[2 * SampleRate / 10];
    application.SetState(new Empty());
    var world = application.State!.World;
    world.AddModule(new WorldSounds(sounds));
    world.AddSystem(new PlayAudio(sounds));
    var looks = new SubtitleSettings { MostLines = 2, Speakers = [new("Guard", new(1, 0, 0))] };
    var subtitles = SubtitleService.With(application, looks).AddTo(world);

    // A tenth of a second of sound and a frame, so many times.
    void Go(int tenths = 1)
    {
        for (var tenth = 0; tenth < tenths; tenth++)
        {
            application.RunFrame();
            sounds.Device.Mix(2, SampleRate, mixed);
        }
        application.RunFrame();
    }
    string Shown() => string.Join(" | ", subtitles.Lines.Select(line => line.Text));

    var guard = world.Spawn(new AudioPlayer { Clip = sounds.Load("res://guard.wav"), Autoplay = true });
    world.Spawn(new AudioPlayer { Clip = sounds.Load("res://wordless.wav"), Autoplay = true });
    application.RunFrame();
    application.Resources.FinishAll();
    Go(2);
    Check(Shown() == "Who is there?", $"what is said now is shown: {Shown()}");
    Go(10);
    Check(Shown() == "", $"and gone between two lines: {Shown()}");
    guard.Get<AudioPlayer>().Value.Seek(2.6f);
    Go();
    Check(subtitles.Lines is [{ IsSound: false }], $"it follows a sound that is sought in, with no sounds in it: {Shown()}");
    guard.Get<AudioPlayer>().Value.Paused = true;
    Go(10);
    Check(subtitles.Lines.Count == 1, "and one that is held");
    subtitles.PlayerLevel = SubtitleLevel.SpeechAndSounds;
    Go();
    Check(subtitles.Lines is [{ IsSound: false }, { IsSound: true }], $"sounds are shown to who asks for them: {Shown()}");

    if (application.Graphics is { } graphics)
    {
        var plain = graphics.ReadPixels();
        File.WriteAllBytes(picture, Fluxion.Image.Image.EncodePng(plain, (int)graphics.Width, (int)graphics.Height));
        var red = 0;
        for (var pixel = 0; pixel < plain.Length; pixel += 4)
            if (plain[pixel] > 200 && plain[pixel + 1] < 40) red++;
        Check(red > 50, $"the speaker's name is in the project's colour: {red} pixels");
        subtitles.Draws = false;
        Go();
        Check(!plain.AsSpan().SequenceEqual(graphics.ReadPixels()) && subtitles.Lines.Count == 2, "a game may draw them itself");
        subtitles.Draws = true;
        // How high the letters of the speaker's red name are, in pixels.
        int LettersHeight()
        {
            var pixels = graphics.ReadPixels();
            var rows = Enumerable.Range(0, pixels.Length / 4).Where(pixel => pixels[pixel * 4] > 200 && pixels[pixel * 4 + 1] < 40).Select(pixel => pixel / (int)graphics.Width).ToArray();
            return rows.Length == 0 ? 0 : rows[^1] - rows[0] + 1;
        }
        Go();
        var onScreen = LettersHeight();
        application.Plugins.Settings<UISettings>().LeastHeadsetFontSize = 44;
        graphics.DrawFlatApart(graphics.Width, graphics.Height);
        Go();
        Check(onScreen > 0 && LettersHeight() > onScreen * 1.7f, $"in a headset they are no smaller than the interface's letters: {onScreen} and {LettersHeight()} pixels");
        graphics.DrawFlatInWindow();
        // Another font, another place and other colours, as another project has them.
        application.Plugins.Settings<UISettings>().LeastHeadsetFontSize = 0;
        (looks.Place, looks.FromTop, looks.TextColor) = (SubtitlePlace.Top, 20, new(0, 1, 0));
        looks.Speakers = [];
        looks.OtherSpeakers = [new(1, 0, 1)];
        Go();
        var moved = graphics.ReadPixels();
        File.WriteAllBytes(Path.ChangeExtension(picture, ".top.png"), Fluxion.Image.Image.EncodePng(moved, (int)graphics.Width, (int)graphics.Height));
        int Colored(int fromRow, int toRow, bool red, bool green, bool blue)
        {
            var count = 0;
            for (var at = fromRow * (int)graphics.Width * 4; at < toRow * (int)graphics.Width * 4; at += 4)
                if (moved[at] > 200 == red && moved[at + 1] > 200 == green && moved[at + 2] > 200 == blue && (red || green || blue)) count++;
            return count;
        }
        var middle = (int)graphics.Height / 2;
        Check(Colored(0, middle, false, true, false) > 50 && Colored(0, middle, true, false, true) > 50 && Colored(middle, (int)graphics.Height, false, true, false) == 0,
              "they stand at the top in the project's colours, where it wants them");
    }
    subtitles.PlayerLevel = SubtitleLevel.Off;
    Go();
    Check(subtitles.Lines.Count == 0, "and none to who wants none");

    // Three voices for two lines, the third too faint for one.
    subtitles.PlayerLevel = SubtitleLevel.Speech;
    guard.Get<AudioPlayer>().Value.Stop();
    var visitor = world.Spawn(new AudioPlayer { Clip = sounds.Load("res://visitor.wav"), Autoplay = true, VolumeDb = -12 });
    var again = world.Spawn(new AudioPlayer { Clip = sounds.Load("res://visitor.wav"), Autoplay = true });
    var far = world.Spawn(new AudioPlayer { Clip = sounds.Load("res://far.wav"), Autoplay = true, VolumeDb = -40 });
    application.RunFrame();
    application.Resources.FinishAll();
    Go();
    Check(Shown() == "Only me.", $"one line from two places is one, and what is hardly heard has none: {Shown()}");
    far.Get<AudioPlayer>().Value.VolumeDb = 6;
    (guard.Get<AudioPlayer>().Value.Paused, guard.Get<AudioPlayer>().Value.VolumeDb) = (false, -6);
    guard.Get<AudioPlayer>().Value.Play();
    Go(2);
    Check(Shown() == "Only me. | Far away.", $"of three the two loudest, each keeping its place: {Shown()}");
    again.Despawn();
    Go(2);
    Check(Shown() == "Far away. | Who is there?", $"and the next when one of them is quieter: {Shown()}");
    // Words that are written while the sounds they are of are played.
    void Write(string name, string text)
    {
        File.WriteAllText(Path.Combine(folder, name + ".words"), $$"""{ "fluxion_words": 1, "lines": [ { "from": 0, "to": 4, "text": "{{text}}" } ] }""");
        application.Resources.Reload([$"res://{name}.words"]);
        application.Resources.FinishAll();
        Go();
        application.Resources.FinishAll();
        Go();
    }
    guard.Get<AudioPlayer>().Value.Stop();
    visitor.Get<AudioPlayer>().Value.Stop();
    Write("far", "Nearer now.");
    Check(Shown() == "Nearer now.", $"a line that was written anew: {Shown()}");
    far.Get<AudioPlayer>().Value.Stop();
    world.Spawn(new AudioPlayer { Clip = sounds.Load("res://wordless.wav"), Autoplay = true }).Name = "Wordless";
    Go();
    Check(Shown() == "", $"a sound with no words: {Shown()}");
    Write("wordless", "Now it has some.");
    Check(Shown() == "Now it has some.", $"and with its first: {Shown()}");
    world.FindByName("Wordless").Despawn();
    subtitles.Translate = key => key == "guard_who" ? "Ki az?" : null;
    Go();
    subtitles.PlayerSize = 1.5f;
    subtitles.PlayerLevel = SubtitleLevel.Off;
    // The world stops its voices before the device they are on goes.
    application.SetState(new Empty());
    sounds.Dispose();
}

using (var application = NewApplication("Renderer2D", "UI", "Audio", "Subtitles"))
{
    application.SetState(new Empty());
    var subtitles = application.State!.World.Module<Subtitles>();
    var settings = application.Plugins.Settings<SubtitleSettings>();
    Check(settings.MostLines == 2 && settings.Speakers is [{ Name: "Guard", Color: { R: 1, G: 0, B: 0 } }], "the project says how they are shown");
    application.RunFrame();
    Check(subtitles is { PlayerLevel: SubtitleLevel.Off, PlayerSize: 1.5f }, "what the player chose is kept into the next run");
}
Console.WriteLine($"Fluxion.Subtitles: {checks} checks passed");

internal sealed class Empty : GameState;
