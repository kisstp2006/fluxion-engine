// SPDX-License-Identifier: MIT OR Apache-2.0
// Two small games made of graphs, each in a whole application with no window: a level with a player who walks, jumps,
// takes a coin and falls out of it, and a door that opens for the player and closes behind him. And the calls graphs
// are made of, as C# has them.
using Fluxion.Audio;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.World;
using Fluxion.GraphGames.Tests;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Scripting;

var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}

if (args is ["first", ..])
{
    Game.RemembersCalls = args.Contains("remembered");
    FirstTimes.Print();
    return;
}
// Named by what a test is, as "ending", only that one runs.
foreach (var (name, run) in ((string, Action<Action<bool, string>>)[])[("level", LevelTests.Run), ("door", DoorTests.Run), ("call", CallTests.Run), ("list", ListTests.Run),
                                                                      ("outside", OutsideTests.Run), ("memory", MemoryTests.Run), ("ending", EndingTests.Run), ("values", ValuesTests.Run), ("forms", FormsTests.Run)])
    if (args.Length == 0 || args.Contains(name)) run(Check);
Console.WriteLine($"Fluxion.GraphGames: {checks} checks passed");

namespace Fluxion.GraphGames.Tests
{
    using Graph = Fluxion.Plugins.Scripting.Graph;

    internal sealed class Playing : GameState;

    /// <summary>A game with no window, whose sounds are mixed here and heard by nobody, and what runs its graphs.</summary>
    internal sealed class Game : IDisposable
    {
        public const float FrameSeconds = 1f / 60;
        private const uint SampleRate = 44100;
        private const int MixedAtOnce = 2 * 735; // two channels for a frame's time

        private readonly Sounds _sounds;
        private readonly float[] _mixed = new float[MixedAtOnce];

        public Game(string name, params string[] plugins) : this(name, again: false, plugins) { }

        /// <param name="again">Whether it is a game that is started again, with the files it had.</param>
        public Game(string name, bool again, params string[] plugins)
        {
            Folder = FolderOf(name);
            if (!again && Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
            Directory.CreateDirectory(Folder);
            Application = Open(plugins);
            Graphs = new GraphHost();
            _sounds = Sounds.On(Application, Backend.Mixer);
            Application.SetState(new Playing());
            World.AddModule(new WorldSounds(_sounds));
            World.AddSystem(new PlayAudio(_sounds));
            Graphs.Graphs.Attach(Application.Files);
            Graphs.Graphs.Attach(World);
        }

        /// <summary>Whether games that are made from now on do so as those that a player starts.</summary>
        public static bool RemembersCalls { get; set; }

        public static string FolderOf(string name) => Path.Combine(Path.GetTempPath(), "fluxion-graph-games", name);

        public string Folder { get; }
        public GameApplication Application { get; }
        public GraphHost Graphs { get; }
        public GameState State => Application.State!;
        public GameWorld World => State.World;

        /// <summary>A game in the same folder, as one that is started again.</summary>
        public GameApplication Open(params string[] plugins) => new(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = Folder, UserRoot = Path.Combine(Folder, "user"),
            Plugins = plugins, FixedFrameSeconds = FrameSeconds, RemembersCalls = RemembersCalls, CacheRoot = RemembersCalls ? FolderOf("caches") : null,
        });

        /// <summary>A file of the game with an identity, and what it is known by.</summary>
        public AssetId File(string name, byte[] bytes)
        {
            System.IO.File.WriteAllBytes(Path.Combine(Folder, name), bytes);
            return Application.Files.Assets.EnsureId("res://" + name);
        }

        /// <summary>A sound of so many seconds.</summary>
        public AssetId Sound(string name, float seconds) => File(name, Wav.Write<float>(new float[(int)(SampleRate * seconds)], WavEncoding.F32, 1, SampleRate));

        public Graph Graph(string name, string text)
        {
            var asset = File(name, System.Text.Encoding.UTF8.GetBytes(text));
            var graph = Graphs.Graphs.Load("res://" + name, text, asset);
            return graph.HasCode && Said(graph).Length == 0 ? graph : throw new Exception($"{name} does not compile: {Said(graph)}");
        }

        /// <summary>What went wrong in a graph.</summary>
        public string Said(Graph graph) => string.Join("; ", Graphs.Host.Diagnostics(graph.Module).Select(said => $"{said.Line}: {said.Message}"));

        public void Frames(int count)
        {
            for (var frame = 0; frame < count; frame++)
            {
                Application.RunFrame();
                _sounds.Device.Mix(2, SampleRate, _mixed);
            }
        }

        public void Seconds(float seconds) => Frames((int)MathF.Ceiling(seconds / FrameSeconds));

        /// <summary>How many sounds play now.</summary>
        public int Playing
        {
            get
            {
                var count = 0;
                foreach (var _ in World.Entities.Query<AudioPlayer>()) count++;
                return count;
            }
        }

        public void Dispose()
        {
            Application.Dispose();
            _sounds.Dispose();
            Graphs.Dispose();
        }
    }

    internal static class Reading
    {
        /// <summary>A graph's variable on its thing, to read and to write.</summary>
        public static unsafe ref T The<T>(this GraphScript script, string name) where T : unmanaged => ref *(T*)script.Instance!.Variable(name)!.Value.Address;
    }
}
