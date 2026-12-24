// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;

namespace Fluxion.Assets.Tests;

/// <summary>A program that is killed while it writes what it knows leaves the older file or the newer one, whole.</summary>
static class KeptTests
{
    private const string Child = "keep-until-killed";
    private static readonly int Kills = TestLength.IsLong ? 12 : 2;

    public static bool IsChild(string[] args) => args.Length == 3 && args[0] == Child;

    public static int KeepUntilKilled(string[] args)
    {
        var index = AssetIndex.Open(args[1], args[2]);
        for (var number = 0; ; number++)
        {
            File.WriteAllText(Path.Combine(args[1], "changing.json"), $"[{number}]");
            index.Follow(["changing.json"]);
            index.Keep();
            if (number == 0) Console.WriteLine("begun");
        }
    }

    public static void Run()
    {
        using var project = new TestProject();
        var hero = project.Add("hero.png", "1");
        for (var number = 0; number < 800; number++) project.Write($"many/{number}.json", $"\"{hero}\"");
        project.Followed().Keep();
        var random = new Random(5);
        for (var kill = 0; kill < Kills; kill++)
        {
            using var child = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, [Child, project.Root, project.Kept]) { RedirectStandardOutput = true })!;
            child.StandardOutput.ReadLine();
            Thread.Sleep(random.Next(60));
            child.Kill();
            child.WaitForExit();
            var index = project.Open();
            Expect.Equal(index.UsedBy(hero).Count, 800, "what is kept after a kill");
            index.Follow(null);
            Expect.Equal(index.Problems.Count, 0, "and it goes on from there");
        }
    }
}
