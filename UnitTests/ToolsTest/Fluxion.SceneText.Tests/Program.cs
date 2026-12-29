// SPDX-License-Identifier: MIT OR Apache-2.0
// Scenes as text: every scene is given back to the byte, an edit changes only its own lines, undo gives the first bytes
// back, unsaved work outlives the program, and a save that fails leaves the old file whole. FLUXION_TEST_SCENES names
// folders of further scenes, apart by semicolons.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Fluxion.SceneText.Tests;

[assembly: SupportedOSPlatform("windows")]

if (JournalTests.IsChild(args)) return JournalTests.EditUntilKilled(args);
var watch = Stopwatch.StartNew();
try
{
    var scenes = TestScenes.All();
    (string Name, Action Run)[] groups =
    [
        ("reading", () => ReadTests.Run(scenes)), ("edits", EditTests.Run), ("copies", () => CopyTests.Run(scenes)), ("scripts", ScriptListTests.Run), ("prefabs", PrefabTests.Run), ("read by the engine", EngineReadsTests.Run), ("any JSON", JsonTextTests.Run), ("lists in JSON", JsonListTests.Run), ("items of a sound text", SoundTextTests.Run), ("any XML", MarkupTextTests.Run), ("uses", UseTests.Run), ("random edits", () => RandomEditTests.Run(scenes)), ("long texts", () => LongTextTests.Run(scenes)),
        ("journal", () => JournalTests.Run(scenes)), ("saving", SaveTests.Run),
    ];
    foreach (var (name, run) in groups)
    {
        run();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {name}"));
    }
    Console.WriteLine($"Fluxion.SceneText: {Expect.Count} checks passed");
    return 0;
}
catch (Exception failed)
{
    Console.Error.WriteLine(failed);
    return 1;
}
