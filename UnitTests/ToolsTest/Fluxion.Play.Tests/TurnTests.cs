// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Plugins.Scripting;

/// <summary>Which builds wait for each other: those that write into the same folders, and no others.</summary>
static class TurnTests
{
    private static readonly string[] EngineVariables = ["FluxionEngine", "FluxionDeps", "FLUXION_ENGINE", "FluxionSource", "FluxionEngines"];

    public static void Run(string folder, Action<bool, string> check)
    {
        var before = EngineVariables.Select(Environment.GetEnvironmentVariable).ToArray();
        try
        {
            foreach (var name in EngineVariables) Environment.SetEnvironmentVariable(name, null);
            var (older, newer, another) = (Engine("engines/1.0"), Engine("engines/1.1"), Engine("elsewhere/engine"));
            var (first, second, third, fourth) = (Game("first", older), Game("second", older), Game("third", newer), Game("fourth", another));
            check(SharedBuild.TurnsOf(first).SequenceEqual(SharedBuild.TurnsOf(second)), "games of one engine wait for each other");
            check(!WaitFor(first, third) && !WaitFor(first, fourth), "games of two engines do not");

            Directory.CreateDirectory(At("engines/fluxion-ecs"));
            check(WaitFor(first, third), "but where both are made of the libraries beside them");
            check(!WaitFor(first, fourth), "which others do not have");
            Directory.CreateDirectory(At("links"));
            Link(At("links/fluxion-ecs"), At("engines/fluxion-ecs"));
            File.WriteAllText(Path.Combine(another, "Fluxion.local.props"), $"<Project><PropertyGroup><FluxionDeps>{At("links")}</FluxionDeps></PropertyGroup></Project>");
            check(WaitFor(first, fourth), "a library is the same one however it is reached");
            // Only the link: a folder with links in it is not deleted whole.
            Directory.Delete(At("links/fluxion-ecs"));
            check(SharedBuild.TurnsOf(Game("fifth", At("no engine"))) is [_], "a game whose engine is not there waits for itself alone");
            File.WriteAllText(At("fifth/Directory.Build.props"), "<Project>");
            check(SharedBuild.TurnsOf(At("fifth/Game/Game.csproj")) is [_], "and so does one whose files cannot be read");

            BuildsBesideAnother(first, second, Game("sixth", Engine("alone/engine")), check);

            Environment.SetEnvironmentVariable("FluxionEngines", At("installed"));
            Directory.CreateDirectory(At("installed/1.0.0"));
            File.WriteAllText(At("installed/1.0.0/engine.json"), """{ "fluxion_engine": 1, "version": "1.0.0", "modules": [] }""");
            check(WaitFor(first, Numbered("seventh", older)), "one that names its engine by the number waits for those of the source that is noted beside it");
            check(!WaitFor(Numbered("eighth"), Numbered("ninth")), "games of an installed engine, which no build changes, do not wait for each other");
            check(SharedBuild.TurnsOf(At("eighth/Game/Game.csproj")) is [_], "but two builds of one of them do");
        }
        finally
        {
            for (var index = 0; index < EngineVariables.Length; index++) Environment.SetEnvironmentVariable(EngineVariables[index], before[index]);
        }

        string At(string path) => Path.GetFullPath(Path.Combine(folder, "turns", path));

        string Engine(string path)
        {
            Directory.CreateDirectory(At(path));
            File.WriteAllText(Path.Combine(At(path), "Fluxion.props"), "<Project/>");
            return At(path);
        }

        string Game(string name, string engine)
        {
            Directory.CreateDirectory(At(name + "/Game"));
            File.WriteAllText(At(name + "/Directory.Build.props"), $"<Project><PropertyGroup><FluxionEngine>{engine}</FluxionEngine></PropertyGroup></Project>");
            return At(name + "/Game/Game.csproj");
        }

        string Numbered(string name, string? source = null)
        {
            var game = Game(name, "");
            File.WriteAllText(At(name + "/Directory.Build.props"), "<Project><PropertyGroup><FluxionVersion>1.0.0</FluxionVersion></PropertyGroup></Project>");
            if (source is not null) File.WriteAllText(At(name + "/Fluxion.local.props"), $"<Project><PropertyGroup><FluxionSource>{source}</FluxionSource></PropertyGroup></Project>");
            return game;
        }

        static bool WaitFor(string one, string other) => SharedBuild.TurnsOf(one).Intersect(SharedBuild.TurnsOf(other)).Any();
    }

    /// <summary>A link that anybody may make, as the libraries of one engine are reached from another.</summary>
    private static void Link(string link, string folder)
    {
        using var made = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{folder}\"") { RedirectStandardOutput = true, CreateNoWindow = true })!;
        made.WaitForExit();
    }

    /// <summary>While one game is built, one of the same engine waits, and one of another is built.</summary>
    private static void BuildsBesideAnother(string built, string ofTheSame, string ofAnother, Action<bool, string> check)
    {
        using var isBuilding = new ManualResetEventSlim();
        using var mayEnd = new ManualResetEventSlim();
        var building = new Thread(() => SharedBuild.Run(built, null, () => { isBuilding.Set(); mayEnd.Wait(); return true; }, default));
        building.Start();
        isBuilding.Wait();
        try
        {
            check(SharedBuild.Run(ofAnother, null, () => true, new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token), "a game of another engine is built meanwhile");
            var waited = false;
            try { SharedBuild.Run(ofTheSame, null, () => true, new CancellationTokenSource(TimeSpan.FromSeconds(0.2)).Token); }
            catch (OperationCanceledException) { waited = true; }
            check(waited, "one of the same engine waits, and can be told to stop waiting");
        }
        finally { mayEnd.Set(); }
        building.Join();
        check(SharedBuild.Run(ofTheSame, null, () => true, default), "and is built after it");
    }
}
