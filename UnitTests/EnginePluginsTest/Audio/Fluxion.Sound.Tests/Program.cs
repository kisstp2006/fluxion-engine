// SPDX-License-Identifier: MIT OR Apache-2.0
// How loud and how far to the side a sound in the 3D world is heard, as numbers. Then through a whole application with
// no window, its sound mixed here: sounds heard from a listener, from the camera and from nowhere, a 2D one as it was,
// another clip played on the same player in one frame, the master's volume, sounds held while they or the world are
// paused, and stopped with what plays them; and a scene that names its clips and its bus, alone and in a script's
// lists, and is written back with them.
using System.Numerics;
using System.Text;
using Fluxion.Audio;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Audio;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;

const float Exact = 1e-5f, Heard = 0.01f;
const uint SampleRate = 44100;
var checks = 0;
void Check(bool condition, string what)
{
    if (!condition) throw new Exception("check failed: " + what);
    checks++;
}
void Near(float wanted, float got, float within, string what) => Check(MathF.Abs(wanted - got) <= within, $"{what}: {got} is not within {within} of {wanted}");

// ---- Loudness and side

var usual = new AudioSpatial3D();
Near(1, usual.GainAt(0), Exact, "at the listener it is as loud as it is");
Near(1, usual.GainAt(10), Exact, "and at its unit size");
Near(0.5f, usual.GainAt(20), Exact, "at twice as far half as loud");
Near(0.001f, usual.GainAt(10_000), Exact, "with no limit it is never quite gone");

var limited = new AudioSpatial3D { UnitSize = 2, MaxDistance = 40 };
Near(0.25f, limited.GainAt(8), Exact, "a limit leaves what is well inside it");
Near(2f / 38 / 2, limited.GainAt(38), Exact, "half way through the last tenth it has half faded");
Check(limited.GainAt(39.9f) is > 0 and < 0.01f && limited.GainAt(40) == 0 && limited.GainAt(50) == 0, "and it is gone at the limit");
Check(new AudioSpatial3D { UnitSize = 100, MaxDistance = 10 }.GainAt(5) == 1, "a unit size past the limit is the limit");
Check(new AudioSpatial3D { UnitSize = 0 }.GainAt(0) == 1, "no unit size still has a loudness");

var even = new AudioSpatial3D { Falloff = SoundFalloff.Linear, UnitSize = 10, MaxDistance = 50 };
Check(even.GainAt(0) == 1 && even.GainAt(10) == 1 && even.GainAt(50) == 0, "one that falls off evenly is whole within its unit size and gone at the limit");
Near(0.75f, even.GainAt(20), Exact, "and says between them how near it is");
Near(0.25f, even.GainAt(40), Exact, "all the way");
var everywhere = new AudioSpatial3D { Falloff = SoundFalloff.None, UnitSize = 1, MaxDistance = 50 };
Check(everywhere.GainAt(1) == 1 && everywhere.GainAt(45) == 1 && everywhere.GainAt(50) == 0, "one that does not fall off is as loud all through the room");
Near(0.5f, everywhere.GainAt(47.5f), Exact, "and fades out at its end");
var drawn = new AudioSpatial3D { Falloff = SoundFalloff.Curve, MaxDistance = 70 };
Near(0.5f, drawn.GainAt(35), Exact, "a curve starts as a straight line");
(drawn.Curve[1], drawn.Curve[2], drawn.Curve[7]) = (0.2f, 0.8f, 0.4f);
Near(0.2f, drawn.GainAt(10), Exact, "what it says at a point is heard there");
Near(0.5f, drawn.GainAt(15), Exact, "between two, what lies between");
Check(MathF.Abs(drawn.GainAt(69.999f) - 0.4f) < 0.001f && drawn.GainAt(70) == 0, "up to its last, where it ends");
Check(new AudioSpatial3D { Falloff = SoundFalloff.Linear }.GainAt(1000) == 1, "with no limit nothing but the usual way falls off");

