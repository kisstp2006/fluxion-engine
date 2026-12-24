// SPDX-License-Identifier: MIT OR Apache-2.0
// What a thousand animated characters cost a frame: each a skeleton of 32 bones whose player plays a blend space of two
// clips half way between them, with a layer over it playing a third clip at half weight on the half of the bones its
// mask has, and every bone's place in the skeleton worked out after. Then the same thousand driven by animators
// instead: a controller whose base layer's state is a blend tree of the two clips half way between them, and whose
// second layer plays the third at half weight through the same mask. A frame is a step of the world, with nothing
// drawn. The best of several runs.
// dotnet publish -c Release, then run the exe pinned to one core. "jobs" after it, not pinned, says instead how long a
// small piece of work shared out over the pool's threads takes, with the pool idle and with it busy.
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using Fluxion.Animation.Animators;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Evaluation;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

const float StepSeconds = 1f / 60;
const int Runs = 5;
const int CharacterCount = 1000;
const int BoneCount = 32;
const float BoneLength = 0.1f;
const int KeysPerSecond = 30;
const int WarmUp = 30, Frames = 300;
const float LayerWeight = 0.5f, Blend = 0.5f;
// The animators' controller: the walk and the run half way in a blend tree, the wave over them at half weight.
const string ControllerText = """
    { "fluxion_animator": 1, "libraries": [ "bench.anim" ], "parameters": [ { "name": "blend", "type": "float", "default": 0.5 } ],
      "layers": [
        { "name": "Base", "machine": { "default": "Move", "states": [
          { "name": "Move", "motion": { "tree": "1d", "parameter": "blend", "children": [ { "clip": "walk", "at": 0 }, { "clip": "run", "at": 1 } ] } } ] } },
        { "name": "Upper", "weight": 0.5, "mask": "upper", "machine": { "default": "Wave", "states": [ { "name": "Wave", "motion": "wave" } ] } } ] }
    """;
if (args is ["jobs"])
{
    ShareOut("idle");
    var stop = false;
    void Hold()
    {
        // As long as a file or a shader is read; then the thread is free for whatever waits.
        Thread.SpinWait(100_000);
        if (!Volatile.Read(ref stop)) ThreadPool.QueueUserWorkItem(_ => Hold());
    }
    for (var one = 0; one < Environment.ProcessorCount * 2; one++) ThreadPool.QueueUserWorkItem(_ => Hold());
    ShareOut("busy");
    Volatile.Write(ref stop, true);
    return;
}

var moveState = AnimatorState.Of("Base/Move");

var folder = Path.Combine(Path.GetTempPath(), "fluxion-animation-bench");
Directory.CreateDirectory(folder);

GameApplication Headless() => new(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, GraphicsBackend = Fluxion.Rhi.Backend.None, Width = 64, Height = 64, ProjectRoot = folder,
    UserRoot = Path.Combine(folder, "user"), Plugins = ["Animation"], FixedFrameSeconds = StepSeconds, ShowConsole = false,
});

GameWorld Fresh(GameApplication application)
{
    application.SetState(new Empty());
    return application.State!.World;
}

var text = LibraryText();
var bones = new Bone[BoneCount];
for (var bone = 0; bone < BoneCount; bone++)
    bones[bone] = new Bone(NameOf(bone), ParentOf(bone)) { Rest = BoneTransform.At(new Vector3(0, BoneLength, 0)) };

var players = Measure(animated: false);
Console.WriteLine($"a frame of {CharacterCount} characters, {BoneCount} bones each, by players:   {players,12:F1} ns");
Console.WriteLine($"a character a frame, by its player:                    {players / CharacterCount,12:F1} ns");
var animators = Measure(animated: true);
Console.WriteLine($"a frame of {CharacterCount} characters, {BoneCount} bones each, by animators: {animators,12:F1} ns");
Console.WriteLine($"a character a frame, by its animator:                  {animators / CharacterCount,12:F1} ns");

double Measure(bool animated)
{
    var best = double.MaxValue;
    for (var run = 0; run < Runs; run++)
    {
        using var application = Headless();
        var world = Fresh(application);
        var library = application.Resources.Add("bench.anim", AnimationFile.Read(text, "bench.anim"));
        var skeleton = application.Resources.Add("bench", new Skeleton(bones));
        var controller = application.Resources.Add("bench.animator", AnimatorFile.Read(ControllerText, "bench.animator"));
        var roots = new Entity[CharacterCount];
        for (var at = 0; at < CharacterCount; at++)
        {
            var root = roots[at] = world.Spawn(Transform3D.At(at % 32, 0, at / 32));
            var rig = world.Spawn(new Transform3D(), Skeleton3D.Of(skeleton));
            rig.SetParent(root);
            rig.Name = "Rig";
            if (animated)
            {
                root.Add(Animator.Of(controller));
                continue;
            }
            root.Add(AnimationPlayer.Of(library));
            var layer = world.Spawn(AnimationPlayer.LayerOf(root.Id, library));
            var player = root.Get<AnimationPlayer>();
            player.Value.SetBlend(Blend);
            player.Play("move");
            player.Seek(at * 0.37f % 1);
            var over = layer.Get<AnimationPlayer>();
            over.SetMask("upper");
            over.Value.Weight = LayerWeight;
            over.Play("wave");
        }
        if (animated)
        {
            // Each made as the world first steps, then put as far through its walk as each player is.
            world.Step();
            for (var at = 0; at < CharacterCount; at++) roots[at].Get<Animator>().Play(moveState, default, at * 0.37f % 1);
        }
        for (var frame = 0; frame < WarmUp; frame++) world.Step();
        var began = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < Frames; frame++) world.Step();
        best = Math.Min(best, Stopwatch.GetElapsedTime(began).TotalNanoseconds / Frames);
    }
    return best;
}

