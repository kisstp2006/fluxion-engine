// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Renderer3D;

/// <summary>The 3D renderer on OpenGL 3.3 and OpenGL ES 3.0, which have no compute shaders and no indirect draws: it is
/// refused with words naming the device, and a game that turns the plugin on carries on without 3D.</summary>
static class OpenGlRefusal
{
    private const uint Size = 64;
    private const int Frames = 3;

    public static void Run(Action<bool, string> check)
    {
        foreach (var backend in (Fluxion.Rhi.Backend[])[Fluxion.Rhi.Backend.Gl, Fluxion.Rhi.Backend.Gles])
        {
            var folder = Path.Combine(Path.GetTempPath(), "fluxion-gl-refusal-" + backend);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer3D"]}}""");
            using var application = new GameApplication(new GameApplicationOptions
            {
                Backend = Fluxion.Platform.Backend.None, GraphicsBackend = backend, CapturePath = Path.Combine(folder, "frame.png"), FrameLimit = Frames,
                Width = Size, Height = Size, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer3D"], ShowConsole = false,
            });
            application.Run();
            check(application.FrameCount == Frames && application.Plugins.Service<Graphics3D>().Renderer is null,
                $"{backend}: a game with the plugin on runs its frames without 3D");

            string refusal = "";
            try
            {
                using var renderer = new SceneRenderer3D(application.Graphics!, application.Resources);
            }
            catch (NotSupportedException refused)
            {
                refusal = refused.Message;
            }
            check(refusal.Contains("compute shaders and indirect draws", StringComparison.Ordinal) && refusal.Contains(backend.ToString(), StringComparison.Ordinal),
                $"{backend}: the renderer says what the device lacks: {refusal}");
        }
    }
}