var ear = Transform3D.At(1, 2, 3);
Near(1, usual.HeardFrom(ear, new Vector3(9, 2, 3)).Pan, Exact, "what is on the right is heard there");
Near(-1, usual.HeardFrom(ear, new Vector3(-9, 2, 3)).Pan, Exact, "and on the left");
Near(0, usual.HeardFrom(ear, new Vector3(1, 2, -9)).Pan, Exact, "what is in front is in the middle");
Near(0, usual.HeardFrom(ear, ear.Position).Pan, Exact, "and what is where the listener is");
Near(MathF.Sqrt(0.5f), usual.HeardFrom(ear, new Vector3(5, 2, -1)).Pan, Exact, "half way to the right is on its way there");
Near(0.5f, (usual with { Panning = 0.5f }).HeardFrom(ear, new Vector3(9, 2, 3)).Pan, Exact, "panned as much as it says");
ear.RotateY(-MathF.PI / 2);
Near(0, usual.HeardFrom(ear, new Vector3(9, 2, 3)).Pan, Exact, "turned to it, it is in front");

// ---- Played

var folder = Path.Combine(Path.GetTempPath(), "fluxion-sound-tests");
if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
Directory.CreateDirectory(folder);
const string StepUid = "uid://5b0c6a52-6d0e-4a7c-9d43-1f1f0f5e7a01", DoorUid = "uid://5b0c6a52-6d0e-4a7c-9d43-1f1f0f5e7a02",
             GoneUid = "uid://5b0c6a52-6d0e-4a7c-9d43-1f1f0f5e7a03";
foreach (var (name, uid) in new[] { ("step.wav", StepUid), ("door.wav", DoorUid) })
{
    File.WriteAllBytes(Path.Combine(folder, name), Wav.Write<float>(new float[64], WavEncoding.F32, 1, SampleRate));
    File.WriteAllText(Path.Combine(folder, name + ".uid"), uid + "\n");
}
GameApplication NewApplication(params string[] plugins) => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"),
    Plugins = plugins, FixedFrameSeconds = 1f / 60,
});

// The plugin itself is off: what it does is done here with a device that mixes into what it is handed.
var application = NewApplication("Renderer2D", "Renderer3D");
var sounds = Sounds.On(application, Backend.Mixer);
var mixed = new float[2 * 4096];

// A flat sound, so what is mixed is its gain, quiet enough for two at once.
float[] flat = new float[4096];
Array.Fill(flat, 0.4f);
var hum = sounds.FromSamples(flat, 1, SampleRate);
Near(flat.Length / (float)SampleRate, sounds.SecondsOf(hum), 0.0001f, "a clip says how long it is");
Check(sounds.SecondsOf(default) == 0 && sounds.AssetOf(hum).IsNone, "no clip has no length, and one made in code no asset");

GameWorld NewWorld()
{
    application.SetState(new Empty());
    var world = application.State!.World;
    world.AddModule(new WorldSounds(sounds));
    world.AddSystem(new PlayAudio(sounds));
    return world;
}

// How loud the left and the right are, once a change of volume has settled.
(float Left, float Right) Hear()
{
    for (var frame = 0; frame < 2; frame++) application.RunFrame();
    for (var time = 0; time < 4; time++) sounds.Device.Mix(2, SampleRate, mixed);
    return (mixed[mixed.Length / 2 - 1], mixed[^1]);
}

AudioPlayer Humming() => new() { Clip = hum, Autoplay = true, Loop = true };

{
    var player = NewWorld().Spawn(Transform2D.At(0, 0), Humming());
    Check(Hear().Left > 0.3f, "a sound is heard");
    application.IsHeld = true;
    Check(Hear() == (0, 0), "a game held still is silent");
    Check(player.Get<AudioPlayer>().Value.Playing, "though nothing in it was told so");
    application.IsHeld = false;
    Check(Hear().Left > 0.3f, "and sounds on when it is let go");
}

// A sound that is played at twice the pitch takes half as long.
{
    const float Fast = 2, Slow = 0.5f;
    const int Loops = 10;
    var ramp = new float[SampleRate * 4];
    var played = NewWorld().Spawn(new AudioPlayer { Clip = sounds.FromSamples(ramp, 1, SampleRate), Autoplay = true, Pitch = Fast });
    float Passed()
    {
        application.RunFrame();
        var before = played.Get<AudioPlayer>().Value.Position;
        for (var time = 0; time < Loops; time++) sounds.Device.Mix(2, SampleRate, mixed);
        application.RunFrame();
        return played.Get<AudioPlayer>().Value.Position - before;
    }
    var wait = Loops * (mixed.Length / 2) / (float)SampleRate;
    application.RunFrame();
    Near(wait * Fast, Passed(), 0.01f, "at twice the pitch twice as much of it passes");
    played.Get<AudioPlayer>().Value.Pitch = Slow;
    Near(wait * Slow, Passed(), 0.01f, "and half as much at half");
}

