// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Play;
using static Fluxion.Live.Tests.Program;

namespace Fluxion.Live.Tests;

/// <summary>This program played as a game from the editor: it is started, joins by its startup hook, and is looked into.</summary>
internal static class PlayedGame
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    /// <summary>The game: one thing that turns, until it is asked to quit.</summary>
    public static int Run(string[] args)
    {
        using var application = new GameApplication(GameApplicationOptions.FromArguments(args, new() { Backend = Platform.Backend.None }));
        application.SetState(new Turns());
        while (application.RunFrame()) Thread.Sleep(1);
        // What a program started by the game would be given.
        Console.WriteLine($"variables left: {Environment.GetEnvironmentVariable("FLUXION_LIVE")}{Environment.GetEnvironmentVariable("DOTNET_STARTUP_HOOKS")}.");
        return 0;
    }

    private sealed class Turns : GameState
    {
        protected override void OnActivated()
        {
            var mill = World.Named("Mill");
            mill.AddScript<Turning>();
            mill.AddScript<Telling>();
        }
    }

    public static async Task Test()
    {
        var folder = Directory.CreateTempSubdirectory("Fluxion live Égi út ").FullName;
        try
        {
            var (said, lines) = (new List<string>(), new List<PlayLine>());
            using var play = new PlaySession(new PlayOptions { ProjectFolder = folder, Program = typeof(PlayedGame).Assembly.Location, StartsHeld = true, Arguments = ["--user", Path.Combine(folder, "user")] });
            play.Said += line => { lock (said) said.Add(line.Text); };
            play.Said += line => { lock (lines) lines.Add(line); };
            var rows = new Heard<LiveRows>();
            play.Live.RowsCame += rows.Add;
            // Asked for before there is a game.
            play.Live.Open(LiveGame.Top, 0, 10);
            play.Start();
            Check(await play.Live.Joined.WaitAsync(Patience), "a played game joins");
            Check(play.Live.Hello!.Process == play.ProcessId, "as the one that was started");
            Check(await Within(() => play.Live.State is { World: 1, IsHeld: true } && rows.Last?.Rows is [{ Name: "Mill" }]), "held as it was to begin, and its tree is told");
            var mill = rows.Last!.Rows[0].Id;
            Check((await play.Live.SetAsync(mill, "scripts/0/Turns", "100").WaitAsync(Patience)) is { Wrong: null, Now: "100" }, "changed while it stands still");
            play.Send("game.pause off");
            Check(await Within(() => !play.Live.State.IsHeld), "let go on");
            PlayLine? told;
            lock (lines) told = lines.Find(line => line.Text == "it turns");
            Check(told?.About is { Name: "Mill" } about && about.Id == mill && about.World == play.Live.State.World && about.Uuid == rows.Last!.Rows[0].Uuid, "what the game says of a thing names it: " + told);
            var end = await play.StopAsync().WaitAsync(Patience);
            Check(end == new PlayEnd(PlayOutcome.Stopped, 0) && play.Live.HasLeft, $"it ends, and is gone: {end}");
            lock (said) Check(said.Contains("variables left: ."), "what it starts is not looked into: " + string.Join('\n', said));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private static async Task<bool> Within(Func<bool> isSo)
    {
        for (var waited = 0; waited < Patience.TotalMilliseconds; waited += 10)
        {
            if (isSo()) return true;
            await Task.Delay(10);
        }
        return false;
    }
}
