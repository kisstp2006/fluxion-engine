// SPDX-License-Identifier: MIT OR Apache-2.0
// The kernel of plugins, tried with plugins that are compiled here as the tests need them. An argument runs only the
// groups whose names begin with it.
using System.Diagnostics;
using Fluxion.Plugins.Kernel.Tests;

(string Name, Action<Checks> Run)[] groups =
[
    ("cards", CardTests.Run),
    ("order", OrderTests.Run),
];
var watch = Stopwatch.StartNew();
var checks = new Checks();
foreach (var (name, run) in groups)
{
    if (args.Length > 0 && !name.StartsWith(args[0], StringComparison.Ordinal)) continue;
    var (before, since) = (checks.Passed, watch.ElapsedMilliseconds);
    try
    {
        run(checks);
    }
    catch (Exception error)
    {
        Console.Error.WriteLine($"{name}: {error}");
        return 1;
    }
    finally
    {
        Toys.Clear();
    }
    Console.WriteLine($"  {name}: {checks.Passed - before} checks in {watch.ElapsedMilliseconds - since} ms");
}
Console.WriteLine($"Fluxion.Plugins.Kernel: {checks.Passed} checks passed");
return 0;
