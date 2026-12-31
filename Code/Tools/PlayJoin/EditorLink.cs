// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using Fluxion.Core.Application;
using Fluxion.Core.Diagnostics;
using Fluxion.Play;
using Fluxion.PlayJoin.Film;
using Fluxion.PlayJoin.Live;

namespace Fluxion.PlayJoin;

/// <summary>Joins the game to the editor that has its project open: it starts with the scene, the unsaved files and the place the
/// editor says, and is heard and steered there. With no editor it starts at once and alone.</summary>
internal static class EditorLink
{
    /// <summary>What the profile that started the game asks for: <c>scene</c>, <c>here</c>, or nothing.</summary>
    private const string Wish = "FLUXION_PLAY";
    /// <summary>How long the editor, which is known to be there, has to answer, and then to write what is not saved. A computer busy with a
    /// build takes a while; with no editor nothing is waited for.</summary>
    private static readonly TimeSpan DoorTime = TimeSpan.FromSeconds(2), WelcomeTime = TimeSpan.FromSeconds(5);

    private static PlayWish _wish;
    /// <summary>The pipe of the editor that looks into this game; null for none.</summary>
    private static string? _live;
    /// <summary>The card of the editor that is to show the game's picture itself; null where the game has its own window.</summary>
    private static ulong? _card;

    public static void WaitForGame()
    {
        if (Environment.GetEnvironmentVariable(FilmWire.Variable) is { Length: > 0 } film)
        {
            // Nobody plays it or looks into it. The programs that a game starts are not filmed.
            Environment.SetEnvironmentVariable(FilmWire.Variable, null);
            FilmRun.WaitForGame(FilmWire.Read(film));
            return;
        }
        _wish = PlayWire.WishOf(Environment.GetEnvironmentVariable(Wish));
        Environment.SetEnvironmentVariable(Wish, null);
        // The programs a game starts are not looked into.
        _live = Environment.GetEnvironmentVariable(LiveWire.Variable);
        Environment.SetEnvironmentVariable(LiveWire.Variable, null);
        _card = ulong.TryParse(Environment.GetEnvironmentVariable(LiveWire.CardVariable), CultureInfo.InvariantCulture, out var card) ? card : null;
        Environment.SetEnvironmentVariable(LiveWire.CardVariable, null);
        Core.Diagnostics.Live.IsExpected = _live is not null;
        GameApplication.Opened += LookInto;
        GameApplicationOptions.Starting += Join;
    }

    private static void LookInto(GameApplication game)
    {
        GameApplication.Opened -= LookInto;
        if (_live is { } pipe) LiveHost.Join(game, pipe, isShownThere: _card is not null);
    }

    private static void Join(GameApplicationOptions options)
    {
        // Once: a program may make another application after its game.
        GameApplicationOptions.Starting -= Join;
        if (_live is not null && _card is { } card) (options.StartsUnseen, options.Card) = (true, card);
        // One an editor started has it already, and a capture shows what is saved.
        if (options.Supervised || options.CapturePath is not null || options.ProjectRoot is not { } project) return;
        NamedPipeClientStream? pipe = null;
        try
        {
            var name = PlayWire.PipeOf(project);
            // Asked without an exception and without a wait, as most games are started with no editor open.
            if (!Mutex.TryOpenExisting(name, out var open))
            {
                Log.Dev("No editor has this project open. The game runs on its own.");
                return;
            }
            open.Dispose();
            pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            pipe.Connect(DoorTime);
            if (Ask(pipe) is not { } welcome)
            {
                Log.Warning("The editor is busy or already runs a game of this project. This game runs on its own.");
                return;
            }
            options.MainScene = welcome.Scene ?? options.MainScene;
            options.OverlayRoot = welcome.Overlay ?? options.OverlayRoot;
            if (StartPlace.TryParse(welcome.At, out var place)) options.StartPlace = place;
            (options.Supervisor, pipe, _live) = (pipe, null, welcome.Live);
            Core.Diagnostics.Live.IsExpected = _live is not null;
            Log.Info("The game is connected to the editor that has this project open.");
        }
        catch (UnauthorizedAccessException)
        {
            Log.Warning("Access to the editor that has this project open was denied. Start the IDE and the editor as the same user, both with or both without administrator rights. The game runs on its own.");
        }
        catch (Exception failure) when (failure is IOException or TimeoutException or OperationCanceledException or InvalidOperationException)
        {
            Log.Warning($"The editor that has this project open does not respond. The game runs on its own: {failure.Message}");
        }
        finally
        {
            pipe?.Dispose();
        }
    }

    private static PlayWelcome? Ask(Stream editor)
    {
        using var limit = new CancellationTokenSource(DoorTime);
        PlayWire.SendAsync(editor, PlayWire.Write(new PlayHello(Environment.ProcessId, Debugger.IsAttached, _wish)), limit.Token).GetAwaiter().GetResult();
        if (PlayWire.ReadLineAsync(editor, limit.Token).GetAwaiter().GetResult() is null) return null;
        limit.CancelAfter(WelcomeTime);
        return PlayWire.ReadWelcome(PlayWire.ReadLineAsync(editor, limit.Token).GetAwaiter().GetResult());
    }
}
