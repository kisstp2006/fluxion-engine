// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text;
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Ecs;

namespace Fluxion.Animation.Skeletons;

/// <summary>A place, a turn and a size from a parent: a bone's at rest, or as a pose leaves it.</summary>
public record struct BoneTransform(Vector3 Translation, Quaternion Rotation, Vector3 Scale)
{
    public static BoneTransform Identity => new(Vector3.Zero, Quaternion.Identity, Vector3.One);

    public static BoneTransform At(Vector3 translation) => new(translation, Quaternion.Identity, Vector3.One);

    /// <summary>As a matrix a point is multiplied by, row-vector style: sized, turned, then moved.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly Matrix4x4 ToMatrix()
    {
        var matrix = Matrix4x4.CreateFromQuaternion(Rotation);
        matrix.M11 *= Scale.X; matrix.M12 *= Scale.X; matrix.M13 *= Scale.X;
        matrix.M21 *= Scale.Y; matrix.M22 *= Scale.Y; matrix.M23 *= Scale.Y;
        matrix.M31 *= Scale.Z; matrix.M32 *= Scale.Z; matrix.M33 *= Scale.Z;
        matrix.M41 = Translation.X; matrix.M42 = Translation.Y; matrix.M43 = Translation.Z;
        return matrix;
    }

    /// <summary>A point of its own space in the space it is in.</summary>
    public readonly Vector3 Apply(Vector3 point) => Translation + Vector3.Transform(point * Scale, Rotation);

    /// <summary>A point of the space it is in, in its own.</summary>
    public readonly Vector3 ApplyInverse(Vector3 point) => Vector3.Transform(point - Translation, Quaternion.Conjugate(Rotation)) / Scale;

    /// <summary>This one placed in <paramref name="parent"/>'s space: where it is from what that is in.</summary>
    public readonly BoneTransform In(in BoneTransform parent) =>
        new(parent.Apply(Translation), Quaternion.Normalize(parent.Rotation * Rotation), parent.Scale * Scale);

    /// <summary>This one, which is in the space <paramref name="parent"/> is in, from <paramref name="parent"/>.</summary>
    public readonly BoneTransform RelativeTo(in BoneTransform parent) =>
        new(parent.ApplyInverse(Translation), Quaternion.Normalize(Quaternion.Conjugate(parent.Rotation) * Rotation), Scale / parent.Scale);

    /// <summary>A matrix taken apart; the identity's parts for one that will not come apart.</summary>
    public static BoneTransform FromMatrix(in Matrix4x4 matrix) =>
        Matrix4x4.Decompose(matrix, out var scale, out var rotation, out var translation)
            ? new BoneTransform(translation, rotation, scale)
            : new BoneTransform(matrix.Translation, Quaternion.Identity, Vector3.One);
}

/// <summary>One of a skeleton's bones: its name, its parent's place (-1 for one at the skeleton's root, in the space of
/// the entity its <see cref="Skeleton3D"/> is on), where it is from that parent at rest, and what takes a vertex from
/// where a mesh it bends was made to the bone's own space.</summary>
public record struct Bone(string Name, int Parent = -1)
{
    public BoneTransform Rest { get; set; } = BoneTransform.Identity;
    public Matrix4x4 InverseBind { get; set; } = Matrix4x4.Identity;
}

/// <summary>
/// The bones a mesh is bent by: a model's, a <c>.skeleton</c> file's or one made in code, held by a
/// <see cref="Skeleton3D"/> with a pose of its own. A bone's bones are not entities: a skeleton of a hundred bones is
/// one entity, and what hangs from a bone is a <see cref="BoneAttachment3D"/> under it.
/// <code>
/// { "fluxion_skeleton": 1, "bones": [ { "name": "Hips", "position": [0, 1, 0] },
///   { "name": "Spine", "parent": 0, "position": [0, 0.2, 0], "rotation": [0, 0, 0, 1], "scale": [1, 1, 1],
///     "inverse_bind": [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, -1.2, 0, 1] } ] }
/// </code>
/// </summary>
public sealed class Skeleton
{
    public const string Extension = ".skeleton";
    public const string Header = "fluxion_skeleton";
    public const int Version = 1;
    /// <summary>The most bones a skeleton may have: what a mesh's vertex can name.</summary>
    public const int MaxBones = 1 << 16;
    private const int MatrixNumbers = 16;

    private readonly Bone[] _bones;
    private readonly int[] _order;
    private readonly Dictionary<string, int> _names = new(StringComparer.Ordinal);