// A file that changes while its sound is played.
{
    const string Loud = "res://again.wav";
    void Write(float level, uint samples)
    {
        var made = new float[samples];
        Array.Fill(made, level);
        File.WriteAllBytes(Path.Combine(folder, "again.wav"), Wav.Write<float>(made, WavEncoding.F32, 1, SampleRate));
    }
    void Change(float level, uint samples)
    {
        Write(level, samples);
        application.Resources.Reload([Loud]);
        application.Resources.FinishAll();
    }
    Write(0.4f, SampleRate * 4);
    var world = NewWorld();
    var clip = sounds.Load(Loud);
    var loops = world.Spawn(new AudioPlayer { Clip = clip, Autoplay = true, Loop = true });
    Near(0.4f, Hear().Left, 0.01f, "as the file was");
    var before = loops.Get<AudioPlayer>().Value.Position;
    Change(0.2f, SampleRate * 2);
    Near(0.2f, Hear().Left, 0.01f, "one that loops goes on with what the file is now");
    Check(loops.Get<AudioPlayer>().Value.Position > before && sounds.Load(Loud) == clip, "from where it was, under the same id");
    Near(2, sounds.SecondsOf(clip), 0.001f, "and it says how long it is now");
    loops.Get<AudioPlayer>().Value.Stop();
    Hear();
    var once = world.Spawn(new AudioPlayer { Clip = clip, Autoplay = true });
    Near(0.2f, Hear().Left, 0.01f, "one that plays once");
    Change(0.6f, SampleRate * 2);
    Near(0.2f, Hear().Left, 0.01f, "goes on as it began");
    once.Get<AudioPlayer>().Value.Play();
    Near(0.6f, Hear().Left, 0.01f, "and is the new one when it is played again");
    File.WriteAllText(Path.Combine(folder, "again.wav"), "no sound at all");
    application.Resources.Reload([Loud]);
    application.Resources.FinishAll();
    Near(0.6f, Hear().Left, 0.01f, "a file that is none leaves what was there");
}

