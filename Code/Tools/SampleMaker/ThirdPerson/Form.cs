// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.ThirdPerson;

/// <summary>A model that is being made of simple forms, each on a surface that has a name. The same calls always make the same model.</summary>
internal sealed class Form
{
    /// <summary>A place, and the point of the material's pictures that is there.</summary>
    public readonly record struct Spot(Vector3 Place, Vector2 Picture);

    /// <summary>Places nearer than this are one.</summary>
    private const float Weld = 1e-4f;
    private const float LeastArea = 1e-9f;

    private readonly List<ModelPart> _parts = [];

    public byte[] ToGlb(string name) => ModelFile.Write(name, _parts);

    /// <summary>Has it all face up, so that it takes the light as the ground does that it stands on.</summary>
    public Form LitAsGround() => Faced((_, _) => Vector3.UnitY);

    /// <summary>Has each of its places face another way, by where it is and which way it faced: it takes the light as what faces that way.</summary>
    public Form Faced(Func<Vector3, Vector3, Vector3> way)
    {
        foreach (var part in _parts)
            for (var corner = 0; corner < part.Normals.Count; corner++) part.Normals[corner] = Vector3.Normalize(way(part.Places[corner], part.Normals[corner]));
        return this;
    }

    /// <summary>Has the points of the pictures said anew, each from its place and the point that was there: to lay a picture on it another way, or to give all of it
    /// one colour of a palette, as the showcase of shaders does.</summary>
    public Form Pictured(Func<Vector3, Vector2, Vector2> at)
    {
        foreach (var part in _parts)
            for (var corner = 0; corner < part.Pictures.Count; corner++) part.Pictures[corner] = at(part.Places[corner], part.Pictures[corner]);
        return this;
    }

    /// <summary>All of another form, moved, turned and sized.</summary>
    public Form Add(Form other, Matrix4x4 place)
    {
        foreach (var part in other._parts)
        {
            var mine = On(part.Name);
            var first = mine.Places.Count;
            mine.Places.AddRange(part.Places.Select(each => Vector3.Transform(each, place)));
            mine.Normals.AddRange(part.Normals.Select(each => Vector3.Normalize(Vector3.TransformNormal(each, place))));
            mine.Pictures.AddRange(part.Pictures);
            mine.Corners.AddRange(part.Corners.Select(corner => first + corner));
        }
        return this;
    }

    public Form Add(Form other, float x, float y, float z, float turned = 0) => Add(other, Matrix4x4.CreateRotationY(turned) * Matrix4x4.CreateTranslation(x, y, z));

    /// <summary>Rows of spots, each with the next one above it, and each going round to the right as it is seen from outside.</summary>
    /// <param name="isFlat">Whether each triangle is lit by itself, as cut stone is, rather than all as one round thing.</param>
    public Form Net(string surface, int rows, int columns, Func<int, int, Spot> at, bool isFlat = false)
    {
        var corners = new List<Spot>();
        AddNet(corners, rows, columns, at);
        return Cover(surface, corners, isFlat);
    }

    /// <summary>An outline turned round the y axis: how far from it, and how high, from below to above.</summary>
    public Form Turned(string surface, int around, ReadOnlySpan<Vector2> outline, bool isFlat = false)
    {
        var points = outline.ToArray();
        return Net(surface, points.Length, around + 1, (row, column) =>
        {
            var (sine, cosine) = MathF.SinCos(MathF.Tau * column / around);
            return new(new(points[row].X * sine, points[row].Y, points[row].X * cosine), new((float)column / around, points[row].Y));
        }, isFlat);
    }

