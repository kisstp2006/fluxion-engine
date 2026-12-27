// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Project;
using Fluxion.Plugins.Scripting;

/// <summary>A game that runs while it is developed, and whose assets are renamed: it finds them where they are now, and its code
/// may call them by their new names at once. Builds a game with MSBuild first, so it runs only when asked for.</summary>
static class AssetRun
{
    private const string State = """
        namespace Meadow;

        public sealed class MainState : GameState
        {
            private Fluxion.Core.Resources.Handle<string> _word;

            protected override void OnActivated()
            {
                Application.Resources.AddLoader(new Words());
                _word = Application.Resources.Load<string>("res://art/word.txt");
            }

            protected override void ProcessInput()
            {
                var root = Application.Files.Assets.ProjectRoot;
                var said = nameof(GameAssets.Art.Hero) + " " + Application.Files.Assets.PathOf(GameAssets.Art.Hero) + " " + Application.Resources.Get(_word);
                try { System.IO.File.WriteAllText(System.IO.Path.Combine(root, "said.txt"), said); }
                catch (System.IO.IOException) { }
                System.Threading.Thread.Sleep(10);
                if (System.IO.File.Exists(System.IO.Path.Combine(root, "stop.txt"))) Application.RequestQuit();
            }
        }

        internal sealed class Words : Fluxion.Core.Resources.ResourceLoader<string, string>
        {
            public override bool Reloads(string part) => true;
            protected override string Decode(byte[] bytes, string path) => System.Text.Encoding.UTF8.GetString(bytes);
            protected override string Create(string decoded, string path) => decoded;
        }
        """;
    private const string Start = """
        using var application = new GameApplication(GameApplicationOptions.FromArguments(args));
        application.SetState(new Meadow.MainState());
        application.Run();
        """;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

    public static void Run(Action<bool, string> check)
    {
        var engine = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(engine, "Fluxion.props"))) engine = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(engine))!;
        var made = Directory.CreateTempSubdirectory("fluxion-asset-run").FullName;
        var folder = Path.Combine(made, "Meadow");
        try
        {
            ProjectTemplate.Create(folder, "Meadow", engine);
            var state = Path.Combine(folder, "Game", "MainState.cs");
            File.WriteAllText(state, State);
            File.WriteAllText(Path.Combine(folder, "Game", "Program.cs"), Start);
            Directory.CreateDirectory(Path.Combine(folder, "art"));
            File.WriteAllText(Path.Combine(folder, "art", "hero.txt"), "hero");
            File.WriteAllText(Path.Combine(folder, "art", "word.txt"), "calm");
            var assets = new AssetDatabase(folder);
            assets.EnsureId("art/hero.txt");
            using var run = DevelopmentRun.Start(folder);
            check(run.Loaded, "a game that names an asset builds: " + string.Join("; ", run.Scripting.Host.Diagnostics(run.GameModule).Select(said => said.Message)));
            var renames = Task.Run(() =>
            {
                try
                {
                    Wait("Hero res://art/hero.txt calm");
                    // The game writes a file of the project in each frame, which holds up neither this nor the code.
                    var written = System.Diagnostics.Stopwatch.GetTimestamp();
                    File.WriteAllText(Path.Combine(folder, "art", "word.txt"), "storm");
                    Wait("Hero res://art/hero.txt storm");
                    Console.WriteLine($"a changed file read again by the running game after {System.Diagnostics.Stopwatch.GetElapsedTime(written).TotalMilliseconds:F0} ms");
                    AssetFiles.Move(assets, "art/hero.txt", "art/knight.txt");
                    File.WriteAllText(state, State.Replace("Art.Hero", "Art.Knight"));
                    Wait("Knight res://art/knight.txt storm");
                    AssetFiles.Move(assets, "art", "people");
                    File.WriteAllText(state, State.Replace("Art.Hero", "People.Knight"));
                    Wait("Knight res://people/knight.txt storm");
                    var began = System.Diagnostics.Stopwatch.GetTimestamp();
                    AssetFiles.Move(assets, "people/knight.txt", "people/king.txt");
                    File.WriteAllText(state, State.Replace("Art.Hero", "People.King"));
                    Wait("King res://people/king.txt storm");
                    Console.WriteLine($"a renamed asset and its code in the running game after {System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds:F0} ms");
                }
                finally { File.WriteAllText(Path.Combine(folder, "stop.txt"), ""); }
            });
            run.RunGame(["--headless", "--project", folder]);
            renames.GetAwaiter().GetResult();
            check(true, "a file and a folder were followed");
        }
        finally { try { Directory.Delete(made, recursive: true); } catch (Exception held) when (held is IOException or UnauthorizedAccessException) { } }

        void Wait(string wanted)
        {
            var (began, said) = (System.Diagnostics.Stopwatch.GetTimestamp(), "");
            while (System.Diagnostics.Stopwatch.GetElapsedTime(began) < Longest)
            {
                try { said = File.ReadAllText(Path.Combine(folder, "said.txt")); }
                catch (IOException) { }
                if (said == wanted) return;
                Thread.Sleep(20);
            }
            throw new Exception($"the game says {said} and not {wanted}");
        }
    }
}
