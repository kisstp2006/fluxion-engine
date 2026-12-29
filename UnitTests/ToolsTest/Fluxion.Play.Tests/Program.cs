// SPDX-License-Identifier: MIT OR Apache-2.0
// A game played as an editor plays it, or come in from an IDE. The game is a small program without the engine that speaks as one does, built
// here; FLUXION_TEST_GAME names a folder with a real one, which is then built, played for a moment and stopped too.
using System.Diagnostics;
using System.Globalization;
using Fluxion.Play;

// How long a process may take to start or to end where the computer has more to do.
var patience = TimeSpan.FromSeconds(60);

const string Game = """
    using System.Text.Json;
    Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
    var scene = args[Array.IndexOf(args, "--scene") + 1];
    Console.WriteLine(string.Join('|', args));
    Console.WriteLine("{\"log\":\"Warning\",\"text\":\"kő\",\"depth\":1}");
    Console.Error.WriteLine("from the driver");
    if (scene == "crash") Doors.Open();
    if (scene == "hang") Thread.Sleep(Timeout.Infinite);
    if (scene == "talk") for (var line = 0; line < 3000; line++) Console.WriteLine("a line long enough to fill the pipe before it is read " + line);
    if (scene is "end" or "talk") return 0;
    while (Console.ReadLine() is { } line && line != "quit") Console.WriteLine("heard " + line);
    return 0;

    static class Doors
    {
        public static void Open()
        {
            try { throw new InvalidOperationException("the door is locked"); }
            catch (Exception failure)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { log = "Error", text = "The game stopped: " + failure, depth = 0 }));
                throw;
            }
        }
    }
    """;
const string Project = """
    <Project Sdk="Microsoft.NET.Sdk">
      <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
    </Project>
    """;

