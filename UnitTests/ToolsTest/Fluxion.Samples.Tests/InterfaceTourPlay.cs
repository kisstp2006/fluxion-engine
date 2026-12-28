// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using InterfaceTour;

namespace Fluxion.Samples.Tests;

/// <summary>The tour of the interface: each page is gone to and used, with the mouse, the keys and a gamepad.</summary>
[Plays("ui-tour", nameof(InterfaceTour))]
internal static class InterfaceTourPlay
{
    /// <summary>What the menu calls the pages, and the scenes they are.</summary>
    private static readonly (string Name, string Scene)[] Pages =
        [("Boxes", "boxes"), ("Text and pictures", "text"), ("Buttons", "buttons"), ("Fields", "fields"), ("A list", "list"), ("Themes", "themes")];

    /// <summary>The window's least size, which the starter's settings give, and one that many have.</summary>
    private static readonly (uint Width, uint Height)[] Sizes = [(960, 540), (1920, 1080)];

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using (var game = new PlayedGame(options))
        {
            game.Start();
            var window = game.State!.World.FindScript<PageMenu>()!.Entity;
            Boxes(game, window, pictures);
            Text(game, window, pictures);
            Buttons(game, window, pictures);
            Fields(game, window, pictures);
            List(game, window, pictures);
            Themes(game, window, pictures);
            WithoutMouse(game, window, pictures);
        }

        foreach (var (width, height) in Sizes)
        {
            (options.Width, options.Height) = (width, height);
            using var game = new PlayedGame(options);
            game.Start();
            var window = game.State!.World.FindScript<PageMenu>()!.Entity;
            foreach (var (name, _) in Pages)
            {
                var page = Open(game, window, name);
                Check.True(Leaves(page).All(control => IsWithin(control, width, height)), $"nothing of \"{name}\" is cut off at {width}x{height}");
                game.Picture(pictures, $"{width} {name}");
            }
        }

