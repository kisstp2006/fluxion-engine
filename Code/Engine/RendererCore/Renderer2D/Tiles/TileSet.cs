// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Text.Json;
using System.Text.Encodings.Web;

namespace Fluxion.Renderer2D;

/// <summary>What the physics stops at in a tile.</summary>
public enum TileCollision : byte
{
    /// <summary>Nothing: the tile is only a picture.</summary>
    None,
    /// <summary>The whole tile. Neighbours of this kind are merged into one box.</summary>
    Full,
    /// <summary>The corners <see cref="TileInfo.Polygon"/> gives: a slope, a half-height ledge.</summary>
    Polygon,
}

/// <summary>What a data layer holds.</summary>
public enum TileDataKind : byte { Int, Float, Bool }

/// <summary>What a tile says under one data layer: a whole number, a number or a truth.</summary>
public readonly struct TileValue : IEquatable<TileValue>
{
    private readonly long _bits;

    private TileValue(TileDataKind kind, long bits) => (Kind, _bits) = (kind, bits);

    public TileDataKind Kind { get; }

    public static TileValue Of(long value) => new(TileDataKind.Int, value);
    public static TileValue Of(double value) => new(TileDataKind.Float, BitConverter.DoubleToInt64Bits(value));
    public static TileValue Of(bool value) => new(TileDataKind.Bool, value ? 1 : 0);

    /// <summary>What a tile that says nothing under a layer of <paramref name="kind"/> says: nought, or false.</summary>
    public static TileValue Zero(TileDataKind kind) => new(kind, 0);

    public long Integer => Kind == TileDataKind.Int ? _bits : 0;
    public double Number => Kind switch
    {
        TileDataKind.Float => BitConverter.Int64BitsToDouble(_bits),
        TileDataKind.Int => _bits,
        _ => 0,
    };
    public bool Truth => Kind == TileDataKind.Bool && _bits != 0;
    public bool IsZero => Kind == TileDataKind.Float ? Number == 0 : _bits == 0;

    public bool Equals(TileValue other) => Kind == other.Kind && _bits == other._bits;
    public override bool Equals(object? other) => other is TileValue value && Equals(value);
    public override int GetHashCode() => HashCode.Combine(Kind, _bits);
    public static bool operator ==(TileValue left, TileValue right) => left.Equals(right);
    public static bool operator !=(TileValue left, TileValue right) => !left.Equals(right);
    public override string ToString() => Kind switch
    {
        TileDataKind.Int => Integer.ToString(System.Globalization.CultureInfo.InvariantCulture),
        TileDataKind.Float => Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => Truth ? "true" : "false",
    };
}

/// <summary>A value every tile of a set may carry under one name: how much a tile hurts, whether it is water.</summary>
public readonly record struct TileDataLayer(string Name, TileDataKind Kind);

/// <summary>What one tile of a source is beyond its picture: a shape the physics stops at, how often a random brush
/// picks it, and its values under the set's data layers.</summary>
public sealed record TileInfo
{
    /// <summary>A tile nothing is said of.</summary>
    public static TileInfo Plain { get; } = new();

    public TileCollision Collision { get; init; }
    /// <summary>Corners in the tile's own pixels from its top left, as the sheet has it: before a cell flips or turns
    /// it. Used when <see cref="Collision"/> is <see cref="TileCollision.Polygon"/>.</summary>
    public ReadOnlyMemory<Vector2> Polygon { get; init; }
    /// <summary>How often a random brush picks it against the others it may pick: one is as often as a tile that says
    /// nothing, nought is never.</summary>
    public float Probability { get; init; } = 1;
    /// <summary>What it says under each data layer, by the layer's place; past its end is nothing.</summary>
    public ReadOnlyMemory<TileValue> Data { get; init; }

    /// <summary>Whether nothing is said of it beyond its picture, so a source need not keep it.</summary>
    public bool IsPlain
    {
        get
        {
            if (Collision != TileCollision.None || Probability != 1) return false;
            foreach (var value in Data.Span)
                if (!value.IsZero) return false;
            return true;
        }
    }

    /// <summary>What it says under the layer at <paramref name="index"/>, which holds <paramref name="kind"/>: a value
    /// of another kind, one the layer held before it changed, is nothing.</summary>
    public TileValue ValueIn(int index, TileDataKind kind) =>
        (uint)index < (uint)Data.Length && Data.Span[index].Kind == kind ? Data.Span[index] : TileValue.Zero(kind);

