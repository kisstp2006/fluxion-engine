// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Audio;
using Fluxion.Core.Application;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Messages;
using Fluxion.Core.Plugins;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;

namespace Fluxion.Plugins.Audio;

/// <summary>Sound for the game. Turned on by <c>"Audio"</c> in <c>plugins.enabled</c>; <see cref="Sounds"/> loads
/// the clips and holds the buses, an <see cref="AudioPlayer"/> plays one.</summary>
[Plugin("Audio", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Playback of .wav, .ogg and .mp3 files with 2D and 3D spatial audio and mixer buses.")]
public sealed class AudioPlugin : GamePlugin
{
    public override void Prepare(PreparedParts parts)
    {
        if (parts.PlaysSound && OperatingSystem.IsWindows()) parts.Begin(() => new Device(Backend.Wasapi));
    }
}

/// <summary>A clip <see cref="Sounds"/> loaded. Default: none. A scene names it by its file's <c>uid://</c>, in a
/// component's or a script's field.</summary>
public readonly record struct AudioClipId(uint Index) : ISceneNamed<AudioClipId>
{
    public bool IsNone => Index == 0;

    static bool ISceneNamed<AudioClipId>.NamesAsset => true;

    static AudioClipId ISceneNamed<AudioClipId>.Read(SceneReader reader, ref Utf8JsonReader json, string key)
    {
        var asset = reader.Asset(ref json, key);
        return asset.IsNone ? default : WorldSounds.Of(reader, key).LoadNamed(asset);
    }

    static void ISceneNamed<AudioClipId>.Write(SceneWriter writer, AudioClipId clip) =>
        writer.AssetValue(writer.World.TryGetModule<WorldSounds>(out var module) ? module.Sounds.AssetOf(clip) : AssetId.None);
}

/// <summary>What a component holds an <see cref="AudioBus"/> by. A scene names it by its name: the project's buses are
/// there before the first, and the game adds any of its own before it loads one.</summary>
public readonly record struct AudioBusId(byte Index) : ISceneNamed<AudioBusId>
{
    public static AudioBusId Master => default;

    static AudioBusId ISceneNamed<AudioBusId>.Read(SceneReader reader, ref Utf8JsonReader json, string key)
    {
        var name = reader.Text(ref json, key);
        if (name == Sounds.MasterName) return Master;
        if (WorldSounds.Of(reader, key).Buses.TryGet(name, out var bus)) return bus;
        Log.Warning($"Audio bus '{name}' does not exist. Its sounds are played on the master bus.");
        return Master;
    }

    static void ISceneNamed<AudioBusId>.Write(SceneWriter writer, AudioBusId bus) =>
        writer.TextValue(writer.World.TryGetModule<WorldSounds>(out var module) ? module.Sounds.Buses[bus].Name : Sounds.MasterName);
}

/// <summary>What a <see cref="AudioPlayer.Play"/>, <see cref="AudioPlayer.Stop"/> or <see cref="AudioPlayer.Seek"/>
/// asked of the next audio pass.</summary>
public enum AudioRequest : byte { None, Play, Stop, Seek }

/// <summary>A sound its entity plays: data the audio pass makes the sound do, once a frame after the game's late
/// systems. <see cref="Play"/>, <see cref="Stop"/> and <see cref="Seek"/> ask that pass; <see cref="Playing"/> and
/// <see cref="Position"/> say what it found. <see cref="AudioPlayer.Finished"/> is said when a sound that does not loop
/// comes to its end. It is held while its entity does not run, as in a paused world, unless a <see cref="Processing"/>
/// on it or above it says otherwise; and it stops when its entity or it goes or is switched off.</summary>
[Component(Name = "AudioPlayer", SnakeCaseFields = true)]
[ScriptApi, GraphNode("Sound", "Sound", Icon = "speaker", Words = "music audio noise player")]
public struct AudioPlayer
{
    public AudioClipId Clip;
    /// <summary>0 plays the clip as loud as it is; -6 about half as loud.</summary>
    [Unit("dB"), Range(Sounds.SilentDb, Sounds.LoudestDb)] public float VolumeDb;
    /// <summary>Above 1 faster and higher, below 1 slower and lower: 2 is an octave up at twice the speed.</summary>
    public float Pitch = 1;
    public AudioBusId Bus;
    /// <summary>Whether it starts by itself the first time the game plays its entity.</summary>
    public bool Autoplay;
    /// <summary>From the start again at the end, rather than stopping.</summary>
    public bool Loop;
    /// <summary>Held where it is while on.</summary>
    public bool Paused;
    /// <summary>Whether it plays - held or not - as of this frame's audio pass, and at once from a play.</summary>
    [Result] public bool Playing;
    /// <summary>Seconds into the clip, as of this frame's audio pass.</summary>
    [Result, Unit("s")] public float Position;
    [Browsable(false)] public AudioRequest Request;
    /// <summary>Where a play or a seek asked to go, in seconds.</summary>
    [Browsable(false), Unit("s")] public float From;
    /// <summary>Whether the audio pass has looked at it yet, and so at <see cref="Autoplay"/>.</summary>
    [Browsable(false)] public bool Started;
    /// <summary>The device's voice playing it, or nought.</summary>
    [Browsable(false)] public ulong Voice;

    public AudioPlayer() { }

    /// <summary>Plays from <paramref name="from"/> seconds in: from the start of what it plays already, too.</summary>
    [GraphNode("Start audio player", Icon = "volumeHigh", Words = "play music audio", IsCommon = true)]
    public void Play(float from = 0)
    {
        Request = AudioRequest.Play;
        From = MathF.Max(from, 0);
        Playing = true;
    }

    /// <summary>Stops, back at the start, saying nothing.</summary>
    [GraphNode("Stop audio player", Icon = "volumeDisabled", Words = "end music audio silence", IsCommon = true)]
    public void Stop()
    {
        Request = AudioRequest.Stop;
        Playing = false;
    }

    /// <summary>To <paramref name="to"/> seconds in, playing or held as it is. One that was just asked to play starts there, and one that
    /// was asked to stop stops.</summary>
    [GraphNode("Seek audio player", Icon = "timeline", Words = "seek jump time")]
    public void Seek(float to)
    {
        From = MathF.Max(to, 0);
        if (Request == AudioRequest.None) Request = AudioRequest.Seek;
    }

    /// <summary>A clip that does not loop played to its end.</summary>
    [GraphNode("Sound finished", "Sound", Icon = "speaker", Words = "finished ended music", IsCommon = true)]
    [Message] public readonly record struct Finished;
}

/// <summary>Beside an <see cref="AudioPlayer"/> and a <c>Transform2D</c>: the player is quieter the farther it is
/// from the listener, and panned to the side it is on.</summary>
[Component(Name = "AudioSpatial2D", SnakeCaseFields = true)]
[GraphNode("2D sound position", "Sound", Icon = "speaker", Words = "spatial distance")]
public struct AudioSpatial2D
{
    private const float LeastSideReach = 0.01f, LeastAttenuation = 0.01f;

    /// <summary>Past this far from the listener it is not heard at all; 0 is no limit, and it is as loud from anywhere.</summary>
    public float MaxDistance = 2000;
    /// <summary>How it falls off on its way to <see cref="MaxDistance"/>: 1 evenly with the distance, more sooner, less later.</summary>
    public float Attenuation = 1;
    /// <summary>The part of <see cref="MaxDistance"/> to a side at which it is panned all the way there. With no such limit it is a part of
    /// the width that the camera shows: 0.5 is at the edge of the picture.</summary>
    [Range(LeastSideReach, 1)] public float SideReach = 0.5f;
    /// <summary>How far to the side it is panned, from none to all the way.</summary>
    [Range(0, 1)] public float Panning = 1;

    public AudioSpatial2D() { }

    /// <summary>How loud, and how far to the side from -1 on the left to 1 on the right, a sound that is <paramref name="offset"/> away
    /// from the listener is heard.</summary>
    /// <param name="across">What <see cref="SideReach"/> is a part of.</param>
    internal readonly (float Gain, float Pan) HeardFrom(Vector2 offset, float across)
    {
        var gain = MaxDistance > 0 ? MathF.Pow(Math.Clamp(1 - offset.Length() / MaxDistance, 0, 1), MathF.Max(Attenuation, LeastAttenuation)) : 1;
        return (gain, Math.Clamp(offset.X / (across * MathF.Max(SideReach, LeastSideReach)), -1, 1) * Math.Clamp(Panning, 0, 1));
    }
}

/// <summary>Where the sounds in the world are heard from, beside a <c>Transform2D</c>: the first found that is
/// current. With none, the middle of what the camera shows.</summary>
[Component(Name = "AudioListener2D", SnakeCaseFields = true)]
[GraphNode("2D listener", "Sound", Icon = "speaker", Words = "listener")]
public struct AudioListener2D
{
    public bool Current = true;

    public AudioListener2D() { }
}

/// <summary>The device, the clips and the buses. Silent with no window: a server, a test, a captured run. While a film is made nothing goes to the loudspeakers, and the
/// film gets what they would.</summary>
public sealed partial class Sounds : GameService, IFilmed
{
    /// <summary>Quieter than this is silence.</summary>
    public const float SilentDb = -80;
    public const float LoudestDb = 24;
    public const string MasterName = "Master";

    private readonly GameApplication _application;
    private readonly List<(Clip Clip, AssetId Asset, string? Path)> _clips = [default];
    private readonly Dictionary<string, AudioClipId> _byPath = [];

    public Sounds(GameApplication application)
        : this(application, application.IsFilmed ? Backend.Mixer
            : application.Window is not null && application.FixedFrameSeconds is null && OperatingSystem.IsWindows() ? Backend.Wasapi : Backend.None) { }

    private Sounds(GameApplication application, Backend backend)
    {
        _application = application;
        application.Resources.AddEndings(typeof(AudioClipId), FileFormats.EndingsOf<SoundFormat>());
        try
        {
            Device = (backend == Backend.Wasapi ? application.Prepared.Take<Device>() : null) ?? new Device(backend);
        }
        catch (AudioException failed)
        {
            Log.Warning($"Audio is not available ({failed.Message}). The game runs without sound.");
            Device = new Device(Backend.None);
        }
        Silent = Device.Info.Backend == Backend.None;
        application.HeldChanged += HoldOrLetGo;
        application.Filmed.Add(this);
        application.Resources.AddReloader(this);
        HoldOrLetGo();
        Buses = new AudioBuses(Device, application.Plugins.TryGetSettings<AudioSettings>(out var settings) ? settings.Buses : []);
    }

    /// <summary>Whether the device plays nothing at all: a voice on it never says that it ended, and is taken to end
    /// as it starts.</summary>
    internal bool Silent { get; }

    /// <summary>Has everything that sounds stand still with the game, and go on from there with it.</summary>
    private void HoldOrLetGo() => Device.SetPaused(_application.IsHeld);

    /// <summary>Sounds on a device of one's own choosing: a test's, that mixes into what it is handed.</summary>
    internal static Sounds On(GameApplication application, Backend backend) => new(application, backend);

    public Device Device { get; }

    /// <summary>What was mixed for a film last.</summary>
    private float[] _filmed = [];

    void IFilmed.AddSound(int channels, int rate, Span<float> into)
    {
        if (_filmed.Length < into.Length) _filmed = new float[into.Length];
        var mixed = _filmed.AsSpan(0, into.Length);
        mixed.Clear();
        Device.Mix((uint)channels, (uint)rate, mixed);
        for (var at = 0; at < into.Length; at++) into[at] += mixed[at];
    }

    /// <summary>What the sounds are mixed on, by name.</summary>
    public AudioBuses Buses { get; }

    public static float Linear(float db) => db <= SilentDb ? 0 : MathF.Pow(10, db / 20);

    /// <summary>The clip of an asset: read once, held after that.</summary>
    public AudioClipId Load(AssetId asset) =>
        Load(_application.Files.Assets.PathOf(asset) ?? throw new FileNotFoundException($"no sound has the id {asset}"));

    /// <summary>The clip a scene names. One that cannot be had is said once, plays nothing, and keeps its name for the
    /// scene to be saved with.</summary>
    internal AudioClipId LoadNamed(AssetId asset)
    {
        var name = asset.ToString();
        if (_byPath.TryGetValue(name, out var silent)) return silent;
        try
        {
            return Load(asset);
        }
        catch (Exception failed) when (failed is IOException or NotSupportedException or AudioException)
        {
            Log.Warning($"A sound could not be loaded ({failed.Message}). It is not played.");
            return _byPath[name] = Add(default, asset, null);
        }
    }

    /// <summary>The clip at <paramref name="path"/> in the game's files: read once, held after that.</summary>
    public AudioClipId Load(string path)
    {
        if (AssetId.TryParse(path, out var named)) return Load(named);
        if (_byPath.TryGetValue(path, out var held)) return held;
        var made = Add(Read(path, _application.Files.ReadBytes(path)), _application.Files.Assets.TryFindId(path, out var asset) ? asset : AssetId.None, path);
        _byPath[path] = made;
        return made;
    }

    private Clip Read(string path, byte[] file)
    {
        var format = FileFormats.Of<SoundFormat>(path)
            ?? throw new NotSupportedException($"{path}: a {Path.GetExtension(path)} file is not a sound this reads; {string.Join(", ", FileFormats.EndingsOf<SoundFormat>())} are");
        try
        {
            return format.Load(Device, file);
        }
        catch (Exception problem) when (problem is not (AudioException or IOException or NotSupportedException))
        {
            throw new IOException($"{path}: {format.GetType().Name} cannot read it: {problem.Message}", problem);
        }
    }

    /// <summary>Samples the game made itself, interleaved by channel.</summary>
    public AudioClipId FromSamples(ReadOnlySpan<float> samples, uint channels, uint sampleRate) =>
        Add(Device.LoadSamples(samples, channels, sampleRate), AssetId.None, null);

    private AudioClipId Add(Clip clip, AssetId asset, string? path)
    {
        _clips.Add((clip, asset, path));
        return new AudioClipId((uint)(_clips.Count - 1));
    }

    internal Clip ClipOf(AudioClipId clip) => clip.Index < (uint)_clips.Count ? _clips[(int)clip.Index].Clip : default;

    /// <summary>How many seconds a clip lasts at its own pitch: nought for none.</summary>
    public float SecondsOf(AudioClipId clip) => (float)(Device.InfoOf(ClipOf(clip))?.Seconds ?? 0);

    /// <summary>The asset a clip was read from: none for one made in code.</summary>
    public AssetId AssetOf(AudioClipId clip) => clip.Index < (uint)_clips.Count ? _clips[(int)clip.Index].Asset : AssetId.None;

    /// <summary>The file a clip was read from; null for one made in code and for none.</summary>
    public string? PathOf(AudioClipId clip) => clip.Index < (uint)_clips.Count ? _clips[(int)clip.Index].Path : null;

    /// <summary>A bus that sends into <paramref name="output"/>, <paramref name="volumeDb"/> loud.</summary>
    public AudioBusId AddBus(string name, float volumeDb = 0, AudioBusId output = default) =>
        Buses.Add(name, volumeDb, Buses[output]);

    /// <summary>The bus called <paramref name="name"/>, or <see cref="AudioBusId.Master"/>.</summary>
    public AudioBusId BusNamed(string name) =>
        Buses.TryGet(name, out var bus) ? bus : AudioBusId.Master;

    public void SetBusVolumeDb(AudioBusId bus, float db) => Buses[bus].VolumeDb = db;

    public void SetBusMuted(AudioBusId bus, bool muted) => Buses[bus].Muted = muted;

    internal Submix SubmixOf(AudioBusId bus) => bus.Index < Buses.Count ? Buses[bus].Submix : Submix.Master;

    /// <summary>How loud the master is: what every voice is scaled by.</summary>
    internal float MasterGain => Buses.Master.Gain;

    protected override void WorldMade(GameWorld world)
    {
        world.AddModule(new WorldSounds(this));
        world.AddSystem(new PlayAudio(this));
    }

    protected override void Dispose(bool disposing)
    {
        if (!disposing) return;
        _application.HeldChanged -= HoldOrLetGo;
        _application.Filmed.Remove(this);
        _application.Resources.RemoveReloader(this);
        Buses.Release();
        Device.Dispose();
    }
}

/// <summary>A world's side of the sounds: what its scenes load clips from, and the voices its players have, which stop
/// with them.</summary>
internal sealed class WorldSounds(Sounds sounds) : WorldModule
{
    /// <summary>What plays a voice, whether it is held, and the last audio pass that found it playing.</summary>
    internal struct Voiced
    {
        public EntityId Entity;
        /// <summary>What was asked for, and the clip that was as it began.</summary>
        public AudioClipId Asked;
        public Clip Clip;
        public bool Held;
        /// <summary>How loud it is where it is heard from, before its bus: nought to one, more for one turned up.</summary>
        public float Loudness;
        public uint Pass;
    }

    private readonly Dictionary<ulong, Voiced> _voices = [];
    private uint _pass;

    public Sounds Sounds { get; } = sounds;

    protected override void Initialize() => Sounds.Join(this);

    public static Sounds Of(SceneReader reader, string key)
    {
        if (!reader.World.TryGetModule<WorldSounds>(out var module)) reader.FailWithoutService(key, "The Audio plugin is not enabled");
        return module.Sounds;
    }

    public void BeginPass() => _pass++;

    public void Add(ulong voice, EntityId entity, AudioClipId asked, Clip clip, bool held) =>
        _voices[voice] = new Voiced { Entity = entity, Asked = asked, Clip = clip, Held = held };

    public bool Plays(Clip clip)
    {
        foreach (var voiced in _voices.Values)
            if (voiced.Clip == clip) return true;
        return false;
    }

    /// <summary>The voice <paramref name="entity"/> plays; a null reference for one that is not its own, as a player
    /// copied from another's has.</summary>
    public ref Voiced Find(ulong voice, EntityId entity)
    {
        ref var voiced = ref CollectionsMarshal.GetValueRefOrNullRef(_voices, voice);
        if (!Unsafe.IsNullRef(ref voiced) && voiced.Entity != entity) return ref Unsafe.NullRef<Voiced>();
        return ref voiced;
    }

    /// <summary>Keeps the voice past this pass.</summary>
    public void Keep(ref Voiced voiced) => voiced.Pass = _pass;

    /// <summary>Stops the voices no player kept in this pass: ended, or their player gone, switched off or on to
    /// another sound.</summary>
    public void EndPass()
    {
        foreach (var (voice, voiced) in _voices)
            if (voiced.Pass != _pass) Stop(voice);
        Sounds.LetOlderGo();
    }

    private void Stop(ulong voice)
    {
        Sounds.Device.Stop(new Voice(voice));
        _voices.Remove(voice);
    }

    public override void Dispose()
    {
        foreach (var voice in _voices.Keys) Stop(voice);
        Sounds.Leave(this);
        base.Dispose();
    }
}

/// <summary>The audio pass: every player's requests, autoplay and place made into what its voice does.</summary>
[RunIn(Phase.Late, Band = SystemBand.EngineLast, Pause = PauseBehavior.Always)]
internal sealed class PlayAudio(Sounds sounds) : GameSystem
{
    /// <summary>Shorter than any clip that is one.</summary>
    private const float LeastSeconds = 0.001f;
    /// <summary>How wide a part of the 2D world is taken to be seen where nothing draws it: a usual screen, a unit a pixel.</summary>
    private const float UsualWidth = 1920;

    private WorldSounds _voices = null!;
    private Transforms2D _transforms = null!;
    private Transforms3D _transforms3D = null!;
    private Viewpoint3D _viewpoint = null!;
    private Viewpoint2D _viewpoint2D = null!;
    private ushort _transformId, _spatialId, _transform3DId, _spatial3DId;
    /// <summary>Where the 3D world is heard from this frame; none for nowhere.</summary>
    private Transform3D? _listener3D;
    /// <summary>How wide a part of the 2D world is seen this frame; none until a sound asks.</summary>
    private float? _widthSeen;

    protected override void OnAdded()
    {
        _voices = World.Module<WorldSounds>();
        _transforms = World.ModuleOrAdd<Transforms2D>();
        _transforms3D = World.ModuleOrAdd<Transforms3D>();
        _viewpoint = World.ModuleOrAdd<Viewpoint3D>();
        _viewpoint2D = World.ModuleOrAdd<Viewpoint2D>();
        _transformId = World.Entities.Id<Transform2D>();
        _spatialId = World.Entities.Id<AudioSpatial2D>();
        _transform3DId = World.Entities.Id<Transform3D>();
        _spatial3DId = World.Entities.Id<AudioSpatial3D>();
    }

    protected override void Update()
    {
        var device = sounds.Device;
        var silent = sounds.Silent;
        // A frame that gives no time starts nothing: an editor's world never starts the sounds of what it edits.
        var startsNothing = Time.Delta == 0 && !World.Paused;
        _voices.BeginPass();
        var listener = Listener();
        _listener3D = Listener3D();
        _widthSeen = null;
        var master = sounds.MasterGain;
        foreach (var chunk in World.Entities.Query<AudioPlayer>())
        {
            var players = chunk.Column<AudioPlayer>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < players.Length; row++)
            {
                ref var player = ref players[row];
                var entity = entities[row];
                if (!player.Started && !startsNothing)
                {
                    player.Started = true;
                    if (player.Autoplay && player.Request == AudioRequest.None) player.Play();
                }
                if (player.Voice != 0 && Unsafe.IsNullRef(ref _voices.Find(player.Voice, entity)))
                {
                    player.Voice = 0;
                    player.Position = 0;
                }
                if (player.Voice == 0 && player.Request == AudioRequest.None)
                {
                    player.Playing = false;
                    continue;
                }
                var held = player.Paused || !Processing.Runs(World.EntityOf(entity));
                var voice = new Voice(player.Voice);
                switch (player.Request)
                {
                    case AudioRequest.Play when !startsNothing:
                        voice = Begin(ref player, entity, player.Clip, player.From, held);
                        player.Request = AudioRequest.None;
                        // Whoever waits for its end does not wait for good where nothing can be played.
                        if (player.Voice == 0) World.Messages.Send(entity, new AudioPlayer.Finished());
                        break;
                    case AudioRequest.Stop:
                        player.Voice = 0;
                        player.Position = 0;
                        player.Request = AudioRequest.None;
                        break;
                    case AudioRequest.Seek:
                        if (player.Voice != 0) device.Seek(voice, player.From);
                        player.Request = AudioRequest.None;
                        break;
                }
                if (player.Voice == 0)
                {
                    player.Playing = player.Request == AudioRequest.Play;
                    continue;
                }
                if (player.Loop && _voices.Find(player.Voice, entity) is var playing && sounds.ClipOf(playing.Asked) is var clip && clip != playing.Clip && clip != default)
                    voice = Begin(ref player, entity, playing.Asked, (float)device.Status(voice).Position % MathF.Max(sounds.SecondsOf(playing.Asked), LeastSeconds), held);
                var status = device.Status(voice);
                if (status.Ends > 0 || silent && !held)
                {
                    player.Voice = 0;
                    player.Playing = false;
                    player.Position = 0;
                    World.Messages.Send(entity, new AudioPlayer.Finished());
                    continue;
                }
                var (gain, pan) = Heard(entity, player, listener);
                device.SetVolume(voice, gain * master);
                device.SetPan(voice, pan);
                device.SetSpeed(voice, player.Pitch);
                device.SetLooping(voice, player.Loop);
                ref var voiced = ref _voices.Find(player.Voice, entity);
                if (voiced.Held != held) device.SetPaused(voice, held);
                (voiced.Held, voiced.Loudness) = (held, gain);
                _voices.Keep(ref voiced);
                player.Playing = true;
                player.Position = (float)status.Position;
            }
        }
        _voices.EndPass();
    }

    /// <summary>Has <paramref name="player"/> play a clip in a voice of its own, unheard until its loudness is known. The voice it had is kept no more, and
    /// so stops with this pass.</summary>
    private Voice Begin(ref AudioPlayer player, EntityId entity, AudioClipId asked, float from, bool held)
    {
        var clip = sounds.ClipOf(asked);
        var voice = clip == default ? default : sounds.Device.Play(clip, new PlayDesc
        {
            Volume = 0, Pitch = 1, Speed = player.Pitch, Start = from, Output = sounds.SubmixOf(player.Bus), Loop = player.Loop, Paused = held,
        });
        player.Voice = voice.Handle;
        if (voice != default) _voices.Add(voice.Handle, entity, asked, clip, held);
        return voice;
    }

    /// <summary>Where the 2D world is heard from: the first current listener, or the middle of what is shown; none where nothing draws
    /// it.</summary>
    private Vector2? Listener()
    {
        foreach (var chunk in World.Entities.Query<Transform2D, AudioListener2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var listeners = chunk.Column<AudioListener2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < listeners.Length; row++)
                if (listeners[row].Current && _transforms.TryResolve(entities[row], places[row], 1, out var at)) return new Vector2(at.X, at.Y);
        }
        return _viewpoint2D.MiddleShown;
    }

    /// <summary>Where the 3D world is heard from: the first current listener, or the current camera.</summary>
    private Transform3D? Listener3D()
    {
        foreach (var chunk in World.Entities.Query<Transform3D, AudioListener3D>())
        {
            var places = chunk.Column<Transform3D>(0);
            var listeners = chunk.Column<AudioListener3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < listeners.Length; row++)
                if (listeners[row].Current && _transforms3D.TryResolve(entities[row], places[row], Time.Alpha, out var at)) return at;
        }
        return _viewpoint.TryFind(out var viewer) ? viewer : null;
    }

    private (float Gain, float Pan) Heard(EntityId entity, in AudioPlayer player, Vector2? listener)
    {
        var gain = Sounds.Linear(player.VolumeDb);
        ref var spatial3D = ref World.Entities.Find<AudioSpatial3D>(entity, _spatial3DId);
        if (!Unsafe.IsNullRef(ref spatial3D))
        {
            ref var local3D = ref World.Entities.Find<Transform3D>(entity, _transform3DId);
            if (_listener3D is not { } ear || Unsafe.IsNullRef(ref local3D) || !_transforms3D.TryResolve(entity, local3D, Time.Alpha, out var placed)) return (gain, 0);
            var heard = spatial3D.HeardFrom(ear, placed.Position);
            return (gain * heard.Gain, heard.Pan);
        }
        ref var spatial = ref World.Entities.Find<AudioSpatial2D>(entity, _spatialId);
        if (listener is not { } ear2D || Unsafe.IsNullRef(ref spatial)) return (gain, 0);
        ref var local = ref World.Entities.Find<Transform2D>(entity, _transformId);
        if (Unsafe.IsNullRef(ref local) || !_transforms.TryResolve(entity, local, 1, out var at)) return (gain, 0);
        var across = spatial.MaxDistance > 0 ? spatial.MaxDistance : _widthSeen ??= _viewpoint2D.WidthShown ?? UsualWidth;
        var heard2D = spatial.HeardFrom(new Vector2(at.X, at.Y) - ear2D, across);
        return (gain * heard2D.Gain, heard2D.Pan);
    }
}
