// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>A box of the 2D world, turned with what is in it: a corner of it, and the ways to the next two.</summary>
public readonly record struct Box2D(Vector2 Corner, Vector2 Across, Vector2 Down)
{
    public Vector2 Middle => Corner + (Across + Down) / 2;

    /// <summary>The box's four corners, in turn round it.</summary>
    public (Vector2 First, Vector2 Second, Vector2 Third, Vector2 Fourth) Corners => (Corner, Corner + Across, Corner + Across + Down, Corner + Down);

    /// <summary>The upright box round it: its lowest and its highest corner.</summary>
    public (Vector2 Low, Vector2 High) Upright
    {
        get
        {
            var (first, second, third, fourth) = Corners;
            return (Vector2.Min(Vector2.Min(first, second), Vector2.Min(third, fourth)), Vector2.Max(Vector2.Max(first, second), Vector2.Max(third, fourth)));
        }
    }

    /// <summary>Where <paramref name="point"/> is in it, from nought to one across and down; none outside it, or in a box
    /// with no inside.</summary>
    public Vector2? Inside(Vector2 point)
    {
        var area = Across.X * Down.Y - Across.Y * Down.X;
        if (area == 0) return null;
        var from = point - Corner;
        var at = new Vector2(from.X * Down.Y - from.Y * Down.X, Across.X * from.Y - Across.Y * from.X) / area;
        return at is { X: >= 0 and <= 1, Y: >= 0 and <= 1 } ? at : null;
    }
}

/// <summary>Says what is under a point of a 2D world's picture and where things are on it, for a tool or a game that lets
/// its player point: sprites, tile maps and labels, in the order they are drawn in.</summary>
public sealed class Picker2D
{
    private readonly Graphics2D _library;
    private readonly LaidText _laid = new();
    private readonly List<(UInt128 Rank, int Order, Entity Entity)> _met = [];

    internal Picker2D(Graphics2D library) => _library = library;

    /// <summary>What is drawn at <paramref name="pixel"/> of the picture <paramref name="view"/> makes of
    /// <paramref name="world"/>, the topmost first, into <paramref name="found"/>. A pixel that is clear in a sprite's or a
    /// tile's picture does not count; a label counts as a whole. What is hidden, on none of the view's layers, or in a separate 2D world, is left
    /// out.</summary>
    public void PickAt(GameWorld world, in View2D view, Vector2 pixel, List<Entity> found)
    {
        ArgumentNullException.ThrowIfNull(world);
        found.Clear();
        _met.Clear();
        var point = view.ToWorld(pixel);
        var transforms = world.ModuleOrAdd<Transforms2D>();
        var separate = SpriteRenderer.HasSeparateWorlds(world);
        PickSprites(world, transforms, point, view.CullMask);
        PickTiles(world, transforms, point, view.CullMask);
        PickTexts(world, transforms, point, view.CullMask);
        // Of two of one rank, the one drawn later lies on top.
        _met.Sort(static (one, other) => (other.Rank, other.Order).CompareTo((one.Rank, one.Order)));
        foreach (var (_, _, entity) in _met)
            if (!separate || World2DOwnership.Of(entity).IsNone) found.Add(entity);
    }

    /// <summary>The topmost thing at <paramref name="pixel"/>, or none.</summary>
    public Entity PickAt(GameWorld world, in View2D view, Vector2 pixel)
    {
        var found = new List<Entity>();
        PickAt(world, view, pixel, found);
        return found.Count > 0 ? found[0] : Entity.None;
    }