    /// <summary>The same tile with the shape <paramref name="corners"/> draw round, at most
    /// <see cref="TileSet.MaxPoints"/>; fewer than three is no shape at all.</summary>
    public TileInfo WithPolygon(ReadOnlySpan<Vector2> corners) => corners.Length < 3
        ? this with { Collision = TileCollision.None, Polygon = default }
        : this with { Collision = TileCollision.Polygon, Polygon = corners[..Math.Min(corners.Length, TileSet.MaxPoints)].ToArray() };

    /// <summary>The same tile saying <paramref name="value"/> under the layer at <paramref name="index"/>.</summary>
    public TileInfo WithValue(int index, TileValue value)
    {
        var data = new TileValue[Math.Max(Data.Length, index + 1)];
        Data.Span.CopyTo(data);
        data[index] = value;
        return this with { Data = data };
    }
}

/// <summary>One sheet, cut into a grid of tiles from its top left past <see cref="MarginX"/>, <see cref="MarginY"/>,
/// with <see cref="SeparationX"/>, <see cref="SeparationY"/> between them. Every cell of the grid is a tile a map can
/// hold; only those with something more to say are kept. A source without a texture is one tile of the white texel,
/// which a map's tint colours.</summary>
public sealed class TileSource
{
    private readonly Dictionary<ushort, TileInfo> _tiles = [];

    internal TileSource(byte id) => Id = id;

    /// <summary>What a cell calls it by: <see cref="TileCell.Source"/>.</summary>
    public byte Id { get; }
    public TextureId Texture { get; set; }
    /// <summary>The texture's file as the tile set's file names it; null for one made in code.</summary>
    public string? TexturePath { get; set; }
    public ushort MarginX { get; set; }
    public ushort MarginY { get; set; }
    public ushort SeparationX { get; set; }
    public ushort SeparationY { get; set; }
    /// <summary>Whether the set read the texture itself, and lets it go with itself.</summary>
    internal bool OwnsTexture { get; set; }

    /// <summary>The tiles something is said of.</summary>
    public int DescribedCount => _tiles.Count;

    private static ushort Key(byte x, byte y) => (ushort)(y << 8 | x);

    /// <summary>The tile at column <paramref name="x"/>, row <paramref name="y"/>: <see cref="TileInfo.Plain"/> when
    /// nothing is said of it.</summary>
    public TileInfo TileAt(byte x, byte y) => _tiles.GetValueOrDefault(Key(x, y)) ?? TileInfo.Plain;

    /// <summary>Says something of a tile; a tile with nothing to say is forgotten.</summary>
    public void SetTileAt(byte x, byte y, TileInfo tile)
    {
        if (tile.IsPlain) _tiles.Remove(Key(x, y));
        else _tiles[Key(x, y)] = tile;
    }

    /// <summary>The tiles something is said of, in reading order.</summary>
    public IEnumerable<(byte X, byte Y, TileInfo Tile)> Described =>
        _tiles.OrderBy(tile => tile.Key).Select(tile => ((byte)(tile.Key & 0xFF), (byte)(tile.Key >> 8), tile.Value));

    /// <summary>How many tiles across and down the sheet holds: one of each with no texture.</summary>
    public (int Columns, int Rows) GridOn(Textures2D textures, int tileWidth, int tileHeight)
    {
        if (Texture.IsNone || !textures.EntryOf(Texture).Live) return (1, 1);
        var (width, height) = textures.SizeOf(Texture);
        return (Count(width, MarginX, tileWidth, SeparationX), Count(height, MarginY, tileHeight, SeparationY));
    }

    private static int Count(uint extent, int margin, int tile, int separation) =>
        (int)Math.Clamp(MathF.Floor((extent - margin + separation) / (float)Math.Max(tile + separation, 1)), 1, 256);

    internal void Edit(Func<TileInfo, TileInfo> change)
    {
        foreach (var (key, tile) in _tiles.ToArray())
        {
            var changed = change(tile);
            if (changed.IsPlain) _tiles.Remove(key);
            else _tiles[key] = changed;
        }
    }
}

