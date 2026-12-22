// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Text.Json;
using Fluxion.Core.Project;

// Run the actual CLI outside the engine and the games, like a build agent would.
var catalog = new ProjectCatalog(ProjectCatalog.FindEngine());
var work = Directory.CreateTempSubdirectory("Fluxion CLI ");
var checks = 0;
try
{
    foreach (var command in new[] { "new", "run", "api" })
    {
        Check(Invoke(0, command, "--help").Contains("fluxion " + command), command + " help");
        Invoke(2, command, "--unknown");
    }
    Invoke(2, "api", "--out");
    Invoke(2, "api", "--out", "a.json", "--out", "b.json");
    Invoke(1, "api", "missing");
    Invoke(1, "run", "missing");
    Invoke(2, "new", "Test", "--engine");
    Invoke(1, "new", "Test", "--modules", "missing-module");
    Check(!work.EnumerateFileSystemInfos().Any(), "invalid commands wrote files");

    var list = Invoke(0, "new", "--list", "--engine", catalog.EngineFolder);
    Check(catalog.Modules.All(m => list.Contains(m.Id)), "missing modules in --list");
    using var engineApi = JsonDocument.Parse(Invoke(0, "api"));
    Check(engineApi.RootElement.GetProperty("functions").GetArrayLength() > 0, "empty engine API");

    foreach (var starter in catalog.Starters)
    {
        Console.WriteLine($"Testing {starter.Id}");
        var folder = Path.Combine(work.FullName, starter.Id);
        string[] create = ["new", "Égi út", folder, "--template", starter.Id, "--namespace", "ExampleGame"];
        var preview = Invoke(0, [.. create, "--dry-run"]);
        Check(list.Contains(starter.Id) && preview.Contains("ExampleGame.slnx") && !Directory.Exists(folder), "preview");
        Invoke(0, create);
        Invoke(1, create);
        var stats = Path.Combine(work.FullName, starter.Id + ".json");
        Invoke(0, "run", folder, "--", "--headless", "--frames", "3", "--user", Path.Combine(work.FullName, "User"),
            "--console", "off", "--stats", stats);
        using var report = JsonDocument.Parse(File.ReadAllText(stats));
        Check(report.RootElement.GetProperty("frames").GetInt32() == 3, "game arguments");
    }
    var game = Path.Combine(work.FullName, catalog.Starters[0].Id);
    var file = Path.Combine(work.FullName, "output", "api.json");
    Check(Invoke(0, "api", game, "--out", file).Length == 0, "unexpected stdout for --out");
    using var gameApi = JsonDocument.Parse(File.ReadAllText(file));
    Check(gameApi.RootElement.GetProperty("functions").GetArrayLength() > 0, "empty game API");
    Console.WriteLine($"Fluxion CLI: {checks} checks passed");
}
finally
{
    work.Delete(recursive: true);
}

void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
    checks++;
}

string Invoke(int expected, params string[] arguments)
{
    var start = new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = work.FullName, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
    };
    // A build's helpers kept for the next one would stay in the games' folders, which could not be deleted then.
    start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
    start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "fluxion.dll"));
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    if (!process.WaitForExit(TimeSpan.FromMinutes(5)))
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit();
        throw new TimeoutException(string.Join(" ", arguments));
    }
    Check(process.ExitCode == expected, $"fluxion {string.Join(" ", arguments)} returned {process.ExitCode}, expected {expected}\n{error.Result}\n{output.Result}");
    return output.Result;
}
