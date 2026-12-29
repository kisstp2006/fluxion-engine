// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Text;
using System.Diagnostics.Contracts;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer2D;

/// <summary>The cells of a world's tile maps, in chunks of sixteen by sixteen kept by map and found by their place:
/// painting a tile finds its chunk without walking every chunk in the world, and a chunk emptied goes. A map's chunks
/// keep the order they were made in, which is the order a scene writes them in, and go when the map does.</summary>
public sealed class TileMaps : WorldModule
{
    /// <summary>A chunk's side is two to this.</summary>
    private const int SideShift = 4;
    private const int SideMask = TileChunk.Side - 1;

    /// <summary>A chunk's place: its map, and where in it, counted in chunks.</summary>
    private readonly struct Place(EntityId map, int x, int y) : IEquatable<Place>
    {
        private const ulong Golden = 0x9E3779B97F4A7C15;
        private readonly ulong _map = map.Value;
        private readonly ulong _at = (ulong)(uint)x << 32 | (uint)y;

        public bool Equals(Place other) => _map == other._map && _at == other._at;
        public override bool Equals(object? other) => other is Place place && Equals(place);
        public override int GetHashCode() => (int)(((_map * Golden) ^ _at) * Golden >> 32);
    }

    private readonly Dictionary<EntityId, List<TileChunk>> _chunks = [];
    private readonly Dictionary<Place, TileChunk> _byPlace = [];
    private readonly List<EntityId> _maps = [];
    /// <summary>The chunk found last, and its map's: painting and reading go cell by cell through a chunk.</summary>
    private TileChunk? _last;
    private EntityId _lastMap;
    private Ecs.World _entities = null!;
    private Scene2D _scene = null!;
    private Transforms2D _transforms = null!;

    protected override void Initialize()
    {
        _entities = World.Entities;
        _scene = World.ModuleOrAdd<Scene2D>();
        _transforms = World.ModuleOrAdd<Transforms2D>();
    }

    /// <summary>The maps with any cells painted.</summary>
    public ReadOnlySpan<EntityId> Maps => CollectionsMarshal.AsSpan(_maps);

    /// <summary>A map's chunks, in the order they were made.</summary>
    public ReadOnlySpan<TileChunk> ChunksOf(EntityId map) =>
        _chunks.TryGetValue(map, out var chunks) ? CollectionsMarshal.AsSpan(chunks) : default;

    /// <summary>A map's chunk at <paramref name="chunkX"/>, <paramref name="chunkY"/>, counted in chunks.</summary>
    public TileChunk? ChunkAt(EntityId map, int chunkX, int chunkY)
    {
        if (_last is { } last && last.X == chunkX && last.Y == chunkY && _lastMap == map) return last;
        if (!_byPlace.TryGetValue(new Place(map, chunkX, chunkY), out var found)) return null;
        (_last, _lastMap) = (found, map);
        return found;
    }

    /// <summary>Puts <paramref name="cell"/> at <paramref name="x"/>, <paramref name="y"/> of <paramref name="map"/>,
    /// counted in tiles from its origin, negative above it and to its left; the chunk it lands in is made when there is
    /// none, and goes when its last tile does. Says whether anything changed.</summary>
    public bool SetTile(EntityId map, int x, int y, TileCell cell)
    {
        if (!IsMap(map)) throw new InvalidOperationException($"{map} has no TileMap to put a tile in");
        var chunk = ChunkAt(map, x >> SideShift, y >> SideShift);
        if (chunk is null)
        {
            if (cell.IsEmpty) return false;
            chunk = MakeChunk(map, x >> SideShift, y >> SideShift);
        }
        var changed = chunk.Set(x & SideMask, y & SideMask, cell);
        if (chunk.IsEmpty) RemoveChunk(map, chunk);
        return changed;
    }

    /// <summary>What is at <paramref name="x"/>, <paramref name="y"/> of <paramref name="map"/>:
    /// <see cref="TileCell.Empty"/> where nothing was painted.</summary>
    public TileCell TileAt(EntityId map, int x, int y) =>
        ChunkAt(map, x >> SideShift, y >> SideShift) is { } chunk ? chunk[x & SideMask, y & SideMask] : TileCell.Empty;

    /// <summary>Empties every cell of a map.</summary>
    public void Clear(EntityId map)
    {
        if (!_chunks.Remove(map, out var chunks)) return;
        foreach (var chunk in chunks) _byPlace.Remove(new Place(map, chunk.X, chunk.Y));
        _maps.Remove(map);
        if (_lastMap == map) _last = null;
    }

