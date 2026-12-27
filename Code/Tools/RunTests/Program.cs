// SPDX-License-Identifier: MIT OR Apache-2.0
// run-tests [all | --only NAME,NAME | --failed] [--since COMMIT] [--near] [--groups NAME,NAME] [--out FOLDER] [--no-build] [--list]
using System.Diagnostics;
using System.Text;
using Fluxion.RunTests;

const string Usage = """
    usage: run-tests [all] [options]
      Builds and runs the tests that what changed since the last push can reach, or all of them, side by side.
      --only NAME,NAME    the runs whose names have one of these in them
      --failed            the runs that failed the last time
      --since COMMIT      what changed since a commit, in place of the last push
      --near              between two steps of a work: the short runs, and of the 3D renderer's a few groups on
                          Direct3D 12, with those --groups names; says what it left out, for the run before a push
      --groups NAME,NAME  only these groups of the 3D renderer's tests
      --out FOLDER        where their logs go
      --no-build          runs what is built
      --list              says what it would run
    """;
const string LastFailures = "failed.txt", LastTimes = "times.txt";
// More runs than this drawing on one card at once hold each other up for longer than they would take in turn.
const int MostOnACard = 2;
const int MostMinutes = 25, TailLines = 12;

var options = new Dictionary<string, string>();
for (var at = 0; at < args.Length; at++)
    switch (args[at])
    {
        case "all" or "--failed" or "--near" or "--no-build" or "--list": options[args[at]] = ""; break;
        case "--only" or "--since" or "--groups" or "--out" when at + 1 < args.Length: options[args[at]] = args[++at]; break;
        default:
            Console.WriteLine(Usage);
            return 2;
    }
if (options.ContainsKey("--near") && (options.ContainsKey("all") || options.ContainsKey("--only") || options.ContainsKey("--failed")))
{
    Console.WriteLine("--near chooses among what changed: not with all, --only or --failed");
    return 2;
}
if (options.ContainsKey("all") && (options.ContainsKey("--only") || options.ContainsKey("--failed")))
{
    Console.WriteLine("all is every run: --only and --failed choose among them without it");
    return 2;
}

var engine = Projects.Slashed(AppContext.BaseDirectory);
while (!File.Exists(engine + "/Fluxion.props")) engine = Path.GetDirectoryName(engine)?.Replace('\\', '/') ?? throw new InvalidOperationException("run-tests is not in the engine's folder");
engine += "/";
var libraries = Projects.Slashed(Environment.GetEnvironmentVariable("FluxionDeps") is { Length: > 0 } given ? given : Projects.NotedLibraries(engine) ?? engine + "..").TrimEnd('/') + "/";
var output = Projects.Slashed(options.GetValueOrDefault("--out") ?? Path.Combine(Path.GetTempPath(), "fluxion-tests")) + "/";
Directory.CreateDirectory(output);

var runs = new Runs(engine, libraries);
foreach (var project in runs.WithoutRun()) throw new InvalidOperationException($"{project} is run by nothing: add it to Runs.cs");
var chosen = Choose();
if (options.TryGetValue("--groups", out var groups) && !options.ContainsKey("--near"))
    chosen = [.. chosen.Where(run => run.Arguments is ["quick"]).Select(run => run with { Environment = [.. run.Environment.Where(set => set.Name != "FLUXION_TEST_GROUPS"), ("FLUXION_TEST_GROUPS", groups)] })];
foreach (var run in chosen) Console.WriteLine($"  {run.Name}{string.Concat(run.Environment.Where(set => set.Name == "FLUXION_TEST_STARTERS" && set.Value.Length > 0).Select(set => ": " + set.Value))}");
if (chosen.Count == 0) Console.WriteLine("Nothing to run.");
if (chosen.Count == 0 || options.ContainsKey("--list")) return 0;
var whole = Stopwatch.StartNew();
if (!options.ContainsKey("--no-build") && !Build()) return 1;
return await RunAll();

List<Run> Choose()
{
    if (options.ContainsKey("all")) return [.. runs.All];
    if (options.TryGetValue("--only", out var names)) return Named(names.Split(','), (run, name) => run.Contains(name, StringComparison.OrdinalIgnoreCase));
    if (options.ContainsKey("--failed"))
        return File.Exists(output + LastFailures) ? Named(File.ReadAllLines(output + LastFailures), (run, name) => run == name) : [];
    var files = Changes.In(engine, options.GetValueOrDefault("--since")).Concat(runs.Libraries().AsParallel().SelectMany(library => Changes.In(library))).ToArray();
    var (reached, others) = runs.ReachedBy(files);
    Console.WriteLine($"{files.Length} changed files reach {reached.Count} of {runs.All.Length} runs:");
    if (others.Count > 0) Console.WriteLine($"  (left to \"run-tests all\", which draw the same on other devices: {string.Join(", ", others.Select(run => run.Name))})");
    if (!options.ContainsKey("--near")) return reached;
    var (near, leftOut) = runs.Near(reached, files, options.GetValueOrDefault("--groups"));
    if (leftOut.Count > 0) Console.WriteLine($"  (left out as --near was asked, and to be run before a push: {string.Join(", ", leftOut)})");
    return near;
}

List<Run> Named(string[] names, Func<string, string, bool> matches)
{
    foreach (var name in names)
        if (!runs.All.Any(run => matches(run.Name, name))) throw new ArgumentException($"no run is named {name}; there are {string.Join(", ", runs.All.Select(run => run.Name))}");
    return [.. runs.All.Where(run => names.Any(name => matches(run.Name, name)))];
}