    /// <summary>The box <paramref name="entity"/>'s own sprite, tiles or label are drawn in, in the world; none where it
    /// draws nothing. What is hidden has one all the same.</summary>
    public Box2D? BoundsOf(Entity entity)
    {
        if (!entity.IsAlive || !entity.TryGet<Transform2D>(out var local)) return null;
        var world = entity.World;
        if (!world.ModuleOrAdd<Transforms2D>().TryResolve(entity.Id, local.Value, world.Time.Alpha, out var placed)) return null;
        if (entity.TryGet<Sprite2D>(out var sprite))
            return BoxOf(sprite.Value, entity.TryGet<ViewTexture>(out var view) ? ShownBy(world.EntityOf(view.Value.View)) ?? sprite.Value.Texture : sprite.Value.Texture, placed);
        if (entity.TryGet<TileMap2D>(out var map)) return BoxOf(world, entity.Id, map.Value, placed);
        if (entity.TryGet<Text2D>(out var label)) return BoxOf(world, entity.Id, label.Value, placed);
        return null;
    }

    private void Meet(GameWorld world, EntityId entity, UInt128 rank) => _met.Add((rank, _met.Count, world.EntityOf(entity)));

    private void PickSprites(GameWorld world, Transforms2D transforms, Vector2 point, uint layers)
    {
        var textures = _library.Textures;
        foreach (var chunk in world.Entities.Query<Transform2D, Sprite2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var sprites = chunk.Column<Sprite2D>(1);
            var views = chunk.Optional<ViewTexture>();
            var entities = chunk.Entities;
            for (var row = 0; row < sprites.Length; row++)
            {
                ref readonly var sprite = ref sprites[row];
                if (!sprite.Visible || sprite.Tint.A <= 0 || (sprite.RenderLayers & layers) == 0) continue;
                if (!transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed)) continue;
                var shown = views.IsEmpty ? sprite.Texture : ShownBy(world.EntityOf(views[row].View)) ?? sprite.Texture;
                if (BoxOf(sprite, shown, placed).Inside(point) is not { } at) continue;
                // What a view draws changes with each frame: all of it counts.
                if (textures.IsClearAt(shown, On(sprite.ShownRegion, at))) continue;
                Meet(world, entities[row], SpriteRenderer.RankOf(sprite.SortLayer, sprite.SortOrder, sprite.Blend, shown.Index));
            }
        }
    }

    private void PickTiles(GameWorld world, Transforms2D transforms, Vector2 point, uint layers)
    {
        if (!world.TryGetModule<TileMaps>(out var maps)) return;
        foreach (var chunk in world.Entities.Query<Transform2D, TileMap2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var tileMaps = chunk.Column<TileMap2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < tileMaps.Length; row++)
            {
                ref readonly var map = ref tileMaps[row];
                if (!map.Visible || map.Tint.A <= 0 || (map.RenderLayers & layers) == 0) continue;
                if (!transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed)) continue;
                var set = _library.Resources.Get(map.TileSet);
                if (placed.ScaleX == 0 || placed.ScaleY == 0) continue;
                var cells = placed.Unapply(point.X, point.Y) / SizeOf(set);
                var (column, line) = ((int)MathF.Floor(cells.X), (int)MathF.Floor(cells.Y));
                var (chunkX, chunkY) = (column >> TileShift, line >> TileShift);
                if (maps.ChunkAt(entities[row], chunkX, chunkY) is not { } tiles) continue;
                var cell = tiles.Cells[(line - chunkY * TileChunk.Side) * TileChunk.Side + column - chunkX * TileChunk.Side];
                if (cell.IsEmpty) continue;
                var sheet = set?.SheetOf(_library.Textures, cell.Source) ?? default;
                if (!sheet.Texture.IsNone)
                {
                    var (region, turned) = cell.DrawnFrom(sheet.RegionOf(cell));
                    var at = new Vector2(cells.X - column, cells.Y - line);
                    // A turned tile's quad begins at the cell's lower left and goes up first, then right.
                    if (turned) at = new Vector2(1 - at.Y, at.X);
                    if (_library.Textures.IsClearAt(sheet.Texture, On(region, at))) continue;
                }
                Meet(world, entities[row], SpriteRenderer.RankOf(map.SortLayer, map.SortOrder, SpriteBlend.Alpha, sheet.Texture.Index));
            }
        }
    }

    private void PickTexts(GameWorld world, Transforms2D transforms, Vector2 point, uint layers)
    {
        foreach (var chunk in world.Entities.Query<Transform2D, Text2D>())
        {
            var places = chunk.Column<Transform2D>(0);
            var labels = chunk.Column<Text2D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < labels.Length; row++)
            {
                ref readonly var label = ref labels[row];
                if (!label.Visible || label.Color.A <= 0 || (label.RenderLayers & layers) == 0) continue;
                if (!transforms.TryResolve(entities[row], places[row], world.Time.Alpha, out var placed)) continue;
                if (BoxOf(world, entities[row], label, placed) is not { } box || box.Inside(point) is null) continue;
                var font = label.Font.IsNone ? _library.Fonts.Default.Index : label.Font.Index;
                Meet(world, entities[row], SpriteRenderer.RankOf(label.SortLayer, label.SortOrder, SpriteBlend.Alpha, font));
            }
        }
    }

    /// <summary>A tile chunk's side as a shift.</summary>
    private const int TileShift = 4;

    /// <summary>A point of a quad, from nought to one across and down, on the picture its region shows.</summary>
    private static Vector2 On(in Region region, Vector2 at) =>
        new(region.U0 + (region.U1 - region.U0) * at.X, region.V0 + (region.V1 - region.V0) * at.Y);

    /// <summary>The picture a view draws, as sprites show it.</summary>
    private TextureId? ShownBy(Entity view) => _library.Renderer?.ViewTextureOf?.Invoke(view);

    private Box2D BoxOf(in Sprite2D sprite, TextureId shown, in Transform2D placed)
    {
        var (width, height) = _library.Textures.SizeOf(shown);
        var size = sprite.SizeOn(width, height);
        return BoxOf(placed, new Vector2(-sprite.PivotX, -sprite.PivotY) * size, size);
    }

    private Box2D? BoxOf(GameWorld world, EntityId entity, in TileMap2D map, in Transform2D placed)
    {
        if (!world.TryGetModule<TileMaps>(out var maps) || maps.UsedCells(entity) is not { } used) return null;
        var tile = SizeOf(_library.Resources.Get(map.TileSet));
        return BoxOf(placed, new Vector2(used.X, used.Y) * tile, new Vector2(used.Width, used.Height) * tile);
    }

    private Box2D? BoxOf(GameWorld world, EntityId entity, in Text2D label, in Transform2D placed)
    {
        if (!world.TryGetModule<Texts2D>(out var texts) || texts.Of(entity) is not { IsEmpty: false } text) return null;
        if (_library.Fonts.FaceOf(label.Font) is not { } face) return null;
        _laid.Make(face, label, text);
        if (_laid.Glyphs.Count == 0) return null;
        var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
        foreach (var glyph in _laid.Glyphs)
        {
            low = Vector2.Min(low, new Vector2(glyph.X, glyph.Y));
            high = Vector2.Max(high, new Vector2(glyph.X + glyph.Width, glyph.Y + glyph.Height));
        }
        return BoxOf(placed, low, high - low);
    }

    private static Vector2 SizeOf(TileSet? set) => new(set?.TileWidth ?? TileSet.DefaultTileSize, set?.TileHeight ?? TileSet.DefaultTileSize);

    /// <summary>A box of what <paramref name="placed"/> places, from its corner <paramref name="from"/>.</summary>
    private static Box2D BoxOf(in Transform2D placed, Vector2 from, Vector2 size)
    {
        var (sine, cosine) = MathF.SinCos(placed.Rotation);
        var across = new Vector2(cosine, sine) * placed.ScaleX;
        var down = new Vector2(-sine, cosine) * placed.ScaleY;
        return new Box2D(new Vector2(placed.X, placed.Y) + across * from.X + down * from.Y, across * size.X, down * size.Y);
    }
}