{
    var world = NewWorld();
    var player = world.Spawn(Transform3D.At(0, 0, -5), Humming(), new AudioSpatial3D());
    var whole = Hear();
    Check(whole.Left > 0.1f && whole.Left == whole.Right, $"with nothing to hear from it plays as it is: {whole}");

    var camera = world.Spawn(Transform3D.At(0, 0, 15), new Camera3D());
    var far = Hear();
    Near(0.5f, far.Left / whole.Left, Heard, "with no listener the camera hears it, twice its unit size away");
    Near(far.Left, far.Right, Heard, "in front");
    camera.Get<Transform3D>().Value = Transform3D.At(5, 0, -5);
    var side = Hear();
    Check(side.Left > 0.1f && side.Right < Heard, $"and to its left: {side}");

    var listener = world.Spawn(Transform3D.At(-5, 0, -5), new AudioListener3D());
    side = Hear();
    Check(side.Right > 0.1f && side.Left < Heard, $"a listener is heard from before the camera: {side}");
    listener.Get<AudioListener3D>().Value.Current = false;
    side = Hear();
    Check(side.Left > 0.1f && side.Right < Heard, $"unless it is not the current one: {side}");

    listener.Get<AudioListener3D>().Value.Current = true;
    for (var step = 0; step < 10; step++) world.Step();
    var before = GC.GetAllocatedBytesForCurrentThread();
    for (var step = 0; step < 100; step++) world.Step();
    Check(GC.GetAllocatedBytesForCurrentThread() == before, "a frame of it takes no memory");

    listener.Get<Transform3D>().Value = Transform3D.At(0, 0, 0);
    var full = Hear();
    sounds.Buses.Master.VolumeDb = -6.0206f;
    Near(0.5f, Hear().Left / full.Left, Heard, "the master turned down turns it down");
    sounds.Buses.Master.Muted = true;
    Check(Hear() == (0, 0), "and muted, silences it");
    sounds.Buses.Master.Muted = false;
    sounds.Buses.Master.VolumeDb = 0;

    // What the player chose goes over what the game makes it.
    sounds.Buses.Master.PlayerVolume = 0.5f;
    Near(0.25f, Hear().Left / full.Left, Heard, "the player's volume, even to the ear");
    sounds.Buses.Master.VolumeDb = -6.0206f;
    Near(0.125f, Hear().Left / full.Left, Heard, "times the game's");
    sounds.Buses.Master.PlayerMuted = true;
    Check(Hear() == (0, 0) && !sounds.Buses.Master.Muted, "and silenced by the player");
    sounds.Buses.Master.PlayerMuted = false;
    (sounds.Buses.Master.PlayerVolume, sounds.Buses.Master.VolumeDb) = (1, 0);
    var quiet = sounds.Buses.Add("Quiet");
    player.Get<AudioPlayer>().Value.Bus = quiet;
    player.Get<AudioPlayer>().Value.Play();
    quiet.PlayerVolume = 0.5f;
    Near(0.25f, Hear().Left / full.Left, Heard, "a bus of the game's own has one too");
    player.Get<AudioPlayer>().Value.Bus = AudioBusId.Master;
    player.Get<AudioPlayer>().Value.Play();

    // A scene's connection stops it, and plays it again.
    var connections = world.ModuleOrAdd<SceneConnections>();
    foreach (var method in (string[])["Stop", "Play"])
    {
        connections.Add(player, new SceneConnection("Timer.Timeout", null, "AudioPlayer." + method, Once: true));
        player.Send(new Fluxion.Core.Time.Timer.Timeout());
        Near(method == "Play" ? 1 : 0, Hear().Left / full.Left, Heard, method + " called by a connection");
    }

    // Two plays in one frame: the last asked for is what plays.
    var silence = sounds.FromSamples(new float[4096], 1, SampleRate);
    ref var played = ref player.Get<AudioPlayer>().Value;
    played.Clip = silence;
    played.Play();
    Check(Hear() == (0, 0) && player.Get<AudioPlayer>().Value.Playing, "another clip on the same player takes the first's place");
    played = ref player.Get<AudioPlayer>().Value;
    played.Play();
    played.Clip = hum;
    played.Play();
    Near(full.Left, Hear().Left, Heard, "and the last of two plays in a frame is what is heard");
}

{
    var world = NewWorld();
    world.Spawn(Transform2D.At(0, 0), new AudioListener2D());
    world.Spawn(Transform3D.At(50, 0, 0), new AudioListener3D());
    world.Spawn(Transform2D.At(1000, 0), Humming(), new AudioSpatial2D { Panning = 0 });
    var half = Hear();
    world.Spawn(Transform2D.At(0, 0), Humming(), new AudioSpatial2D { Panning = 0 });
    Near(3, Hear().Left / half.Left, Heard, "in the 2D world, half of its reach away is half as loud, whatever the 3D one has");
}

// What hangs at the end of a long chain, a metre to the right a link, is heard where it is.
{
    var world = NewWorld();
    Entity Deep(Entity from, Func<Entity> link)
    {
        for (var links = 0; links < 100; links++)
        {
            var next = link();
            next.SetParent(from);
            from = next;
        }
        return from;
    }
    world.Spawn(Transform3D.At(95, 0, 0), new AudioListener3D());
    var tip = Deep(world.Spawn(Transform3D.At(0, 0, 0)), () => world.Spawn(Transform3D.At(1, 0, 0)));
    tip.Add(Humming());
    tip.Add(new AudioSpatial3D());
    var heard = Hear();
    Check(heard.Right > 0.1f && heard.Left < Heard, $"a sound a hundred links down is heard from where it is, to the right: {heard}");
}
{
    var world = NewWorld();
    world.Spawn(Transform2D.At(0, 0), new AudioListener2D());
    var end = world.Spawn(Transform2D.At(0, 0));
    for (var links = 0; links < 100; links++)
    {
        var next = world.Spawn(Transform2D.At(10, 0));
        next.SetParent(end);
        end = next;
    }
    end.Add(Humming());
    end.Add(new AudioSpatial2D { Panning = 0 });
    var half = Hear();
    world.Spawn(Transform2D.At(0, 0), Humming(), new AudioSpatial2D { Panning = 0 });
    Near(3, Hear().Left / half.Left, Heard, "and in the 2D world, half of its reach away, half as loud");
}

