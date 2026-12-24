// SPDX-License-Identifier: MIT OR Apache-2.0
// Scenes as text: every scene is given back to the byte, an edit changes only its own lines, undo gives the first bytes
// back, and what is wrong is refused. FLUXION_TEST_SCENES names
// folders of further scenes, apart by semicolons.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Fluxion.SceneText.Tests;

[assembly: SupportedOSPlatform("windows")]

var watch = Stopwatch.StartNew();
try
{
    var scenes = TestScenes.All();
    (string Name, Action Run)[] groups =
    [
        ("reading", () => ReadTests.Run(scenes)), ("edits", EditTests.Run), ("random edits", () => RandomEditTests.Run(scenes)),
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