    /// <summary>A box round the middle with round edges. Its picture goes along its longest side, a metre to one.</summary>
    /// <param name="grain">Where on the picture it begins, so that no two boards are alike.</param>
    public Form Box(string surface, Vector3 size, float round, float grain = 0)
    {
        const int steps = 2, sides = 4;
        var inner = size / 2 - new Vector3(round);
        // A ball that is pulled apart at its eight corners, and closed above and below.
        return Net(surface, 2 * (steps + 1) + 2, sides * (steps + 1) + 1, (row, column) =>
        {
            var isAbove = row > steps + 1;
            var isMiddle = row == 0 || row == 2 * (steps + 1) + 1;
            var climb = MathF.PI / 2 * (isAbove ? (row - steps - 2f) / steps : (row - 1f) / steps - 1);
            var corner = column / (steps + 1) % sides;
            var turn = MathF.PI / 2 * (corner + (float)(column % (steps + 1)) / steps);
            var way = new Vector3(MathF.Cos(climb) * MathF.Sin(turn), MathF.Sin(climb), MathF.Cos(climb) * MathF.Cos(turn));
            var place = new Vector3(corner < 2 ? inner.X : -inner.X, isAbove ? inner.Y : -inner.Y, corner is 0 or 3 ? inner.Z : -inner.Z) + way * round;
            if (isMiddle) place = new(0, isAbove ? size.Y / 2 : -size.Y / 2, 0);
            var picture = size.X >= size.Y && size.X >= size.Z ? new Vector2(place.X, place.Y + place.Z)
                : size.Y >= size.Z ? new Vector2(place.Y, place.X + place.Z) : new Vector2(place.Z, place.X + place.Y);
            return new(place, picture + new Vector2(grain, 1.7f * grain));
        });
    }

    /// <summary>A lump round the middle that is as far out each way as it is told.</summary>
    /// <param name="picture">The point of the picture for each way out.</param>
    public Form Lump(string surface, int steps, Func<Vector3, float> far, Func<Vector3, Vector2> picture, bool isFlat = false)
    {
        // The six sides of a cube blown up, which has no poles.
        var corners = new List<Spot>();
        foreach (var (right, up) in (ReadOnlySpan<(Vector3, Vector3)>)[(Vector3.UnitX, Vector3.UnitY), (-Vector3.UnitX, Vector3.UnitY), (Vector3.UnitZ, Vector3.UnitY),
                     (-Vector3.UnitZ, Vector3.UnitY), (Vector3.UnitX, -Vector3.UnitZ), (Vector3.UnitX, Vector3.UnitZ)])
        {
            var ahead = Vector3.Cross(right, up);
            AddNet(corners, steps + 1, steps + 1, (row, column) =>
            {
                var (x, y) = (MathF.Tan(MathF.PI / 4 * (2f * column / steps - 1)), MathF.Tan(MathF.PI / 4 * (2f * row / steps - 1)));
                var way = Vector3.Normalize(ahead + right * x + up * y);
                return new(way * far(way), picture(way));
            });
        }
        return Cover(surface, corners, isFlat);
    }

    /// <summary>The skin round all that is inside, whatever its shape: where what <paramref name="far"/> says of a place, how far outside it is, is
    /// nought. It is looked for in a box, whose rim has to be outside all over.</summary>
    /// <param name="step">How large the pieces of the skin are.</param>
    /// <param name="picture">The point of the picture for each place.</param>
    public Form Skin(string surface, Vector3 low, Vector3 high, float step, Func<Vector3, float> far, Func<Vector3, Vector2> picture)
    {
        var size = (high - low) / step;
        var (wide, tall, deep) = ((int)size.X + 1, (int)size.Y + 1, (int)size.Z + 1);
        Vector3 Place(int x, int y, int z) => low + new Vector3(x, y, z) * step;
        var outside = new float[(wide + 1) * (tall + 1) * (deep + 1)];
        int At(int x, int y, int z) => (z * (tall + 1) + y) * (wide + 1) + x;
        Parallel.For(0, deep + 1, z =>
        {
            for (var y = 0; y <= tall; y++)
                for (var x = 0; x <= wide; x++) outside[At(x, y, z)] = far(Place(x, y, z));
        });
        // The way out of it: where it gets farther the fastest.
        Vector3 Out(Vector3 place)
        {
            var near = step / 8;
            float Farther(Vector3 way) => far(place + way * near) - far(place - way * near);
            return Vector3.Normalize(new(Farther(Vector3.UnitX), Farther(Vector3.UnitY), Farther(Vector3.UnitZ)));
        }
        // One spot in each small cube that the skin goes through: the middle of where it cuts the cube's edges.
        Spot SpotIn(int x, int y, int z)
        {
            var (sum, cuts) = (Vector3.Zero, 0);
            for (var one = 0; one < 8; one++)
                foreach (var across in (ReadOnlySpan<int>)[1, 2, 4])
                {
                    if ((one & across) != 0) continue;
                    var two = one | across;
                    var (from, to) = ((X: x + (one & 1), Y: y + (one >> 1 & 1), Z: z + (one >> 2)), (X: x + (two & 1), Y: y + (two >> 1 & 1), Z: z + (two >> 2)));
                    var (here, there) = (outside[At(from.X, from.Y, from.Z)], outside[At(to.X, to.Y, to.Z)]);
                    if (here < 0 == there < 0) continue;
                    sum += Vector3.Lerp(Place(from.X, from.Y, from.Z), Place(to.X, to.Y, to.Z), here / (here - there));
                    cuts++;
                }
            // The middle is a little beside the skin: from there straight onto it.
            var place = sum / cuts;
            place -= Out(place) * far(place);
            return new(place, picture(place));
        }
        // Where the skin cuts an edge between two corners, the spots of the four cubes round that edge are a piece of it.
        var corners = new List<Spot>();
        for (var z = 1; z < deep; z++)
            for (var y = 1; y < tall; y++)
                for (var x = 1; x < wide; x++)
                {
                    var isInside = outside[At(x, y, z)] < 0;
                    if (isInside != outside[At(x + 1, y, z)] < 0) Piece(isInside, SpotIn(x, y - 1, z - 1), SpotIn(x, y, z - 1), SpotIn(x, y, z), SpotIn(x, y - 1, z));
                    if (isInside != outside[At(x, y + 1, z)] < 0) Piece(isInside, SpotIn(x - 1, y, z - 1), SpotIn(x - 1, y, z), SpotIn(x, y, z), SpotIn(x, y, z - 1));
                    if (isInside != outside[At(x, y, z + 1)] < 0) Piece(isInside, SpotIn(x - 1, y - 1, z), SpotIn(x, y - 1, z), SpotIn(x, y, z), SpotIn(x - 1, y, z));
                }
        return Cover(surface, corners, isFlat: false).Faced((place, _) => Out(place));

        void Piece(bool isOutward, Spot one, Spot two, Spot three, Spot four) =>
            corners.AddRange(isOutward ? [one, two, three, one, three, four] : [one, three, two, one, four, three]);
    }