/// <summary>Where the tiles of one source are on its sheet, in its pixels: what <see cref="TileSet.PictureOf"/> finds
/// for every tile, found once.</summary>
internal readonly record struct TileSheet(TextureId Texture, float MarginX, float MarginY, float StepX, float StepY, float Width, float Height,
                                          float SheetWidth, float SheetHeight)
{
    /// <summary>The cell's tile on the sheet; all of the white texel with no sheet.</summary>
    public Region RegionOf(TileCell cell) => Texture.IsNone
        ? Region.Full
        : Region.FromPixels(MarginX + cell.X * StepX, MarginY + cell.Y * StepY, Width, Height, SheetWidth, SheetHeight);
}

/// <summary>A <c>.tileset</c> file that does not read: what is wrong, and where.</summary>
public sealed class TileSetException(string message) : FormatException(message);

/// <summary>The tiles a <see cref="TileMap2D"/> is painted with, as a <c>.tileset</c> file describes them:
/// <code>
/// {
///   "fluxion_tileset": 1,
///   "tile_size": [16, 16],
///   "data_layers": [{ "name": "damage", "type": "int" }],
///   "sources": [{
///     "id": 0, "texture": "res://art/terrain.png", "margin": [0, 0], "separation": [0, 0],
///     "tiles": [
///       { "at": [0, 0], "collision": "full" },
///       { "at": [2, 0], "collision": "polygon", "polygon": [[0, 16], [16, 0], [16, 16]] },
///       { "at": [1, 0], "probability": 0.5, "data": { "damage": 2 } }
///     ]
///   }]
/// }
/// </code>
/// Read by the resources as any other asset, with its sheets; a tool that changes one calls <see cref="Touched"/>, and
/// what was built from it, a map's bodies, is built again.</summary>
public sealed class TileSet
{
    public const string Extension = ".tileset";
    public const int FileVersion = 1;
    /// <summary>A tile's size in pixels where there is no tile set to say.</summary>
    public const int DefaultTileSize = 16;
    /// <summary>The most corners a tile's shape has.</summary>
    public const int MaxPoints = 8;
    public const int MaxDataLayers = 8;
    private const int MaxSources = 256;

    private readonly List<TileSource> _sources = [];
    private readonly List<TileDataLayer> _layers = [];
    private int _tileWidth = DefaultTileSize, _tileHeight = DefaultTileSize;

    /// <summary>An empty set, called <paramref name="name"/> in the log.</summary>
    public TileSet(string name = "tile set") => Name = name;

    /// <summary>The file it was read from, or what made it.</summary>
    public string Name { get; }
    public int TileWidth
    {
        get => _tileWidth;
        set => _tileWidth = Math.Clamp(value, 1, ushort.MaxValue);
    }
    public int TileHeight
    {
        get => _tileHeight;
        set => _tileHeight = Math.Clamp(value, 1, ushort.MaxValue);
    }
    public IReadOnlyList<TileSource> Sources => _sources;
    public IReadOnlyList<TileDataLayer> DataLayers => _layers;
    /// <summary>Steps with every <see cref="Touched"/>; never 0.</summary>
    public uint Revision { get; private set; } = 1;

    /// <summary>Says that what it holds changed, so what was built from it is built again.</summary>
    public void Touched() => Revision = Revision == uint.MaxValue ? 1 : Revision + 1;

    // ---- Data layers ---------------------------------------------------------------------------

    /// <summary>The place of the layer called <paramref name="name"/>, or -1.</summary>
    public int DataLayerNamed(string name)
    {
        for (var index = 0; index < _layers.Count; index++)
            if (_layers[index].Name == name) return index;
        return -1;
    }

    /// <summary>A layer every tile may say a <paramref name="kind"/> under, after the others; every tile says nothing
    /// under it yet. Gives its place.</summary>
    public int AddDataLayer(string name, TileDataKind kind)
    {
        CheckName(name, -1);
        if (_layers.Count >= MaxDataLayers) throw new InvalidOperationException($"a tile set has {MaxDataLayers} data layers at most");
        _layers.Add(new TileDataLayer(name, kind));
        Forget(_layers.Count - 1);
        return _layers.Count - 1;
    }

    public void RenameDataLayer(int index, string name)
    {
        CheckName(name, index);
        _layers[index] = _layers[index] with { Name = name };
    }

