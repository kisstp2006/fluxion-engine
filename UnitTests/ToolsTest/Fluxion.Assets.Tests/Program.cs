// SPDX-License-Identifier: MIT OR Apache-2.0
// What names what in a project: found in every kind of text, followed through anything that happens to the files, and kept
// through a program that is killed; moves and copies, what they change in code, and sheets cut into frames. With
// FLUXION_TEST_LONG=1 there are ten thousand random changes and a project of ten thousand files, which takes minutes;
// FLUXION_TEST_SEED makes other changes.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Fluxion.Assets.Tests;

[assembly: SupportedOSPlatform("windows")]

if (KeptTests.IsChild(args)) return KeptTests.KeepUntilKilled(args);
var watch = Stopwatch.StartNew();
try
{
    // Side by side, as each has its folder and mostly waits for the disk; then those that look at the time.
    Parallel.ForEach([("index", (Action)IndexTests.Run), ("names in code", NameTests.Run), ("moves and copies", FileTests.Run), ("random changes", RandomTests.Run), ("killed while writing", KeptTests.Run)], Run);
    foreach (var group in ((string, Action)[])[("sheets", SheetTests.Run), ("a large project", SpeedTests.Run)]) Run(group);
    Console.WriteLine($"Fluxion.Assets: {Expect.Count} checks passed");
    return 0;
}
catch (Exception failed)
{
    Console.Error.WriteLine(failed);
    return 1;
}

void Run((string Name, Action Run) group)
{
    if (args.Length > 0 && !args.Contains(group.Name)) return;
    group.Run();
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {group.Name}"));
}
