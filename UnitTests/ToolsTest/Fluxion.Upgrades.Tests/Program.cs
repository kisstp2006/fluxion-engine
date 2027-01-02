// SPDX-License-Identifier: MIT OR Apache-2.0
// A project of an older engine made to fit a newer one: what is listed, what is changed in its code and its scenes, its backup, and that it is byte for byte as before
// once it is taken back. The words behind the program's name choose tests.
using System.Diagnostics;
using System.Globalization;
using Fluxion.Upgrades.Tests;

(string Name, Action Run)[] tests =
[
    ("members in code", CodeTests.RenamesMembers), ("what only looks alike", CodeTests.LeavesWhatMeansOther), ("types in code", CodeTests.RenamesTypes), ("all else in a file", CodeTests.KeepsAllElse),
    ("fields in scenes", SceneTests.RenamesFields), ("components in scenes", SceneTests.RenamesComponents), ("values in scenes", SceneTests.ChangesValues),
    ("the list", PlanTests.ListsWithoutChanging), ("there and back", PlanTests.IsTakenBack), ("all or nothing", PlanTests.IsAllOrNothing), ("the engine's own steps", PlanTests.OwnStepsAreWhole),
];
var watch = Stopwatch.StartNew();
var failed = 0;
foreach (var (name, run) in tests.Where(test => args.Length == 0 || args.Any(test.Name.Contains)))
    try
    {
        run();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"ok   {name} ({watch.Elapsed.TotalSeconds:0.0} s)"));
    }
    catch (Exception fault)
    {
        failed++;
        Console.WriteLine($"FAIL {name}: {fault}");
    }
Trial.Clean();
Console.WriteLine($"Fluxion.Upgrades: {Trial.Checks} checks passed, {failed} tests failed");
return failed == 0 ? 0 : 1;
