// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Fluxion.SampleMaker;

/// <summary>What the materials of the gallery are shown on: a ball a metre across with a groove round it, so that a
/// material is seen on a round surface, on narrow edges and in a shade, and a foot with a material of its own. As a
/// <c>.glb</c> file.</summary>
internal static class GalleryForm
{
    private const float Radius = 0.5f, FootHeight = 0.1f, NeckRadius = 0.15f;
    /// <summary>The groove: how far from the south pole its middle is, how wide and how deep it is, and how wide its edges are.</summary>
    private const float GrooveAt = 62 * MathF.PI / 180, GrooveHalf = 2.6f * MathF.PI / 180, GrooveDepth = 0.035f, GrooveEdge = 0.9f * MathF.PI / 180;
    private const int Around = 80, BallSteps = 44, GrooveSteps = 6;
    /// <summary>How often a picture goes round the ball: whole, so that it has no seam. One is then about a metre.</summary>
    private const float PicturesAround = 3;

    private sealed record Part(string Name, List<Vector3> Places, List<Vector3> Normals, List<Vector2> Pictures, List<ushort> Corners);

    public static byte[] Make() => Write([Turned("Form", Ball()), Turned("Foot", Foot())]);

    /// <summary>The ball's outline from its neck to its north pole: how far from the axis, and how high.</summary>
    private static List<Vector2> Ball()
    {
        var from = MathF.Asin(NeckRadius / Radius);
        var (low, high) = (GrooveAt - GrooveHalf - GrooveEdge, GrooveAt + GrooveHalf + GrooveEdge);
        var angles = new List<float>();
        void Go(float start, float end, int steps)
        {
            for (var step = 0; step < steps; step++) angles.Add(float.Lerp(start, end, (float)step / steps));
        }
        var below = (int)MathF.Round(BallSteps * (low - from) / (MathF.PI - from));
        Go(from, low, below);
        Go(low, high, GrooveSteps * 2);
        Go(high, MathF.PI, BallSteps - below);
        angles.Add(MathF.PI);
        return [.. angles.Select(angle =>
        {
            var away = MathF.Abs(angle - GrooveAt) - GrooveHalf;
            var inside = 1 - Math.Clamp(away / GrooveEdge, 0, 1);
            var radius = Radius - GrooveDepth * inside * inside * (3 - 2 * inside);
            return new Vector2(radius * MathF.Sin(angle), Middle - radius * MathF.Cos(angle));
        })];
    }

    private static float Middle => FootHeight + MathF.Sqrt(Radius * Radius - NeckRadius * NeckRadius);

