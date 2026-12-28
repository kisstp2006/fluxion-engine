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

    private readonly Arena _arena;
    private readonly Vector2 _corner;
    private readonly float _dotSize;
    private readonly float[] _reaches = new float[Rays + 1];
    private readonly byte[] _bytes;

    public LightPicture(Arena arena, int dotsATile)
    {
        (_arena, _dotSize) = (arena, 1f / dotsATile);
        (Width, Height) = (arena.Cells.Width * dotsATile, arena.Cells.Height * dotsATile);
        _corner = new(arena.Cells.X, arena.Cells.Y);
        (Dots, _bytes) = (new Vector3[Width * Height], new byte[Width * Height * 4]);
    }

    public int Width { get; }
    public int Height { get; }
    public Vector3[] Dots { get; }

    /// <summary>The middle of a dot, in tiles.</summary>
    public Vector2 PlaceOf(int column, int row) => _corner + new Vector2(column + 0.5f, row + 0.5f) * _dotSize;

    /// <summary>Lays a light on it.</summary>
    /// <param name="from">Where it comes from, in tiles.</param>
    /// <param name="forwards">How much of it goes only the way it is turned.</param>
    public void Add(Vector2 from, Vector3 light, float reach, float forwards = 0, float turned = 0)
    {
        var endsAtWalls = reach > Short;
        if (endsAtWalls) LookRound(from, reach);
        var (first, last) = ((from - _corner - new Vector2(reach)) / _dotSize, (from - _corner + new Vector2(reach)) / _dotSize);
        for (var row = Math.Max((int)first.Y, 0); row <= Math.Min((int)last.Y, Height - 1); row++)
            for (var column = Math.Max((int)first.X, 0); column <= Math.Min((int)last.X, Width - 1); column++)
            {
                var to = PlaceOf(column, row) - from;
                var far = to.Length();
                if (far >= reach) continue;
                var share = 1 - far * far / (reach * reach);
                share *= share;
                if (endsAtWalls || forwards > 0)
                {
                    var angle = MathF.Atan2(to.Y, to.X);
                    if (endsAtWalls) share *= Math.Clamp((ReachAt(angle) - far) / Softness + 0.5f, 0, 1);
                    if (forwards > 0) share *= 1 - forwards + forwards * MathF.Pow(MathF.Max(MathF.Cos(angle - turned), 0), 5);
                }
                Dots[row * Width + column] += light * share;
            }
    }

    /// <summary>The picture as a texture has it: four bytes for each dot.</summary>
    public ReadOnlySpan<byte> ToBytes()
    {
        for (var dot = 0; dot < Dots.Length; dot++)
        {
            var share = Vector3.Clamp(Dots[dot] / Brightest, Vector3.Zero, Vector3.One) * byte.MaxValue;
            (_bytes[dot * 4], _bytes[dot * 4 + 1], _bytes[dot * 4 + 2], _bytes[dot * 4 + 3]) = ((byte)share.X, (byte)share.Y, (byte)share.Z, byte.MaxValue);
        }
        return _bytes;
    }

    /// <summary>Notes for each way round how far one can see from there.</summary>
    private void LookRound(Vector2 from, float reach)
    {
        for (var ray = 0; ray < Rays; ray++)
        {
            var (sine, cosine) = MathF.SinCos(ray * MathF.Tau / Rays);
            var far = 0f;
            while (far < reach && !IsWallAt(from + new Vector2(cosine, sine) * far)) far += RayStep;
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

    public bool IsWallAt(Vector2 place) => _arena.IsWall((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y));
}