    /// <summary>Takes a layer out, and what every tile said under it; the layers after it move up one.</summary>
    public void RemoveDataLayer(int index)
    {
        if ((uint)index >= (uint)_layers.Count) return;
        _layers.RemoveAt(index);
        foreach (var source in _sources)
            source.Edit(tile => tile.Data.Length <= index ? tile : tile with { Data = (TileValue[])[.. tile.Data.Span[..index], .. tile.Data.Span[(index + 1)..]] });
    }

    /// <summary>Lets a layer hold another kind; what tiles said under it goes, as a number is not a truth.</summary>
    public void SetDataLayerKind(int index, TileDataKind kind)
    {
        if ((uint)index >= (uint)_layers.Count || _layers[index].Kind == kind) return;
        _layers[index] = _layers[index] with { Kind = kind };
        Forget(index);
    }

    private void Forget(int index)
    {
        foreach (var source in _sources)
            source.Edit(tile => tile.Data.Length <= index ? tile : tile.WithValue(index, default));
    }

    private void CheckName(string name, int except)
    {
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("a data layer is asked for by its name, so it has one", nameof(name));
        var taken = DataLayerNamed(name);
        if (taken >= 0 && taken != except) throw new ArgumentException($"another data layer is called {name}", nameof(name));
    }

    /// <summary>What the tile <paramref name="cell"/> holds says under the layer called <paramref name="name"/>: null
    /// for an empty cell, or a name the set has no layer of.</summary>
    public TileValue? DataOf(TileCell cell, string name)
    {
        if (cell.IsEmpty) return null;
        var index = DataLayerNamed(name);
        return index < 0 ? null : TileOf(cell).ValueIn(index, _layers[index].Kind);
    }

    // ---- Sources and tiles ---------------------------------------------------------------------

    public TileSource? SourceById(byte id)
    {
        foreach (var source in _sources)
            if (source.Id == id) return source;
        return null;
    }

    /// <summary>A sheet, numbered with the lowest number no source has: a cell names one in a byte.</summary>
    public TileSource AddSource(TextureId texture = default)
    {
        for (var number = 0; number < MaxSources; number++)
            if (SourceById((byte)number) is null)
            {
                var made = new TileSource((byte)number) { Texture = texture };
                _sources.Add(made);
                return made;
            }
        throw new InvalidOperationException($"a tile set holds {MaxSources} sources at most");
    }

    /// <summary>Takes a sheet out: cells that named it draw the white texel until they are painted again.</summary>
    public void RemoveSource(byte id) => _sources.RemoveAll(source => source.Id == id);

    /// <summary>What the tile a cell holds is: <see cref="TileInfo.Plain"/> for an empty cell or one naming a source
    /// the set has not got.</summary>
    public TileInfo TileOf(TileCell cell) =>
        !cell.IsEmpty && SourceById(cell.Source) is { } source ? source.TileAt(cell.X, cell.Y) : TileInfo.Plain;

    /// <summary>The part of which texture a cell shows before it flips or turns: the white texel for a source the set
    /// has not got, or one with no texture.</summary>
    public (TextureId Texture, Region Region) PictureOf(Textures2D textures, TileCell cell)
    {
        var sheet = SheetOf(textures, cell.Source);
        return (sheet.Texture, sheet.RegionOf(cell));
    }

    /// <summary>Where the tiles of source <paramref name="source"/> are on its sheet, found once for all its tiles; no
    /// texture when it has none, or its texture is not live.</summary>
    internal TileSheet SheetOf(Textures2D textures, byte source) => SheetOf(textures, SourceById(source));

    private TileSheet SheetOf(Textures2D textures, TileSource? source)
    {
        if (source is not { Texture: { IsNone: false } texture } held) return default;
        ref readonly var entry = ref textures.EntryOf(texture);
        return entry.Live
            ? new TileSheet(texture, held.MarginX, held.MarginY, _tileWidth + held.SeparationX, _tileHeight + held.SeparationY, _tileWidth, _tileHeight,
                entry.Width, entry.Height)
            : default;
    }

    private static ulong _lastSheetsVersion;
    private readonly List<(byte Source, TileSheet Sheet)> _seenSheets = [];
    private ulong _sheetsVersion;

