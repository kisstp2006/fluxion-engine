// SPDX-License-Identifier: MIT OR Apache-2.0
// What a hundred timelines of ten tracks each cost a frame, over the same world where none of them plays: a field of a component each, of an entity of its own, along
// four keys that go to each other by a curve; then the same with a clip, a switch, events and a timeline inside among the ten; and a hundred that are there and wait.
// A frame is a step of the world, with nothing drawn: what the pass of the timelines takes of it, and all that it takes more, as what was moved has its place worked
// out anew. The best of several runs, and the garbage of one.
// dotnet publish -c Release, then run the exe pinned to one core.
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Fluxion.Animation.Clips;
using Fluxion.Core.Application;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Plugins.Timeline;
using Fluxion.Plugins.Timeline.Tracks;
using Fluxion.Renderer2D;

const int Timelines = 100, TracksOfEach = 10, KeysOfEach = 4, Runs = 100, WarmUp = 1000, Frames = 60;
const float StepSeconds = 1f / 60, Length = 3;
string[] fields = ["Transform3D.position", "Transform3D.rotation", "Transform3D.scale", "Transform2D.x,y", "Transform2D.rotation"];

var folder = Path.Combine(Path.GetTempPath(), "fluxion-timeline-bench");
Directory.CreateDirectory(folder);
File.WriteAllText(Path.Combine(folder, "sway.anim"), """
    { "fluxion_animation": 1, "animations": [ { "name": "sway", "length": 1, "loop": "repeat", "tracks": [
      { "target": "", "property": "Transform2D.x", "keys": [ { "time": 0, "value": 0 }, { "time": 0.5, "value": 8, "ease": "quad_out" }, { "time": 1, "value": 0 } ] },
      { "target": "", "property": "Transform2D.y", "keys": [ { "time": 0, "value": 0 }, { "time": 1, "value": 8 } ] } ] } ] }
    """);
File.WriteAllText(Path.Combine(folder, "inner.timeline"), """
    { "fluxion_timeline": 1, "length": 3, "roles": { "t8": {} }, "tracks": {
      "a": { "kind": "property", "role": "t8", "field": "Transform2D.rotation", "keys": [ { "time": 0, "value": 0 }, { "time": 3, "value": 8 } ] } } }
    """);

using var application = new GameApplication(new GameApplicationOptions
{
    Backend = Fluxion.Platform.Backend.None, GraphicsBackend = Fluxion.Rhi.Backend.None, Width = 64, Height = 64, ProjectRoot = folder,
    UserRoot = Path.Combine(folder, "user"), Plugins = ["Animation", "Renderer2D", "Timeline"], FixedFrameSeconds = StepSeconds, ShowConsole = false,
});
var library = application.Files.Assets.EnsureId("res://sway.anim").ToString();
var inner = application.Files.Assets.EnsureId("res://inner.timeline").ToString();

var none = Measure(null, plays: false);
Tell("fields", Measure(OfFields(), plays: true));
Tell("of every kind", Measure(OfEveryKind(), plays: true));
Tell("that wait", Measure(OfFields(), plays: false));

void Tell(string what, Cost cost) => Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
    $"{Timelines} timelines of {TracksOfEach} tracks, {what}: {cost.Pass,7:F1} us a frame for the pass, {cost.Frame - none.Frame,7:F1} in all, {cost.Garbage} bytes of garbage in {Frames} frames"));

Cost Measure(Timeline? timeline, bool plays)
{
    application.SetState(new Empty());
    var world = application.State!.World;
    for (var at = 0; at < Timelines; at++)
    {
        var parent = world.Spawn(new Transform3D());
        for (var track = 0; track < TracksOfEach; track++)
        {
            var thing = world.Spawn(new Transform3D(), new Transform2D());
            thing.Name = $"T{track}";
            thing.SetParent(parent);
        }
        if (timeline is null) continue;
        var player = TimelinePlayer.Of(application.Resources.Add($"{at}.timeline", timeline), autoplay: plays);
        player.Loop = LoopMode.Repeat;
        parent.Add(player);
    }
    // The files are read in the background, and what they move is looked for once they are there.
    while (plays && !AllPlay(world)) application.RunFrame();
    for (var frame = 0; frame < WarmUp; frame++) application.RunFrame();
    var (best, bestPass) = (double.MaxValue, double.MaxValue);
    var pass = world.Schedule.SystemsIn(Phase.Update).OfType<PlayTimelines>().Single();
    world.Schedule.MeasureSystems = true;
    var garbage = GC.GetAllocatedBytesForCurrentThread();
    for (var run = 0; run < Runs; run++)
    {
        var (started, passed) = (Stopwatch.GetTimestamp(), 0.0);
        for (var frame = 0; frame < Frames; frame++)
        {
            application.RunFrame();
            passed += pass.TimeLastFrame.TotalMicroseconds;
        }
        best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalMicroseconds / Frames);
        bestPass = Math.Min(bestPass, passed / Frames);
    }
    return new Cost(best, bestPass, (GC.GetAllocatedBytesForCurrentThread() - garbage) / Runs);
}

static bool AllPlay(GameWorld world)
{
    foreach (var chunk in world.Entities.Query<TimelinePlayer>())
        foreach (ref readonly var player in chunk.Column<TimelinePlayer>(0))
            if (player.Time <= 0) return false;
    return true;
}

Timeline Empty()
{
    var made = new Timeline { Length = Length };
    for (var at = 0; at < TracksOfEach; at++) made.Roles.Add(new TimelineRole($"t{at}") { Path = $"T{at}" });
    return made;
}

PropertyTrack Field(int at)
{
    var track = new PropertyTrack(fields[at % fields.Length]) { Id = $"f{at}", Role = $"t{at}" };
    for (var key = 0; key < KeysOfEach; key++)
    {
        var (time, amount) = (key * Length / (KeysOfEach - 1), key + 1f);
        track.Keys.Add((at % fields.Length) switch
        {
            0 or 2 => TimelineKey.Of(time, new Vector3(amount), Ease.CubicInOut),
            1 => TimelineKey.Of(time, Quaternion.CreateFromAxisAngle(Vector3.UnitY, amount), Ease.CubicInOut),
            3 => TimelineKey.Of(time, new Vector2(amount), Ease.CubicInOut),
            _ => TimelineKey.Of(time, amount, Ease.CubicInOut),
        });
    }
    return track;
}

Timeline OfFields()
{
    var made = Empty();
    for (var at = 0; at < TracksOfEach; at++) made.Tracks.Add(Field(at));
    return made;
}

Timeline OfEveryKind()
{
    var made = Empty();
    made.Tracks.Add(new ClipTrack { Id = "clip", Role = "t6", Blocks = { new ClipBlock { Length = Length, Library = library, Clip = "sway" } } });
    made.Tracks.Add(new SwitchTrack { Id = "switch", Role = "t7", Keys = { TimelineKey.Of(0, true), TimelineKey.Of(1.5f, false) } });
    made.Tracks.Add(new EventTrack { Id = "event", Marks = { new TimelineMark(1, "one"), new TimelineMark(2, "two") } });
    made.Tracks.Add(new SubTimelineTrack { Id = "timeline", Blocks = { new SubTimelineBlock { Length = Length, Timeline = inner } } });
    for (var at = made.Tracks.Count; at < TracksOfEach; at++) made.Tracks.Add(Field(at - 4));
    return made;
}

internal sealed class Empty : GameState;

/// <summary>What a frame costs in microseconds, what of it the pass of the timelines does, and the bytes of garbage of a run.</summary>
internal readonly record struct Cost(double Frame, double Pass, long Garbage);
