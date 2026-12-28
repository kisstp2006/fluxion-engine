// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Text;

namespace Fluxion.SampleMaker;

/// <summary>One surface of a model, which is given its material by its name: places, each with the way it faces and a point of the
/// material's pictures, and corners, three to a triangle, that say which places belong together.</summary>
internal sealed record ModelPart(string Name, List<Vector3> Places, List<Vector3> Normals, List<Vector2> Pictures, List<int> Corners)
{
    public ModelPart(string name) : this(name, [], [], [], []) { }
}

/// <summary>Writes a model of one mesh as a <c>.glb</c> file.</summary>
internal static class ModelFile
{
    private const int Floats = 5126, Shorts = 5123, Wholes = 5125, CornerData = 34962, IndexData = 34963;

    public static byte[] Write(string name, IReadOnlyList<ModelPart> parts)
    {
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
            var place = Add(Bytes(part.Places.SelectMany(p => new[] { p.X, p.Y, p.Z })), CornerData, Floats, part.Places.Count, "VEC3",
                FormattableString.Invariant($",\"min\":[{least.X},{least.Y},{least.Z}],\"max\":[{most.X},{most.Y},{most.Z}]"));
            var normal = Add(Bytes(part.Normals.SelectMany(n => new[] { n.X, n.Y, n.Z })), CornerData, Floats, part.Normals.Count, "VEC3");
            var picture = Add(Bytes(part.Pictures.SelectMany(p => new[] { p.X, p.Y })), CornerData, Floats, part.Pictures.Count, "VEC2");
            var isSmall = part.Places.Count <= ushort.MaxValue;
            var index = Add(Indices(part.Corners, isSmall), IndexData, isSmall ? Shorts : Wholes, part.Corners.Count, "SCALAR");
            materials.Add($$"""{"name":"{{part.Name}}","pbrMetallicRoughness":{"baseColorFactor":[0.6,0.6,0.6,1],"metallicFactor":0,"roughnessFactor":0.5} }""");
            primitives.Add($$"""{"attributes":{"POSITION":{{place}},"NORMAL":{{normal}},"TEXCOORD_0":{{picture}}},"indices":{{index}},"material":{{materials.Count - 1}}}""");
        }
        var json = $$"""{"asset":{"version":"2.0","generator":"Fluxion's sample maker"},"scene":0,"scenes":[{"nodes":[0]}],"nodes":[{"name":"{{name}}","mesh":0}],"meshes":[{"name":"{{name}}","primitives":[{{string.Join(',', primitives)}}]}],"materials":[{{string.Join(',', materials)}}],"accessors":[{{string.Join(',', accessors)}}],"bufferViews":[{{string.Join(',', views)}}],"buffers":[{"byteLength":{{data.Length}}}]}""";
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

    private static byte[] Indices(List<int> corners, bool areSmall)
    {
        var bytes = new byte[corners.Count * (areSmall ? sizeof(ushort) : sizeof(uint))];
        for (var at = 0; at < corners.Count; at++)
            if (areSmall) BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at * sizeof(ushort)), (ushort)corners[at]);
            else BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at * sizeof(uint)), (uint)corners[at]);
        return bytes;
    }

    private static byte[] Bytes(IEnumerable<float> numbers) => [.. numbers.SelectMany(BitConverter.GetBytes)];
}
