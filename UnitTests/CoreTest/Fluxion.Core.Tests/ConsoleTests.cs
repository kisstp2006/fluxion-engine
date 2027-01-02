// SPDX-License-Identifier: MIT OR Apache-2.0
// Settings by name and the file that keeps them, and the console that runs
// commands and sets settings while a game runs.

internal static partial class Program
{
    private static readonly BoolCVar Vsync = new("test.renderer.vsync", true, "Wait for the screen between frames.", CVarFlags.Save);
    private static readonly IntCVar Shadows = new("test.renderer.shadow_size", 2048, "Shadow map side.", CVarFlags.Save | CVarFlags.RequiresRestart, 256, 8192);
    private static readonly FloatCVar Volume = new("test.audio.volume", 0.8f, "Music volume.", CVarFlags.Save, 0, 1);
    private static readonly StringCVar PlayerName = new("test.player.name", "player");

    private static void Settings()
    {
        var changes = new List<string>();
        Volume.Changed += cvar => changes.Add(cvar.ValueText);
        Volume.Value = 2;
        Volume.Value = 1;
        Volume.Value = float.NaN;
        Check(changes.SequenceEqual(["1", "0.8"]), "held to its range, NaN is the default, a change only when it changes: " + string.Join(", ", changes));
        Check(CVars.Find("TEST.Renderer.VSync") == Vsync && Vsync, "found whatever the case; read as its value");
        Check(!Shadows.TrySetText("100", out var problem) && problem.Contains("256") && Shadows.Value == 2048, "out of range is refused, saying why");
        Check(Shadows.TrySetText(" 4096 ", out _) && Shadows.Value == 4096 && !Shadows.IsDefault, "set from text");
        Check(Vsync.TrySetText("off", out _) && !Vsync.Value && !Vsync.TrySetText("maybe", out _), "true or false in words");
        Check(Throws<InvalidOperationException>(() => new IntCVar("test.renderer.shadow_size", 1)), "a name twice");

        var saved = CVars.Save();
        Check(saved.Contains("\"test.renderer.vsync\": \"false\"") && saved.Contains("\"test.renderer.shadow_size\": \"4096\"") &&
              !saved.Contains("test.audio.volume") && !saved.Contains("test.player.name"),
              "saved: only those marked to be, and only when not as they would be");
        Vsync.Reset();
        Shadows.Reset();
        var problems = CVars.Load(saved.Replace("\"values\": {", "\"values\": { \"test.later.fov\": \"75\", \"test.audio.volume\": \"loud\","));
        Check(!Vsync.Value && Shadows.Value == 4096 && problems.Single().Contains("test.audio.volume"), "loaded back; a bad value is named");
        var fieldOfView = new FloatCVar("test.later.fov", 60, flags: CVarFlags.Save);
        Check(fieldOfView.Value == 75, "a value for a setting made later is given to it when it is");
        Check(CVars.Unregister(fieldOfView) && CVars.Save().Contains("test.later.fov") && CVars.Find("test.later.fov") == null,
              "a setting that goes keeps its value in the file");
        Check(Throws<FormatException>(() => CVars.Load("""{ "fluxion_cvars": 2 }""")), "another version is refused");
        Vsync.Reset();
        Shadows.Reset();
    }