// Five ranges, as of seventeen to twenty animators, begun a frame apart as a game does.
static void ShareOut(string pool)
{
    const int Ranges = 5, Times = 400;
    using var jobs = new AnimationJobs();
    var (work, times) = (new Spinning(), new double[Times]);
    for (var time = 0; time < Times; time++)
    {
        Thread.Sleep(1);
        var began = Stopwatch.GetTimestamp();
        jobs.Run(work, Ranges, 1);
        times[time] = Stopwatch.GetElapsedTime(began).TotalMicroseconds;
    }
    Array.Sort(times);
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{Ranges} ranges shared out, the pool {pool}: {times[0],8:F1} us at best, {times[Times / 2],8:F1} in the middle, {times[Times * 95 / 100],8:F1} at the 95th, {times[^1],8:F1} at most"));
}

static string NameOf(int bone) => "B" + bone.ToString(CultureInfo.InvariantCulture);

static int ParentOf(int bone) => bone == 0 ? -1 : (bone - 1) / 2;

// Three clips keyed thirty times a second on every bone: a walk turning them about z, a run twice as fast about x,
// a wave about y; the hips bob in the first two. The blend space "move" goes from the walk to the run; the mask
// "upper" has the second bone and every one under it.
static string LibraryText()
{
    var text = new StringBuilder("{ \"fluxion_animation\": 1, \"animations\": [\n");
    Clip(text, "walk", 1, Vector3.UnitZ, 0.3f, true);
    text.Append(",\n");
    Clip(text, "run", 0.5f, Vector3.UnitX, 0.5f, true);
    text.Append(",\n");
    Clip(text, "wave", 1, Vector3.UnitY, 0.4f, false);
    text.Append(" ],\n \"blend_spaces\": [ { \"name\": \"move\", \"points\": [ { \"animation\": \"walk\", \"at\": 0 }, { \"animation\": \"run\", \"at\": 1 } ] } ],\n");
    text.Append(" \"masks\": [ { \"name\": \"upper\", \"bones\": [ { \"target\": \"Rig\", \"bone\": \"B1\" } ] } ] }\n");
    return text.ToString();
}

static void Clip(StringBuilder text, string name, float length, Vector3 axis, float swing, bool bob)
{
    var keys = (int)MathF.Round(length * KeysPerSecond);
    text.Append(CultureInfo.InvariantCulture, $"  {{ \"name\": \"{name}\", \"length\": {length}, \"loop\": \"repeat\", \"tracks\": [\n");
    for (var bone = 0; bone < BoneCount; bone++)
    {
        text.Append(CultureInfo.InvariantCulture, $"    {{ \"target\": \"Rig\", \"bone\": \"{NameOf(bone)}\", \"property\": \"rotation\", \"keys\": [");
        for (var key = 0; key <= keys; key++)
        {
            var time = key / (float)KeysPerSecond;
            var turn = Quaternion.CreateFromAxisAngle(axis, swing * MathF.Sin(2 * MathF.PI * time / length + 0.1f * bone));
            text.Append(CultureInfo.InvariantCulture,
                        $"{(key == 0 ? " " : ", ")}{{ \"time\": {time:F5}, \"value\": {{ \"x\": {turn.X:F6}, \"y\": {turn.Y:F6}, \"z\": {turn.Z:F6}, \"w\": {turn.W:F6} }} }}");
        }
        text.Append(" ] }");
        text.Append(bone + 1 < BoneCount || bob ? ",\n" : "\n");
    }
    if (bob)
    {
        text.Append("    { \"target\": \"Rig\", \"bone\": \"B0\", \"property\": \"position\", \"keys\": [");
        for (var key = 0; key <= keys; key++)
        {
            var time = key / (float)KeysPerSecond;
            text.Append(CultureInfo.InvariantCulture,
                        $"{(key == 0 ? " " : ", ")}{{ \"time\": {time:F5}, \"value\": [0, {BoneLength + 0.05f * MathF.Sin(4 * MathF.PI * time / length):F6}, 0] }}");
        }
        text.Append(" ] }\n");
    }
    text.Append("  ] }");
}

internal sealed class Empty : GameState;

internal sealed class Spinning : IRangeWork
{
    public void Run(int start, int end) => Thread.SpinWait(500 * (end - start));
}