if (await DoorTests.AsAnother(args) is { } done) return done;
var watch = Stopwatch.StartNew();
var checks = 0;
var folder = Directory.CreateTempSubdirectory("Fluxion play Égi út ");
try
{
    ReadsWhatIsSaid();
    TurnTests.Run(folder.FullName, Check);
    var project = folder.CreateSubdirectory("Game").FullName;
    var code = Path.Combine(project, "Program.cs");
    File.WriteAllText(Path.Combine(project, "Game.csproj"), Project);

    var unbuilt = await Play(new PlayOptions { ProjectFolder = folder.FullName, Build = false });
    Check(unbuilt.End == new PlayEnd(PlayOutcome.NotStarted, null) && unbuilt.Lines is [{ Level: PlayLevel.Error, Speaker: PlaySpeaker.Build }], "a game not built yet is not played");

    File.WriteAllText(code, Game.Replace("Doors.Open();", "Doors.Shut();"));
    var broken = await Play(Options(null));
    Check(broken.End == new PlayEnd(PlayOutcome.NotStarted, null), "what does not build is not played");
    Check(broken.Lines is [{ Level: PlayLevel.Error, Speaker: PlaySpeaker.Build, Place: { Line: 7 } at } said] && at.File == code && said.Text.StartsWith("CS0117"),
          "its error is told with its file and line: " + string.Join('\n', broken.Lines));
    Time("a build that fails");

    File.WriteAllText(code, Game);
    var overlay = folder.CreateSubdirectory("unsaved").FullName;
    var ended = await Play(Options("end"));
    Check(ended.End == new PlayEnd(PlayOutcome.Finished, 0), "a game that ends by itself: " + string.Join('\n', ended.Lines));
    Check(ended.Lines.Exists(line => line.Text == $"--project|{folder.FullName}{Path.DirectorySeparatorChar}|--supervised|--scene|end|--overlay|{overlay}|--size|640x360"), "what it is started with");
    Check(ended.Lines.Contains(new PlayLine(PlayLevel.Warning, PlaySpeaker.Log, "kő", 1)), "an entry of its log");
    Check(ended.Lines.Contains(new PlayLine(PlayLevel.Error, PlaySpeaker.Program, "from the driver")), "and what else it writes");
    Check(ended.States.SequenceEqual([PlayState.Building, PlayState.Running, PlayState.Ended]), "its states in turn");
    Time("a build and a game that ends");

    var crashed = await Play(Options("crash", build: false));
    Check(crashed.End is { Outcome: PlayOutcome.Crashed, ExitCode: not 0 }, "a game that crashes");
    var errors = crashed.Lines.FindAll(line => line.Text.Contains("locked"));
    Check(errors is [{ Level: PlayLevel.Error, Speaker: PlaySpeaker.Log, Place: { } thrown }] && thrown == new PlayPlace(code, 18), "its error is told once, with where it was thrown: " + string.Join('\n', errors));
    Time("a crash");

    var playing = new PlaySession(Options("play", build: false));
    var heard = new TaskCompletionSource();
    playing.Said += line =>
    {
        if (line.Text == "heard renderer.vsync off") heard.TrySetResult();
    };
    playing.StateChanged += state =>
    {
        if (state == PlayState.Running) playing.Send("renderer.vsync off");
    };
    for (var waited = Stopwatch.StartNew(); HeldThreads() > 1 && waited.Elapsed.TotalSeconds < 5;) await Task.Delay(20);
    var held = HeldThreads();
    playing.Start();
    await heard.Task.WaitAsync(patience);
    Check(playing.State == PlayState.Running && playing.ProcessId != 0, "a command is heard while it runs");
    for (var waited = Stopwatch.StartNew(); HeldThreads() > held && waited.Elapsed.TotalSeconds < 5;) await Task.Delay(20);
    Check(HeldThreads() <= held, $"a game that says nothing holds none of the threads that all share, of which there are few: {HeldThreads()} after {held}");
    Check(await playing.StopAsync() == new PlayEnd(PlayOutcome.Stopped, 0) && !playing.Send("quit") && playing.ProcessId == 0, "one asked to stop ends by itself");

    // More than a pipe holds, so a game nobody read any more would never end.
    var deaf = new PlaySession(Options("talk", build: false));
    var (deafHeard, deafEnded) = (0, false);
    deaf.Said += _ =>
    {
        if (++deafHeard == 1) throw new InvalidOperationException("the listener's own");
    };
    deaf.Ended += _ => deafEnded = true;
    deaf.Start();
    var fault = "";
    try
    {
        await deaf.Completion.WaitAsync(patience);
    }
    catch (InvalidOperationException listeners)
    {
        fault = listeners.Message;
    }
    Check(fault == "the listener's own" && deafHeard > 3000 && deafEnded && deaf.ProcessId == 0, $"a listener that throws holds up neither the game nor the rest of what it says: {deafHeard}, {fault}");

    var hung = new PlaySession(Options("hang", build: false));
    var running = new TaskCompletionSource();
    hung.StateChanged += state =>
    {
        if (state == PlayState.Running) running.TrySetResult();
    };
    hung.Start();
    await running.Task.WaitAsync(patience);
    Check((await hung.StopAsync()).Outcome == PlayOutcome.Stopped, "one that hangs is ended");

    var (givenUp, longest) = await StoppedAfter(300, Options("end"));
    Check(givenUp == new PlayEnd(PlayOutcome.Stopped, null), "a build is given up");
    // Windows looks long at a program it has not seen yet before it starts it, and at one of these times it does so.
    var made = Path.Combine(folder.FullName, "Game", "bin", "Release", "net10.0");
    foreach (var after in (int[])[5, 20, 40])
    {
        var unseen = folder.CreateSubdirectory("unseen" + after).FullName;
        foreach (var file in Directory.GetFiles(made)) File.Copy(file, Path.Combine(unseen, Path.GetFileName(file)));
        using (var program = File.Open(Path.Combine(unseen, "Game.exe"), FileMode.Append)) program.Write(BitConverter.GetBytes(Stopwatch.GetTimestamp()));
        longest = Math.Max(longest, (await StoppedAfter(after, Options("play", program: Path.Combine(unseen, "Game.dll")))).Asked);
    }
    const double MostMilliseconds = 100;
    Check(longest < MostMilliseconds, $"who asks for it goes on at once, also while a build is ended or a program starts: held up for {longest:0} ms at the most");
    Time("stopping");
    await DoorTests.Run(folder.FullName, Check);
    Time("games that come in by the door, and an editor that is gone");
    if (Environment.GetEnvironmentVariable("FLUXION_TEST_GAME") is { Length: > 0 } real) await PlayReal(real);
    Console.WriteLine($"Fluxion.Play: {checks} checks passed");
    return 0;

    // How it ended, and for how long the one who asked for its end was held up, in milliseconds.
    static async Task<(PlayEnd End, double Asked)> StoppedAfter(int milliseconds, PlayOptions options)
    {
        var session = new PlaySession(options);
        session.Start();
        await Task.Delay(milliseconds);
        var asked = Stopwatch.GetTimestamp();
        var ending = session.StopAsync();
        var held = Stopwatch.GetElapsedTime(asked).TotalMilliseconds;
        return (await ending, held);
    }

    static int HeldThreads()
    {
        ThreadPool.GetMaxThreads(out var most, out _);
        ThreadPool.GetAvailableThreads(out var free, out _);
        return most - free;
    }

    PlayOptions Options(string? scene, bool build = true, string? program = null) => new()
    {
        ProjectFolder = folder.FullName, Scene = scene, OverlayFolder = Path.Combine(folder.FullName, "unsaved"), Build = build, Program = program, Arguments = ["--size", "640x360"],
        StopTime = TimeSpan.FromSeconds(1), Environment = new Dictionary<string, string> { ["MSBUILDDISABLENODEREUSE"] = "1" },
    };
}
catch (Exception failed)
{
    Console.Error.WriteLine(failed);
    return 1;
}
finally
{
    folder.Delete(recursive: true);
}

