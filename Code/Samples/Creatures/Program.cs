// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Renderer2D;
using Fluxion.Samples.Creatures;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Creatures - Fluxion Engine", Width = 960, Height = 540, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer2D", "ImmediateUI"],
});
using var application = new GameApplication(options);
Console.WriteLine("Arrows, WASD, a controller's left stick or the held mouse button to steer the one with the ring;");
Console.WriteLine("drag with the right mouse button to look around; F1 for the developer console; F11 to fill the screen; Escape to leave.");

application.SetState(new CreaturesGame());
application.Run();

if (application.Plugins.Service<Graphics2D>().Renderer is { } renderer)
    Console.WriteLine($"{application.FrameCount} frames, {application.State!.World.Entities.Count} entities, " +
                      $"{renderer.Stats.Drawn} sprites in {renderer.Stats.DrawCalls} draw call(s) on the last one");
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
