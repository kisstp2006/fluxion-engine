// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.SampleMaker.Showcase;

/// <summary>Noise that begins again after a whole number of steps, for pictures that are laid beside themselves without a seam.</summary>
internal static class TiledNoise
{
    /// <summary>A number nought to one that belongs to a cell.</summary>
    public static float OfCell(int x, int y, int z = 0)
    {
        var bits = (uint)x * 1597334677u ^ (uint)y * 3812015801u ^ (uint)z * 2798796415u;
        bits = (bits ^ bits >> 15) * 2246822519u;
        bits = (bits ^ bits >> 13) * 3266489917u;
        return (bits ^ bits >> 16) / (float)uint.MaxValue;
    }

    /// <summary>Soft hills and hollows of one size, about minus one to one, that begin again after <paramref name="period"/> steps.</summary>
    public static float Soft(Vector3 place, int period)
    {
        var floor = new Vector3(MathF.Floor(place.X), MathF.Floor(place.Y), MathF.Floor(place.Z));
        var at = place - floor;
        var eased = at * at * at * (at * (at * 6 - new Vector3(15)) + new Vector3(10));
        var sum = 0f;
        for (var corner = 0; corner < 8; corner++)
        {
            var step = new Vector3(corner & 1, corner >> 1 & 1, corner >> 2);
            var cell = floor + step;
            int Wrapped(float number) => ((int)number % period + period) % period;
            var (x, y, z) = (Wrapped(cell.X), Wrapped(cell.Y), Wrapped(cell.Z));
            // A slope through the corner, each its own way.
            var (sine, cosine) = MathF.SinCos(OfCell(x, y, z) * MathF.Tau);
            var up = OfCell(y, z, x) * 2 - 1;
            var flat = MathF.Sqrt(1 - up * up);
            var share = Vector3.One - step + (step * 2 - Vector3.One) * eased;
            sum += Vector3.Dot(new(cosine * flat, sine * flat, up), at - step) * share.X * share.Y * share.Z;
        }
        return sum * 1.6f;
    }

    /// <summary>Clouds: noise over noise, each twice as fine and half as strong as the one before.</summary>
    public static float Clouds(Vector3 place, int period, int layers = 5)
    {
        var (sum, strength) = (0f, 0.5f);
        for (var layer = 0; layer < layers; layer++, place *= 2, period *= 2, strength /= 2) sum += Soft(place + new Vector3(0, 0, layer * 7.3f), period) * strength;
        return sum;
    }

    /// <summary>Points strewn over a net of cells: how far the nearest and the next one are, and a number of the nearest one's own.</summary>
    public static (float Nearest, float Next, float Own) Cells(Vector2 place, int period, float disorder = 1)
    {
        var (column, row) = ((int)MathF.Floor(place.X), (int)MathF.Floor(place.Y));
        var (nearest, next, own) = (float.MaxValue, float.MaxValue, 0f);
        for (var beside = 0; beside < 25; beside++)
        {
            var (x, y) = (column + beside % 5 - 2, row + beside / 5 - 2);
            var (cellX, cellY) = ((x % period + period) % period, (y % period + period) % period);
            var strewn = new Vector2(OfCell(cellX, cellY, 1), OfCell(cellX, cellY, 2)) - new Vector2(0.5f);
            var away = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f) + strewn * disorder, place);
            if (away < nearest) (next, nearest, own) = (nearest, away, OfCell(cellX, cellY, 3));
            else if (away < next) next = away;
        }
        return (nearest, next, own);
    }
}