    private readonly List<TileChunk> _read = [];

    /// <summary>A scene is about to say all the chunks of a map with <see cref="LoadChunk"/>.</summary>
    internal void BeginRead(EntityId map) => _read.Clear();

    /// <summary>A chunk of <paramref name="cells"/> put in at once, as a scene has it. One that has these cells already stays
    /// as it is, so that nothing made of it is made anew.</summary>
    internal void LoadChunk(EntityId map, int chunkX, int chunkY, ReadOnlySpan<TileCell> cells)
    {
        if (!cells.ContainsAnyExcept(TileCell.Empty)) return;
        var chunk = ChunkAt(map, chunkX, chunkY) ?? MakeChunk(map, chunkX, chunkY);
        if (!chunk.Cells.SequenceEqual(cells)) chunk.Load(cells);
        _read.Add(chunk);
    }

    /// <summary>What was painted before does not stay under what the scene has, and the chunks have the scene's order.</summary>
    internal void EndRead(EntityId map)
    {
        if (_read.Count == 0)
        {
            Clear(map);
            return;
        }
        var chunks = _chunks[map];
        if (!chunks.SequenceEqual(_read))
        {
            var said = _read.ToHashSet();
            foreach (var chunk in chunks)
                if (!said.Contains(chunk)) _byPlace.Remove(new Place(map, chunk.X, chunk.Y));
            chunks.Clear();
            // One that is said twice is there once.
            foreach (var chunk in _read)
                if (said.Remove(chunk)) chunks.Add(chunk);
            _last = null;
        }
        _read.Clear();
    }

    /// <summary>One chunk as a scene has it now, among the others.</summary>
    internal void PutChunk(EntityId map, int chunkX, int chunkY, ReadOnlySpan<TileCell> cells)
    {
        var chunk = ChunkAt(map, chunkX, chunkY) ?? MakeChunk(map, chunkX, chunkY);
        if (!chunk.Cells.SequenceEqual(cells)) chunk.Load(cells);
    }

    /// <summary>Has a map only the chunks at these places, in this order.</summary>
    /// <returns>False, and nothing done, where one of them is not there.</returns>
    internal bool Arrange(EntityId map, ReadOnlySpan<(int X, int Y)> places)
    {
        var chunks = _chunks[map];
        var wanted = new List<TileChunk>(places.Length);
        foreach (var (x, y) in places)
        {
            if (!_byPlace.TryGetValue(new Place(map, x, y), out var chunk)) return false;
            wanted.Add(chunk);
        }
        if (chunks.SequenceEqual(wanted)) return true;
        var said = wanted.ToHashSet();
        if (said.Count != wanted.Count) return false;
        foreach (var chunk in chunks)
            if (!said.Contains(chunk)) _byPlace.Remove(new Place(map, chunk.X, chunk.Y));
        chunks.Clear();
        chunks.AddRange(wanted);
        _last = null;
        return true;
    }

    private TileChunk MakeChunk(EntityId map, int chunkX, int chunkY)
    {
        if (!_chunks.TryGetValue(map, out var chunks))
        {
            _chunks[map] = chunks = [];
            _maps.Add(map);
        }
        var chunk = new TileChunk(chunkX, chunkY);
        chunks.Add(chunk);
        _byPlace[new Place(map, chunkX, chunkY)] = chunk;
        (_last, _lastMap) = (chunk, map);
        return chunk;
    }

    private void RemoveChunk(EntityId map, TileChunk chunk)
    {
        var chunks = _chunks[map];
        chunks.Remove(chunk);
        _byPlace.Remove(new Place(map, chunk.X, chunk.Y));
        if (_last == chunk) _last = null;
        if (chunks.Count == 0) Clear(map);
    }

    /// <summary>Forgets the cells of maps that are gone, or are maps no more: a switched-off map keeps its own.</summary>
    public void Prune()
    {
        for (var index = _maps.Count - 1; index >= 0; index--)
            if (!IsMap(_maps[index])) Clear(_maps[index]);
    }

    private bool IsMap(EntityId map) => _entities.Has<TileMap2D>(map) || _entities.IsDisabled<TileMap2D>(map);

    // ---- What a map's cells are -----------------------------------------------------------------

    /// <summary>The tile set a map paints with, when it has one and it has loaded.</summary>
    public TileSet? TileSetOf(EntityId map)
    {
        ref var held = ref _entities.FindEvenDisabled<TileMap2D>(map);
        return Unsafe.IsNullRef(ref held) ? null : _scene.Library?.Resources.Get(held.TileSet);
    }

