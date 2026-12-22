// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Plugins.XR;
using Fluxion.Samples.VrRoom;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "VR Room - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer3D", "Physics3D", "Import", "Animation", "ImmediateUI", "XR", "XRInteraction", "XRBody"],
});
using var application = new GameApplication(options);
Console.WriteLine("Put the headset on to stand in the room, or watch it here. T changes between teleporting and walking, R recentres the room on the headset, Escape leaves.");

application.SetState(new VrRoomGame());
application.Run();

// Written while the headset is still open, with how its frames came: the runtime's own log of its shutdown follows the
// application's end.
var xr = application.Plugins.Service<XrService>();
Console.WriteLine($"{application.FrameCount} frames, {(xr.Headset is { } headset ? $"in the headset. {headset.Timing}" : $"on the monitor: {xr.MonitorReason}")}");
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
