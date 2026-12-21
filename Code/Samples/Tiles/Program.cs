// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Platform;
using Fluxion.Plugins.ImmediateUI;
using Fluxion.Plugins.Physics2D;
using Fluxion.Renderer2D;
using Fluxion.Samples.Tiles;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "Tiles - Fluxion Engine", Width = 960, Height = 540, ProjectRoot = AppContext.BaseDirectory,
    Plugins = ["Renderer2D", "Physics2D", "DebugDraw", "ImmediateUI"],
});
// --views on: start with F3's view showing.
var views = args.AsSpan().IndexOf("--views") is var at and >= 0 && at + 1 < args.Length && args[at + 1] == "on";
using var application = new GameApplication(options);
// F3 is this game's view: the systems' profile moves to F4.
application.Plugins.Settings<ImmediateUISettings>().ProfileKey = Key.F4;
Console.WriteLine("Left mouse paints ground, right mouse erases it, space drops a crate. F3 shows what the physics sees, F1 the developer console, F11 fills the screen, Escape leaves.");

application.SetState(new TilesGame(views));
application.Run();

var physics = application.State!.World.Module<PhysicsWorld2D>();
var drawn = application.Plugins.Service<Graphics2D>().Renderer?.Stats.TileChunksDrawn ?? 0;
Console.WriteLine($"{application.FrameCount} frames, {physics.BodyCount} bodies, {drawn} tile chunks drawn");
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
