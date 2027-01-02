// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>A flat scene in a game that has 3D ones besides: both renderers draw into the one picture, and only the first of them clears it.</summary>
static class FlatScenes
{
    private const uint Side = 64;

    public static void Run(Backend backend, GeometryPath3D path, Action<bool, string> check)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"fluxion-3d-flat-{backend}-{path}");
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer2D","Renderer3D"]}}""");
            using var application = new GameApplication(new GameApplicationOptions
            {
                // Vulkan has no device in software.
                Backend = Fluxion.Platform.Backend.None, GraphicsBackend = backend, SoftwareCapture = backend != Backend.Vulkan, CapturePath = Path.Combine(folder, "frame.png"),
                Width = Side, Height = Side, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Renderer3D"], ShowConsole = false,
            });
            application.SetState(new Empty());
            var world = application.State!.World;
            world.Spawn(new Background2D { Color = Color.Hex(0x4D6680) });
            check(Shown() == (0x4D, 0x66, 0x80), $"{path}: a scene without a 3D camera has its 2D background behind it: {Shown()}");
            world.Spawn(new Background3D { Color = new Vector4(0, 1, 0, 1) });
            check(Shown() == (0, 255, 0), $"{path}: unless it has one of the 3D world too: {Shown()}");

            (int R, int G, int B) Shown()
            {
                application.RunFrame();
                return Pictures.At(application.Graphics!.ReadPixels(), Side, ((int)Side / 2, (int)Side / 2));
            }
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Empty : GameState;
}
