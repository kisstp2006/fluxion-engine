// SPDX-License-Identifier: MIT OR Apache-2.0
// What a development tool does to a game it did not start: it changes what the game starts with, hears its log and sends
// it commands over a pipe, and cannot hold it up.
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Numerics;
using Fluxion.Core.Diagnostics;

internal static partial class Program
{
    private static void StartPlaces()
    {
        var before = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        comma.NumberFormat.NegativeSign = "~";
        try
        {
            CultureInfo.CurrentCulture = comma;
            static StartPlace? At(string text) => GameApplicationOptions.FromArguments(["--at", text]).StartPlace;
            Check(At("3,0,-4,90") == new StartPlace(new Vector3(3, 0, -4), 90) && At("-1.5,2") == new StartPlace(new Vector3(-1.5f, 2, 0)), "a start place, whatever the computer's language");
            Check(At("3") is null && At("1,2,3,4,5") is null && At("1,NaN") is null && At("a,b") is null && At("") is null, "and none of what is no place");
            var place = new StartPlace(new Vector3(0.1f, -2.25f, 1e-7f), -45.5f);
            Check(StartPlace.TryParse(place.ToString(), out var back) && back == place, "written and read back: " + place);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static GameApplicationOptions Alone(int? frames = null) => new() { Backend = Backend.None, UserRoot = TestUserFolder, FrameLimit = frames };

    private static void StartChangedByATool()
    {
        var (project, overlay) = (NewFolder("started"), NewFolder("started-over"));
        string? root = null;
        void Change(GameApplicationOptions options)
        {
            root = options.ProjectRoot;
            (options.MainScene, options.OverlayRoot, options.StartPlace) = ("res://told.json", overlay, new StartPlace(Vector3.UnitX, 90));
        }
        File.WriteAllText(Path.Combine(overlay, "unsaved.txt"), "unsaved");
        GameApplicationOptions Options() => new() { Backend = Backend.None, UserRoot = TestUserFolder, ProjectRoot = project, MainScene = "res://own.json" };
        GameApplicationOptions.Starting += Change;
        try
        {
            using var told = new GameApplication(Options());
            Check(root == project && told.MainScene == "res://told.json" && told.StartPlace == new StartPlace(Vector3.UnitX, 90)
                  && told.Files.ReadText("res://unsaved.txt") == "unsaved", "a tool changes what a game starts with, before any of it is used");
            using var unsaid = new GameApplication(Alone());
            Check(root == Environment.CurrentDirectory || Directory.Exists(root), "and knows its folder where no option says it");
        }
        finally
        {
            GameApplicationOptions.Starting -= Change;
        }
        using var alone = new GameApplication(Options());
        Check(alone.MainScene == "res://own.json" && alone.StartPlace is null, "without one nothing is changed");
    }

    /// <summary>Two ends of a pipe: the game's and the program's that joined it.</summary>
    private static (Stream Game, NamedPipeServerStream Tool) Pipes()
    {
        var name = "fluxion-test-" + Guid.NewGuid().ToString("N");
        var tool = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var game = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        game.Connect(1000);
        tool.WaitForConnection();
        return (game, tool);
    }

    private static void SupervisedOverAStream()
    {
        var (game, tool) = Pipes();
        var options = Alone();
        options.Supervisor = game;
        var application = new GameApplication(options);
        var heard = new StreamReader(tool);
        Log.Info("kő\nand stone");
        var lines = new List<string>();
        while (lines.Count == 0 || !lines[^1].Contains("stone")) lines.Add(heard.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).Result ?? throw new Exception("the log ended: " + string.Join('\n', lines)));
        Check(lines[^1] == """{"log":"Info","text":"kő\nand stone","depth":0}""", "the log over a stream: " + lines[^1]);

        List<string> Until(string end)
        {
            var said = new List<string>();
            while (said.Count == 0 || !said[^1].Contains(end))
            {
                var line = heard.ReadLineAsync();
                Check(line.Wait(TimeSpan.FromSeconds(20)) && line.Result is not null, $"nothing with \"{end}\" is heard: " + string.Join('\n', said));
                said.Add(line.Result!);
            }
            return said;
        }
        System.Console.Write("one ");
        System.Console.WriteLine("line\r\nand árvíz");
        Log.Info("once");
        System.Console.Error.WriteLine("wrong");
        Check(Until("wrong").SequenceEqual(["""{"log":"Info","text":"one line","depth":0}""", """{"log":"Info","text":"and árvíz","depth":0}""", """{"log":"Info","text":"once","depth":0}""", """{"log":"Error","text":"wrong","depth":0}"""]),
            "what the game writes to its console is heard too, and the log but once");

        bool HeldWithin(bool held)
        {
            for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 5000; Thread.Sleep(5))
            {
                application.RunFrame();
                if (application.IsHeld == held) return true;
            }
            return false;
        }
        tool.Write("game.pause on\n"u8);
        Check(HeldWithin(true), "a command over it is taken before a frame");
        tool.Dispose();
        Check(HeldWithin(false) && !application.QuitRequested, "a game held by a program that is gone plays on");
        application.Dispose();
        Check(Throws<Exception>(() => game.WriteByte(0)), "its end is closed with the game");
    }

    private static void SupervisorThatDoesNotRead()
    {
        var (game, tool) = Pipes();
        var options = Alone();
        options.Supervisor = game;
        var application = new GameApplication(options);
        // More than the pipe and the queue hold, which the console need not see.
        var writers = Log.Writers.ToArray();
        var console = writers[0];
        Log.RemoveWriter(console);
        var watch = Stopwatch.StartNew();
        for (var line = 0; line < 4 * SupervisorLink.Capacity; line++) Log.Info("said to nobody who reads it");
        application.RunFrame();
        var took = watch.ElapsedMilliseconds;
        watch.Restart();
        application.Dispose();
        var ended = watch.ElapsedMilliseconds;
        Log.AddWriter(console);
        Check(took < 1000, $"a program that does not read holds up no frame: {took} ms");
        Check(ended < 3000, $"nor the end of the game: {ended} ms");
        tool.Dispose();

        // One that reads late is told what it has not heard.
        var text = new System.Text.StringBuilder();
        (game, tool) = Pipes();
        using (var link = new SupervisorLink(game, _ => { }, () => { }))
        {
            for (var line = 0; line < 4 * SupervisorLink.Capacity; line++) link.Write(new LogEntry(LogLevel.Info, "late", 0));
            var reading = Task.Run(() => text.Append(new StreamReader(tool).ReadToEnd()));
            Thread.Sleep(200);
            link.Dispose();
            reading.Wait(TimeSpan.FromSeconds(5));
        }
        tool.Dispose();
        Check(text.ToString().Contains("are left out here"), "what is left out is said");
    }
}
