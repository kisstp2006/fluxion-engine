// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Binary;
using System.Text.Json;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;

namespace Fluxion.Plugins.Import;

/// <summary>What a VRM 1.0 says of its avatar past its bones and expressions, read from its glTF JSON: how it looks at
/// things, who sees which mesh, its spring bones and their colliders, its node constraints, and its expressions'
/// overrides.</summary>
public static class VrmExtensions
{
    private const uint BinaryMagic = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const int HeaderBytes = 12;
    private const int ChunkHeaderBytes = 8;
    private const byte OpenBrace = (byte)'{';
    private static ReadOnlySpan<byte> Blank => " \t\r\n"u8;
    /// <summary>How far past the last bone of a chain with no tail its tail is, as UniVRM has it, in metres.</summary>
    public const float EndTailLength = 0.07f;

    /// <summary>A model's glTF JSON: a <c>.glb</c>'s JSON chunk or a <c>.gltf</c>'s text; null for anything else.</summary>
    public static JsonDocument? JsonOf(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= HeaderBytes + ChunkHeaderBytes && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == BinaryMagic)
        {
            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes[HeaderBytes..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(bytes[(HeaderBytes + 4)..]) != JsonChunk || length > bytes.Length - HeaderBytes - ChunkHeaderBytes) return null;
            return JsonDocument.Parse(bytes.Slice(HeaderBytes + ChunkHeaderBytes, length).ToArray());
        }
        var start = bytes.IndexOfAnyExcept(Blank);
        return start >= 0 && bytes[start] == OpenBrace ? JsonDocument.Parse(bytes.ToArray()) : null;
    }

    /// <summary>The look, first person, springs and constraints of a VRM 1.0 into <paramref name="rig"/>, its lengths
    /// times <paramref name="scale"/>.</summary>
    public static void Read(JsonElement root, HumanoidRig rig, ModelNodes nodes, float scale)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(nodes);
        if (Extension(root, "VRMC_vrm") is { } vrm)
        {
            if (Member(vrm, "lookAt") is { } look) rig.LookAt = LookOf(look, scale);
            if (Member(vrm, "firstPerson") is { } firstPerson && Member(firstPerson, "meshAnnotations") is { } meshes)
                foreach (var mesh in Items(meshes))
                    if (NodeOf(mesh, "node", nodes) is { } node) rig.FirstPerson.Add(new FirstPersonMesh(nodes.Paths[node], FirstPersonOf(Text(mesh, "type"))));
        }
        if (Extension(root, "VRMC_springBone") is { } springs) ReadSprings(springs, rig, nodes, scale);
        if (Member(root, "nodes") is { } all)
        {
            var node = 0;
            foreach (var held in Items(all))
            {
                if (Extension(held, "VRMC_node_constraint") is { } constraint && Member(constraint, "constraint") is { } made && ConstraintOf(made, node, nodes) is { } read)
                    rig.Constraints.Add(read);
                node++;
            }
        }
    }

    /// <summary>The expression with what its VRM 1.0 says of its overrides and whether it is binary.</summary>
    public static Expression Overridden(JsonElement root, Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        if (Extension(root, "VRMC_vrm") is not { } vrm || Member(vrm, "expressions") is not { } expressions) return expression;
        var group = expression.Preset is null ? "custom" : "preset";
        if (Member(expressions, group) is not { } named || Member(named, expression.Name) is not { } said) return expression;
        return expression with
        {
            Binary = Member(said, "isBinary") is { ValueKind: JsonValueKind.True } || expression.Binary,
            OverrideBlink = OverrideOf(Text(said, "overrideBlink")),
            OverrideLookAt = OverrideOf(Text(said, "overrideLookAt")),
            OverrideMouth = OverrideOf(Text(said, "overrideMouth")),
        };
    }

    private static LookAtMaps LookOf(JsonElement look, float scale) => new()
    {
        Kind = Text(look, "type") == "expression" ? LookAtKind.Expression : LookAtKind.Bone,
        Offset = Vector(look, "offsetFromHeadBone", new Vector3(0, 0.06f, 0)) * scale,
        HorizontalInner = MapOf(look, "rangeMapHorizontalInner"),
        HorizontalOuter = MapOf(look, "rangeMapHorizontalOuter"),
        VerticalDown = MapOf(look, "rangeMapVerticalDown"),
        VerticalUp = MapOf(look, "rangeMapVerticalUp"),
    };

    private static RangeMap MapOf(JsonElement look, string name)
    {
        var made = new RangeMap();
        return Member(look, name) is { } map ? new RangeMap(Number(map, "inputMaxValue", made.InputMax), Number(map, "outputScale", made.OutputScale)) : made;
    }

    private static void ReadSprings(JsonElement springs, HumanoidRig rig, ModelNodes nodes, float scale)
    {
        var colliderOf = new List<int>();
        foreach (var collider in Items(Member(springs, "colliders")))
        {
            if (NodeOf(collider, "node", nodes) is not { } node || Member(collider, "shape") is not { } shape)
            {
                colliderOf.Add(-1);
                continue;
            }
            var (path, bone) = nodes.PlaceOf(node);
            var capsule = Member(shape, "capsule");
            var held = capsule ?? Member(shape, "sphere") ?? default;
            colliderOf.Add(rig.Colliders.Count);
            rig.Colliders.Add(new SpringCollider(new BonePlace(path, bone), Number(held, "radius", 0) * scale)
            {
                Offset = Vector(held, "offset", Vector3.Zero) * scale,
                Tail = capsule is null ? null : Vector(held, "tail", Vector3.Zero) * scale,
            });
        }
        var groups = new List<int[]>();
        foreach (var group in Items(Member(springs, "colliderGroups")))
            groups.Add([.. Items(Member(group, "colliders")).Select(at => at.TryGetInt32(out var index) && (uint)index < (uint)colliderOf.Count ? colliderOf[index] : -1)
                                                              .Where(index => index >= 0)]);
        foreach (var spring in Items(Member(springs, "springs")))
        {
            var given = Items(Member(spring, "joints")).ToArray();
            var joints = new List<SpringJoint>();
            for (var at = 0; at < given.Length; at++)
            {
                if (NodeOf(given[at], "node", nodes) is not { } node) break;
                var tail = at + 1 < given.Length && NodeOf(given[at + 1], "node", nodes) is { } next
                    ? nodes.Rests[node].ApplyInverse(nodes.Rests[next].Translation)
                    : at == 0 ? EndTailOf(node, nodes, scale) : (Vector3?)null;
                if (tail is null) break;
                var (path, bone) = nodes.PlaceOf(node);
                var joint = given[at];
                joints.Add(new SpringJoint(new BonePlace(path, bone), tail.Value)
                {
                    Rest = nodes.Locals[node].Rotation,
                    HitRadius = Number(joint, "hitRadius", 0) * scale,
                    Stiffness = Number(joint, "stiffness", 1),
                    GravityPower = Number(joint, "gravityPower", 0),
                    GravityDirection = Vector(joint, "gravityDir", -Vector3.UnitY),
                    Drag = Number(joint, "dragForce", 0.5f),
                });
            }
            if (joints.Count == 0) continue;
            var colliders = Items(Member(spring, "colliderGroups"))
                .SelectMany(at => at.TryGetInt32(out var index) && (uint)index < (uint)groups.Count ? groups[index] : []).Distinct().ToArray();
            var center = NodeOf(spring, "center", nodes) is { } centerNode ? nodes.PlaceOf(centerNode) : ((string, string)?)null;
            rig.Springs.Add(new Spring(Text(spring, "name"), [.. joints])
            {
                Colliders = colliders,
                Center = center is var (centerPath, centerBone) ? new BonePlace(centerPath, centerBone) : null,
            });
        }
    }

    /// <summary>A point a little past a lone joint, along the way from what it hangs from to it, in its own space.</summary>
    private static Vector3 EndTailOf(int node, ModelNodes nodes, float scale)
    {
        var place = nodes.Rests[node];
        var way = place.Translation - nodes.ParentRestOf(node).Translation;
        var along = way.LengthSquared() > 0 ? Vector3.Normalize(way) : Vector3.UnitY;
        return place.ApplyInverse(place.Translation + along * (EndTailLength * scale));
    }

    private static NodeConstraint? ConstraintOf(JsonElement made, int node, ModelNodes nodes)
    {
        foreach (var (name, kind) in (ReadOnlySpan<(string, ConstraintKind)>)[("roll", ConstraintKind.Roll), ("aim", ConstraintKind.Aim), ("rotation", ConstraintKind.Rotation)])
        {
            if (Member(made, name) is not { } held || NodeOf(held, "source", nodes) is not { } source) continue;
            var (destinationPath, destinationBone) = nodes.PlaceOf(node);
            var (sourcePath, sourceBone) = nodes.PlaceOf(source);
            return new NodeConstraint(kind, new BonePlace(destinationPath, destinationBone), new BonePlace(sourcePath, sourceBone))
            {
                Axis = AxisOf(Text(held, kind == ConstraintKind.Roll ? "rollAxis" : "aimAxis")),
                Weight = Number(held, "weight", 1),
                SourceRest = nodes.Locals[source].Rotation,
                DestinationRest = nodes.Locals[node].Rotation,
            };
        }
        return null;
    }

    private static ConstraintAxis AxisOf(string name) => name switch
    {
        "X" or "PositiveX" => ConstraintAxis.PositiveX,
        "NegativeX" => ConstraintAxis.NegativeX,
        "Y" or "PositiveY" => ConstraintAxis.PositiveY,
        "NegativeY" => ConstraintAxis.NegativeY,
        "Z" or "PositiveZ" => ConstraintAxis.PositiveZ,
        "NegativeZ" => ConstraintAxis.NegativeZ,
        _ => ConstraintAxis.PositiveX,
    };

    private static FirstPersonKind FirstPersonOf(string name) => name switch
    {
        "both" => FirstPersonKind.Both,
        "thirdPersonOnly" => FirstPersonKind.ThirdPersonOnly,
        "firstPersonOnly" => FirstPersonKind.FirstPersonOnly,
        _ => FirstPersonKind.Auto,
    };

    private static ExpressionOverride OverrideOf(string name) => name switch
    {
        "block" => ExpressionOverride.Block,
        "blend" => ExpressionOverride.Blend,
        _ => ExpressionOverride.None,
    };

    private static JsonElement? Extension(JsonElement held, string name) =>
        Member(held, "extensions") is { } extensions ? Member(extensions, name) : null;

    private static JsonElement? Member(JsonElement held, string name) =>
        held.ValueKind == JsonValueKind.Object && held.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null ? value : null;

    private static IEnumerable<JsonElement> Items(JsonElement? held) =>
        held is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static string Text(JsonElement held, string name) => Member(held, name) is { ValueKind: JsonValueKind.String } text ? text.GetString()! : "";

    private static float Number(JsonElement held, string name, float otherwise) =>
        Member(held, name) is { ValueKind: JsonValueKind.Number } number ? number.GetSingle() : otherwise;

    private static int? NodeOf(JsonElement held, string name, ModelNodes nodes) =>
        Member(held, name) is { ValueKind: JsonValueKind.Number } number && number.TryGetInt32(out var node) && (uint)node < (uint)nodes.Count ? node : null;

    private static Vector3 Vector(JsonElement held, string name, Vector3 otherwise)
    {
        if (Member(held, name) is not { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() < 3) return otherwise;
        return new Vector3(array[0].GetSingle(), array[1].GetSingle(), array[2].GetSingle());
    }
}
