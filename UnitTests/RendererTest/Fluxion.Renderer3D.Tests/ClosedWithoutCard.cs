// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Renderer3D;
using Fluxion.Rhi;

/// <summary>A graphics card that stopped is no reason for a renderer or a game not to be let go of: all of it goes, and the log says once why it went
/// without the card. The card is Direct3D 12's software device, which is told to stop and which nothing else draws on.</summary>
static unsafe class ClosedWithoutCard
{
    private const uint Side = 64;
    /// <summary>In how many places of an opening the card stops.</summary>
    private const int Stops = 6;
    /// <summary>ID3D12Device5, and where RemoveDevice is among its functions.</summary>
    private static readonly Guid Device5 = new("8b4f173b-2fea-4b80-8f58-4307191ab95d");
    private const int RemoveDevice = 58;

    private sealed class Heard : LogWriter
    {
        public readonly List<string> Said = [];
        public override void Write(in LogEntry entry)
        {
            if (entry.Level is LogLevel.Error or LogLevel.Warning or LogLevel.SeriousWarning) Said.Add(entry.Text);
        }
    }

    public static void Run(GameFiles files, string folder, Action<bool, string> check)
    {
        // A device that is watched says at the next submit that its card stopped; one that is not, as a player's, only refuses what it is asked to make.
        foreach (var isWatched in (bool[])[true, false])
        {
            var device = isWatched ? "on a watched device" : "on a device nobody watches";
            var all = Closes($"a renderer that was there {device}", files, isWatched, things: int.MaxValue, check);
            for (var stop = 0; stop < Stops; stop++)
            {
                var things = 1 + stop * (all - 2) / (Stops - 1);
                var what = $"one with {things} of its {all} things {device}";
                // The last is closed: with all but one of its things it may ask nothing more of the card that could be refused.
                if (stop % 2 == 0) Refuses(what, files, isWatched, things, check);
                else Closes(what, files, isWatched, things, check);
            }
        }
        // One of its own, as the tests may run beside themselves on another interface.
        var project = Path.Combine(folder, $"without-card-{Environment.ProcessId}");
        GameCloses(project, check);
        Directory.Delete(project, recursive: true);
    }

    private static GraphicsDevice Open(bool isWatched) =>
        GraphicsDevice.ForWindow(Device.Open(new DeviceDesc { Backend = Backend.D3D12, Software = true, ShaderCache = ShaderCache.Hooks, Debug = isWatched }), 0, Side, Side, capture: true);

    /// <summary>One let go of after its card stopped.</summary>
    /// <returns>How many things it had.</returns>
    private static int Closes(string what, GameFiles files, bool isWatched, int things, Action<bool, string> check)
    {
        using var graphics = Open(isWatched);
        using var resources = new ResourceManager(files);
        var (opening, had) = ClosedWhileOpening.Begun(graphics, resources, path: null, things);
        Stop(graphics.Device);
        var (thrown, said) = Ended((IDisposable?)opening.Renderer ?? opening);
        check(thrown is null, $"{what} is let go of though its card stopped; thrown was: {thrown}");
        // One that has no table of pictures yet waits for no card, and has nothing to say.
        check(said.Count == 1 || said.Count == 0 && opening.Renderer is null, $"{what}: the log says it once: {string.Join(" | ", said)}");
        check(said.TrueForAll(static line => !line.Contains('\n')), $"{what}: and in one line: {string.Join(" | ", said)}");
        check(Left(graphics.Device).Count == 0, $"{what}: nothing of it is left: {string.Join(", ", Left(graphics.Device))}");
        return had;
    }

    /// <summary>The card stops while a renderer is made, and refuses what is asked of it next: the opening fails, and leaves nothing of what it had, nor the
    /// shader of what was refused.</summary>
    private static void Refuses(string what, GameFiles files, bool isWatched, int things, Action<bool, string> check)
    {
        using var graphics = Open(isWatched);
        using var resources = new ResourceManager(files);
        var shaders = ClosedWhileOpening.Places.OfShaders(graphics.Device);
        var before = shaders.Taken();
        var (opening, _) = ClosedWhileOpening.Begun(graphics, resources, path: null, things);
        Stop(graphics.Device);
        Exception? refused = null;
        try
        {
            while (!opening.Continue(TimeSpan.Zero)) { }
        }
        catch (RhiException failure)
        {
            refused = failure;
        }
        check(StoppedCard.IsWhy(refused), $"{what} is not made without its card, and why is known: {refused?.Message}");
        var (thrown, _) = Ended(opening);
        var now = shaders.Taken();
        check(thrown is null && now == before && Left(graphics.Device).Count == 0, $"{what} leaves nothing: {now - before} shaders, {string.Join(", ", Left(graphics.Device))}; thrown was: {thrown}");
    }

    /// <summary>Asks something of the card as it is left.</summary>
    private sealed class MakesLast : GameState
    {
        protected override void OnDeactivated() => Application.Graphics!.Device.CreateBuffer(BufferKind.Storage, Side, false, "made last");
    }

    /// <summary>A whole game as a player has it, whose card stopped while it ran and whose state asks something of it as it is left.</summary>
    private static void GameCloses(string folder, Action<bool, string> check)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """{"fluxion_project":2,"plugins":{"enabled":["Renderer2D","Renderer3D"]}}""");
        var application = new GameApplication(new GameApplicationOptions
        {
            Backend = Fluxion.Platform.Backend.None, GraphicsBackend = Backend.D3D12, SoftwareCapture = true, CapturePath = Path.Combine(folder, "frame.png"),
            Width = Side, Height = Side, ProjectRoot = folder, UserRoot = Path.Combine(folder, "user"), Plugins = ["Renderer2D", "Renderer3D"], ShowConsole = false,
        });
        application.SetState(new MakesLast());
        application.RunFrame();
        Stop(application.Graphics!.Device);
        var (thrown, said) = Ended(application);
        check(thrown is null, $"a game whose card stopped ends as any does; thrown was: {thrown}");
        check(said.Count(static line => line.StartsWith("The game closed without", StringComparison.Ordinal)) == 1 && said.TrueForAll(static line => line.Contains("graphics card", StringComparison.Ordinal)),
              $"and the log says what was left undone: {string.Join(" | ", said)}");
    }

    /// <summary>What was thrown as <paramref name="opened"/> was let go of, and what the log said of it.</summary>
    private static (string? Thrown, List<string> Said) Ended(IDisposable opened)
    {
        var heard = new Heard();
        Log.AddWriter(heard);
        try
        {
            opened.Dispose();
            return (null, heard.Said);
        }
        catch (RhiException refused)
        {
            return (refused.Message, heard.Said);
        }
        finally
        {
            Log.RemoveWriter(heard);
        }
    }

    /// <summary>The renderer's textures and buffers there still are.</summary>
    private static List<string> Left(Device device) =>
        [.. device.Held.List().Where(static one => one.Holder.StartsWith("3D", StringComparison.Ordinal)).Select(static one => one.Holder)];

    /// <summary>Stops the card between two frames.</summary>
    private static void Stop(Device device)
    {
        device.Wait(device.SubmitTo(Queue.Graphics, new CommandList(capacity: 1)));
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(device.Native!.Value.Device, in Device5, out var device5));
        ((delegate* unmanaged[Stdcall]<nint, void>)(*(void***)device5)[RemoveDevice])(device5);
        Marshal.Release(device5);
    }
}