    /// <summary>A skeleton of <paramref name="bones"/>; throws <see cref="InvalidDataException"/> for more than
    /// <see cref="MaxBones"/>, a parent past them, or a parent that is its own ancestor.</summary>
    public Skeleton(ReadOnlySpan<Bone> bones)
    {
        if (bones.Length > MaxBones) throw new InvalidDataException($"a skeleton of {bones.Length} bones has more than {MaxBones}");
        _bones = bones.ToArray();
        for (var at = 0; at < _bones.Length; at++)
        {
            if (_bones[at].Parent >= _bones.Length) throw new InvalidDataException($"bone {_bones[at].Name}'s parent {_bones[at].Parent} is past the bones");
            _names.TryAdd(_bones[at].Name, at);
        }
        _order = OrderOf(_bones);
    }

    /// <summary>Each bone, by its place.</summary>
    public ReadOnlySpan<Bone> Bones => _bones;

    /// <summary>Each bone's place, every parent before its children: the order a pose is worked out in.</summary>
    public ReadOnlySpan<int> Order => _order;

    public int Count => _bones.Length;

    /// <summary>The place of the bone called <paramref name="name"/> (the first of two of one name), or -1.</summary>
    public int Find(string name) => _names.TryGetValue(name, out var at) ? at : -1;

    /// <summary>Each bone's place from the skeleton's root, at rest.</summary>
    public void RestGlobals(Span<Matrix4x4> into)
    {
        foreach (var at in _order)
        {
            ref readonly var bone = ref _bones[at];
            var local = bone.Rest.ToMatrix();
            into[at] = bone.Parent >= 0 ? local * into[bone.Parent] : local;
        }
    }

    private static int[] OrderOf(Bone[] bones)
    {
        var order = new int[bones.Length];
        var placed = new bool[bones.Length];
        var count = 0;
        while (count < bones.Length)
        {
            var before = count;
            for (var at = 0; at < bones.Length; at++)
            {
                if (placed[at] || (bones[at].Parent >= 0 && !placed[bones[at].Parent])) continue;
                placed[at] = true;
                order[count++] = at;
            }
            if (count == before) throw new InvalidDataException("a skeleton's bone is its own ancestor");
        }
        return order;
    }

