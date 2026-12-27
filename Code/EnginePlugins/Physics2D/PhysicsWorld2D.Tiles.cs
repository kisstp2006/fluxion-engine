// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Resources;
using Fluxion.Ecs;
using Fluxion.Physics;
using Fluxion.Renderer2D;
using PhysicsFilter = Fluxion.Physics.Filter;

namespace Fluxion.Plugins.Physics2D;

/// <summary>The tile maps' side of the physics: each chunk with solid tiles is one static body at its map's place,
/// the tiles its set calls full merged into as few boxes as they make and each tile with a shape of its own one
/// polygon, turned as its cell is. Made again when a cell of the chunk, the map's set or settings, or its place
/// change; a shape names its map, so a ray or a contact with the tiles comes back as the map.</summary>
public sealed partial class PhysicsWorld2D
{
    private readonly record struct TileSettings(Handle<TileSet> Tiles, uint TilesRevision, uint CollisionLayer, uint CollisionMask, float Friction, float Bounce);

    private struct TileBody
    {
        /// <summary>None for a chunk with nothing solid in it.</summary>
        public Body Body;
        public EntityId Map;
        public uint Revision;
        public TileSettings Settings;
        public Pose Placed;
        public uint Seen;
    }

    private readonly Dictionary<TileChunk, TileBody> _tileBodies = [];
    private readonly Dictionary<Body, EntityId> _tileMapOfBody = [];
    private readonly List<TileChunk> _staleTiles = [];
    private TileMaps? _tileMaps;

    /// <summary>The bodies the tile maps' solid tiles make: what the debug views draw beside the colliders.</summary>
    internal Dictionary<Body, EntityId>.KeyCollection TileBodies => _tileMapOfBody.Keys;

    private void SyncTiles()
    {
        if (_tileMaps is null && World.TryGetModule<TileMaps>(out var found)) _tileMaps = found;
        if (_tileMaps is { } maps)
            foreach (var map in maps.Maps)
            {
                ref var held = ref _entities.Find<TileMap2D>(map);
                if (Unsafe.IsNullRef(ref held)) continue;
                ref var local = ref _entities.Find<Transform2D>(map, _transformId);
                if (Unsafe.IsNullRef(ref local) || !TryPlace(map, local, out var at)) continue;
                var tiles = Drawings?.Resources.Get(held.TileSet);
                var settings = new TileSettings(held.TileSet, tiles?.Revision ?? 0, held.CollisionLayer, held.CollisionMask, held.Friction, held.Bounce);
                foreach (var chunk in maps.ChunksOf(map))
                {
                    ref var link = ref CollectionsMarshal.GetValueRefOrAddDefault(_tileBodies, chunk, out var exists);
                    if (exists && link.Map == map && link.Revision == chunk.Revision && link.Settings == settings && link.Placed == at)
                    {
                        link.Seen = _mark;
                        continue;
                    }
                    if (exists) DestroyTileBody(link.Body);
                    link = new TileBody
                    {
                        Body = MakeTileBody(chunk, map, held, tiles, at), Map = map, Revision = chunk.Revision, Settings = settings, Placed = at, Seen = _mark,
                    };
                }
            }
        if (_tileBodies.Count == 0) return;
        foreach (var (chunk, link) in _tileBodies)
            if (link.Seen != _mark) _staleTiles.Add(chunk);
        foreach (var chunk in _staleTiles)
        {
            DestroyTileBody(_tileBodies[chunk].Body);
            _tileBodies.Remove(chunk);
        }
        _staleTiles.Clear();
    }

    /// <summary>A chunk's body at its map's place, its shapes scaled as the map is; none when nothing in it is solid,
    /// or the map has no tile set to say what is.</summary>
    private Body MakeTileBody(TileChunk chunk, EntityId map, in TileMap2D held, TileSet? tiles, Pose at)
    {
        if (tiles is null) return default;
        Span<TileSolid> solids = stackalloc TileSolid[TileChunk.CellCount];
        var count = TileSolids.Of(chunk, tiles, solids);
        if (count == 0) return default;
        var definition = BodyDef.Of(BodyType.Static, new Vector2(at.X, at.Y));
        definition.Angle = at.Rotation;
        definition.UserData = map.Value;
        var body = Physics.CreateBody(definition);
        _tileMapOfBody[body] = map;
        var tile = new Vector2(tiles.TileWidth, tiles.TileHeight);
        var scale = new Vector2(at.ScaleX, at.ScaleY);
        var origin = new Vector2(chunk.X, chunk.Y) * TileChunk.Side;
        var material = new Material { Friction = held.Friction, Restitution = held.Bounce, Density = 1 };
        var filter = new PhysicsFilter { Category = held.CollisionLayer, Mask = held.CollisionMask };
        Span<Vector2> corners = stackalloc Vector2[TileSet.MaxPoints];
        foreach (var solid in solids[..count])
        {
            var corner = origin + new Vector2(solid.X, solid.Y);
            Geometry geometry;
            if (solid.IsBox)
            {
                var size = new Vector2(solid.Width, solid.Height);
                var half = size * tile * Vector2.Abs(scale) / 2;
                geometry = Geometry.OffsetBox(half.X, half.Y, (corner + size / 2) * tile * scale, 0);
            }
            else
            {
                var polygon = tiles.TileOf(solid.Cell).Polygon.Span;
                for (var index = 0; index < polygon.Length; index++)
                    corners[index] = (corner + solid.Cell.Place(polygon[index].X / tile.X, polygon[index].Y / tile.Y)) * tile * scale;
                try
                {
                    geometry = Geometry.Hull(corners[..polygon.Length]);
                }
                catch (PhysicsException failed)
                {
                    if (WarnsFirst(map, out var thing)) Log.Warning($"a tile's shape on {thing} is not a polygon the physics can hold: {failed.Message}", thing);
                    continue;
                }
            }
            var shape = ShapeDef.Of(geometry);
            shape.Material = material;
            shape.Filter = filter;
            shape.UserData = map.Value;
            Physics.AddShape(body, shape);
        }
        return body;
    }

    private void DestroyTileBody(Body body)
    {
        if (body.IsNone) return;
        _tileMapOfBody.Remove(body);
        Destroy(body);
    }
}
