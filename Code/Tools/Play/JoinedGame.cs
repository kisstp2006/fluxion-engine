// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;

namespace Fluxion.Play;

/// <summary>A game an IDE or <c>dotnet run</c> started, which came in by the <see cref="PlayDoor"/>. It is the IDE's: it is
/// asked to stop and never ended by force, and it plays on when this program goes. One halted at a breakpoint says and does
/// nothing for as long as somebody reads the code, which is no fault of the game's: see <see cref="HasDebugger"/>.</summary>
public sealed partial class JoinedGame : IPlayedGame
{
    /// <summary>What a program returns that was ended from outside, as an IDE's stop button does.</summary>
    private const int EndedFromOutside = -1;
    /// <summary>How long after its last word a game may take to be gone. At a debugger's halt it is not gone then either.</summary>
    private static readonly TimeSpan LeavingTime = TimeSpan.FromSeconds(3);

    private readonly NamedPipeServerStream _pipe;
    private readonly string _folder;
    private readonly Process? _process;
    /// <summary>On their way to the game, which does not read them while it is halted: nobody waits for that.</summary>
    private readonly Channel<string> _commands = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true });
    private readonly TaskCompletionSource<PlayEnd> _end = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private volatile bool _asked, _letGo;

    internal JoinedGame(NamedPipeServerStream pipe, PlayHello hello, string projectFolder, LiveGame live)
    {
        (_pipe, HasDebugger, Live) = (pipe, hello.HasDebugger, live);
        _folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectFolder)) + Path.DirectorySeparatorChar;
        // As Windows has it, and not as the message says: this process is waited for.
        ProcessId = OperatingSystem.IsWindows() && GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var id) ? (int)id : hello.Process;
        try
        {
            _process = Process.GetProcessById(ProcessId);
            // Opened now, it can still be asked how it ended when it is gone.
            _ = _process.SafeHandle;
        }
        catch (Exception gone) when (gone is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // It has ended already, or may not be asked: the pipe says when it ends.
        }
    }

    public event Action<PlayLine>? Said;
    public event Action<PlayEnd>? Ended;

    public int ProcessId { get; }

    /// <summary>Whether a debugger held it as it started: its silence is then no sign that it hangs.</summary>
    public bool HasDebugger { get; }

    public Task<PlayEnd> Completion => _end.Task;

    public LiveGame Live { get; }

    public bool Send(string command) => !_end.Task.IsCompleted && _commands.Writer.TryWrite(command);

    /// <summary>Asks the game to end as its window's close button does, and waits for as long as it takes: at a breakpoint, until
    /// somebody lets it go on.</summary>
    public Task<PlayEnd> StopAsync()
    {
        _asked = true;
        Send("quit");
        return Completion;
    }

    /// <summary>Lets go of the game, which plays on alone.</summary>
    public void Dispose()
    {
        _letGo = true;
        _pipe.Dispose();
        Live.Dispose();
    }

    /// <summary>Listens until the game is gone.</summary>
    internal async Task ListenAsync()
    {
        var sending = SendAllAsync();
        try
        {
            using var lines = new StreamReader(_pipe, Encoding.UTF8, leaveOpen: true);
            while (await lines.ReadLineAsync().ConfigureAwait(false) is { } line) Raise(() => Said?.Invoke(PlayText.OfGame(line, _folder)));
        }
        catch (Exception closed) when (closed is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            // As at its end.
        }
        _commands.Writer.TryComplete();
        var end = await EndAsync().ConfigureAwait(false);
        _pipe.Dispose();
        Live.Dispose();
        await sending.ConfigureAwait(false);
        _process?.Dispose();
        Raise(() => Ended?.Invoke(end));
        _end.TrySetResult(end);
    }

    private async Task SendAllAsync()
    {
        try
        {
            await foreach (var command in _commands.Reader.ReadAllAsync().ConfigureAwait(false))
                await PlayWire.SendAsync(_pipe, command, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception closed) when (closed is IOException or ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            // The game is gone, which the listening says.
        }
    }

    private async Task<PlayEnd> EndAsync()
    {
        int? code = null;
        if (_process is { } process && !_letGo)
            try
            {
                await process.WaitForExitAsync().WaitAsync(LeavingTime).ConfigureAwait(false);
                code = process.ExitCode;
            }
            catch (Exception unknown) when (unknown is TimeoutException or InvalidOperationException or Win32Exception)
            {
                // Halted by the debugger on its way out, or let go of here.
            }
        var outcome = _asked || code == EndedFromOutside ? PlayOutcome.Stopped : code is null or 0 ? PlayOutcome.Finished : PlayOutcome.Crashed;
        return new PlayEnd(outcome, code);
    }

    /// <summary>What a game says is read whatever a listener does with it.</summary>
    private static void Raise(Action tell)
    {
        try
        {
            tell();
        }
        catch (Exception fault)
        {
            Trace.TraceError($"A listener of a joined game: {fault}");
        }
    }

    [LibraryImport("kernel32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeClientProcessId(nint pipe, out uint process);
}
