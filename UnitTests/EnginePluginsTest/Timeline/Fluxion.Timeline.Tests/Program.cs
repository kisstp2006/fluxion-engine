// SPDX-License-Identifier: MIT OR Apache-2.0
// Timelines: their files, what every kind of track does as a player plays it and as a tool poses it, and what is put back. All of it, or the
// groups that are named; with "every", also each of the damages to a file instead of some of them, which takes half a minute.
using Fluxion.Timelines.Tests;

(string Name, Action Run)[] groups =
[
    ("file", FileTests.Run),
    ("play", PlayTests.Run),
    ("pose", PoseTests.Run),
    ("clip", ClipTests.Run),
    ("step", StepTests.Run),
    ("sound", SoundTests.Run),
    ("scene", SceneTests.Run),
    ("story", StoryTests.Run),
    ("handle", HandleTests.Run),
    ("live", LiveTests.Run),
    ("movement", MovementTests.Run),
    ("shared", SharedTests.Run),
    ("together", TogetherTests.Run),
    ("camera", CameraTests.Run),
    ("way", WayTests.Run),
    ("limb", LimbTests.Run),
    ("damage", DamageTests.Run),
];
if (args.Contains("every")) DamageTests.Step = 1;
foreach (var (name, run) in groups)
{
    if (args.Length > 0 && !args.Contains(name) && args is not ["every"]) continue;
    var before = Checks.Count;
    run();
    Console.WriteLine($"{name}: {Checks.Count - before} checks passed");
}
Console.WriteLine($"timelines: {Checks.Count} checks passed");
