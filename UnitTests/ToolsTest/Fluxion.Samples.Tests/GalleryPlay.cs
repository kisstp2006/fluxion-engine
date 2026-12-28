// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Spatial;
using Fluxion.Platform;
using Fluxion.Plugins.UI;
using Fluxion.Renderer2D;
using Fluxion.Renderer3D;
using Gallery;

namespace Fluxion.Samples.Tests;

/// <summary>The gallery of materials, gone through with the keys.</summary>
[Plays("materials", nameof(Gallery))]
internal static class GalleryPlay
{
    private const int Across = 5, FramesToArrive = 180;

    public static void Run(GameApplicationOptions options, string? pictures)
    {
        using var game = new PlayedGame(options);
        game.Start();
        var world = game.State!.World;
        var camera = world.FindScript<TourCamera>()!;
        // As they stand: from left to right, the front row first.
        Stand[] stands = [.. world.AllScripts<Stand>().OrderByDescending(stand => MathF.Round(At(stand).Z, 1)).ThenBy(stand => At(stand).X)];
        Check.True(stands.Length % Across == 0 && stands.DistinctBy(stand => stand.Title).Count() == stands.Length, $"{stands.Length} stands in rows of {Across}, each called something else");
        Check.True(stands.All(stand => stand is { About.Length: > 0, Source.Length: > 0 } && !stand.Entity.Get<Material3D>().Value.Material.IsNone), "each says what it is made of and whose it is, and wears a material");
        Check.True(stands.All(stand => Plaque(stand) == stand.Title), "and has its name before it");
        Check.True(Said() == camera.Overview, "all of it is seen to begin with: " + Said());
        var overview = camera.Entity.Get<Transform3D>().Value.Position;

        // Along each row to its end, where it goes no farther, and back.
        game.Press(Key.Right);
        for (var row = 0; row < stands.Length / Across; row++)
        {
            for (var column = 0; column < Across; column++)
            {
                var stand = stands[row * Across + column];
                Check.True(Said() == stand.Title && camera.Source.Entity.UiText() == stand.Source, $"at {stand.Title}: {Said()}");
                game.Press(Key.Right);
            }
            Check.True(Said() == stands[row * Across + Across - 1].Title, "beyond the last of a row there is nothing");
            for (var column = 1; column < Across; column++) game.Press(Key.Left);
            Check.True(Said() == stands[row * Across].Title, "back at the first of the row: " + Said());
            game.Press(Key.Up);
        }
        Check.True(Said() == stands[^Across].Title, "nothing is behind the last row");
        game.Press(Key.S);
        Check.True(Said() == stands[^(2 * Across)].Title, "and down it is the row before: " + Said());

        Check.True(stands.Count(stand => stand.IsSeen) == 1, "one of them knows that it is looked at");
        game.Frames(FramesToArrive);
        game.Picture(pictures, "stand");
        var far = Vector3.Distance(camera.Entity.Get<Transform3D>().Value.Position, At(stands[^(2 * Across)]) + new Vector3(0, camera.Middle, 0));
        Check.True(MathF.Abs(far - camera.Distance) < 0.01f, $"the camera is as far from it as it is told: {far}");
        game.Press(Key.Space);
        game.Frames(FramesToArrive);
        game.Picture(pictures, "gallery");
        Check.True(Said() == camera.Overview && Vector3.Distance(camera.Entity.Get<Transform3D>().Value.Position, overview) < 0.01f, "and all of it is seen again");

        string Said() => camera.Title.Entity.UiText();
    }

    private static string? Plaque(Stand stand)
    {
        foreach (var part in stand.Entity.Children)
            if (part.Has<Text3D>()) return part.Text().ToString();
        return null;
    }

    private static Vector3 At(Stand stand) => stand.Entity.Get<Transform3D>().Value.Position;
}
