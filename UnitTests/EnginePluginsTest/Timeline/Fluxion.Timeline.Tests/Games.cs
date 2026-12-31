// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using Fluxion.Audio;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.Messages;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Plugins.Audio;
using Fluxion.Plugins.Timeline;

namespace Fluxion.Timelines.Tests;

/// <summary>How a lamp shines, for a field of each kind that a timeline can move.</summary>
public enum LampMode : byte { Steady, SlowFlicker, Off }

/// <summary>A component of the tests' game.</summary>
[Component(Name = "Lamp", SnakeCaseFields = true)]
public struct Lamp
{
    public float Strength;
    public double Exact;
    public long Charge;
    public Color Tint = new(1, 1, 1);
    public bool IsLit;
    public LampMode Mode;
    public Handle<Timeline> Show;

    public Lamp() { }
}

/// <summary>A script of the tests' game: what it hears, and fields for a timeline to move.</summary>
public sealed class Door : Script, IHears<TimelinePlayer.MarkReached>, IHears<TimelinePlayer.Finished>
{
    public float Speed;
    public Vector3 Way;
    public string Sign = "shut";

    [NonSerialized] public List<string> Heard = [];

    public void OnMessage(in TimelinePlayer.MarkReached mark) => Heard.Add(string.Join(" ", ((string[])[mark.NameText, mark.Number == 0 ? "" : $"{mark.Number}", mark.TextValue]).Where(static part => part.Length > 0)));

    public void OnMessage(in TimelinePlayer.Finished message) => Heard.Add("finished");
}

/// <summary>A state that is only its world.</summary>
public sealed class Empty : GameState;

/// <summary>A whole application with no window, and a frame of it an eighth of a second unless another is asked for.</summary>
internal sealed class Game : IDisposable
{
    public const float Eighth = 0.125f;
    /// <summary>Of this run alone: several may go beside each other.</summary>
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), $"fluxion-timeline-tests-{Environment.ProcessId}");

    static Game()
    {
        Directory.CreateDirectory(Folder);
        AppDomain.CurrentDomain.ProcessExit += static (_, _) => Directory.Delete(Folder, recursive: true);
    }

    public Game(float frame = Eighth, params string[] plugins)
    {
        Application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = Folder, UserRoot = Path.Combine(Folder, "user"),
            Plugins = plugins.Length > 0 ? plugins : ["Animation", "Renderer2D", "Timeline"], FixedFrameSeconds = frame, ShowConsole = false,
        });
        Application.SetState(new Empty());
    }

    public GameApplication Application { get; }
    public GameWorld World => Application.State!.World;
    public Fluxion.Plugins.Timeline.Timelines Timelines => World.Module<Fluxion.Plugins.Timeline.Timelines>();

    public static string PathOf(string name) => Path.Combine(Folder, name);

    /// <summary>Puts a file in the project, and gives its id.</summary>
    public string Write(string name, string text) => Write(name, Checks.Bytes(text));

    public string Write(string name, byte[] bytes)
    {
        File.WriteAllBytes(PathOf(name), bytes);
        return Application.Files.Assets.EnsureId($"res://{name}").ToString();
    }

    public Handle<Timeline> Add(Timeline timeline, string name = "test") => Application.Resources.Add($"{name}{_added++}.timeline", timeline);

    private int _added;

    /// <summary>An entity that plays a timeline.</summary>
    public Entity Play(Timeline timeline, Action<TimelinePlayerSetup>? change = null)
    {
        var setup = new TimelinePlayerSetup { Player = TimelinePlayer.Of(Add(timeline), autoplay: true) };
        change?.Invoke(setup);
        return World.Spawn(setup.Player);
    }

    public Entity Spawn<T>(string name, T component) where T : unmanaged
    {
        var made = World.Spawn(component);
        made.Name = name;
        return made;
    }

    public void Frames(int count)
    {
        for (var frame = 0; frame < count; frame++) Application.RunFrame();
    }

    /// <summary>Goes on until a player has played its first frame: its files are read in the background, for as long as that takes.</summary>
    public void Begin(Entity player)
    {
        for (var frame = 0; frame < 5000 && player.Get<TimelinePlayer>().Value.Time == 0; frame++)
        {
            Frames(1);
            Thread.Sleep(1);
        }
    }

    /// <summary>Sounds that a test mixes itself, as if the Audio plugin was on.</summary>
    public Sounds MixSounds()
    {
        var sounds = Sounds.On(Application, Backend.Mixer);
        ServicesOf(Application.Plugins)[typeof(Sounds)] = sounds;
        World.AddModule(new WorldSounds(sounds));
        World.AddSystem(new PlayAudio(sounds));
        return sounds;
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_serviceByType")]
    private static extern ref Dictionary<Type, GameService> ServicesOf(PluginManager plugins);

    public void Dispose() => Application.Dispose();
}

/// <summary>A player's component on its way to an entity.</summary>
internal sealed class TimelinePlayerSetup
{
    public TimelinePlayer Player;
}