// ---- Held, and stopped

{
    var world = NewWorld();
    var ended = 0;
    // Two seconds that count up, so what is heard says where in it the sound is; played once.
    var rising = new float[2 * SampleRate];
    for (var at = 0; at < rising.Length; at++) rising[at] = (float)at / rising.Length;
    var climb = sounds.FromSamples(rising, 1, SampleRate);
    var player = world.Spawn(new AudioPlayer { Clip = climb, Autoplay = true });
    player.Connect((Entity _, in AudioPlayer.Finished _) => ended++);
    ref AudioPlayer Player() => ref player.Get<AudioPlayer>().Value;
    var first = Hear().Left;
    Check(first > 0, "it plays");

    void GoesOn(string how)
    {
        var next = Hear().Left;
        Check(next > first && next < first * 4 && ended == 0, $"{how}, it goes on from where it was: {next} after {first}");
        first = next;
    }

    Player().Paused = true;
    for (var time = 0; time < 5; time++) Check(Hear() == (0, 0), "a paused player is silent");
    Check(Player().Playing && ended == 0, "and still in its sound");
    Player().Paused = false;
    GoesOn("unpaused");

    world.Paused = true;
    for (var time = 0; time < 5; time++) Check(Hear() == (0, 0), "a paused world is silent");
    Check(Player().Playing && ended == 0, "its sounds held");
    var menu = world.Spawn(new Processing { Mode = ProcessingMode.WhenPaused });
    var click = world.Spawn(Humming());
    click.SetParent(menu);
    Check(Hear().Left > 0.1f, "a pause menu is heard in it, by what it hangs from");
    world.Paused = false;
    click.Get<AudioPlayer>().Value.Stop();
    GoesOn("when the world goes on");

    for (var time = 0; time < 4; time++) Hear();
    Check(ended == 1 && !Player().Playing && Hear() == (0, 0), $"it ends once: {ended}");
    Player().Play();
    Check(Hear().Left > 0 && Player().Playing, "and plays again when asked");

    // Asked for two things in one frame: a stop that waits is not undone by a seek, and a play goes where the seek after it says.
    Player().Stop();
    Player().Seek(0.5f);
    Check(Hear() == (0, 0) && !Player().Playing, "a sound that was stopped does not go on for a seek");
    Player().Seek(0.5f);
    Check(Hear() == (0, 0) && !Player().Playing, "nor does one that does not play start");
    Player().Play();
    Player().Seek(1);
    Check(Hear().Left > 0.4f && Player().Position >= 1, $"one asked to play and then to seek plays from there: {Player().Position}");
    Player().Seek(0);
    Player().Seek(0.5f);
    Check(Hear().Left > 0.2f && Player().Position is >= 0.5f and < 1, $"and the last of two seeks holds: {Player().Position}");
    Player().Stop();

    void StopsWith(string what, Action<Entity> gone)
    {
        var humming = world.Spawn(Humming());
        Check(Hear().Left > 0.1f, "a sound is heard");
        gone(humming);
        Check(Hear() == (0, 0), "and not once " + what);
    }
    StopsWith("its entity is destroyed", static entity => entity.Despawn());
    StopsWith("its player is removed", static entity => entity.Remove<AudioPlayer>());
    StopsWith("its player is switched off", entity => world.Entities.SetEnabled<AudioPlayer>(entity.Id, false));
    StopsWith("its entity is switched off", entity => world.Tree.SetEnabled(entity.Id, false));
    StopsWith("its world is gone", _ => application.SetState(new Empty()));
    Check(ended == 1, "none of which is an end");
}

application.Dispose();
sounds.Dispose();

// ---- Named in scenes

