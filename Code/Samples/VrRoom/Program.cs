// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Application;
using Fluxion.Plugins.XR;
using Fluxion.Samples.VrRoom;

var options = GameApplicationOptions.FromArguments(args, new GameApplicationOptions
{
    Title = "VR Room - Fluxion Engine", Width = 1280, Height = 720, ProjectRoot = AppContext.BaseDirectory, Plugins = ["Renderer3D", "XR"],
});
using var application = new GameApplication(options);
Console.WriteLine("Put the headset on to stand in the room, or watch it here. R recentres the room on the headset, Escape leaves.");

application.SetState(new VrRoomGame());
application.Run();

var xr = application.Plugins.Service<XrService>();
Console.WriteLine($"{application.FrameCount} frames, {(xr.Headset is not null ? "in the headset" : $"on the monitor: {xr.MonitorReason}")}");
if (options.CapturePath is { } capture) Console.WriteLine($"wrote {capture}");
