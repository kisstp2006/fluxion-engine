// SPDX-License-Identifier: MIT OR Apache-2.0
// make-engine <folder> [--engine <source>] [--work <folder>] [--trial]: the engine of the source as it is installed, in a new folder.
using Fluxion.Core.Project;
using Fluxion.EnginePackages;

const string Usage = """
    make-engine <folder> [--engine <folder of the source>] [--work <folder>] [--trial]

      <folder>     Where the installed engine is made; new or empty
      --work       What is built on the way; kept, so that the next time only what changed is built
      --trial      Takes source that is not committed, for an engine that is not given to anybody
    """;

string? target = null, engine = null, work = null;
var isTrial = false;
for (var at = 0; at < args.Length; at++)
{
    if (args[at] == "--trial") isTrial = true;
    else if (args[at] is "--engine" or "--work" && at + 1 < args.Length)
    {
        if (args[at] == "--engine") engine = args[++at];
        else work = args[++at];
    }
    else if (!args[at].StartsWith('-') && target is null) target = args[at];
    else return Wrong();
}
if (target is null) return Wrong();
try
{
    var source = new ProjectCatalog(engine ?? ProjectCatalog.FindEngine());
    new EngineMaker(source, Path.GetFullPath(target), Path.GetFullPath(work ?? Path.Combine(Path.GetTempPath(), "fluxion-make-engine")), isTrial).Make();
    return 0;
}
catch (Exception wrong) when (wrong is IOException or UnauthorizedAccessException or InvalidDataException or System.ComponentModel.Win32Exception)
{
    Console.Error.WriteLine(wrong.Message);
    return 1;
}

static int Wrong()
{
    Console.Error.WriteLine("usage: " + Usage);
    return 2;
}