using (application = NewApplication("Renderer2D", "Audio", "Renderer3D"))
{
    sounds = application.Plugins.Service<Sounds>();
    var music = sounds.Buses.Add("Music");
    var json = $$"""
        { "fluxion_scene": 3, "entities": [ { "uuid": "0b8e3c1a-1f0e-4f8b-8a57-3c1a0b8e4f01", "name": "walker",
          "Transform3D": {}, "AudioPlayer": { "clip": "{{StepUid}}", "volume_db": -3, "bus": "Music" },
          "AudioSpatial3D": { "unit_size": 4, "max_distance": 60, "panning": 0.5, "falloff": "curve", "curve": [1, 0.5, 0.25] }, "AudioListener3D": { "current": false },
          "scripts": [ { "type": "Walker", "Landing": "{{DoorUid}}", "Steps": ["{{StepUid}}", null, "{{DoorUid}}"],
                         "Others": ["{{DoorUid}}", "{{GoneUid}}"] } ] } ] }
        """;
    application.SetState(new Empty());
    var world = application.State!.World;
    var walker = Scene.Load(world, Encoding.UTF8.GetBytes(json), new SceneLoadOptions { Files = application.Files, Resources = application.Resources })[0];
    var (step, door) = (sounds.Load("res://step.wav"), sounds.Load(DoorUid));
    Check(!step.IsNone && !door.IsNone && step != door, "a clip is loaded by its path and by its id");
    Check(walker.Get<AudioPlayer>().Value is { VolumeDb: -3 } player && player.Clip == step, "a scene's player has its clip, the one held already");
    Check(walker.Get<AudioSpatial3D>().Value is { UnitSize: 4, MaxDistance: 60, Panning: 0.5f } && !walker.Get<AudioListener3D>().Value.Current,
          "the 3D parts are read by their names");
    var falling = walker.Get<AudioSpatial3D>().Value;
    Check(falling.Falloff == SoundFalloff.Curve && falling.Curve[1] == 0.5f && falling.Curve[2] == 0.25f && falling.Curve[4] == 1 - 4 / 7f, "a curve is read as far as the scene says it");
    Check(walker.Get<AudioPlayer>().Value.Bus == music, "and the bus by its own");
    var script = walker.GetScript<Walker>()!;
    Check(script.Landing == door, "a script's field has its clip");
    Check(script.Steps.SequenceEqual([step, default, door]), "and an array of them");
    Check(script.Others.Count == 2 && script.Others[0] == door && !script.Others[1].IsNone, "and a list, one that is gone kept");
    walker.Get<AudioPlayer>().Value.Clip = script.Others[1];
    walker.Get<AudioPlayer>().Value.Play();
    application.RunFrame();
    Check(!walker.Get<AudioPlayer>().Value.Playing, "one that is gone plays nothing");
    walker.Get<AudioPlayer>().Value.Clip = step;

    var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Indent = 0, Resources = application.Resources }));
    Check(saved.Contains("\"falloff\":\"curve\",\"unit_size\":4,\"max_distance\":60,\"curve\":[1,0.5,0.25],"), "and written as far: " + saved);
    Check(saved.Contains("\"bus\":\"Music\"") && saved.Contains($"\"clip\":\"{StepUid}\"") && saved.Contains($"\"Landing\":\"{DoorUid}\"")
          && saved.Contains($"\"Steps\":[\"{StepUid}\",null,\"{DoorUid}\"]") && saved.Contains($"\"Others\":[\"{DoorUid}\",\"{GoneUid}\"]"),
          $"a scene is written with its bus's name and its clips' ids: {saved}");
}

// ---- With the plugins off