    /// <summary>How big one tile of a map is in its own pixels: its tile set's, or the default.</summary>
    public Vector2 TileSizeOf(EntityId map) => TileSetOf(map) is { } tiles
        ? new Vector2(tiles.TileWidth, tiles.TileHeight)
        : new Vector2(TileSet.DefaultTileSize);

    /// <summary>Which cell of a map a point of the world is in, counted as <see cref="SetTile"/> counts them; null for
    /// an entity with no <see cref="TileMap2D"/>, or one that cannot be placed.</summary>
    public TileCoordinates? CellAt(EntityId map, Vector2 point)
    {
        ref var local = ref _entities.Find<Transform2D>(map);
        if (!IsMap(map) || Unsafe.IsNullRef(ref local) || !_transforms.TryResolve(map, local, 1, out var placed)) return null;
        var inside = placed.Unapply(point.X, point.Y);
        var tile = TileSizeOf(map);
        return new TileCoordinates((int)MathF.Floor(inside.X / tile.X), (int)MathF.Floor(inside.Y / tile.Y));
    }

    /// <summary>The smallest rectangle round the cells something is painted in; null for a map with nothing.</summary>
    public TileRectangle? UsedCells(EntityId map)
    {
        TileRectangle? used = null;
        foreach (var chunk in ChunksOf(map))
        {
            // All of it is in what was found already, as the most of a large map is.
            if (used is { } sofar && sofar.X <= chunk.X * TileChunk.Side && sofar.Y <= chunk.Y * TileChunk.Side
                && sofar.X + sofar.Width >= (chunk.X + 1) * TileChunk.Side && sofar.Y + sofar.Height >= (chunk.Y + 1) * TileChunk.Side) continue;
            var cells = chunk.Cells;
            for (var at = 0; at < cells.Length; at++)
            {
                if (cells[at].IsEmpty) continue;
                var x = chunk.X * TileChunk.Side + at % TileChunk.Side;
                var y = chunk.Y * TileChunk.Side + at / TileChunk.Side;
                used = used is { } held ? held.Including(x, y) : new TileRectangle(x, y, 1, 1);
            }
        }
        return used;
    }

    /// <summary>The box a map's painted tiles fill, in its own pixels; false for a map with nothing painted.</summary>
    public bool TryGetBounds(EntityId map, out Vector2 topLeft, out Vector2 bottomRight)
    {
        (topLeft, bottomRight) = (default, default);
        if (!IsMap(map) || UsedCells(map) is not { } used) return false;
        var tile = TileSizeOf(map);
        topLeft = new Vector2(used.X, used.Y) * tile;
        bottomRight = new Vector2(used.X + used.Width, used.Y + used.Height) * tile;
        return true;
    }

    /// <summary>What the tile at <paramref name="x"/>, <paramref name="y"/> says under its set's data layer
    /// <paramref name="layer"/>: nought, or false, where it says nothing, and null where nothing is painted, or the
    /// map has no set or the set no layer of that name.</summary>
    public TileValue? TileData(EntityId map, int x, int y, string layer) => TileSetOf(map)?.DataOf(TileAt(map, x, y), layer);

    /// <summary>The same for the tile under a point of the world: the one something stands on.</summary>
    public TileValue? TileDataAt(EntityId map, Vector2 point, string layer) =>
        CellAt(map, point) is { } cell ? TileData(map, cell.X, cell.Y, layer) : null;
}

/// <summary>Tile sets as scripts of other languages load them, <c>TileSets.Load</c> and so on: a set's handle is what
/// a <see cref="TileMap2D"/>'s <c>tile_set</c> holds. C# code loads them through <see cref="Graphics2D"/>.</summary>
[ScriptApi(Name = "TileSets"), GraphNode("", "Tiles", Icon = "grid")]
public static class ScriptTileSets
{
    /// <summary>A <c>.tileset</c> and its sheets, read now, or the one kept under that name.</summary>
    [GraphNode("Load a tile set", Words = "sheet file")]
    public static Handle<TileSet> Load(string path) => Resources.Load<TileSet>(path);

    /// <summary>Read on a loading thread: <see cref="State"/> says when it is ready.</summary>
    [GraphNode("Load a tile set beside the game", Words = "sheet file async background")]
    public static Handle<TileSet> LoadAsync(string path) => Resources.LoadAsync<TileSet>(path);