    /// <summary>A rope or a trunk through some points, closed at both ends.</summary>
    /// <param name="thick">Half of how thick it is at each share of the way.</param>
    public Form Tube(string surface, int around, Func<float, float> thick, params Vector3[] through)
    {
        var last = through.Length - 1;
        var ways = through.Select((_, at) => Vector3.Normalize(through[Math.Min(at + 1, last)] - through[Math.Max(at - 1, 0)])).ToArray();
        var side = Vector3.Normalize(Vector3.Cross(ways[0], MathF.Abs(ways[0].Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX));
        var sides = new Vector3[through.Length];
        for (var at = 0; at <= last; at++) sides[at] = side = Vector3.Normalize(side - ways[at] * Vector3.Dot(side, ways[at]));
        return Net(surface, through.Length + 2, around + 1, (row, column) =>
        {
            var at = Math.Clamp(row - 1, 0, last);
            var radius = row == 0 || row == last + 2 ? 0 : thick((float)at / last);
            var (sine, cosine) = MathF.SinCos(MathF.Tau * column / around);
            return new(through[at] + (sides[at] * cosine + Vector3.Cross(ways[at], sides[at]) * sine) * radius, new((float)at / last, (float)column / around));
        });
    }

    /// <summary>A flat piece with an outline that goes round to the left, as thick as it is told, its back at nought.</summary>
    public Form Slab(string surface, float thick, float round, params Vector2[] outline)
    {
        var middle = outline.Aggregate(Vector2.Add) / outline.Length;
        ReadOnlySpan<(float In, float Out)> edge = [(0, 0), (0, thick - round), (0.3f * round, thick - 0.3f * round), (round, thick)];
        var rows = edge.ToArray();
        return Net(surface, rows.Length + 1, outline.Length + 1, (row, column) =>
        {
            var at = outline[column % outline.Length];
            var place = row == rows.Length ? middle : at - Vector2.Normalize(at - middle) * rows[row].In;
            return new(new(place, row == rows.Length ? thick : rows[row].Out), place);
        });
    }

    private static void AddNet(List<Spot> corners, int rows, int columns, Func<int, int, Spot> at)
    {
        for (var row = 0; row + 1 < rows; row++)
            for (var column = 0; column + 1 < columns; column++)
            {
                var (here, right, above, across) = (at(row, column), at(row, column + 1), at(row + 1, column), at(row + 1, column + 1));
                corners.AddRange([here, right, across]);
                corners.AddRange([here, across, above]);
            }
    }

    /// <summary>Gives each spot the way it faces, and spots of the same place one way unless they are flat.</summary>
    private Form Cover(string surface, List<Spot> corners, bool isFlat)
    {
        static (int, int, int) Cell(Vector3 place) => ((int)MathF.Round(place.X / Weld), (int)MathF.Round(place.Y / Weld), (int)MathF.Round(place.Z / Weld));
        var facing = new Dictionary<(int, int, int), Vector3>();
        var ways = new Vector3[corners.Count / 3];
        for (var triangle = 0; triangle < ways.Length; triangle++)
        {
            var (one, two, three) = (corners[3 * triangle].Place, corners[3 * triangle + 1].Place, corners[3 * triangle + 2].Place);
            // As long as it is large, so that broad sides count for more than their round edges.
            ways[triangle] = Vector3.Cross(two - one, three - one);
            foreach (var place in (ReadOnlySpan<Vector3>)[one, two, three]) facing[Cell(place)] = facing.GetValueOrDefault(Cell(place)) + ways[triangle];
        }
        var part = On(surface);
        var known = new Dictionary<((int, int, int), Vector2), int>();
        for (var triangle = 0; triangle < ways.Length; triangle++)
        {
            if (ways[triangle].Length() < LeastArea) continue;
            for (var corner = 0; corner < 3; corner++)
            {
                var (place, picture) = corners[3 * triangle + corner];
                var key = (Cell(place), picture);
                if (!isFlat && known.TryGetValue(key, out var index))
                {
                    part.Corners.Add(index);
                    continue;
                }
                if (!isFlat) known[key] = part.Places.Count;
                part.Corners.Add(part.Places.Count);
                part.Places.Add(place);
                part.Normals.Add(Vector3.Normalize(isFlat ? ways[triangle] : facing[Cell(place)]));
                part.Pictures.Add(picture);
            }
        }
        return this;
    }

    private ModelPart On(string surface)
    {
        if (_parts.Find(part => part.Name == surface) is { } there) return there;
        var made = new ModelPart(surface);
        _parts.Add(made);
        return made;
    }
}

/// <summary>What goes up and down without a pattern, and is the same each time.</summary>
internal static class Uneven
{
    /// <summary>A number from nought to one for each whole place.</summary>
    public static float At(int x, int y, int z, int seed)
    {
        var mixed = unchecked((uint)(x * 374761393 + y * 668265263 + z * 1440662683 + seed * 974634777));
        mixed = (mixed ^ (mixed >> 13)) * 1274126177;
        mixed = (mixed ^ (mixed >> 16)) * 2246822519;
        return (mixed ^ (mixed >> 15)) / (float)uint.MaxValue;
    }

