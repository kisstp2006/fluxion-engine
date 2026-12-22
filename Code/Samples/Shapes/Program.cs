// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Samples.Shapes;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Shapes - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer2D", "Renderer3D", "Physics3D", "Csg"],
});
using var application = new GameApplication(options);
Console.WriteLine("Left click says which shape is under the pointer. Escape leaves.");
application.SetState(new ShapesGame());
application.Run();
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
