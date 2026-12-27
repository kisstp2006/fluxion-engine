// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Cards;
using Fluxion.Core.Input;
using Fluxion.Core.Project;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Samples.Tests;

// The memory game is made from its template and played to its end: with the mouse, the keys and a gamepad, each alone. The gallery of
// materials is gone through. A folder as the first argument gets pictures of them; without one nothing is drawn, which is quicker.
var pictures = args is [var into, ..] ? Directory.CreateDirectory(into).FullName : null;
var work = Directory.CreateTempSubdirectory("fluxion-samples-");
try
{
    var options = Made("Cards", "cards");
    Play(options);
    using var later = new PlayedGame(options);
    later.Start();
    Check.True(later.State!.World.FindScript<Board>()!.Best.Entity.UiText() == "Best: 8", "the best is known when the game is started again");
    GalleryTour.Run(Made("Gallery", "materials"), pictures);
}
finally { work.Delete(recursive: true); }
Console.WriteLine($"Passed {Check.Count} checks.");

GameApplicationOptions Made(string name, string starter)
{
    var plan = ProjectTemplate.Plan(new ProjectCatalog(ProjectCatalog.FindEngine()), Path.Combine(work.FullName, name), name, starter, projectName: name);
    plan.Create();
    return new()
    {
        Backend = Backend.None, ProjectRoot = plan.Folder, UserRoot = Path.Combine(work.FullName, "user " + name),
        GraphicsBackend = pictures is null ? Fluxion.Rhi.Backend.None : Fluxion.Rhi.Backend.Auto,
        CapturePath = pictures is null ? null : Path.Combine(work.FullName, "last.png"), FixedFrameSeconds = 1f / 60, ShowConsole = false,
    };
}

void Play(GameApplicationOptions options)
{
    using var game = new PlayedGame(options);
    game.Start();
    var board = game.State!.World.FindScript<Board>()!;
    var cards = game.State.World.AllScripts<Card>();
    Check.True(cards.Count == 16 && cards.GroupBy(card => card.Face).All(pair => pair.Count() == 2) && cards.All(card => !card.IsOpen), "sixteen cards lie face down, two of each face");
    game.Picture(pictures, "start");

    // Two that are no pair are turned back, and a third is not turned meanwhile.
    var first = cards[0];
    var other = cards.First(card => card.Face != first.Face);
    var third = cards.First(card => card != first && card != other);
    game.Click(first.Entity);
    game.Frames(20);
    game.Click(other.Entity);
    game.Frames(25);
    game.Click(third.Entity);
    Check.True(first.IsOpen && other.IsOpen && !third.IsOpen, "two are looked at");
    game.Picture(pictures, "looking");
    game.Frames(90);
    Check.True(!first.IsOpen && !other.IsOpen && board.Tries.Entity.UiText() == "Tries: 1", "they are turned back: " + board.Tries.Entity.UiText());

    foreach (var pair in cards.GroupBy(card => card.Face).ToArray())
        foreach (var card in pair)
        {
            game.Click(card.Entity);
            game.Frames(20);
        }
    game.Frames(30);
    Check.True(board.WonPanel.Value.Open && board.Tries.Entity.UiText() == "Tries: 9" && board.Best.Entity.UiText() == "Best: 9", "won with the mouse alone: " + board.Tries.Entity.UiText());
    game.Picture(pictures, "won");
    game.Click(board.AgainButton.Entity);
    game.Frames(30);
    Check.True(!board.WonPanel.Value.Open && cards.All(card => !card.IsOpen) && board.Tries.Entity.UiText() == "Tries: 0", "it is dealt anew");

    // From card to card by the arrows, chosen with Enter; then the same with a gamepad. The pointer is away from the cards.
    game.Point(new(2, 2));
    foreach (var (name, press) in ((string, Action<Key>)[])[("the keys", game.Press), ("a gamepad", game.PressPad)])
    {
        foreach (var pair in cards.GroupBy(card => card.Face).ToArray())
            foreach (var card in pair)
            {
                game.GoTo(cards, card, press);
                if (pair.Key == cards[5].Face) game.Picture(pictures, name);
                press(Key.Enter);
                game.Frames(20);
            }
        game.Frames(30);
        Check.True(board.WonPanel.Value.Open && board.Best.Entity.UiText() == "Best: 8", $"won with {name} alone: {board.Best.Entity.UiText()}");
        Check.True(board.AgainButton.Entity.UiHasFocus(), "the panel's button is the next to press");
        press(Key.Enter);
        game.Frames(30);
        Check.True(!board.WonPanel.Value.Open && board.Tries.Entity.UiText() == "Tries: 0", "and it starts the next game");
    }

    // Dealing anew while two are looked at: what waited for them does nothing to the new deal.
    first = cards[3];
    other = cards.First(card => card.Face != first.Face);
    game.Click(first.Entity);
    game.Click(other.Entity);
    board.Restart();
    game.Frames(20);
    game.Click(cards[7].Entity);
    game.Frames(120);
    Check.True(cards.Count(card => card.IsOpen) == 1 && cards[7].IsOpen, "one card is open in the new deal");
}