    /// <summary>The foot's outline: a flat disc with a round edge, hollowed up to the neck.</summary>
    private static List<Vector2> Foot()
    {
        const float wide = 0.3f, edge = 0.018f;
        List<Vector2> outline = [new(0, 0), new(wide - edge, 0)];
        for (var step = 1; step <= 12; step++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI * step / 12);
            outline.Add(new(wide - edge + edge * sine, edge - edge * cosine));
        }
        for (var step = 1; step <= 10; step++)
        {
            var (sine, cosine) = MathF.SinCos(MathF.PI / 2 * step / 10);
            outline.Add(new(NeckRadius + (wide - edge - NeckRadius) * (1 - sine), 2 * edge + (FootHeight + 0.01f - 2 * edge) * (1 - cosine)));
        }
        return outline;
    }

    /// <summary>An outline turned round the y axis.</summary>
    private static Part Turned(string name, List<Vector2> outline)
    {
        var part = new Part(name, [], [], [], []);
        var along = 0f;
        for (var at = 0; at < outline.Count; at++)
        {
            if (at > 0) along += Vector2.Distance(outline[at - 1], outline[at]);
            var way = Vector2.Normalize(outline[Math.Min(at + 1, outline.Count - 1)] - outline[Math.Max(at - 1, 0)]);
            for (var step = 0; step <= Around; step++)
            {
                var (sine, cosine) = MathF.SinCos(MathF.Tau * step / Around);
                part.Places.Add(new(outline[at].X * sine, outline[at].Y, outline[at].X * cosine));
                part.Normals.Add(Vector3.Normalize(new(way.Y * sine, -way.X, way.Y * cosine)));
                part.Pictures.Add(new(PicturesAround * step / Around, -along * PicturesAround / (MathF.Tau * Radius)));
            }
        }
        for (var at = 0; at + 1 < outline.Count; at++)
        {
            for (var step = 0; step < Around; step++)
            {
                var here = at * (Around + 1) + step;
                var above = here + Around + 1;
                if (outline[at].X > 0) part.Corners.AddRange([(ushort)here, (ushort)(here + 1), (ushort)(above + 1)]);
                if (outline[at + 1].X > 1e-5f) part.Corners.AddRange([(ushort)here, (ushort)(above + 1), (ushort)above]);
            }
        }
        return part;
    }

    private static byte[] Write(Part[] parts)
    {
        const int floats = 5126, shorts = 5123, corners = 34962, indices = 34963;
        var data = new MemoryStream();
        var (views, accessors, primitives, materials) = (new List<string>(), new List<string>(), new List<string>(), new List<string>());
        int Add(byte[] bytes, int target, int kind, int count, string type, string more = "")
        {
            views.Add($$"""{"buffer":0,"byteOffset":{{data.Length}},"byteLength":{{bytes.Length}},"target":{{target}}}""");
            data.Write(bytes);
            while (data.Length % 4 != 0) data.WriteByte(0);
            accessors.Add($$"""{"bufferView":{{views.Count - 1}},"componentType":{{kind}},"count":{{count}},"type":"{{type}}"{{more}}}""");
            return accessors.Count - 1;
        }
        foreach (var part in parts)
        {
            var (least, most) = (part.Places.Aggregate(Vector3.Min), part.Places.Aggregate(Vector3.Max));
            var place = Add(Bytes(part.Places.SelectMany(p => new[] { p.X, p.Y, p.Z })), corners, floats, part.Places.Count, "VEC3",
                FormattableString.Invariant($",\"min\":[{least.X},{least.Y},{least.Z}],\"max\":[{most.X},{most.Y},{most.Z}]"));
            var normal = Add(Bytes(part.Normals.SelectMany(n => new[] { n.X, n.Y, n.Z })), corners, floats, part.Normals.Count, "VEC3");
            var picture = Add(Bytes(part.Pictures.SelectMany(p => new[] { p.X, p.Y })), corners, floats, part.Pictures.Count, "VEC2");
            var words = new byte[part.Corners.Count * 2];
            for (var at = 0; at < part.Corners.Count; at++) BinaryPrimitives.WriteUInt16LittleEndian(words.AsSpan(at * 2), part.Corners[at]);
            var index = Add(words, indices, shorts, part.Corners.Count, "SCALAR");
            materials.Add($$"""{"name":"{{part.Name}}","pbrMetallicRoughness":{"baseColorFactor":[0.6,0.6,0.6,1],"metallicFactor":0,"roughnessFactor":0.5} }""");
            primitives.Add($$"""{"attributes":{"POSITION":{{place}},"NORMAL":{{normal}},"TEXCOORD_0":{{picture}}},"indices":{{index}},"material":{{materials.Count - 1}}}""");
        }
        var json = $$"""{"asset":{"version":"2.0","generator":"Fluxion's sample maker"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"name":"Form","mesh":0}],"meshes":[{"name":"Form","primitives":[{{string.Join(',', primitives)}}]}],"materials":[{{string.Join(',', materials)}}],"accessors":[{{string.Join(',', accessors)}}],"bufferViews":[{{string.Join(',', views)}}],"buffers":[{"byteLength":{{data.Length}}}]}""";
        var text = Encoding.UTF8.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        const uint magic = 0x46546C67, version = 2, textChunk = 0x4E4F534A, dataChunk = 0x004E4942;
        writer.Write(magic);
        writer.Write(version);
        writer.Write((uint)(12 + 8 + text.Length + 8 + data.Length));
        writer.Write((uint)text.Length);
        writer.Write(textChunk);
        writer.Write(text);
        writer.Write((uint)data.Length);
        writer.Write(dataChunk);
        writer.Write(data.ToArray());
        return file.ToArray();
    }

    private static byte[] Bytes(IEnumerable<float> numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];
}
