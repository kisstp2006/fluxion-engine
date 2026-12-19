// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Platform;

static class HudBenchmark
{
    public static void Run(string root, string outputBase, string backend, bool windowed)
    {
        using var app = new GameApplication(new GameApplicationOptions
        {
            Backend = windowed ? Backend.Auto : Backend.None, GraphicsBackend = Enum.Parse<Fluxion.Rhi.Backend>(backend, true),
            Width = 1280, Height = 720, FixedFrameSeconds = 1f / 60, FrameLimit = 360,
            ProjectRoot = Path.GetFullPath(root), UserRoot = Path.Combine(Path.GetTempPath(), "fluxion-hud-bench"),
            CapturePath = windowed ? null : outputBase + ".png", StatsPath = outputBase + ".json",
            SoftwareCapture = false, VerticalSync = false, Plugins = ["UI"], ShowConsole = false,
        });
        app.Graphics!.ClearColor = Color.Hex(0x0E1013);
        app.SetState(new Hud());
        app.Run();
        Console.WriteLine($"HUD rendered for {app.FrameCount} frames at {app.Graphics.Width}x{app.Graphics.Height} on {app.Graphics.Device.Info.Renderer}.");
    }

    private sealed class Hud : GameState
    {
        protected override void OnActivated() => LoadScene("res://HUD.json");
    }
}

