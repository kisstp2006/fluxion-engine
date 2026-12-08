// SPDX-License-Identifier: BSD-3-Clause
// What the core costs a frame: systems called, messages heard, fixed steps.
// dotnet publish -c Release, then run the exe pinned to one core.
using System.Diagnostics;
using Fluxion.Core;
using Fluxion.Ecs;

const int SystemCount = 50, MessagesPerFrame = 1000, WarmUpFrames = 1000, MeasuredFrames = 20000, Runs = 5;
const float FrameSeconds = 1f / 60f;

double BestNanosecondsPerFrame(GameWorld world)
{
    for (var frame = 0; frame < WarmUpFrames; frame++) world.Step();
    var best = double.MaxValue;
    for (var run = 0; run < Runs; run++)
    {
        var started = Stopwatch.GetTimestamp();
        for (var frame = 0; frame < MeasuredFrames; frame++) world.Step();
        best = Math.Min(best, Stopwatch.GetElapsedTime(started).TotalNanoseconds / MeasuredFrames);
    }
    return best;
}

using (var empty = new GameWorld(new FrameTime(FrameSeconds)))
    Console.WriteLine($"an empty frame (no systems):              {BestNanosecondsPerFrame(empty),8:F1} ns");

using (var systems = new GameWorld(new FrameTime(FrameSeconds)))
{
    var calls = 0L;
    for (var index = 0; index < SystemCount; index++) systems.AddSystem(Phase.Update, "system " + index, _ => calls++);
    var frame = BestNanosecondsPerFrame(systems);
    Console.WriteLine($"{SystemCount} empty systems, each:                {frame / SystemCount,8:F1} ns  ({calls} calls)");
}

using (var messaging = new GameWorld(new FrameTime(FrameSeconds)))
{
    var total = 0L;
    var target = messaging.Entities.Spawn();
    messaging.Messages.Handle((GameWorld _, Entity _, in Hit hit) => total += hit.Damage);
    messaging.AddSystem(Phase.Update, "sender", world =>
    {
        for (var index = 0; index < MessagesPerFrame; index++) world.Send(target, new Hit(1));
    });
    var frame = BestNanosecondsPerFrame(messaging);
    Console.WriteLine($"a message sent and heard:                 {frame / MessagesPerFrame,8:F1} ns  ({total} heard)");
}

internal readonly record struct Hit(int Damage);
