// SPDX-License-Identifier: MIT OR Apache-2.0
using System.IO.Pipes;

namespace Fluxion.Play;

/// <summary>Where a game of the project comes in that somebody else started: F5 in an IDE, <c>dotnet run</c>. It is told what to
/// start with, and is then heard and steered as one played from here. Only programs of the same user find it.
/// <code>
/// using var door = new PlayDoor(folder, async hello => game is null ? new PlayWelcome(Overlay: await WriteUnsaved()) : null);
/// door.Joined += joined => { game = joined; joined.Said += line => output.Add(line); };
/// </code></summary>
public sealed class PlayDoor : IDisposable
{
    /// <summary>How long one that knocked has to say who it is.</summary>
    private static readonly TimeSpan GreetingTime = TimeSpan.FromSeconds(5);
    private const int BufferBytes = 1 << 16;

    private readonly string _folder;
    private readonly Func<PlayHello, Task<PlayWelcome?>> _answer;
    private readonly CancellationTokenSource _closing = new();
    /// <summary>There as long as the door is, for a second one to find; nobody owns it.</summary>
    private readonly Mutex _isOpen;

    /// <summary>Opens it.</summary>
    /// <param name="answer">What the game starts with, or null where another game is played. Called from another thread; the game
    /// waits for it some seconds and then starts alone.</param>
    /// <exception cref="IOException">Another program has the door of this project open.</exception>
    public PlayDoor(string projectFolder, Func<PlayHello, Task<PlayWelcome?>> answer)
    {
        (_folder, _answer) = (projectFolder, answer);
        var name = PlayWire.PipeOf(projectFolder);
        // The pipe itself cannot say it: games that came in hold it longer than the door is open.
        _isOpen = new Mutex(false, name, out var isFirst);
        if (!isFirst)
        {
            _isOpen.Dispose();
            throw new IOException($"another program already plays the project in {projectFolder}");
        }
        var first = Open(name);
        _ = Task.Run(() => LetInAsync(name, first));
    }

    /// <summary>A game came in. From another thread; it is heard once this returns, so nothing it says is missed.</summary>
    public event Action<JoinedGame>? Joined;

    /// <summary>Closes the door. Games that came in stay.</summary>
    public void Dispose()
    {
        _closing.Cancel();
        _isOpen.Dispose();
    }

    private static NamedPipeServerStream Open(string name) =>
        new(name, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, BufferBytes, BufferBytes);

    private async Task LetInAsync(string name, NamedPipeServerStream door)
    {
        try
        {
            while (true)
            {
                try
                {
                    await door.WaitForConnectionAsync(_closing.Token).ConfigureAwait(false);
                }
                catch (IOException)
                {
                    // One that knocked and went before the door saw it: its pipe is of no use any more, and the next one gets another.
                    var gone = door;
                    door = Open(name);
                    gone.Dispose();
                    continue;
                }
                var visitor = door;
                // The next one is there before this one is spoken with, so that nobody finds the door gone.
                door = Open(name);
                _ = GreetAsync(visitor);
            }
        }
        catch (OperationCanceledException)
        {
            // The door is closed.
        }
        finally
        {
            door.Dispose();
        }
    }

    private async Task GreetAsync(NamedPipeServerStream visitor)
    {
        LiveGame? live = null;
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
            limit.CancelAfter(GreetingTime);
            if (PlayWire.ReadHello(await PlayWire.ReadLineAsync(visitor, limit.Token).ConfigureAwait(false)) is not { } hello)
            {
                visitor.Dispose();
                return;
            }
            await PlayWire.SendAsync(visitor, PlayWire.Door, limit.Token).ConfigureAwait(false);
            var welcome = await _answer(hello).ConfigureAwait(false);
            if (welcome is null)
            {
                await PlayWire.SendAsync(visitor, PlayWire.Busy, _closing.Token).ConfigureAwait(false);
                visitor.Dispose();
                return;
            }
            live = new LiveGame();
            // A game that did not wait so long plays alone: writing to it fails.
            await PlayWire.SendAsync(visitor, PlayWire.Write(welcome with { Live = live.Pipe }), _closing.Token).ConfigureAwait(false);
            var game = new JoinedGame(visitor, hello, _folder, live);
            Joined?.Invoke(game);
            await game.ListenAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Whatever is wrong with one that knocked, or with the answer to it: it starts alone, and the next one may come in.
            visitor.Dispose();
            live?.Dispose();
        }
    }
}
