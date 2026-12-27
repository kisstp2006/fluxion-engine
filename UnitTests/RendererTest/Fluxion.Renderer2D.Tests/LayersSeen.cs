// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Application;
using Fluxion.Core.Graphics;
using Fluxion.Core.World;
using Fluxion.Renderer2D;

/// <summary>A camera draws the pictures, tiles and labels of the layers it sees, and what a tool finds under the pointer are those
/// alone.</summary>
static class LayersSeen
{
    private const uint First = 1, Second = 2, Third = 4;
    private const float Side = 40;

    public static void Run(GameApplication application, Action<bool, string> check)
    {
        var graphics = application.Graphics!;
        var library = application.Plugins.Service<Graphics2D>();
        var world = application.State!.World;
        var camera = world.Spawn(Transform2D.At(0, 0), new Camera2D());
        // Beside each other: a picture, a map of one tile, and a label.
        var picture = world.Spawn(Transform2D.At(-100, 0), new Sprite2D { Width = Side, Height = Side, Tint = Color.Red });
        var set = library.AddTileSet("layers.tileset", $$"""{ "fluxion_tileset": 1, "tile_size": [{{Side}}, {{Side}}], "sources": [{ "id": 0 }] }""");
        var map = world.Spawn(Transform2D.At(-Side / 2, -Side / 2), TileMap2D.Of(set) with { Tint = Color.Red });
        map.SetTile(0, 0, TileCell.At(0, 0, 0));
        var label = world.Spawn(Transform2D.At(80, -Side), new Text2D { Size = Side * 2, Color = Color.Red });
        label.SetText("MMM");

        // Whether anything red is in the square around a place of the world.
        bool IsSeen(float x)
        {
            var pixels = graphics.ReadPixels();
            var zoom = world.Module<Scene2D>().View.ZoomX;
            var (left, top) = ((int)(graphics.Width / 2 + (x - Side / 2) * zoom), (int)(graphics.Height / 2 - Side / 2 * zoom));
            for (var line = top; line < top + (int)(Side * zoom); line++)
                for (var column = left; column < left + (int)(Side * zoom); column++)
                    if (pixels[(line * (int)graphics.Width + column) * 4] > 200) return true;
            return false;
        }
        (bool Picture, bool Map, bool Label) Seen(uint mask)
        {
            camera.Get<Camera2D>().Value.CullMask = mask;
            application.RunFrame();
            return (IsSeen(-100), IsSeen(0), IsSeen(100));
        }
        Entity Found(float x)
        {
            var scene = world.Module<Scene2D>();
            var view = scene.View;
            return library.Picker.PickAt(world, view, new Vector2(scene.Width / 2f + x * view.ZoomX, scene.Height / 2f));
        }

        check(Seen(uint.MaxValue) == (true, true, true), "a camera sees all layers at first, and all things are on the first");
        check(Seen(First) == (true, true, true) && Seen(Second) == (false, false, false), "one that sees another layer alone sees none of them");
        picture.Get<Sprite2D>().Value.RenderLayers = Second;
        map.Get<TileMap2D>().Value.RenderLayers = Third;
        label.Get<Text2D>().Value.RenderLayers = Second | Third;
        check(Seen(First) == (false, false, false), "a thing on other layers is not on the first any more");
        check(Seen(Second) == (true, false, true), "each is seen by a camera that sees one of its layers");
        check(Found(-100) == picture && Found(0).IsNone && Found(100) == label, "and only what is seen is found under the pointer");
        check(Seen(Third) == (false, true, true) && Found(-100).IsNone && Found(0) == map, "the same for tiles");
        foreach (var made in (Entity[])[camera, picture, map, label]) made.Despawn();
    }
}
