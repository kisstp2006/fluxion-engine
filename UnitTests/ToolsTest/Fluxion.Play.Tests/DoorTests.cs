// SPDX-License-Identifier: MIT OR Apache-2.0
// Games that somebody else started and that come in by the door, and what becomes of games when the editor is gone. The
// other programs are this one, started again with a word that says what it is to be.
using System.Diagnostics;
using System.IO.Pipes;
using Fluxion.Play;

internal static class DoorTests
{
    private const string AsEditor = "as-editor", AsGame = "as-game";
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>What this program does as another; null where it is the tests.</summary>
    public static async Task<int?> AsAnother(string[] arguments)
    {
        if (arguments is [AsEditor, var folder])
        {
            // It has a door, and plays a game of its own that never ends by itself.
            using var door = new PlayDoor(folder, _ => Task.FromResult<PlayWelcome?>(new PlayWelcome()));
            door.Joined += _ => Console.WriteLine("joined");
            var play = new PlaySession(new PlayOptions { ProjectFolder = folder, Scene = "hang", OverlayFolder = folder, Build = false });
            play.StateChanged += state =>
            {
                if (state == PlayState.Running) Console.WriteLine("plays " + play.ProcessId);
            };
            play.Start();
            await Task.Delay(Timeout.Infinite);
        }
        if (arguments is not [AsGame, var project, var code]) return null;
        using var game = Knock(project);
        await PlayWire.SendAsync(game, PlayWire.Write(new PlayHello(1, true, PlayWish.FromHere)), CancellationToken.None);
        if (await PlayWire.ReadLineAsync(game, CancellationToken.None) != PlayWire.Door || PlayWire.ReadWelcome(await PlayWire.ReadLineAsync(game, CancellationToken.None)) is null) return 99;
        while (await PlayWire.ReadLineAsync(game, CancellationToken.None) is { } command && command != "quit")
            await PlayWire.SendAsync(game, "heard " + command, CancellationToken.None);
        Console.WriteLine("alone or asked to quit");
        if (code == "stays") await Task.Delay(Timeout.Infinite);
        return int.Parse(code);
    }

    public static async Task Run(string folder, Action<bool, string> check)
    {
        check(PlayWire.PipeOf(folder) == PlayWire.PipeOf(folder.ToUpperInvariant() + "/") && PlayWire.PipeOf(folder) != PlayWire.PipeOf(folder + "2"), "one pipe a project, however its folder is written");
        await Messages(folder, check);
        await Others(folder, check);
        await Joins(folder, check);
        await EditorGone(folder, check);
    }

