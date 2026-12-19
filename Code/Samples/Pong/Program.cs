// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Renderer2D;
using Fluxion.Samples.Pong;

const uint MinimumWidth = (uint)(Rules.FieldWidth / 2), MinimumHeight = (uint)(Rules.FieldHeight / 2);

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Pong - Fluxion Engine", Width = 960, Height = 540, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer2D", "ImmediateUI"],
});
using var application = new GameApplication(options);
// The camera fits the field to any window, down to about half the field, below which the ball is a speck.
application.Window?.SetSizeLimits(MinimumWidth, MinimumHeight);
Console.WriteLine("W/S and Up/Down to play, space to serve, R to start again, F1 for the developer console, F11 to fill the screen, Escape to leave.");
Console.WriteLine("Or a controller each: left stick or d-pad to move, A to serve, Start to begin again.");

application.SetState(new PongGame());
application.Run();

if (application.Plugins.Service<Graphics2D>().Renderer is { } renderer)
    Console.WriteLine($"{application.FrameCount} frames, {renderer.Stats.Drawn} sprites in {renderer.Stats.DrawCalls} draw call(s) on the last one");
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