// The chosen projects built together, before any runs: a build writes into the folders they run from.
bool Build()
{
    var solution = output + "Tests.slnx";
    var projects = chosen.Select(runs.ProjectOf).Distinct();
    File.WriteAllText(solution, $"<Solution>\n{string.Concat(projects.Select(project => $"  <Project Path=\"{project}\" />\n"))}</Solution>\n");
    var log = output + "build.log";
    // A solution would build what is not named in it, the engine itself, without the configuration: as Debug, many times slower.
    var built = Start("dotnet", ["build", solution, "-c", "Release", "-v", "q", "-nologo", "-p:ShouldUnsetParentConfigurationAndPlatform=false"], engine, log,
        [("FluxionDeps", libraries)], out var writing);
    built.WaitForExit();
    writing.Wait();
    Console.WriteLine($"built in {whole.Elapsed.TotalSeconds:0} s");
    if (built.ExitCode == 0) return true;
    foreach (var line in File.ReadLines(log).Where(line => line.Contains(" error ")).Distinct().Take(TailLines)) Console.WriteLine(line);
    return false;
}

// As many side by side as the processor has threads for and a card bears, the longest first, as they were the last time.
async Task<int> RunAll()
{
    var times = File.Exists(output + LastTimes) ? File.ReadAllLines(output + LastTimes).Select(line => line.Split('\t')).ToDictionary(line => line[0], line => int.Parse(line[1])) : [];
    var waiting = chosen.OrderByDescending(run => times.GetValueOrDefault(run.Name, run.Seconds)).ToList();
    var running = new Dictionary<Task<bool>, Run>();
    var (free, failed) = (Environment.ProcessorCount, new List<string>());
    while (waiting.Count > 0 || running.Count > 0)
    {
        for (var next = 0; next < waiting.Count;)
        {
            var run = waiting[next];
            // One that wants more than there are runs alone.
            if (run.Threads > free && running.Count > 0 || run.On != Card.None && running.Values.Count(other => other.On == run.On) >= MostOnACard)
            {
                next++;
                continue;
            }
            waiting.RemoveAt(next);
            free -= run.Threads;
            running.Add(RunOne(run, times), run);
        }
        var done = await Task.WhenAny(running.Keys);
        free += running[done].Threads;
        if (!await done) failed.Add(running[done].Name);
        running.Remove(done);
    }
    File.WriteAllLines(output + LastFailures, failed);
    File.WriteAllLines(output + LastTimes, times.Select(time => $"{time.Key}\t{time.Value}"));
    Console.WriteLine($"{chosen.Count - failed.Count} of {chosen.Count} passed in {whole.Elapsed.TotalMinutes:0.0} minutes{(failed.Count > 0 ? "; failed: " + string.Join(", ", failed) : "")}; the logs are in {output}");
    return failed.Count == 0 ? 0 : 1;
}

async Task<bool> RunOne(Run run, Dictionary<string, int> times)
{
    var name = run.Name.Replace(' ', '-');
    var folder = $"{Path.GetDirectoryName(runs.ProjectOf(run))}/bin/Release/net10.0/";
    // Files the tests write go to a folder of the run's own, as some have fixed names, and no headset is looked for.
    var temporary = output + name;
    Directory.CreateDirectory(temporary);
    (string, string)[] environment = [("TMP", temporary), ("TEMP", temporary), ("FLUXION_TEST_GPU", "0"), ("FluxionDeps", libraries), ("XR_RUNTIME_JSON", output + "no-headset.json"), .. run.Environment];
    var arguments = run.Arguments.Select(argument => argument == "pictures" ? temporary : argument).ToArray();
    var (log, watch) = ($"{output}{name}.log", Stopwatch.StartNew());
    using var process = Start($"{folder}{run.Project}.exe", arguments, engine, log, environment, out var writing);
    // The computer stays usable while they run.
    process.PriorityClass = ProcessPriorityClass.BelowNormal;
    using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(MostMinutes));
    try
    {
        await process.WaitForExitAsync(limit.Token);
    }
    catch (OperationCanceledException)
    {
        process.Kill(entireProcessTree: true);
    }
    await writing;
    var passed = process.HasExited && process.ExitCode == 0;
    if (passed) lock (times) times[run.Name] = (int)watch.Elapsed.TotalSeconds;
    var lines = File.ReadAllLines(log);
    Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {run.Name}, {watch.Elapsed.TotalSeconds:0} s: {(lines.Length > 0 ? lines[^1] : "")}");
    if (!passed)
        foreach (var line in lines.TakeLast(TailLines)) Console.WriteLine("     " + line);
    return passed;
}

// A process whose output and errors go to a log; writing ends once all of it is there.
static Process Start(string program, string[] arguments, string folder, string log, (string Name, string Value)[] environment, out Task writing)
{
    var start = new ProcessStartInfo(program, arguments)
    {
        WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = Encoding.UTF8,
    };
    foreach (var (name, value) in environment) start.Environment[name] = value;
    var process = Process.Start(start)!;
    var file = TextWriter.Synchronized(new StreamWriter(log) { AutoFlush = true });
    async Task Copy(StreamReader from)
    {
        while (await from.ReadLineAsync() is { } line) file.WriteLine(line);
    }
    writing = Task.WhenAll(Copy(process.StandardOutput), Copy(process.StandardError)).ContinueWith(_ => file.Dispose(), TaskScheduler.Default);
    return process;
}