    private static NamedPipeClientStream Knock(string folder)
    {
        var pipe = new NamedPipeClientStream(".", PlayWire.PipeOf(folder), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        pipe.Connect(5000);
        return pipe;
    }

    private static async Task<string?> Line(Stream pipe) => await PlayWire.ReadLineAsync(pipe, new CancellationTokenSource(Patience).Token);

    private static async Task<string?> Greet(string folder, string hello)
    {
        using var game = Knock(folder);
        await PlayWire.SendAsync(game, hello, CancellationToken.None);
        return await Line(game) == PlayWire.Door ? await Line(game) : null;
    }

    private static async Task Messages(string folder, Action<bool, string> check)
    {
        await Task.CompletedTask;
        PlayHello hello = new(4711, true, PlayWish.OpenScene);
        PlayWelcome welcome = new("res://Égi/\"two\".json", @"C:\Az út\unsaved", "3,0,-4,90");
        check(PlayWire.ReadHello(PlayWire.Write(hello)) == hello && PlayWire.ReadWelcome(PlayWire.Write(welcome)) == welcome && !PlayWire.Write(welcome).Contains('\n'), "both messages, written and read");
        check(PlayWire.ReadHello("""{"hello":7,"later":[1,{}],"process":"x","play":"later"}""") == new PlayHello(0, false, PlayWish.Project), "members and words not known are skipped");
        check(PlayWire.ReadHello("{\"hello\":1") is null && PlayWire.ReadHello("[1]") is null && PlayWire.ReadHello(null) is null && PlayWire.ReadWelcome(PlayWire.Busy) is null, "what is no such message");
    }

    private static async Task Others(string folder, Action<bool, string> check)
    {
        PlayWelcome? answer = null;
        using var door = new PlayDoor(folder, hello => hello.Process == 13 ? throw new InvalidOperationException("the editor's own") : Task.FromResult(answer));
        new PlayDoor(folder + "2", _ => Task.FromResult<PlayWelcome?>(null)).Dispose();
        new PlayDoor(folder + "2", _ => Task.FromResult<PlayWelcome?>(null)).Dispose();
        try
        {
            using var second = new PlayDoor(folder, _ => Task.FromResult<PlayWelcome?>(null));
            check(false, "two doors of a project");
        }
        catch (IOException)
        {
            check(true, "");
        }
        check(await Greet(folder, "{\"hello\":1}") == PlayWire.Busy, "another game is played");
        check(await Greet(folder, "what?") is null, "one that says something else is not let in");
        check(await Greet(folder, "{\"hello\":1,\"process\":13}") is null, "nor one the editor fails to answer");
        Knock(folder).Dispose();
        using (var silent = Knock(folder)) await silent.WriteAsync("{\"hel"u8.ToArray());
        answer = new PlayWelcome("res://a.json");
        check(await IsLetIn(), "and the next one comes in all the same");
        // Many that come and go at once: some are gone before the door has seen them.
        const int Knockers = 8, Knocks = 50;
        await Task.WhenAll(Enumerable.Range(0, Knockers).Select(_ => Task.Factory.StartNew(() =>
        {
            for (var knock = 0; knock < Knocks; knock++) Knock(folder).Dispose();
        }, TaskCreationOptions.LongRunning))).WaitAsync(Patience);
        check(await IsLetIn(), "and after many that came and went");

        // Each is told a pipe of its own beside.
        async Task<bool> IsLetIn() => PlayWire.ReadWelcome(await Greet(folder, "{\"hello\":1}")) is { Live.Length: > 0 } welcome && welcome with { Live = null } == answer;
    }

    private static async Task Joins(string folder, Action<bool, string> check)
    {
        PlayHello? asked = null;
        var came = new TaskCompletionSource<JoinedGame>();
        var lines = new List<string>();
        using var door = new PlayDoor(folder, hello =>
        {
            asked = hello;
            return Task.FromResult<PlayWelcome?>(new PlayWelcome());
        });
        door.Joined += joined =>
        {
            joined.Said += line =>
            {
                lock (lines) lines.Add(line.Text);
                throw new InvalidOperationException("the listener's own");
            };
            came.TrySetResult(joined);
        };
        using (var other = StartSelf(AsGame, folder, "0"))
        {
            var game = await came.Task.WaitAsync(Patience);
            check(asked is { HasDebugger: true, Wish: PlayWish.FromHere } && game is { HasDebugger: true } && game.ProcessId == other.Id, "a game comes in, and its process is as the system has it");
            check(game.Send("game.pause on") && await Within(() => lines.Contains("heard game.pause on")), "it is heard and steered, whatever a listener does");
            check(await game.StopAsync().WaitAsync(Patience) == new PlayEnd(PlayOutcome.Stopped, 0) && !game.Send("quit"), "and stops when asked");
        }
        foreach (var (code, outcome) in ((int, PlayOutcome)[])[(0, PlayOutcome.Finished), (3, PlayOutcome.Crashed), (-1, PlayOutcome.Stopped)])
        {
            came = new();
            using var other = StartSelf(AsGame, folder, code.ToString());
            var game = await came.Task.WaitAsync(Patience);
            game.Send("quit");
            check(await game.Completion.WaitAsync(Patience) == new PlayEnd(outcome, code), $"one that ends by itself with {code}: {game.Completion.Result}");
        }

        // One halted by a debugger reads nothing: neither asking it anything nor giving it up may wait for it.
        came = new();
        using (var halted = Knock(folder))
        {
            await PlayWire.SendAsync(halted, "{\"hello\":1,\"debugger\":true}", CancellationToken.None);
            var game = await came.Task.WaitAsync(Patience);
            var watch = Stopwatch.StartNew();
            for (var command = 0; command < 20000; command++) game.Send("game.frame and words enough to fill what a pipe holds");
            var stopping = game.StopAsync();
            check(watch.ElapsedMilliseconds < 1000, $"a halted game holds nobody up: {watch.ElapsedMilliseconds} ms");
            await Task.Delay(300);
            check(!stopping.IsCompleted, "and is neither ended nor called ended");
            game.Dispose();
            await game.Completion.WaitAsync(Patience);
        }
    }

    // The editor is ended by force: the game it plays goes with it, and one that came in plays on.
    private static async Task EditorGone(string folder, Action<bool, string> check)
    {
        using var editor = StartSelf(AsEditor, folder);
        Process? played = null, joined = null;
        try
        {
            var said = await editor.StandardOutput.ReadLineAsync().WaitAsync(Patience) ?? "";
            check(said.StartsWith("plays "), "an editor plays: " + said);
            played = Process.GetProcessById(int.Parse(said["plays ".Length..]));
            joined = StartSelf(AsGame, folder, "stays");
            check(await editor.StandardOutput.ReadLineAsync().WaitAsync(Patience) == "joined", "and another game comes in");
            check(!played.HasExited, "both run");
            editor.Kill(entireProcessTree: false);
            check(played.WaitForExit(Patience), "the game an editor played ends with it");
            check(await joined.StandardOutput.ReadLineAsync().WaitAsync(Patience) == "alone or asked to quit" && !joined.HasExited, "and one that came in plays on alone");
        }
        finally
        {
            foreach (var program in (Process?[])[editor, played, joined])
                if (program is { HasExited: false }) program.Kill();
        }
    }

    private static async Task<bool> Within(Func<bool> done)
    {
        for (var watch = Stopwatch.StartNew(); watch.Elapsed < Patience; await Task.Delay(5))
            if (done()) return true;
        return false;
    }

    private static Process StartSelf(params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(typeof(DoorTests).Assembly.Location);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        return Process.Start(start)!;
    }
}
