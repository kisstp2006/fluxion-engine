// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Samples.Light;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Light - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer3D"],
});
using var application = new GameApplication(options);
Console.WriteLine("Space turns the light from everywhere off and on, C lets the lamp change colour, B bakes the room's light. Escape leaves.");
application.SetState(new LightGame());
application.Run();
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
