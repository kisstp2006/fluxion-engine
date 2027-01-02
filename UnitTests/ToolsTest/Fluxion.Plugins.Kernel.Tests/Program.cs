// SPDX-License-Identifier: MIT OR Apache-2.0
// The kernel of plugins, tried with plugins that are compiled here as the tests need them. An argument runs only the
// groups whose names begin with it.
using System.Diagnostics;
using Fluxion.Plugins.Kernel.Tests;
using Fluxion.Plugins.Kernel.Tests.Shared;

(string Name, Action<Checks> Run)[] groups =
[
    ("cards", CardTests.Run),
    ("order", OrderTests.Run),
    ("rows", HostTests.Run),
    ("places", PlaceTests.Run),
    ("faults", FaultTests.Run),
    ("calls", CallTests.Run),
    ("words", WordsTests.Run),
    ("speed", SpeedTests.Run),
];
bool Wanted(string name) => args.Length == 0 || name.StartsWith(args[0], StringComparison.Ordinal);

var watch = Stopwatch.StartNew();
var checks = new Checks();
try
{
    // Only waits for other programs, and shares nothing with the groups.
    var commands = Wanted("commands") ? Task.Run(() => CommandTests.Run(checks)) : Task.CompletedTask;
    foreach (var (name, run) in groups)
    {
        if (!Wanted(name)) continue;
        var since = watch.ElapsedMilliseconds;
        try
        {
            run(checks);
        }
        finally
        {
            Toys.Clear();
            Editor.Take();
        }
        Console.WriteLine($"  {name} in {watch.ElapsedMilliseconds - since} ms");
    }
    commands.GetAwaiter().GetResult();
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}
Console.WriteLine($"Fluxion.Plugins.Kernel: {checks.Passed} checks passed in {watch.Elapsed.TotalSeconds:0.0} s");
return checks.Passed > 0 ? 0 : 1;