    [Pure, GraphNode("Is a tile set loaded", Words = "state ready")]
    public static ResourceState State(Handle<TileSet> set) => Resources.StateOf(set);

    /// <summary>Lets it go: the last who loaded it frees it.</summary>
    [GraphNode("Let a tile set go", Words = "release free")]
    public static void Release(Handle<TileSet> set) => Resources.Release(set);

    private static ResourceManager Resources => ApiCall.Current<ResourceManager>();
}

/// <summary>Tiles painted on the entity a <see cref="TileMap2D"/> is on: scripts of other languages call them
/// <c>Tiles.SetTile</c> and so on, the map's handle first.</summary>
[ScriptApi(Name = "Tiles"), GraphNode("", "Tiles", Icon = "grid")]
public static class TileExtensions
{
    /// <summary>See <see cref="TileMaps.SetTile"/>.</summary>
    [GraphNode("Set a tile", Words = "paint put cell")]
    public static bool SetTile(this Entity map, int x, int y, TileCell cell) => map.World.ModuleOrAdd<TileMaps>().SetTile(map.Id, x, y, cell);

    /// <summary>Paints the tile at <paramref name="column"/>, <paramref name="row"/> of its set's source
    /// <paramref name="source"/>, as a script names a tile: by where it is on the sheet.</summary>
    [GraphNode("Paint a tile", Words = "put set cell ground wall build", IsCommon = true)]
    public static bool PaintTile(this Entity map, int x, int y, byte column, byte row, byte source = 0) =>
        map.SetTile(x, y, TileCell.At(source, column, row));

    [GraphNode("Take a tile away", Words = "erase remove clear dig break", IsCommon = true)]
    public static bool EraseTile(this Entity map, int x, int y) => map.SetTile(x, y, TileCell.Empty);

    [GraphNode("Tile at a place", Words = "get cell")]
    public static TileCell TileAt(this Entity map, int x, int y) => map.World.ModuleOrAdd<TileMaps>().TileAt(map.Id, x, y);
}

/// <summary>A map's tiles in a scene: under <c>cells</c>, a line of base64 for each chunk under the chunk's place,
/// <c>"x,y"</c>. A chunk at a time so that a change to a corner of a level is a change to one line of the file, and
/// base64 because a chunk is a kilobyte of numbers nobody reads.</summary>
internal sealed class TileCellsInScenes() : SceneBeside(Name)
{
    private const string Name = "cells";
    private const int ChunkBytes = TileChunk.CellCount * 4;
    private const int PlaceLength = 24;

    public override void Write(SceneWriter writer, EntityId entity)
    {
        if (!writer.World.TryGetModule<TileMaps>(out var maps)) return;
        var chunks = maps.ChunksOf(entity);
        if (chunks.IsEmpty) return;
        var json = writer.Json;
        Span<byte> text = stackalloc byte[Base64.GetMaxEncodedToUtf8Length(ChunkBytes)];
        Span<char> place = stackalloc char[PlaceLength];
        json.WriteStartObject(Name);
        foreach (var chunk in chunks)
        {
            Base64.EncodeToUtf8(MemoryMarshal.AsBytes(chunk.Cells), text, out _, out var written);
            place.TryWrite(CultureInfo.InvariantCulture, $"{chunk.X},{chunk.Y}", out var length);
            json.WriteString(place[..length], text[..written]);
        }
        json.WriteEndObject();
    }

    public override void Read(SceneReader reader, EntityId entity, ref Utf8JsonReader json)
    {
        if (json.TokenType != JsonTokenType.StartObject) reader.Fail(Key, "a map's tiles, which is an object of its chunks");
        var maps = reader.World.ModuleOrAdd<TileMaps>();
        maps.BeginRead(entity);
        Span<TileCell> cells = stackalloc TileCell[TileChunk.CellCount];
        try
        {
            while (SceneReader.NextField(ref json))
            {
                var (x, y) = ReadChunk(reader, ref json, cells);
                maps.LoadChunk(entity, x, y, cells);
            }
        }
        finally
        {
            maps.EndRead(entity);
        }
    }

    public override void TakeOff(GameWorld world, EntityId entity)
    {
        if (world.TryGetModule<TileMaps>(out var maps)) maps.Clear(entity);
    }

