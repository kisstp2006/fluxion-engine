// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;
using Fluxion.Core.Project;
using Fluxion.Samples.Tests;

// Each sample is made from its template and played as a player would. A folder as the first argument gets pictures of them; without
// one nothing is drawn, which is quicker. Names of templates after it are those played; all of them where there is none.
var drawsInto = args.FirstOrDefault(argument => argument.IndexOfAny(['/', '\\']) >= 0);
var pictures = drawsInto is null ? null : Directory.CreateDirectory(drawsInto).FullName;
var named = args.Where(argument => argument != drawsInto).ToArray();
var work = Directory.CreateTempSubdirectory("fluxion-samples-");
try
{
    foreach (var play in Assembly.GetExecutingAssembly().GetTypes().OrderBy(type => type.Name))
    {
        if (play.GetCustomAttribute<PlaysAttribute>() is not { } sample || named.Length > 0 && !named.Contains(sample.Template)) continue;
        Console.WriteLine($"-- {sample.Template}");
        play.GetMethod("Run")!.CreateDelegate<Action<GameApplicationOptions, string?>>()(Made(sample), pictures);
    }
}
finally { work.Delete(recursive: true); }
Console.WriteLine($"Passed {Check.Count} checks.");

GameApplicationOptions Made(PlaysAttribute sample)
{
    var plan = ProjectTemplate.Plan(new ProjectCatalog(ProjectCatalog.FindEngine()), Path.Combine(work.FullName, sample.Called), sample.Called, sample.Template, projectName: sample.Called);
    plan.Create();
    return new()
    {
        Backend = Fluxion.Platform.Backend.None, ProjectRoot = plan.Folder, UserRoot = Path.Combine(work.FullName, "user " + sample.Called),
        GraphicsBackend = pictures is null ? Fluxion.Rhi.Backend.None : Fluxion.Rhi.Backend.Auto,
        CapturePath = pictures is null ? null : Path.Combine(work.FullName, "last.png"), FixedFrameSeconds = 1f / 60, ShowConsole = false, SoftwareCapture = false,
    };
}

namespace Fluxion.Samples.Tests
{
    /// <summary>A class whose <c>Run(GameApplicationOptions, string? pictures)</c> plays a sample.</summary>
    /// <param name="called">The namespace that its scripts have here, and the project's name.</param>
    [AttributeUsage(AttributeTargets.Class)]
    internal sealed class PlaysAttribute(string template, string called) : Attribute
    {
        public string Template => template;
        public string Called => called;
    }
}
