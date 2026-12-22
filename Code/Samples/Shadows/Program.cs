// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Samples.Shadows;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Shadows - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer3D"],
});
// --light lamp|spot|sun: the light to start with.
var light = args.AsSpan().IndexOf("--light") is var at and >= 0 && at + 1 < args.Length && Enum.TryParse<ShownLight>(args[at + 1], ignoreCase: true, out var named)
    ? named : ShownLight.Lamp;
using var application = new GameApplication(options);
Console.WriteLine("L changes the light, F how its shadows are softened, T looks down from the top, V shows the renderer's own views. Escape leaves.");
application.SetState(new ShadowsGame(light));
application.Run();
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