    public override bool ReadSome(SceneReader reader, EntityId entity, ref Utf8JsonReader json, IReadOnlyList<string>? order)
    {
        if (json.TokenType != JsonTokenType.StartObject || !reader.World.TryGetModule<TileMaps>(out var maps) || maps.ChunksOf(entity).IsEmpty) return false;
        Span<TileCell> cells = stackalloc TileCell[TileChunk.CellCount];
        while (SceneReader.NextField(ref json))
        {
            var (x, y) = ReadChunk(reader, ref json, cells);
            // One without a tile is there in no map, and which one goes is for the whole reading.
            if (!cells.ContainsAnyExcept(TileCell.Empty)) return false;
            maps.PutChunk(entity, x, y, cells);
        }
        if (order is null) return true;
        var places = new (int X, int Y)[order.Count];
        for (var at = 0; at < places.Length; at++)
            if (!TryPlace(order[at], out places[at].X, out places[at].Y)) return false;
        return maps.Arrange(entity, places);
    }

    private static bool TryPlace(string text, out int x, out int y)
    {
        var comma = text.IndexOf(',');
        (x, y) = (0, 0);
        return comma >= 0 && int.TryParse(text.AsSpan(0, comma), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out x)
            && int.TryParse(text.AsSpan(comma + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out y);
    }

    /// <summary>Reads one chunk into <paramref name="cells"/>, and gives its place.</summary>
    private (int X, int Y) ReadChunk(SceneReader reader, ref Utf8JsonReader json, scoped Span<TileCell> cells)
    {
        var place = json.GetString()!;
        if (!TryPlace(place, out var x, out var y)) reader.Fail(Key, $"chunks under their places, written \"x,y\", and \"{place}\" is not one");
        json.Read();
        byte[]? bytes = null;
        if (json.TokenType != JsonTokenType.String || !json.TryGetBytesFromBase64(out bytes) || bytes.Length != ChunkBytes)
            reader.Fail(Key, $"a chunk's tiles, which are {ChunkBytes} bytes in base64");
        bytes.CopyTo(MemoryMarshal.AsBytes(cells));
        return (x, y);
    }
}

#pragma warning disable CA2255 // A scene reads a map's tiles once this assembly is loaded, however it was reached.
file static class TileRegistration
{
    [ModuleInitializer]
    internal static void Register() => SceneBeside.Add(new TileCellsInScenes());
}
#pragma warning restore CA2255

/// <summary>Reads a <c>.tileset</c> and its sheets on a loading thread, and puts the sheets on the GPU on the game's.
/// A sheet's path with no scheme is the project's.</summary>
internal sealed class TileSetLoader(Textures2D textures, GameFiles files) : ResourceLoader<TileSet, TileSetLoader.Decoded>
{
    public override IReadOnlyList<string> Endings => [TileSet.Extension];
    public override bool Reloads(string part) => part.Length == 0;

    /// <summary>The sheets that could not be read: those that could are read again by themselves.</summary>
    public override IReadOnlyList<string> MadeOf(TileSet resource) =>
        [.. resource.Sources.Where(source => source is { TexturePath: not null, Texture.IsNone: true }).Select(source => PathOf(source.TexturePath!))];

    private static string PathOf(string texture) => texture.Contains("://", StringComparison.Ordinal) ? texture : GameFiles.ProjectScheme + texture;

    internal sealed record Decoded(TileSet Set, PictureFile?[] Sheets, List<string> Problems);

    protected override Decoded Decode(byte[] bytes, string path)
    {
        var problems = new List<string>();
        var set = TileSet.Parse(path, bytes, problems.Add);
        var sheets = new PictureFile?[set.Sources.Count];
        for (var index = 0; index < sheets.Length; index++)
        {
            if (set.Sources[index].TexturePath is not { } texture) continue;
            try
            {
                sheets[index] = PictureFile.Read(files, PathOf(texture));
            }
            catch (Exception failed) when (failed is IOException or Fluxion.Image.ImageException or UnauthorizedAccessException)
            {
                problems.Add($"{path}: the texture {texture} does not read: {failed.Message}");
            }
        }
        return new Decoded(set, sheets, problems);
    }

    protected override TileSet Create(Decoded decoded, string path)
    {
        foreach (var problem in decoded.Problems) Log.Warning(problem);
        for (var index = 0; index < decoded.Sheets.Length; index++)
            if (decoded.Sheets[index] is { } sheet)
            {
                var source = decoded.Set.Sources[index];
                source.Texture = textures.Add(sheet);
                source.OwnsTexture = true;
            }
        return decoded.Set;
    }

    public override void Release(TileSet resource) => resource.ReleaseTextures(textures);
}