    /// <summary>Soft hills from minus one to one, about one to a metre.</summary>
    public static float Soft(Vector3 place, int seed)
    {
        var cell = new Vector3(MathF.Floor(place.X), MathF.Floor(place.Y), MathF.Floor(place.Z));
        var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
        var part = place - cell;
        part = part * part * (new Vector3(3) - 2 * part);
        float Row(int up, int back) => float.Lerp(At(x, y + up, z + back, seed), At(x + 1, y + up, z + back, seed), part.X);
        return 2 * float.Lerp(float.Lerp(Row(0, 0), Row(1, 0), part.Y), float.Lerp(Row(0, 1), Row(1, 1), part.Y), part.Z) - 1;
    }

    /// <summary>Blocks beside each other, each from minus one to one as a whole, about one to a metre: how stone breaks.</summary>
    public static float Blocks(Vector3 place, int seed)
    {
        var (x, y, z) = ((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y), (int)MathF.Floor(place.Z));
        var (nearest, value) = (float.MaxValue, 0f);
        for (var at = 0; at < 27; at++)
        {
            var (i, j, k) = (x + at % 3 - 1, y + at / 3 % 3 - 1, z + at / 9 - 1);
            var middle = new Vector3(i + At(i, j, k, seed), j + At(i, j, k, seed + 1), k + At(i, j, k, seed + 2));
            var far = Vector3.DistanceSquared(middle, place);
            if (far < nearest) (nearest, value) = (far, 2 * At(i, j, k, seed + 3) - 1);
        }
        return value;
    }
}
