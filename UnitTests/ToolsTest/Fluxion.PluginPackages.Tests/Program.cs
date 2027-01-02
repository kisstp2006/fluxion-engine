// SPDX-License-Identifier: MIT OR Apache-2.0
// Plugins packed into one file, opened, installed in part into another project, and taken out of it again: what is written where, what is refused, and that a project
// is byte for byte as before. The words behind the program's name choose tests.
using System.Diagnostics;
using System.Globalization;
using Fluxion.PluginPackages.Tests;

(string Name, Action Run)[] tests =
[
    ("what a plugin says of itself", PackTests.DescribesItself), ("what may not be given out", PackTests.RefusesWhatIsNotWhole), ("packed and opened", PackTests.IsPackedAndOpened),
    ("paths that lead elsewhere", PackTests.RefusesPaths), ("installed and taken out again", InstallTests.LeavesTheProjectAsBefore), ("installed in part", InstallTests.TakesOnlyWhatIsTicked),
    ("settings that come along", InstallTests.BringsItsSettings), ("installed and off", InstallTests.IsInstalledAndOff), ("what is nobody else's to see", PackTests.TellsWhatIsNotForOthers),
    ("a package for nuget.org", PackTests.GoesIntoOneOfNuGets), ("found on nuget.org", FeedTests.FindsAndFetches),
    ("ids that are taken", InstallTests.GivesNewIds), ("another file there", InstallTests.AsksAboutOthers), ("a newer version", InstallTests.TakesANewerVersion), ("one file that cannot be written", InstallTests.ChangesAllOrNothing),
    ("plugins for all projects", ForAllTests.AreInstalledAndRemoved), ("plugins that may run", ForAllTests.RunOnceTrusted),
    ("a project for a plugin", NewPluginTests.IsAProjectOfItsOwn), ("a plugin begun in a project", NewPluginTests.IsBegunInAProject),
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
Console.WriteLine($"Fluxion.PluginPackages: {Trial.Checks} checks passed, {failed} tests failed");
return failed == 0 ? 0 : 1;