void ReadsWhatIsSaid()
{
    Check(PlayText.OfBuild(@"  C:\Az út\Door.cs(12,5): warning CS0168: The variable is never used [C:\Az út\Game.csproj]")
          == new PlayLine(PlayLevel.Warning, PlaySpeaker.Build, "CS0168: The variable is never used", Place: new(@"C:\Az út\Door.cs", 12, 5)), "a compiler's warning");
    Check(PlayText.OfBuild(@"C:\Game\Game.csproj : error NU1101: Unable to find package") is { Level: PlayLevel.Error, Place: null, Text: "NU1101: Unable to find package" }, "an error of no line");
    Check(PlayText.OfBuild(@"C:\Game\Game.csproj(7): error : the tool is missing [C:\Game\Game.csproj]")
          == new PlayLine(PlayLevel.Error, PlaySpeaker.Build, "the tool is missing", Place: new(@"C:\Game\Game.csproj", 7)), "an error of no code and no column");
    Check(PlayText.OfBuild("MSBUILD : error MSB1009: Project file does not exist.") is { Text: "MSB1009: Project file does not exist." }, "MSBuild's own");
    Check(PlayText.OfBuild("Build succeeded.") is null, "and nothing else");
    const string Thrown = "It stopped: X\n   at Engine.Run() in C:\\Engine\\Run.cs:line 3\n   at Game.Door.Open() in C:\\Game\\Door.cs:line 12\n";
    Check(PlayText.PlaceIn(Thrown, @"c:\game\") == new PlayPlace(@"C:\Game\Door.cs", 12), "the project's own code before the engine's");
    Check(PlayText.PlaceIn(Thrown, @"D:\Other\") == new PlayPlace(@"C:\Engine\Run.cs", 3) && PlayText.PlaceIn("no code", "C:") is null, "or else the first");
    // A file of the project that a message is about.
    foreach (var (text, file, line, column) in ((string, string, int, int)[])[
                 ("res://art/hero.png cannot be read again (torn): what was read of it before stays", @"C:\Game\art\hero.png", 0, 0),
                 ("res://rust.shader3d:2:14: this value is vec2, and a vec3 was wanted", @"C:\Game\rust.shader3d", 2, 14),
                 ("res://words/en.json:7: a comma is missing", @"C:\Game\words\en.json", 7, 0),
                 ("res://doors/Café door.fxgraph:15, node 7: division by zero", @"C:\Game\doors\Café door.fxgraph", 15, 0),
                 ("a scene of res://my scenes/night 2.scene.json.", @"C:\Game\my scenes\night 2.scene.json", 0, 0)])
        Check(PlayText.PlaceIn(text, @"C:\Game\") == new PlayPlace(file, line, column), $"{text}: {PlayText.PlaceIn(text, @"C:\Game\")}");
    Check(PlayText.PlaceIn("res://art/hero.png " + Thrown, @"c:\game\") == new PlayPlace(@"C:\Game\Door.cs", 12), "where code threw goes before the file it was about");
    Check(PlayText.OfGame("{\"log\":not JSON", "") is { Speaker: PlaySpeaker.Program }, "a line that only begins like the log's");
}

async Task PlayReal(string real)
{
    var game = new PlaySession(new PlayOptions { ProjectFolder = real, Arguments = ["--size", "640x360"] });
    var running = new TaskCompletionSource();
    game.Said += line =>
    {
        Console.WriteLine($"  {line.Level} {line.Speaker} {line.Place} {line.Text}");
        if (line.Text.StartsWith("Rendering with")) running.TrySetResult();
    };
    _ = game.Completion.ContinueWith(_ => running.TrySetResult());
    game.Start();
    await running.Task;
    await Task.Delay(1500);
    var end = await game.StopAsync();
    Check(end == new PlayEnd(PlayOutcome.Stopped, 0), $"the game in {real} is played and stops: {end}");
    Time("the real one");
}

async Task<(PlayEnd End, List<PlayLine> Lines, List<PlayState> States)> Play(PlayOptions options)
{
    var session = new PlaySession(options);
    var (lines, states) = (new List<PlayLine>(), new List<PlayState>());
    session.Said += lines.Add;
    session.StateChanged += states.Add;
    session.Start();
    return (await session.Completion.WaitAsync(TimeSpan.FromMinutes(1)), lines, states);
}

void Check(bool ok, string what)
{
    if (!ok) throw new Exception("check failed: " + what);
    checks++;
}

void Time(string what) => Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {what}"));
