// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Animation.Tests;

/// <summary>Counts what was checked, and stops at the first check that fails.</summary>
internal static class Checks
{
    public static int Count { get; private set; }

    public static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception("check failed: " + what);
        Count++;
    }

    public static void Near(float want, float got, string what, float within = 1e-3f) =>
        Check(MathF.Abs(want - got) <= within, $"{what}: want {want}, got {got}");

    public static void Near(Vector3 want, Vector3 got, string what, float within = 1e-4f) =>
        Check(Vector3.Distance(want, got) <= within, $"{what}: want {want}, got {got}");

    /// <summary>Whether two turns turn the same, either sign.</summary>
    public static void SameTurn(Quaternion want, Quaternion got, string what, float within = 1e-4f) =>
        Check(MathF.Abs(MathF.Abs(Quaternion.Dot(Quaternion.Normalize(want), Quaternion.Normalize(got))) - 1) <= within, $"{what}: want {want}, got {got}");
}

/// <summary>A component the tests' tracks move, as a UI's look would be: its colour and whether it shows.</summary>
[Component(Name = "Appearance", SnakeCaseFields = true)]
public struct Appearance
{
    public Color Modulate;
    public bool Visible;

    public Appearance() => (Modulate, Visible) = (new Color(1, 1, 1), true);
}

/// <summary>Whole applications with no window, every frame a quarter of a second.</summary>
internal static class Apps
{
    public const float QuarterSecond = 0.25f;
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "fluxion-animation-tests");
    private static readonly List<GameApplication> Made = [];

    static Apps()
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        Directory.CreateDirectory(Folder);
    }

    public static string ProjectFolder => Folder;

    /// <summary>An application with the animation, 2D and import plugins on, in a state of its own: its world.</summary>
    public static (GameApplication Application, GameWorld World) QuarterSecondApp()
    {
        var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, Width = 64, Height = 64, ProjectRoot = Folder, UserRoot = Path.Combine(Folder, "user"),
            Plugins = ["Animation", "Renderer2D", "Import"], FixedFrameSeconds = QuarterSecond,
        });
        Made.Add(application);
        application.SetState(new Empty());
        return (application, application.State!.World);
    }

    public static void Steps(GameWorld world, int count)
    {
        for (var at = 0; at < count; at++) world.Step();
    }

    public static void CleanUp()
    {
        foreach (var application in Made) application.Dispose();
        Made.Clear();
    }
}

internal sealed class Empty : GameState;