        (options.Width, options.Height) = (null, null);
        foreach (var (name, scene) in Pages)
        {
            options.MainScene = $"res://scenes/pages/{scene}.json";
            using var game = new PlayedGame(options);
            game.Start();
            Check.True(game.State!.World.Tree.Find("Notes") is { IsNone: false } notes && game.State.World.EntityOf(notes).TryGetUiRect(out _), $"\"{name}\" opens alone");
        }
        options.MainScene = null;
    }

    private static void Boxes(PlayedGame game, Entity window, string? pictures)
    {
        Check.True(OpenPages(window) == "Boxes", "the first page is open, and no other: " + OpenPages(window));
        game.Picture(pictures, "Boxes");
        var page = window.FindByName("Boxes page");
        var (one, two) = (WidthOf(page.FindByName("First share")), WidthOf(page.FindByName("Second share")));
        Check.True(MathF.Abs(WidthOf(page.FindByName("Fixed")) - 160) < 1 && MathF.Abs(two - 2 * one) < 2, $"a fixed box has its width, and one of weight 2 is twice as wide: {one} and {two}");
    }

    private static void Text(PlayedGame game, Entity window, string? pictures)
    {
        var page = Open(game, window, "Text and pictures");
        game.Picture(pictures, "Text and pictures");
        Check.True(page.FindByName("Fill").FindByName("Picture").TryGetUiRect(out _) && WidthOf(page.FindByName("Cover").FindByName("Frame")) > 0, "the pictures are shown");
    }

    private static void Buttons(PlayedGame game, Entity window, string? pictures)
    {
        var page = Open(game, window, "Buttons");
        var picture = page.FindByName("Picture");
        game.Picture(pictures, "Buttons");
        game.Click(page.FindByName("Hide"));
        Check.True(!picture.Enabled, "the picture is hidden by a click");
        game.Click(page.FindByName("Disabled"));
        Check.True(!picture.Enabled && !page.FindByName("Disabled").UiHasFocus(), "the disabled button does nothing");
        game.Click(page.FindByName("Show"));
        Check.True(picture.Enabled, "and shown again");
    }

    private static void Fields(PlayedGame game, Entity window, string? pictures)
    {
        var page = Open(game, window, "Fields");
        var fields = page.GetScript<Fields>()!;
        game.Click(fields.Words.Entity);
        Type(game, "!");
        Check.True(fields.Shown.Entity.UiText().Contains('!') && fields.Shown.Entity.UiText() == fields.Words.Entity.UiText(), "the label shows what is typed: " + fields.Shown.Entity.UiText());
        game.Click(fields.Capitals.Entity);
        Check.True(fields.Shown.Entity.UiText() == fields.Words.Entity.UiText().ToUpper(), "in capital letters: " + fields.Shown.Entity.UiText());
        game.Click(page.FindByName("Slider"));
        Check.True(fields.Bar.Value.Value == 50, "the bar goes where the slider is clicked: " + fields.Bar.Value.Value);
        game.Press(Key.Right);
        Check.True(fields.Bar.Value.Value == 55, "and a step on by the right arrow: " + fields.Bar.Value.Value);
        game.Picture(pictures, "Fields");
    }

    private static void List(PlayedGame game, Entity window, string? pictures)
    {
        var page = Open(game, window, "A list");
        var list = page.GetScript<ShoppingList>()!;
        var count = list.Rows.Children.Count;
        game.Click(page.FindByName("Add"));
        Check.True(list.Rows.Children.Count == count, "a row without a text is not added");
        foreach (var (text, add) in ((string, Action)[])[("Honey", () => game.Click(page.FindByName("Add"))), ("Rice", () => game.Press(Key.Enter))])
        {
            game.Click(list.NewItem.Entity);
            Type(game, text);
            add();
            game.Frames(2);
            Check.True(list.Rows.Children.Count == ++count && list.Rows.Children[0].UiText() == text && list.NewItem.Entity.UiText() == "", $"{list.Rows.Children[0].UiText()} is at the top, and the field empty");
        }
        game.Picture(pictures, "A list");
        game.Click(list.Rows.Children[1].FindByName("Remove"));
        game.Frames(2);
        Check.True(list.Rows.Children.Count == count - 1 && list.Rows.Children[1].UiText() == "Apples", "its button takes a row away");
        list.Rows.Children[3].TryGetUiRect(out var before);
        // On the row beside its button, which would keep the wheel to itself.
        game.Point(new(before.X + before.Z / 2, before.Y + before.W / 2));
        game.Wheel(-1);
        game.Frames(3);
        list.Rows.Children[3].TryGetUiRect(out var after);
        Check.True(after.Y < before.Y - 20, $"the wheel scrolls the rows, from {before.Y} to {after.Y}");
    }

    private static void Themes(PlayedGame game, Entity window, string? pictures)
    {
        var page = Open(game, window, "Themes");
        var themes = page.GetScript<ThemeSwitch>()!;
        game.Click(page.FindByName("Dark"));
        game.Frames(20);
        game.Picture(pictures, "Themes");
        Check.True(ThemeOf(game, window) == themes.Dark.ToString(), "the whole window has the dark theme");
        foreach (var name in (string[])["Fields", "A list", "Text and pictures"])
        {
            Open(game, window, name);
            game.Picture(pictures, "dark " + name);
        }
        Open(game, window, "Themes");
        game.Click(page.FindByName("Dark"));
        Check.True(ThemeOf(game, window) == themes.Light.ToString(), "and the light one again");
    }

    /// <summary>From the menu into a page and back, by the arrows and Enter, and by a gamepad.</summary>
    private static void WithoutMouse(PlayedGame game, Entity window, string? pictures)
    {
        foreach (var (name, press) in ((string, Action<Key>)[])[("the keys", game.Press), ("a gamepad", game.PressPad)])
        {
            Open(game, window, "Boxes");
            game.Point(new(2, 2));
            press(Key.Down);
            press(Key.Down);
            press(Key.Enter);
            game.Frames(2);
            Check.True(OpenPages(window) == "Buttons", $"a page is opened with {name}: {OpenPages(window)}");
            var page = window.FindByName("Buttons page");
            press(Key.Right);
            Check.True(page.FindByName("Show").UiHasFocus() || page.FindByName("Hide").UiHasFocus(), "the right arrow goes on into the page");
            if (page.FindByName("Show").UiHasFocus()) press(Key.Down);
            press(Key.Enter);
            Check.True(!page.FindByName("Picture").Enabled, $"its button is pressed with {name}");
            game.Picture(pictures, name);
            press(Key.Up);
            press(Key.Enter);
            Check.True(page.FindByName("Picture").Enabled, "and the one above it");
            press(Key.Left);
            Check.True(FocusIsIn(window.FindByName("Menu")), "the left arrow goes back to the menu");
        }
    }

    /// <summary>Opens a page by its button of the menu.</summary>
    private static Entity Open(PlayedGame game, Entity window, string name)
    {
        game.Click(window.FindByName("Menu").FindByName(name));
        game.Frames(3);
        Check.True(OpenPages(window) == name, $"\"{name}\" is open: {OpenPages(window)}");
        return window.FindByName(name + " page");
    }

    /// <summary>The pages that are open. Where the mark of a page's button is wrong, it says so.</summary>
    private static string OpenPages(Entity window)
    {
        var open = new List<string>();
        foreach (var (name, _) in Pages)
        {
            var isOpen = window.FindByName(name + " page").Enabled;
            var isMarked = window.FindByName("Menu").FindByName(name).Get<Button>().Value.Checked;
            if (isOpen != isMarked) open.Add(name + " with a wrong mark");
            else if (isOpen) open.Add(name);
        }
        return string.Join(", ", open);
    }

    private static void Type(PlayedGame game, string text)
    {
        foreach (var letter in text)
        {
            game.Send(new Event { Kind = EventKind.Char, Character = new CharData { Codepoint = letter } });
            game.RunFrame();
        }
        game.Frames(2);
    }

    /// <summary>The theme that the window itself names, as a scene that is saved says it.</summary>
    private static string ThemeOf(PlayedGame game, Entity window)
    {
        game.State!.SaveScene("user://themed.json");
        using var saved = System.Text.Json.JsonDocument.Parse(game.Files.ReadBytes("user://themed.json"));
        return saved.RootElement.GetProperty("entities").EnumerateArray().First(entity => entity.GetProperty("name").GetString() == window.Name)
            .GetProperty("Control").GetProperty("theme").GetString()!;
    }

    private static float WidthOf(Entity control) => control.TryGetUiRect(out var box) ? box.Z : 0;

    private static bool FocusIsIn(Entity control)
    {
        foreach (var child in control.Children)
            if (child.UiHasFocus()) return true;
        return false;
    }

    /// <summary>The controls that have no others in them, but for those that are scrolled and cut on purpose.</summary>
    private static IEnumerable<Entity> Leaves(Entity control)
    {
        if (control.Has<ScrollContainer>() || control.Get<Control>().Value.Clip || control.Children.Count == 0) return [control];
        var found = new List<Entity>();
        foreach (var child in control.Children) found.AddRange(Leaves(child));
        return found;
    }

    /// <summary>Whether a control is in the window, and in the panel it stands in.</summary>
    private static bool IsWithin(Entity control, uint width, uint height)
    {
        if (!control.TryGetUiRect(out var box)) return false;
        var (left, top, right, bottom) = (0f, 0f, (float)width, (float)height);
        for (var around = control.Parent; !around.IsNone; around = around.Parent)
            if (around.Name == "Example" && around.TryGetUiRect(out var panel)) (left, top, right, bottom) = (panel.X, panel.Y, panel.X + panel.Z, panel.Y + panel.W);
        var isWithin = box.X >= left && box.Y >= top && box.X + box.Z <= right && box.Y + box.W <= bottom;
        if (!isWithin) Console.WriteLine($"{control.Name}: {box} is not within {left}, {top} to {right}, {bottom}");
        return isWithin;
    }
}
