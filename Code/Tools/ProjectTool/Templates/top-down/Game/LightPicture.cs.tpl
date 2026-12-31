using Fluxion.Renderer2D;

namespace {{Namespace}};

/// <summary>How bright it is everywhere in the garden, as a small picture with a few dots for each tile. Light ends at walls: before it is laid on the picture it is
/// looked all round from where it comes how far it gets.</summary>
public sealed class LightPicture
{
    /// <summary>A light is brighter than this in no place: the picture keeps every brightness as a share of it.</summary>
    public const float Brightest = 2;
    private const int Rays = 160;
    /// <summary>Of a light that gets no farther than this one does not see that a wall is in its way.</summary>
    private const float Short = 1.9f;
    /// <summary>How soft the edge of a shadow is, and how far light gets onto a wall, in tiles.</summary>
    private const float Softness = 0.25f, OntoWalls = 0.9f, RayStep = 0.125f;

    private readonly TileRectangle _cells;
    private readonly bool[] _walls;
    private readonly Vector2 _corner;
    private readonly float _dotSize;
    /// <summary>The ways it is looked round, and how far one can see each way from the light that is laid on now.</summary>
    private readonly Vector2[] _ways = new Vector2[Rays];
    private readonly float[] _reaches = new float[Rays + 1];
    private readonly byte[] _bytes;

    public LightPicture(Arena arena, int dotsATile)
    {
        (_cells, _dotSize) = (arena.Cells, 1f / dotsATile);
        // No wall comes or goes while the game runs, and they are asked for thousands of times a frame.
        _walls = new bool[_cells.Width * _cells.Height];
        for (var cell = 0; cell < _walls.Length; cell++) _walls[cell] = arena.IsWall(_cells.X + cell % _cells.Width, _cells.Y + cell / _cells.Width);
        for (var ray = 0; ray < Rays; ray++) (_ways[ray].Y, _ways[ray].X) = MathF.SinCos(ray * MathF.Tau / Rays);
        (Width, Height) = (_cells.Width * dotsATile, _cells.Height * dotsATile);
        _corner = new(_cells.X, _cells.Y);
        (Dots, _bytes) = (new Vector4[Width * Height], new byte[Width * Height * 4]);
    }

    public int Width { get; }
    public int Height { get; }
    /// <summary>The red, green and blue of each dot. The fourth number means nothing: with it the processor reckons with a dot in one go.</summary>
    public Vector4[] Dots { get; }

    /// <summary>The middle of a dot, in tiles.</summary>
    public Vector2 PlaceOf(int column, int row) => _corner + new Vector2(column + 0.5f, row + 0.5f) * _dotSize;

    /// <summary>Lays a light on it.</summary>
    /// <param name="from">Where it comes from, in tiles.</param>
    /// <param name="forwards">How much of it goes only the way it is turned.</param>
    public void Add(Vector2 from, Vector3 light, float reach, float forwards = 0, float turned = 0)
    {
        var endsAtWalls = reach > Short;
        if (endsAtWalls) LookRound(from, reach);
        var color = new Vector4(light, 0);
        var (first, last) = ((from - _corner - new Vector2(reach)) / _dotSize, (from - _corner + new Vector2(reach)) / _dotSize);
        for (var row = Math.Max((int)first.Y, 0); row <= Math.Min((int)last.Y, Height - 1); row++)
            for (var column = Math.Max((int)first.X, 0); column <= Math.Min((int)last.X, Width - 1); column++)
            {
                var to = PlaceOf(column, row) - from;
                if (to.LengthSquared() >= reach * reach) continue;
                var far = to.Length();
                var share = 1 - far * far / (reach * reach);
                share *= share;
                if (endsAtWalls || forwards > 0)
                {
                    var angle = MathF.Atan2(to.Y, to.X);
                    if (endsAtWalls) share *= Math.Clamp((ReachAt(angle) - far) / Softness + 0.5f, 0, 1);
                    if (forwards > 0) share *= 1 - forwards + forwards * MathF.Pow(MathF.Max(MathF.Cos(angle - turned), 0), 5);
                }
                Dots[row * Width + column] += color * share;
            }
    }

    /// <summary>The picture as a texture has it: four bytes for each dot.</summary>
    public ReadOnlySpan<byte> ToBytes()
    {
        for (var dot = 0; dot < Dots.Length; dot++)
        {
            var share = Vector4.Clamp(Dots[dot] / Brightest, Vector4.Zero, Vector4.One) * byte.MaxValue;
            (_bytes[dot * 4], _bytes[dot * 4 + 1], _bytes[dot * 4 + 2], _bytes[dot * 4 + 3]) = ((byte)share.X, (byte)share.Y, (byte)share.Z, byte.MaxValue);
        }
        return _bytes;
    }

    /// <summary>Notes for each way round how far one can see from there.</summary>
    private void LookRound(Vector2 from, float reach)
    {
        for (var ray = 0; ray < Rays; ray++)
        {
            var far = 0f;
            while (far < reach && !IsWallAt(from + _ways[ray] * far)) far += RayStep;
            _reaches[ray] = far + OntoWalls;
        }
        _reaches[Rays] = _reaches[0];
    }

    private float ReachAt(float angle)
    {
        var ray = (angle < 0 ? angle + MathF.Tau : angle) * Rays / MathF.Tau;
        var before = Math.Min((int)ray, Rays - 1);
        return float.Lerp(_reaches[before], _reaches[before + 1], ray - before);
    }

    /// <summary>Whether a wall is there, or nothing at all.</summary>
    public bool IsWallAt(Vector2 place)
    {
        var (column, row) = ((int)MathF.Floor(place.X) - _cells.X, (int)MathF.Floor(place.Y) - _cells.Y);
        return column < 0 || row < 0 || column >= _cells.Width || row >= _cells.Height || _walls[row * _cells.Width + column];
    }
}