    private static void ConsoleCommands()
    {
        var console = new CommandConsole();
        var said = new List<string>();
        console.LinePrinted += line => said.Add(line.Kind + ": " + line.Text);

        Check(console.Execute("test.renderer.vsync") && said[^2].StartsWith("Output: test.renderer.vsync = true (bool, default true)") &&
              said[^1] == "Output: Wait for the screen between frames.", "a setting's name says it");
        Check(console.Execute("test.renderer.vsync false") && !Vsync.Value, "a name and a value sets it");
        Check(console.Execute("toggle test.renderer.vsync; set test.renderer.shadow_size 1024") && Vsync.Value && Shadows.Value == 1024 &&
              said[^1].EndsWith("(from the next start)"), "two commands in a line; one that waits for a restart says so");
        Check(console.Execute("reset test.renderer.shadow_size") && Shadows.IsDefault, "reset");
        Check(console.Execute("set test.player.name \"Ada \\\"the\\\" Lovelace\"") && PlayerName.Value == "Ada \"the\" Lovelace", "quotes hold spaces and quotes");
        Check(!console.Execute("toggle test.audio.volume") && said[^1].StartsWith("Error: test.audio.volume is a float"), "toggle is for true or false");
        Check(!console.Execute("nothing.here") && said[^1] == "Error: no command or setting is called \"nothing.here\"", "an unknown name");
        console.Add(new ConsoleCommand("broken", "throws", (_, _) => throw new InvalidOperationException("it broke")));
        Check(!console.Execute("broken; echo still here") && said[^1] == "Output: still here" && said.Contains("Error: broken: it broke"),
              "a command that throws says so, and the line goes on");
        Check(Throws<ArgumentException>(() => console.Add(new ConsoleCommand("ECHO", "", (_, _) => { }))), "a command's name twice, whatever the case");

        console.Execute("echo once");
        console.Execute("echo once");
        Check(console.History.Count(line => line == "echo once") == 1 && console.History[^1] == "echo once", "a line run twice in a row is remembered once");
        for (var line = 0; line < CommandConsole.HistoryCapacity + CommandConsole.LineCapacity; line++) console.Execute("echo " + line);
        Check(console.History.Count == CommandConsole.HistoryCapacity && console.Lines.Count == CommandConsole.LineCapacity, "both kept to their size");

        var candidates = new List<string>();
        Check(console.Complete("tog", candidates) == "toggle " && candidates.Single() == "toggle", "one way to finish a word: finished");
        Check(console.Complete("test.renderer.", candidates) == "test.renderer." && candidates.SequenceEqual(["test.renderer.shadow_size", "test.renderer.vsync"]),
              "more than one: as far as they agree, and what they are");
        Check(console.Complete("toggle test.renderer.v", candidates) == "toggle test.renderer.vsync " &&
              console.Complete("echo te", candidates) == "echo te" && candidates.Count == 0, "after toggle a setting; after echo, nothing");
        Check(CommandConsole.Split("a b;; c \"d e\"").Select(words => string.Join("|", words)).SequenceEqual(["a|b", "", "c|d e"]), "lines split");

        using var application = new GameApplication(new GameApplicationOptions { Backend = Backend.None, UserRoot = TestUserFolder });
        var level = new LevelState([]);
        application.SetState(level);
        application.RunFrame();
        var ran = level.World.Time.Frame;
        application.Console.Execute("game.pause on");
        Check(application.RunFrame() && application.RunFrame() && level.World.Time.Frame == ran, "a game held still runs no frame of its world");
        application.Console.Execute("game.frame");
        Check(application.RunFrame() && application.RunFrame() && level.World.Time.Frame == ran + 1 && level.World.Time.Delta == level.World.Time.FixedDelta, "but the one it is asked for, a fixed step long");
        application.Console.Execute("game.pause off");
        Check(application.RunFrame() && level.World.Time.Frame == ran + 2, "and goes on when it is let go");
        application.Console.Execute("game.speed 0.25");
        application.RunFrame();
        Check(application.ToolSpeed == 0.25f && level.World.Time.ToolSpeed == 0.25f && level.World.Time.Scale == 1, "it runs slower when it is told to");
        foreach (var refused in (string[])["game.speed", "game.speed 0", "game.speed -1", "game.speed fast", "game.speed NaN"]) application.Console.Execute(refused);
        Check(application.ToolSpeed == 0.25f, "and says how fast it runs where no speed is given");
        application.SetState(new LevelState([]));
        application.RunFrame();
        Check(application.State!.World.Time.ToolSpeed == 0.25f, "the next scene runs as fast");
        application.Console.Execute("quit");
        Check(!application.RunFrame(), "quit ends the game");

        Check(application.Player == 1, "a game is for one player, unless it is started for another");
        using (var second = new GameApplication(GameApplicationOptions.FromArguments(["--player", "0", "--player", "2", "--player", "many"], new GameApplicationOptions { Backend = Backend.None, UserRoot = TestUserFolder })))
            Check(second.Player == 2, "by a number from one on");

        using var held = new GameApplication(GameApplicationOptions.FromArguments(["--held"], new GameApplicationOptions { Backend = Backend.None, UserRoot = TestUserFolder }));
        var turns = 0;
        held.HeldChanged += () => turns++;
        held.RunFrame();
        Check(!held.IsHeld, "a game that is to begin held waits for its first scene");
        var first = new LevelState([]);
        held.SetState(first);
        held.RunFrame();
        held.RunFrame();
        held.RunFrame();
        Check(held.IsHeld && turns == 1 && first.World.Time.Frame == 1, $"runs one frame of it, and stands: {first.World.Time.Frame}");
        held.IsHeld = false;
        held.IsHeld = false;
        held.RunFrame();
        held.RunFrame();
        Check(!held.IsHeld && turns == 2 && first.World.Time.Frame == 3, "and once it is let go it goes on for good");

        using var letGoEarly = new GameApplication(GameApplicationOptions.FromArguments(["--held"], new GameApplicationOptions { Backend = Backend.None, UserRoot = TestUserFolder }));
        letGoEarly.Console.Execute("game.pause off");
        letGoEarly.SetState(new LevelState([]));
        letGoEarly.RunFrame();
        letGoEarly.RunFrame();
        Check(!letGoEarly.IsHeld, "one that is told to go on before its first scene is there does not stand at it");
    }
}
