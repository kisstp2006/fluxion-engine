// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using Fluxion.Core.Diagnostics;
using ImmediateTour;

namespace Fluxion.Samples.Tests;

/// <summary>The tour of the immediate interface: every page is opened and used with the pointer, where its things are at 1280x720.</summary>
[Plays("immediate-tour", nameof(ImmediateTour))]
internal static class ImmediateTourPlay
{
    private const double TipSeconds = 0.5;
    private static readonly Vector2 FirstInList = new(100, 26), NextInList = new(0, 24);

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        var (errors, warnings) = (Log.ErrorCount, Log.WarningCount);
        using var game = new PlayedGame(options);
        game.Start();
        var tour = game.State!.World.FindScript<TourWindow>()!;

        Open<FirstWindowPage>();
        Click(317, 175);
        Click(317, 175);
        Check.True(Value<int>("_coins") == 2, "two coins are taken");
        Drag(new(380, 94), new(760, 134));
        game.Picture(pictures, "immediate-window");
        Click(801, 215);
        Check.True(Value<int>("_coins") == 0, "the window was dragged away, and gives them back where it is now");

        // The wheel over the list moves nothing: were the whole window scrolled, the next page would not be where it is clicked.
        Point(FirstInList);
        Gui.Gui.GetIO().AddMouseWheelEvent(0, -5);
        game.Frames(20);

        Open<StatePage>();
        Click(800, 54);
        Gui.Gui.GetIO().AddInputCharacters(" Red");
        game.Frames(2);
        Click(257, 144);
        Drag(new(515, 114), new(900, 114));
        Check.True(Value<string>("_name") == "Robin Red" && Value<bool>("_canFly") && Value<float>("_speed") > 9, "what is typed, ticked and slid is in the page's fields");
        Click(580, 84);
        game.Picture(pictures, "immediate-choice");
        Click(400, 142);
        Check.True(Value<int>("_animal") == 1, "the owl is chosen");
        game.Frames(3);
        game.Picture(pictures, "immediate-state");
        Click(327, 257);
        Check.True(Value<string>("_name") == "Robin" && Value<float>("_speed") > 9, "of two buttons with one name the second is the name's");
        Click(269, 257);
        Check.True(Value<float>("_speed") == 4, "and the first the speed's");

        Open<PlacingPage>();
        Click(422, 84);
        Click(771, 145);
        Click(273, 237);
        Check.True(Value<int>("_level") == 2 && Value<bool>("_fullScreen") && Value<int>("_volume") == 6, "a line, a column and a group each hear their click");
        game.Picture(pictures, "immediate-placing");

        Open<TablePage>();
        Click(300, 100);
        Check.True(Value<object>("_chosen").ToString()!.Contains("Owl"), "a row of the table is chosen");
        Click(300, 247);
        Check.True(Value<object>("_chosen").ToString()!.Contains("Beetle"), "and a leaf of the tree");
        game.Frames(3);
        game.Picture(pictures, "immediate-table");

        Open<MenusPage>();
        Click(270, 54);
        game.Picture(pictures, "immediate-menu");
        Click(290, 110);
        Check.True(Value<List<string>>("_basket").SequenceEqual(["Apple", "Plum", "Pear"]), "the menu puts a pear into the basket");
        Point(new(312, 178));
        // The interface goes by the clock, and a tip waits for a hand at rest.
        for (var rest = Stopwatch.StartNew(); rest.Elapsed.TotalSeconds < TipSeconds;) game.RunFrame();
        game.Picture(pictures, "immediate-tip");
        Click(312, 178);
        game.Frames(2);
        game.Picture(pictures, "immediate-popup");
        Click(335, 224);
        Check.True(Value<List<string>>("_basket").Count == 0, "the popup empties it, once it is told yes");

        Open<DrawingPage>();
        Drag(new(430, 54), new(700, 54));
        Check.True(Value<float>("_waves") > 3, "there are more waves");
        game.Picture(pictures, "immediate-drawing");

        Check.True(game.Errors.MessageCount == 0 && (Log.ErrorCount, Log.WarningCount) == (errors, warnings), "nothing complained");

        void Open<TPage>() where TPage : IPage
        {
            var at = tour.Pages.TakeWhile(page => page is not TPage).Count();
            Point(FirstInList + at * NextInList);
            Press(true);
            Press(false);
            game.Frames(2);
            var name = typeof(TPage).Name;
            Check.True(tour.Page is TPage && tour.Code.Contains($"class {name} : IPage") && tour.Code.TrimEnd().EndsWith('}'), $"{name} is open, with its whole file below it");
        }

        T Value<T>(string field) => (T)tour.Page.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tour.Page)!;

        void Click(float x, float y)
        {
            Point(new(x, y));
            Press(true);
            Press(false);
        }

        void Drag(Vector2 from, Vector2 to)
        {
            Point(from);
            Press(true);
            Point(Vector2.Lerp(from, to, 0.5f));
            Point(to);
            Press(false);
        }

        // A game without a window hands no mouse to the interface, so it is told of it here.
        void Point(Vector2 at)
        {
            Gui.Gui.GetIO().AddMousePosEvent(at.X, at.Y);
            game.RunFrame();
        }

        void Press(bool isDown)
        {
            Gui.Gui.GetIO().AddMouseButtonEvent(0, isDown);
            game.RunFrame();
        }
    }
}
