// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Image;

/// <summary>The project the bench loads, made once and the same each time: a flat level of many large pictures, and a level in 3D
/// of models that carry their pictures, as a <c>.glb</c> from a modelling program does.</summary>
static class BenchProject
{
    public const string FlatScene = "res://flat.scene", ModelScene = "res://models.scene";
    public const int FlatPictures = 60, FlatSide = 1024;
    public const int Models = 6, PicturesAModel = 4, ModelPictureSide = 1024;
    /// <summary>A model is a wavy cloth of so many squares each way.</summary>
    private const int ClothSquares = 120;
    private const int BytesPerTexel = 4;
    /// <summary>Raised when the project is made otherwise, to be made again.</summary>
    private const string Version = "3, scenes with ids";

    /// <summary>Makes it in <paramref name="folder"/> where it is not there yet.</summary>
    public static void MakeIn(string folder)
    {
        var made = Path.Combine(folder, "made.txt");
        if (File.Exists(made) && File.ReadAllText(made) == Version) return;
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "project.fluxion"), """
            { "fluxion_project": 2, "application": { "name": "Loading bench", "main_scene": "uid://10000000-0000-4000-8000-0000000007d1" }, "export": { "graphics": ["d3d12"] }, "plugins": { "enabled": ["Renderer2D", "Renderer3D", "Import"] } }
            """);

        var flat = new List<string> { """{ "name": "Camera", "Transform2D": {}, "Camera2D": {} }""" };
        Parallel.For(0, FlatPictures, at => File.WriteAllBytes(Path.Combine(folder, $"sheet-{at}.png"), Image.EncodePng(Texels(FlatSide, at), FlatSide, FlatSide)));
        for (var at = 0; at < FlatPictures; at++)
            flat.Add($$"""{ "name": "Sprite {{at}}", "Transform2D": { "x": {{at * 20}}, "y": 100 }, "Sprite": { "texture": "{{IdOf(folder, $"sheet-{at}.png", at)}}" } }""");
        WriteScene(folder, "flat.scene", 2000, flat);

        var models = new List<string>
        {
            """{ "name": "Camera", "Transform3D": { "position": { "y": 4, "z": 14 } }, "Camera3D": {} }""",
            """{ "name": "Sun", "Transform3D": { "rotation": { "x": -0.4, "y": 0.2, "w": 0.9 } }, "DirectionalLight3D": {} }""",
        };
        Parallel.For(0, Models, at => File.WriteAllBytes(Path.Combine(folder, $"cloth-{at}.glb"), Cloth(at)));
        for (var at = 0; at < Models; at++)
            models.Add($$"""{ "uuid": "00000000-0000-4000-8000-00000000000{{at}}", "name": "Cloth {{at}}", "instance": "{{IdOf(folder, $"cloth-{at}.glb", 1000 + at)}}", "Transform3D": { "position": { "x": {{at * 3 - 8}} } } }""");
        WriteScene(folder, "models.scene", 2001, models);
        File.WriteAllText(made, Version);
    }

    private static void WriteScene(string folder, string name, int number, List<string> entities)
    {
        IdOf(folder, name, number);
        File.WriteAllText(Path.Combine(folder, name), $$"""{ "fluxion_scene": 3, "entities": [ {{string.Join(",\n", entities)}} ] }""");
    }

    private static string IdOf(string folder, string file, int number)
    {
        var id = $"uid://10000000-0000-4000-8000-{number:x12}";
        File.WriteAllText(Path.Combine(folder, file + ".uid"), id + "\n");
        return id;
    }

    /// <summary>A picture that is neither flat nor noise, so that it is packed and compressed about as a painted one is.</summary>
    private static byte[] Texels(int side, int seed)
    {
        var random = new Random(seed);
        var texels = new byte[side * side * BytesPerTexel];
        for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var at = (y * side + x) * BytesPerTexel;
                var wave = MathF.Sin(x * 0.02f + seed) * MathF.Cos(y * 0.03f - seed) * 60;
                var grain = random.Next(12);
                texels[at] = (byte)(120 + wave + grain);
                texels[at + 1] = (byte)(100 + wave / 2 + grain + (x / 64 + y / 64) % 2 * 40);
                texels[at + 2] = (byte)(90 - wave + grain);
                texels[at + 3] = byte.MaxValue;
            }
        return texels;
    }

    /// <summary>A binary glTF: one mesh a picture, each with a material of its own.</summary>
    private static byte[] Cloth(int seed)
    {
        var buffer = new MemoryStream();
        var views = new List<string>();
        int View(ReadOnlySpan<byte> bytes)
        {
            while (buffer.Length % 4 != 0) buffer.WriteByte(0);
            views.Add($$"""{ "buffer": 0, "byteOffset": {{buffer.Length}}, "byteLength": {{bytes.Length}} }""");
            buffer.Write(bytes);
            return views.Count - 1;
        }

        var (positions, normals, uvs, indices) = (new List<Vector3>(), new List<Vector3>(), new List<Vector2>(), new List<uint>());
        for (var y = 0; y <= ClothSquares; y++)
            for (var x = 0; x <= ClothSquares; x++)
            {
                var (across, up) = ((float)x / ClothSquares, (float)y / ClothSquares);
                positions.Add(new Vector3(across * 2, up * 2, MathF.Sin(across * 20 + seed) * 0.05f));
                normals.Add(Vector3.Normalize(new Vector3(-MathF.Cos(across * 20 + seed) * 0.5f, 0, 1)));
                uvs.Add(new Vector2(across, up));
                if (x == ClothSquares || y == ClothSquares) continue;
                var corner = (uint)(y * (ClothSquares + 1) + x);
                indices.AddRange([corner, corner + 1, corner + ClothSquares + 1, corner + 1, corner + ClothSquares + 2, corner + ClothSquares + 1]);
            }
        var (positionView, normalView, uvView, indexView) = (View(Bytes(positions)), View(Bytes(normals)), View(Bytes(uvs)), View(Bytes(indices)));
        var pictureViews = Enumerable.Range(0, PicturesAModel).Select(at => View(Image.EncodePng(Texels(ModelPictureSide, seed * PicturesAModel + at), ModelPictureSide, ModelPictureSide))).ToArray();
        string Each(Func<int, string> one) => string.Join(", ", Enumerable.Range(0, PicturesAModel).Select(one));
        var json = $$"""
            { "asset": { "version": "2.0" }, "scene": 0, "scenes": [ { "nodes": [{{Each(at => at.ToString(CultureInfo.InvariantCulture))}}] } ],
              "nodes": [{{Each(at => $$"""{ "mesh": {{at}}, "translation": [0, {{at * 2}}, 0] }""")}}],
              "meshes": [{{Each(at => $$"""{ "primitives": [ { "attributes": { "POSITION": 0, "NORMAL": 1, "TEXCOORD_0": 2 }, "indices": 3, "material": {{at}} } ] }""")}}],
              "materials": [{{Each(at => $$"""{ "pbrMetallicRoughness": { "baseColorTexture": { "index": {{at}} }, "metallicFactor": 0 } }""")}}],
              "textures": [{{Each(at => $$"""{ "source": {{at}} }""")}}],
              "images": [{{Each(at => $$"""{ "bufferView": {{pictureViews[at]}}, "mimeType": "image/png" }""")}}],
              "accessors": [ { "bufferView": {{positionView}}, "componentType": 5126, "count": {{positions.Count}}, "type": "VEC3", "min": [0, 0, -0.05], "max": [2, 2, 0.05] },
                { "bufferView": {{normalView}}, "componentType": 5126, "count": {{normals.Count}}, "type": "VEC3" }, { "bufferView": {{uvView}}, "componentType": 5126, "count": {{uvs.Count}}, "type": "VEC2" },
                { "bufferView": {{indexView}}, "componentType": 5125, "count": {{indices.Count}}, "type": "SCALAR" } ],
              "bufferViews": [{{string.Join(", ", views)}}], "buffers": [ { "byteLength": {{buffer.Length}} } ] }
            """;
        return Glb(Encoding.UTF8.GetBytes(json), buffer.ToArray());
    }

    private static ReadOnlySpan<byte> Bytes<T>(List<T> list) where T : unmanaged => MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(list));

    private static byte[] Glb(byte[] json, byte[] binary)
    {
        const uint Magic = 0x46546C67, FormatVersion = 2, JsonChunk = 0x4E4F534A, BinaryChunk = 0x004E4942;
        const int Header = 12, ChunkHeader = 8;
        static int Whole(int length) => (length + 3) / 4 * 4;
        var file = new byte[Header + ChunkHeader + Whole(json.Length) + ChunkHeader + Whole(binary.Length)];
        var at = 0;
        void Word(uint word)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), word);
            at += sizeof(uint);
        }
        void Chunk(uint kind, byte[] bytes, byte filler)
        {
            Word((uint)Whole(bytes.Length));
            Word(kind);
            bytes.CopyTo(file, at);
            file.AsSpan(at + bytes.Length, Whole(bytes.Length) - bytes.Length).Fill(filler);
            at += Whole(bytes.Length);
        }
        Word(Magic);
        Word(FormatVersion);
        Word((uint)file.Length);
        Chunk(JsonChunk, json, (byte)' ');
        Chunk(BinaryChunk, binary, 0);
        return file;
    }
}
