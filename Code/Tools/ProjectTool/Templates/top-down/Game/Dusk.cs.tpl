using System.ComponentModel;
using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>Works out how bright it is everywhere in the garden: the sky, the last sun with the long shadows of the walls, and all that glows. This becomes a small
/// picture, and whatever wears one of its materials is as bright as that picture says. It gets darker the longer the round goes on.</summary>
public sealed class Dusk : Script
{
    /// <summary>The materials that are given the picture.</summary>
    public Handle<Material2D>[] Materials = [];
    /// <summary>How many dots of the picture there are for a tile, across and down.</summary>
    [Range(1, 32)] public int DotsATile = 8;

    /// <summary>The light that comes from the whole sky at the beginning.</summary>
    [Category("Evening")] public Color Sky = new(0.36f, 0.4f, 0.66f);
    /// <summary>The light of the sky once it is night.</summary>
    [Category("Evening")] public Color NightSky = new(0.24f, 0.28f, 0.56f);
    /// <summary>The light of the last sun. It is gone at night.</summary>
    [Category("Evening")] public Color Sun = new(0.66f, 0.5f, 0.22f);
    /// <summary>Which way the shadows fall, and how long that of a wall is, in tiles.</summary>
    [Category("Evening")] public Vector2 Shadows = new(1.9f, 1.05f);
    /// <summary>How long it takes until it is night.</summary>
    [Category("Evening"), Unit("s"), Range(1, 3600)] public float NightAfter = 170;

    /// <summary>Under how many slightly different ways the sun is looked at, for soft edges, and in how many steps each.</summary>
    private const int SunLooks = 5, SunSteps = 14;
    /// <summary>How far round it is looked for walls that hide some of the sky, in tiles, and how much they hide at most.</summary>
    private const float NearWalls = 0.55f, HiddenSky = 0.5f;
    private const string PictureInShader = "light", SizeInShader = "garden";

    private Arena _arena = null!;
    private Round _round = null!;
    private LightPicture _picture = null!;
    /// <summary>What stays the same for each dot: how much of the sky and of the sun it sees, and the light of the lamps.</summary>
    private float[] _sky = [], _sun = [];
    private Vector4[] _lamps = [];
    private TextureId _texture;

    /// <summary>How far it is with the evening: from 0 at the beginning of the round to 1 at night.</summary>
    public float Night => MathF.Min(_round.Seconds / NightAfter, 1);

    protected override void OnStart()
    {
        (_arena, _round) = (this.Need<Arena>(), this.Need<Round>());
        _picture = new(_arena, DotsATile);
        foreach (var glow in World.AllScripts<Glow>())
            if (glow.StandsStill) Add(glow);
        _lamps = [.. _picture.Dots];
        (_sky, _sun) = (new float[_lamps.Length], new float[_lamps.Length]);
        for (var row = 0; row < _picture.Height; row++)
            for (var column = 0; column < _picture.Width; column++)
            {
                var place = _picture.PlaceOf(column, row);
                // A wall stands so high that all of the sky is over it, and the sun reaches it too.
                var isWall = _picture.IsWallAt(place);
                (_sky[row * _picture.Width + column], _sun[row * _picture.Width + column]) = isWall ? (1, 1) : (SkyOver(place), SunAt(place));
            }
        _texture = World.Module<Scene2D>().Textures.FromPixels((uint)_picture.Width, (uint)_picture.Height, _picture.ToBytes(), TextureFilter.Linear, TextureWrap.Clamp);
    }

    protected override void OnUpdate(float delta)
    {
        foreach (var handle in Materials)
            if (Application.Resources.Get(handle) is { } material)
            {
                material.ShaderPictures[PictureInShader] = _texture;
                material.ShaderValues[SizeInShader] = new(_arena.Cells.Width * _arena.TileSize, _arena.Cells.Height * _arena.TileSize, 0, 0);
            }
        var (sky, sun) = (new Vector4(Vector3.Lerp(LightOf(Sky), LightOf(NightSky), Night), 0), new Vector4(LightOf(Sun) * (1 - Night), 0));
        for (var dot = 0; dot < _lamps.Length; dot++) _picture.Dots[dot] = _lamps[dot] + sky * _sky[dot] + sun * _sun[dot];
        foreach (var glow in World.AllScripts<Glow>())
            if (!glow.StandsStill && glow.Entity.IsActive) Add(glow);
        World.Module<Scene2D>().Textures.Write(_texture, _picture.ToBytes());
    }

    private void Add(Glow glow) => _picture.Add(glow.Place.Position / _arena.TileSize, glow.Light, glow.Reach, glow.Forwards, glow.Place.Rotation);

    private static Vector3 LightOf(Color color) => new(color.R, color.G, color.B);

    private float SkyOver(Vector2 place)
    {
        const int Ways = 12;
        var hidden = 0f;
        for (var way = 0; way < Ways; way++)
        {
            var (sine, cosine) = MathF.SinCos(way * MathF.Tau / Ways);
            if (_picture.IsWallAt(place + new Vector2(cosine, sine) * NearWalls)) hidden += 0.5f;
            if (_picture.IsWallAt(place + new Vector2(cosine, sine) * NearWalls / 2)) hidden += 0.5f;
        }
        return 1 - HiddenSky * MathF.Min(2 * hidden / Ways, 1);
    }

    private float SunAt(Vector2 place)
    {
        var seen = 0f;
        for (var look = 0; look < SunLooks; look++)
        {
            var way = Vector2.Transform(Shadows, Matrix3x2.CreateRotation((look - (SunLooks - 1) / 2f) * 0.045f));
            var step = 1;
            while (step <= SunSteps && !_picture.IsWallAt(place - way * step / SunSteps)) step++;
            // The end of a shadow is softer than its beginning.
            seen += step > SunSteps ? 1 : MathF.Pow((float)step / SunSteps, 6);
        }
        return seen / SunLooks;
    }
}