// The scene opens all the same, and nothing that it says of sounds and pictures is lost.
using (application = NewApplication())
{
    string[] parts =
    [
        $$"""{ "clip": "{{StepUid}}", "volume_db": -3.0 }""", """{ "bus": "Music" }""",
        $$"""{ "texture": { "file": "{{GoneUid}}", "filter": "nearest" }, "tint": [1, 0, 0, 1] }""", $$"""{ "text": "To the door", "font": "{{GoneUid}}" }""",
        $$"""{ "sprite_frames": "{{GoneUid}}" }""", $$"""{ "mesh": "{{GoneUid}}" }""",
    ];
    var json = $$"""
        { "fluxion_scene": 3, "entities": [
          { "name": "door", "Transform2D": { "x": 5 }, "AudioPlayer": {{parts[0]}}, "Sprite": {{parts[2]}}, "MeshInstance3D": {{parts[5]}} },
          { "name": "sign", "AudioPlayer": {{parts[1]}}, "Text2D": {{parts[3]}}, "AnimatedSprite2D": {{parts[4]}} },
          { "name": "bell", "AudioPlayer": { "volume_db": -6 } } ] }
        """;
    application.SetState(new Empty());
    var world = application.State!.World;
    File.WriteAllText(Path.Combine(folder, "quiet.json"), json);
    application.State.LoadScene("res://quiet.json");
    var door = world.FindByName("door");
    Check(door.Get<Transform2D>().Value.X == 5 && !door.Has<AudioPlayer>() && !door.Has<Sprite2D>() && !door.Has<MeshInstance3D>(), "a scene of a game without sound and pictures opens without them");
    Check(world.FindByName("bell").Get<AudioPlayer>().Value.VolumeDb == -6, "a player that names nothing is there");
    application.RunFrame();
    var saved = Encoding.UTF8.GetString(Scene.Save(world, new SceneSaveOptions { Resources = application.Resources }));
    foreach (var part in parts) Check(saved.Contains(part), $"and it is saved as it was: {part} in {saved}");
}

// ---- With nothing that draws in 2D

{
    using (var alone = NewApplication("Audio"))
        Check(alone.Plugins.IsEnabled("Audio") && !alone.Plugins.IsEnabled("Renderer2D") && alone.Plugins.Service<Sounds>().Buses.Count > 0, "sound is turned on alone");
    // The same places heard in a game with the renderer and in one without.
    foreach (var plugins in (string[][])[["Renderer2D", "Renderer3D"], ["Renderer3D"]])
    {
        application = NewApplication(plugins);
        sounds = Sounds.On(application, Backend.Mixer);
        hum = sounds.FromSamples(flat, 1, SampleRate);
        var draws = plugins.Length == 2;
        var world = NewWorld();
        var parent = world.Spawn(Transform2D.At(400, 0));
        var player = world.Spawn(Transform2D.At(100, 0), Humming(), new AudioSpatial2D { MaxDistance = 1000 });
        player.SetParent(parent);
        var heard = Hear();
        // Half its reach to the right of the middle of the picture, or as it is where there is no picture.
        Check(draws ? heard.Right > 0.1f && heard.Left < 0.03f : heard.Left > 0.3f && heard.Left == heard.Right, $"with {string.Join(" and ", plugins)} and no listener: {heard}");
        var listener = world.Spawn(Transform2D.At(500, 0), new AudioListener2D());
        heard = Hear();
        Near(heard.Left, heard.Right, Heard, "on a listener it is in the middle");
        listener.Get<Transform2D>().Value.X = 750;
        heard = Hear();
        Check(heard.Left > 0.1f && heard.Right < heard.Left, $"and to its left it is on the left, whether or not anything draws: {heard}");

        // With no limit it is as loud from anywhere, and quite on its side at the edge of the picture, 64 units across, or of a usual one.
        player.Get<AudioSpatial2D>().Value.MaxDistance = 0;
        listener.Get<Transform2D>().Value.X = 1_000_000;
        var far = Hear();
        Check(far.Left > 0.3f && far.Right < Heard, $"with no limit it is heard from however far, on its side: {far}");
        listener.Get<Transform2D>().Value.X = 500 + 32;
        heard = Hear();
        Check(draws ? heard.Right < Heard && MathF.Abs(heard.Left - far.Left) < Heard : heard.Right > 0.2f && heard.Right < heard.Left, $"with {string.Join(" and ", plugins)}, at the edge of the picture: {heard}");
        (player.Get<AudioSpatial2D>().Value.MaxDistance, listener.Get<Transform2D>().Value.X) = (1000, 750);
        if (draws)
        {
            // Heard from where a camera is held by its limits, not from what it looks at.
            listener.Despawn();
            world.Spawn(Transform2D.At(5000, 0), new Camera2D { LimitRight = 500 });
            heard = Hear();
            Near(heard.Left, heard.Right, Heard, $"with a camera held where the sound is, it is in the middle: {heard}");
            Check(heard.Left > 0.3f, $"and as loud as it is: {heard}");
        }
        application.Dispose();
        sounds.Dispose();
    }
}

// ---- A format of the game's own

