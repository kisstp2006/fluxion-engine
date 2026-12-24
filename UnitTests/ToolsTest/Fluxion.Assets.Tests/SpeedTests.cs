// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using Fluxion.Core.Assets;

namespace Fluxion.Assets.Tests;

/// <summary>A project of a thousand files, or ten thousand: how long an index takes. The limits are far above what was measured, so that a busy
/// computer does not fail them.</summary>
static class SpeedTests
{
    private static readonly int Assets = TestLength.IsLong ? 4_000 : 400, Scenes = Assets / 4, CodeFiles = Assets / 4;
    private const double MostWarmStart = 2_000, MostOneFile = 100;

    public static void Run()
    {
        using var project = new TestProject();
        var ids = new AssetId[Assets];
        Parallel.For(0, Assets, number => ids[number] = project.Add($"art/{number % 60}/picture {number}.png", "picture" + number));
        Parallel.For(0, Scenes, number =>
            project.Write($"scenes/{number % 20}/{number}.json", "{" + string.Join(",\n", Enumerable.Range(0, 40).Select(each => $"\"{each}\": \"{ids[(number * 7 + each) % Assets]}\"")) + "}"));
        Parallel.For(0, CodeFiles, number => project.Write($"Game/{number}.cs", $"class A{number} {{ object a = GameAssets.Art._{number % 60}.Picture{number}; }}\n" + new string('/', 3000)));
        AssetIndex index = null!;
        Say("first start", () => index = project.Followed());
        Say("keeping it", index.Keep);
        // What the first of its kind takes is the compiler's time.
        project.Followed();
        var warm = Say("warm start", () => index = project.Followed());
        Expect.True(index.UsedBy("art/0/picture 60.png").Count > 1, "it knows who uses a picture");
        var one = double.MaxValue;
        for (var time = 0; time < 5; time++)
        {
            project.Write("scenes/0/0.json", $"\"{ids[time]}\"");
            one = Math.Min(one, Say("one changed file", () => index.Follow([project.Whole("scenes/0/0.json")])));
        }
        project.Write("scenes/0/0.json", "\"new\"");
        Say("of which the system takes to open and read it", () => project.Text("scenes/0/0.json"));
        for (var time = 0; time < 2; time++)
        {
            project.Write("scenes/0/0.json", $"\"{ids[time + 9]}\"");
            index.Follow(["scenes/0/0.json"]);
            Say("all files as a list", () => _ = index.Files);
            Say("what is not used", () => _ = index.NotUsed([]));
            Say("problems", () => _ = index.Problems);
            Say("what a renamed folder changes", () => _ = NameChanges.Of(index, [new("art/1", "art/one")]));
        }
        var database = new AssetDatabase(project.Root);
        Say("a database takes all", () => database.Take(index.Assets));
        Say("a database reads all", database.Rescan);
        Expect.True(warm < MostWarmStart, "a warm start is quick");
        Expect.True(one < MostOneFile, "one changed file is quick");
    }

    private static double Say(string what, Action act)
    {
        var began = Stopwatch.GetTimestamp();
        act();
        var took = Stopwatch.GetElapsedTime(began).TotalMilliseconds;
        Console.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"         {took,8:0.0} ms  {what}"));
        return took;
    }
}
