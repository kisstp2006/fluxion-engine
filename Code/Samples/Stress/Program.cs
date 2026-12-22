// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Samples.Stress;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Stress - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer3D"],
});
// --rooms N: that many rooms along each side of the building.
var rooms = args.AsSpan().IndexOf("--rooms") is var at and >= 0 && at + 1 < args.Length && int.TryParse(args[at + 1], out var given) && given > 0
    ? given : Building.Rooms;
// Frames are drawn as fast as they can be, to see how many there are.
GraphicsDevice.VerticalSync.Value = false;
using var application = new GameApplication(options);
Console.WriteLine($"Walking through {rooms * rooms} rooms. Escape leaves.");
var game = new StressGame(rooms);
application.SetState(game);
application.Run();
Console.WriteLine($"{game.Things} things, {game.Lamps} lamps, {game.AverageMilliseconds:0.00} ms a frame over {application.FrameCount} frames");
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
