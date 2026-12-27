// SPDX-License-Identifier: MIT OR Apache-2.0
// Materials made of nodes: every node there is becomes a shader that the compiler takes, for each of its types and in each kind of graph; documents are read
// with their wires, functions and offered values; what needs no shader gets none; and a sheet of thousands of nodes is read and written in a moment.
// The names of groups as arguments run those alone.
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using Fluxion.MaterialGraphs.Tests;

[assembly: SupportedOSPlatform("windows")]

var watch = Stopwatch.StartNew();
(string Name, Action Run)[] groups =
[
    ("the nodes", NodeTests.Run), ("reading", ReadTests.Run), ("writing", WriteTests.Run), ("small pictures", PictureTests.Run), ("changes", EditTests.Run), ("functions", FunctionTests.Run), ("own nodes", OwnNodeTests.Run), ("many nodes", ManyTests.Run),
];
var failed = 0;
foreach (var (name, run) in groups)
{
    if (args.Length > 0 && !args.Contains(name)) continue;
    try
    {
        run();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{watch.Elapsed.TotalSeconds,6:0.0} s  {name}"));
    }
    catch (Exception problem)
    {
        failed++;
        Console.Error.WriteLine($"FAIL {name}: {problem}");
    }
}
Console.WriteLine(failed > 0 ? $"Fluxion.MaterialGraphs: {failed} groups FAILED" : $"Fluxion.MaterialGraphs: {Expect.Count} checks passed");
return failed;