    /// <summary>A <c>.skeleton</c> file's skeleton; throws <see cref="InvalidDataException"/> for what is not one.</summary>
    public static Skeleton Read(ReadOnlySpan<byte> bytes)
    {
        using var document = JsonDocument.Parse(bytes.ToArray(), HandWrittenJson.Document);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(Header, out var version) || version.GetInt32() != Version)
            throw new InvalidDataException($"not a skeleton of version {Version}");
        var bones = new List<Bone>();
        if (root.TryGetProperty("bones", out var list))
            foreach (var given in list.EnumerateArray())
            {
                var parent = given.TryGetProperty("parent", out var held) && held.ValueKind == JsonValueKind.Number ? held.GetInt32() : -1;
                var rotation = Numbers(given, "rotation", 4, [0, 0, 0, 1]);
                var inverse = Numbers(given, "inverse_bind", MatrixNumbers, [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1]);
                bones.Add(new Bone(given.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "", parent)
                {
                    Rest = new BoneTransform(Vector(Numbers(given, "position", 3, [0, 0, 0])),
                        Quaternion.Normalize(new Quaternion(rotation[0], rotation[1], rotation[2], rotation[3])), Vector(Numbers(given, "scale", 3, [1, 1, 1]))),
                    InverseBind = new Matrix4x4(inverse[0], inverse[1], inverse[2], inverse[3], inverse[4], inverse[5], inverse[6], inverse[7],
                        inverse[8], inverse[9], inverse[10], inverse[11], inverse[12], inverse[13], inverse[14], inverse[15]),
                });
            }
        return new Skeleton(CollectionsMarshal.AsSpan(bones));
    }

    /// <summary>The skeleton as a <c>.skeleton</c> file's text.</summary>
    public string Write()
    {
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber(Header, Version);
            json.WriteStartArray("bones");
            foreach (var bone in _bones)
            {
                json.WriteStartObject();
                json.WriteString("name", bone.Name);
                if (bone.Parent >= 0) json.WriteNumber("parent", bone.Parent);
                var rest = bone.Rest;
                WriteNumbers(json, "position", [rest.Translation.X, rest.Translation.Y, rest.Translation.Z]);
                WriteNumbers(json, "rotation", [rest.Rotation.X, rest.Rotation.Y, rest.Rotation.Z, rest.Rotation.W]);
                WriteNumbers(json, "scale", [rest.Scale.X, rest.Scale.Y, rest.Scale.Z]);
                var inverse = bone.InverseBind;
                WriteNumbers(json, "inverse_bind", [inverse.M11, inverse.M12, inverse.M13, inverse.M14, inverse.M21, inverse.M22, inverse.M23, inverse.M24,
                    inverse.M31, inverse.M32, inverse.M33, inverse.M34, inverse.M41, inverse.M42, inverse.M43, inverse.M44]);
                json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private static float[] Numbers(JsonElement owner, string key, int count, float[] defaults)
    {
        if (!owner.TryGetProperty(key, out var list) || list.ValueKind != JsonValueKind.Array || list.GetArrayLength() != count) return defaults;
        var numbers = new float[count];
        var at = 0;
        foreach (var number in list.EnumerateArray()) numbers[at++] = number.GetSingle();
        return numbers;
    }

    private static Vector3 Vector(float[] numbers) => new(numbers[0], numbers[1], numbers[2]);

    private static void WriteNumbers(Utf8JsonWriter json, string key, ReadOnlySpan<float> numbers)
    {
        json.WriteStartArray(key);
        foreach (var number in numbers) json.WriteNumberValue(number);
        json.WriteEndArray();
    }
}

/// <summary>Reads <c>.skeleton</c> files.</summary>
public sealed class SkeletonLoader : ResourceLoader<Skeleton, Skeleton>
{
    public override IReadOnlyList<string> Endings => [Skeleton.Extension];

    protected override Skeleton Decode(byte[] bytes, string path) => Skeleton.Read(bytes);

    protected override Skeleton Create(Skeleton decoded, string path) => decoded;
}

/// <summary>A skeleton on an entity, with a pose of its own: where each of its bones is now, as an animation or a
/// script left it. A mesh it bends is drawn in the entity's space.</summary>
[Component(Name = "Skeleton3D", SnakeCaseFields = true)]
public struct Skeleton3D
{
    public Handle<Skeleton> Skeleton;
    /// <summary>Whether its bones are drawn, each a line to its parent, with the debug drawing.</summary>
    public bool ShowBones;
    /// <summary>Whether the light from everywhere is darker round the meshes it bends, so that the figure stands on the ground and does
    /// not seem to float.</summary>
    public bool AmbientShadow = true;

    public Skeleton3D() { }

    public static Skeleton3D Of(Handle<Skeleton> skeleton) => new() { Skeleton = skeleton };
}

/// <summary>A bone's name, kept as its number in <see cref="Clips.AnimationNames"/> while the game runs; a scene has the
/// name.</summary>
public readonly record struct BoneName(int Number) : ISceneNamed<BoneName>
{
    public static implicit operator BoneName(string name) => new(Clips.AnimationNames.Intern(name));

    public override string ToString() => Clips.AnimationNames.TextOf(Number);

    static BoneName ISceneNamed<BoneName>.Read(SceneReader reader, ref Utf8JsonReader json, string key) => reader.Text(ref json, key);

    static void ISceneNamed<BoneName>.Write(SceneWriter writer, BoneName bone) => writer.TextValue(bone.ToString());
}

/// <summary>An entity under a <see cref="Skeleton3D"/>'s, moved to the bone of its name each frame: its transform the
/// bone's place in the skeleton's space. What hangs under it moves with it: a prop in a hand, a hat. In a model it has to be
/// the child of the part that has the <see cref="Skeleton3D"/>, which is seldom the model's root.</summary>
[Component(Name = "BoneAttachment3D", SnakeCaseFields = true)]
public struct BoneAttachment3D
{
    public BoneName Bone;

    public static BoneAttachment3D Of(string bone) => new() { Bone = bone };

    public readonly string BoneName => Bone.ToString();
}

/// <summary>The names of a mesh's morphs, by their places: what a morph's track finds its weight by.</summary>
public sealed class MorphSet(IReadOnlyList<string> names)
{
    private readonly string[] _names = [.. names];

    public ReadOnlySpan<string> Names => _names;
    public int Count => _names.Length;

    /// <summary>The morph's place, or -1.</summary>
    public int Find(string name) => Array.IndexOf(_names, name);
}

/// <summary>How far each morph of a mesh is drawn, by its place among them: nought as the mesh was made, one all the
/// way, each move added. <see cref="Morphs"/> names them, for a morph's track.</summary>
[Component(Name = "MorphWeights3D", SnakeCaseFields = true)]
public struct MorphWeights3D
{
    /// <summary>The most morphs a mesh draws.</summary>
    public const int MaxMorphs = 128;

    public Handle<MorphSet> Morphs;
    public MorphWeightArray Weights;

    public static MorphWeights3D Of(Handle<MorphSet> morphs) => new() { Morphs = morphs };

    /// <summary>Whether the first <paramref name="count"/> weights are all nought: the mesh as it was made.</summary>
    public readonly bool Still(int count)
    {
        ReadOnlySpan<float> weights = Weights;
        foreach (var weight in weights[..Math.Min(count, MaxMorphs)])
            if (weight != 0) return false;
        return true;
    }
}

/// <summary>A morph's weight for each of the most a mesh draws.</summary>
[InlineArray(MorphWeights3D.MaxMorphs)]
public struct MorphWeightArray
{
    private float _first;
}