{
    File.WriteAllText(Path.Combine(folder, "level.tone"), "0.4 4096");
    File.WriteAllText(Path.Combine(folder, "bad.TONE"), "not a tone");
    File.WriteAllText(Path.Combine(folder, "level.xm"), "");
    using var toned = NewApplication("Renderer2D", "Audio");
    var clips = toned.Plugins.Service<Sounds>();
    Near(4096f / SampleRate, clips.SecondsOf(clips.Load("res://level.tone")), 0.0001f, "a kind of sound files that the game reads itself is a clip as any");
    Check(toned.Resources.EndingsOf(typeof(AudioClipId)).SequenceEqual([".wav", ".ogg", ".mp3", ".tone"]), "and offered as one: " + string.Join(' ', toned.Resources.EndingsOf(typeof(AudioClipId))));
    try
    {
        clips.Load("res://bad.TONE");
        Check(false, "one it cannot read is said");
    }
    catch (IOException wrong)
    {
        Check(wrong.Message.Contains("bad.TONE") && wrong.Message.Contains(nameof(ToneSounds)), "with its file and what read it: " + wrong.Message);
    }
    try
    {
        clips.Load("res://level.xm");
        Check(false, "and one that nothing reads");
    }
    catch (NotSupportedException unknown)
    {
        Check(unknown.Message.Contains(".tone"), "with what is read");
    }
}

// ---- The project's buses

var project = Path.Combine(folder, "with-buses");
Directory.CreateDirectory(project);
File.WriteAllText(Path.Combine(project, "project.fluxion"), """
    { "fluxion_project": 2, "audio": { "buses": [
      { "name": "Menu", "output": "Music", "muted": true },
      { "name": "Music", "volume_db": -6 },
      { "name": "Round", "output": "Trip" }, { "name": "Trip", "output": "Round" },
      { "name": "Master", "volume_db": -3 }
    ] } }
    """);
using (application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Audio", "Renderer3D"],
}))
{
    var buses = application.Plugins.Service<Sounds>().Buses;
    Check(buses["Music"].VolumeDb == -6 && buses["Menu"] is { Muted: true, VolumeDb: 0 } && buses.Master.VolumeDb == -3, "the project's buses are there at once, whatever order it has them in");
    Check(buses.Count == 5 && buses.TryGet("Round", out _) && buses.TryGet("Trip", out _), "two that are mixed into each other still sound");
    var steps = buses.Add("Steps", volumeDb: -12, output: buses["Music"]);
    buses["Music"].PlayerVolume = 0.25f;
    buses["Music"].VolumeDb = -20;
    AudioBusId held = steps;
    Check(buses[held] == steps && buses["Steps"] == steps && !buses.TryGet("Voices", out _), "a game adds its own, and a component holds one by its id");
    try
    {
        _ = buses["Voices"];
        Check(false, "a bus that is not there is said");
    }
    catch (KeyNotFoundException missing)
    {
        Check(missing.Message.Contains("Voices"), "by its name");
    }
}

using (application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = project, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Audio", "Renderer3D"],
}))
{
    var music = application.Plugins.Service<Sounds>().Buses["Music"];
    Check(music is { PlayerVolume: 0.25f, PlayerMuted: false, VolumeDb: -6 }, "in the next run the player's volume is as it was left, and the game's as the project has it");
    Check(File.ReadAllText(Path.Combine(folder, "user", "settings.json")).Contains("\"audio.volume.music\": \"0.25\""), "kept with the other settings");
}

Console.WriteLine($"Fluxion.Sound: {checks} checks passed");
return 0;

internal sealed class Empty : GameState;

/// <summary>A flat tone, written as how loud it is and how many samples it lasts.</summary>
public sealed class ToneSounds : SoundFormat
{
    public override IReadOnlyList<string> Endings => [".tone"];

    public override Clip Load(Device device, ReadOnlySpan<byte> file)
    {
        var words = Encoding.UTF8.GetString(file).Split(' ');
        var samples = new float[int.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture)];
        Array.Fill(samples, float.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture));
        return device.LoadSamples(samples, channels: 1, sampleRate: 44100);
    }
}

/// <summary>Holds clips every way a script may.</summary>
public sealed class Walker : Script
{
    public AudioClipId Landing;
    public AudioClipId[] Steps = [];
    public List<AudioClipId> Others = [];
}