    /// <summary>A number that changes whenever the place of a tile on its sheet does, or a sheet comes or goes; never nought,
    /// and never that of another set.</summary>
    internal ulong SheetsVersion(Textures2D textures)
    {
        var same = _sheetsVersion != 0 && _seenSheets.Count == _sources.Count;
        for (var index = 0; same && index < _sources.Count; index++)
            same = _seenSheets[index] == (_sources[index].Id, SheetOf(textures, _sources[index]));
        if (same) return _sheetsVersion;
        _seenSheets.Clear();
        foreach (var source in _sources) _seenSheets.Add((source.Id, SheetOf(textures, source)));
        return _sheetsVersion = Interlocked.Increment(ref _lastSheetsVersion);
    }

    /// <summary>Lets go of the sheets it read itself.</summary>
    internal void ReleaseTextures(Textures2D textures)
    {
        foreach (var source in _sources)
            if (source.OwnsTexture)
            {
                textures.Release(source.Texture);
                (source.Texture, source.OwnsTexture) = (default, false);
            }
    }

    // ---- The file ------------------------------------------------------------------------------

    private static readonly JsonDocumentOptions Reading = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>A set from a <c>.tileset</c> file's text, its textures named and not yet read. A file that does not make
    /// sense throws, saying why; a tile or a layer that does not is passed over and said to <paramref name="warn"/>.</summary>
    public static TileSet Parse(string name, ReadOnlySpan<byte> json, Action<string>? warn = null)
    {
        warn ??= static _ => { };
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json.ToArray(), Reading);
        }
        catch (JsonException failed)
        {
            throw new TileSetException($"{name} is not JSON: {failed.Message}");
        }
        using (document)
        {
            var set = new TileSet(name);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new TileSetException($"{name} is not a tile set, which is an object");
            if (!root.TryGetProperty("fluxion_tileset", out var version) || !version.TryGetInt32(out var number))
                throw new TileSetException($"{name} does not say \"fluxion_tileset\": {FileVersion}");
            if (number != FileVersion) throw new TileSetException($"{name} is tile set version {number}, and this engine reads version {FileVersion}");
            foreach (var member in root.EnumerateObject())
                switch (member.Name)
                {
                    case "fluxion_tileset":
                        break;
                    case "tile_size":
                        (set.TileWidth, set.TileHeight) = Pair(member.Value, name, "tile_size");
                        break;
                    case "data_layers":
                        foreach (var layer in Items(member.Value, name, "data_layers")) ReadLayer(set, layer, warn);
                        break;
                    case "sources":
                        foreach (var source in Items(member.Value, name, "sources")) ReadSource(set, source, warn);
                        break;
                    default:
                        throw new TileSetException($"{name} has \"{member.Name}\", which a tile set has not");
                }
            return set;
        }
    }

    private static void ReadLayer(TileSet set, JsonElement layer, Action<string> warn)
    {
        var name = layer.TryGetProperty("name", out var given) && given.ValueKind == JsonValueKind.String ? given.GetString()! : "";
        var kind = layer.TryGetProperty("type", out var type) ? KindOf(type, set.Name) : TileDataKind.Int;
        if (name.Length == 0) warn($"{set.Name} has a data layer with no name, which is passed over");
        else if (set.DataLayerNamed(name) >= 0) warn($"{set.Name} has two data layers named {name}; the second is passed over");
        else if (set._layers.Count >= MaxDataLayers) warn($"{set.Name} has more than {MaxDataLayers} data layers; {name} is passed over");
        else set._layers.Add(new TileDataLayer(name, kind));
    }

    private static TileDataKind KindOf(JsonElement type, string file) => TextOf(type) switch
    {
        "int" => TileDataKind.Int,
        "float" => TileDataKind.Float,
        "bool" => TileDataKind.Bool,
        var other => throw new TileSetException($"{file}: a data layer holds an int, a float or a bool, not {other}"),
    };

    private static void ReadSource(TileSet set, JsonElement given, Action<string> warn)
    {
        var file = set.Name;
        var id = given.TryGetProperty("id", out var number) && number.TryGetByte(out var parsed) ? parsed
            : given.TryGetProperty("id", out _) ? throw new TileSetException($"{file}: a source's id is a number from 0 to 255") : (byte)0;
        if (set.SourceById(id) is not null)
        {
            warn($"{file} has two sources numbered {id}; the second is passed over");
            return;
        }
        var source = new TileSource(id);
        foreach (var member in given.EnumerateObject())
            switch (member.Name)
            {
                case "id":
                    break;
                case "texture":
                    source.TexturePath = member.Value.ValueKind == JsonValueKind.Null ? null
                        : member.Value.ValueKind == JsonValueKind.String ? member.Value.GetString()
                        : throw new TileSetException($"{file}: a source's texture is a path");
                    break;
                case "margin":
                    (source.MarginX, source.MarginY) = Pair(member.Value, file, "margin");
                    break;
                case "separation":
                    (source.SeparationX, source.SeparationY) = Pair(member.Value, file, "separation");
                    break;
                case "tiles":
                    foreach (var tile in Items(member.Value, file, "tiles")) ReadTile(set, source, tile, warn);
                    break;
                default:
                    throw new TileSetException($"{file}: a source has \"{member.Name}\", which a source has not");
            }
        set._sources.Add(source);
    }

    private static void ReadTile(TileSet set, TileSource source, JsonElement given, Action<string> warn)
    {
        var file = set.Name;
        if (!given.TryGetProperty("at", out var at)) throw new TileSetException($"{file}: a tile says where it is on its sheet with \"at\"");
        var (x, y) = Pair(at, file, "at");
        if (x > byte.MaxValue || y > byte.MaxValue) throw new TileSetException($"{file}: a tile is at a column and a row of 0 to 255");
        var tile = TileInfo.Plain;
        var corners = Array.Empty<Vector2>();
        foreach (var member in given.EnumerateObject())
            switch (member.Name)
            {
                case "at":
                    break;
                case "collision":
                    tile = tile with
                    {
                        Collision = TextOf(member.Value) switch
                        {
                            "none" => TileCollision.None,
                            "full" => TileCollision.Full,
                            "polygon" => TileCollision.Polygon,
                            var other => throw new TileSetException($"{file}: a tile's collision is none, full or polygon, not {other}"),
                        },
                    };
                    break;
                case "polygon":
                    corners = [.. Items(member.Value, file, "polygon").Select(point => Point(point, file))];
                    break;
                case "probability":
                    if (!member.Value.TryGetSingle(out var chance)) throw new TileSetException($"{file}: a tile's probability is a number");
                    if (chance >= 0) tile = tile with { Probability = chance };
                    else warn($"{file}: tile ({x}, {y}) is picked with a probability of {chance}, and none is below nought; it has 1");
                    break;
                case "data":
                    tile = ReadData(set, tile, member.Value, x, y, warn);
                    break;
                default:
                    throw new TileSetException($"{file}: a tile has \"{member.Name}\", which a tile has not");
            }
        if (tile.Collision == TileCollision.Polygon)
        {
            if (corners.Length is < 3 or > MaxPoints)
            {
                warn($"{file}: the shape of tile ({x}, {y}) has {corners.Length} corners, and one has 3 to {MaxPoints}; it has none");
                tile = tile with { Collision = TileCollision.None };
            }
            else tile = tile with { Polygon = corners };
        }
        source.SetTileAt((byte)x, (byte)y, tile);
    }

    /// <summary>A tile's values by the names of their layers: a name the set has no layer of, or a value its layer
    /// cannot hold, is said and passed over. A whole number is a float as well, and nothing else is anything but
    /// itself.</summary>
    private static TileInfo ReadData(TileSet set, TileInfo tile, JsonElement values, int x, int y, Action<string> warn)
    {
        if (values.ValueKind == JsonValueKind.Null) return tile;
        if (values.ValueKind != JsonValueKind.Object)
        {
            warn($"{set.Name}: the data of tile ({x}, {y}) is not names and values");
            return tile;
        }
        foreach (var value in values.EnumerateObject())
        {
            var index = set.DataLayerNamed(value.Name);
            if (index < 0)
            {
                warn($"{set.Name}: tile ({x}, {y}) says {value.Name}, and the set has no data layer of that name");
                continue;
            }
            var kind = set._layers[index].Kind;
            TileValue? read = (kind, value.Value.ValueKind) switch
            {
                (TileDataKind.Int, JsonValueKind.Number) when value.Value.TryGetInt64(out var whole) => TileValue.Of(whole),
                (TileDataKind.Float, JsonValueKind.Number) => TileValue.Of(value.Value.GetDouble()),
                (TileDataKind.Bool, JsonValueKind.True or JsonValueKind.False) => TileValue.Of(value.Value.GetBoolean()),
                _ => null,
            };
            if (read is { } held) tile = tile.WithValue(index, held);
            else warn($"{set.Name}: tile ({x}, {y}) says {value.Name}, which holds {kind.ToString().ToLowerInvariant()}, and what it says is not one");
        }
        return tile;
    }

    private static string? TextOf(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static JsonElement.ArrayEnumerator Items(JsonElement value, string file, string key) =>
        value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : throw new TileSetException($"{file}: \"{key}\" is a list");

    private static (ushort First, ushort Second) Pair(JsonElement value, string file, string key)
    {
        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 2 && value[0].TryGetUInt16(out var first) && value[1].TryGetUInt16(out var second))
            return (first, second);
        throw new TileSetException($"{file}: \"{key}\" is two whole numbers from 0 to {ushort.MaxValue}");
    }

    private static Vector2 Point(JsonElement value, string file)
    {
        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 2 && value[0].TryGetSingle(out var x) && value[1].TryGetSingle(out var y))
            return new Vector2(x, y);
        throw new TileSetException($"{file}: a corner of a tile's shape is two numbers");
    }

    /// <summary>The set as its file: only what differs from the default, and the tiles in reading order, so a file
    /// saved again changes only where the set did.</summary>
    public byte[] ToJson()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true, IndentSize = 2, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteNumber("fluxion_tileset", FileVersion);
            WritePair(json, "tile_size", _tileWidth, _tileHeight);
            if (_layers.Count > 0)
            {
                json.WriteStartArray("data_layers");
                foreach (var layer in _layers)
                {
                    json.WriteStartObject();
                    json.WriteString("name", layer.Name);
                    json.WriteString("type", layer.Kind.ToString().ToLowerInvariant());
                    json.WriteEndObject();
                }
                json.WriteEndArray();
            }
            json.WriteStartArray("sources");
            foreach (var source in _sources) WriteSource(json, source);
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return buffer.WrittenSpan.ToArray();
    }

    private void WriteSource(Utf8JsonWriter json, TileSource source)
    {
        json.WriteStartObject();
        json.WriteNumber("id", source.Id);
        if (source.TexturePath is { } texture) json.WriteString("texture", texture);
        if (source.MarginX != 0 || source.MarginY != 0) WritePair(json, "margin", source.MarginX, source.MarginY);
        if (source.SeparationX != 0 || source.SeparationY != 0) WritePair(json, "separation", source.SeparationX, source.SeparationY);
        json.WriteStartArray("tiles");
        foreach (var (x, y, tile) in source.Described)
        {
            json.WriteStartObject();
            WritePair(json, "at", x, y);
            if (tile.Collision != TileCollision.None) json.WriteString("collision", tile.Collision.ToString().ToLowerInvariant());
            if (tile.Collision == TileCollision.Polygon)
            {
                json.WriteStartArray("polygon");
                foreach (var corner in tile.Polygon.Span)
                {
                    json.WriteStartArray();
                    json.WriteNumberValue(corner.X);
                    json.WriteNumberValue(corner.Y);
                    json.WriteEndArray();
                }
                json.WriteEndArray();
            }
            if (tile.Probability != 1) json.WriteNumber("probability", tile.Probability);
            var any = false;
            for (var index = 0; index < _layers.Count; index++)
            {
                var value = tile.ValueIn(index, _layers[index].Kind);
                if (value.IsZero) continue;
                if (!any) json.WriteStartObject("data");
                any = true;
                switch (value.Kind)
                {
                    case TileDataKind.Int: json.WriteNumber(_layers[index].Name, value.Integer); break;
                    case TileDataKind.Float: json.WriteNumber(_layers[index].Name, value.Number); break;
                    default: json.WriteBoolean(_layers[index].Name, value.Truth); break;
                }
            }
            if (any) json.WriteEndObject();
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void WritePair(Utf8JsonWriter json, string key, int first, int second)
    {
        json.WriteStartArray(key);
        json.WriteNumberValue(first);
        json.WriteNumberValue(second);
        json.WriteEndArray();
    }
}
