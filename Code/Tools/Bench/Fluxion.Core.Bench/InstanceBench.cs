// SPDX-License-Identifier: MIT OR Apache-2.0
// A scene of ten thousand instances of a prefab of five parts, each standing elsewhere: read and
// written, beside the same fifty thousand entities written out one by one.
using System.Diagnostics;
using System.Text;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;

internal static class InstanceBench
{
    private const int InstanceCount = 10_000, Runs = 5;
    private static readonly string[] PartNames = ["Post", "Arm", "Lamp", "Bulb"];

    public static void Run()
    {
        var project = Directory.CreateTempSubdirectory("fluxion-instances").FullName;
        try
        {
            File.WriteAllText(Path.Combine(project, "post.json"), $"{{ \"fluxion_scene\": 3, \"entities\": [\n{Post(Id('a', 0), "")}\n] }}");
            using var files = new GameFiles(project, project);
            using var resources = new ResourceManager(files);
            var options = new SceneLoadOptions { Files = files, Resources = resources };
            Measure($"{InstanceCount} instances", options, string.Join(",\n", Enumerable.Range(0, InstanceCount).Select(static at =>
                $"  {{ \"uuid\": \"{Id('b', at)}\", \"instance\": \"res://post.json\", \"Transform2D\": {{ \"position\": {{ \"x\": {at}, \"y\": 3 }} }} }}")));
            Measure($"{InstanceCount} times the same, written out", options, string.Join(",\n", Enumerable.Range(0, InstanceCount).Select(static at => Post(Id('b', at), $"\"x\": {at}, "))));
        }
        finally
        {
            Directory.Delete(project, recursive: true);
        }
    }

    private static string Id(char kind, int at) => $"{kind}0000000-0000-4000-8000-{at:D12}";

    /// <summary>The prefab: one entity, and four that hang from it, each with a place, one of them with a script.</summary>
    private static string Post(string root, string x)
    {
        var text = new StringBuilder($"  {{ \"uuid\": \"{root}\", \"name\": \"Lamp post\", \"Transform2D\": {{ \"position\": {{ {x}\"y\": 3 }} }} }}");
        for (var part = 0; part < PartNames.Length; part++)
        {
            text.Append($",\n  {{ \"uuid\": \"c{part}{root[2..]}\", \"parent\": \"{root}\", \"name\": \"{PartNames[part]}\", \"Transform2D\": {{ \"position\": {{ \"x\": {part + 1}, \"y\": 0.5 }} }}");
            if (part == PartNames.Length - 1) text.Append(", \"scripts\": [ { \"type\": \"Guard\", \"Health\": 42, \"Speed\": 2.5 } ]");
            text.Append(" }");
        }
        return text.ToString();
    }

    private static void Measure(string what, SceneLoadOptions options, string entities)
    {
        var scene = Encoding.UTF8.GetBytes($"{{ \"fluxion_scene\": 3, \"entities\": [\n{entities}\n] }}");
        var (read, write, held) = (double.MaxValue, double.MaxValue, long.MaxValue);
        var written = 0;
        // The first run warms up.
        for (var run = 0; run <= Runs; run++)
        {
            using var world = new GameWorld(new FrameTime(1f / 60));
            var before = GC.GetTotalMemory(forceFullCollection: true);
            var started = Stopwatch.GetTimestamp();
            Scene.Load(world, scene, options, "bench");
            var took = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var holds = GC.GetTotalMemory(forceFullCollection: true) - before;
            started = Stopwatch.GetTimestamp();
            written = Scene.Save(world, new SceneSaveOptions { Resources = options.Resources }).Length;
            var wrote = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            if (run > 0) (read, write, held) = (Math.Min(read, took), Math.Min(write, wrote), Math.Min(held, holds));
        }
        Console.WriteLine($"{what}: read in {read:F0} ms, written in {write:F0} ms ({written / 1024} KB), {held / 1024 / 1024} MB kept");
    }
}
