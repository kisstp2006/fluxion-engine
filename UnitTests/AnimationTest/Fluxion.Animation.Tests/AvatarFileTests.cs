// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Humanoid;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Spatial;
using Fluxion.Plugins.Import;
using static Fluxion.Animation.Tests.Checks;

namespace Fluxion.Animation.Tests;

/// <summary>Avatars written here, a VRM 0.x and a VRM 1.0: what each says of itself, its look, who sees its face, and the
/// hair that swings on its head.</summary>
internal static class AvatarFileTests
{
    private const float Tolerance = 1e-5f;

    /// <summary>A body of four bones, a face hung on its head, and hair of a bone with two on it.</summary>
    private const string Body = """
        "scene": 0, "scenes": [ { "nodes": [ 0 ] } ],
        "nodes": [
          { "name": "hips", "translation": [ 0, 1, 0 ], "children": [ 1 ] },
          { "name": "spine", "translation": [ 0, 0.2, 0 ], "children": [ 2 ] },
          { "name": "head", "translation": [ 0, 0.3, 0 ], "children": [ 3, 4 ] },
          { "name": "face", "mesh": 0 },
          { "name": "hair", "translation": [ 0, 0.1, 0.1 ], "children": [ 5, 6 ] },
          { "name": "curl", "translation": [ 0.1, 0, 0 ] },
          { "name": "lock", "translation": [ 0, -0.2, 0 ] } ],
        "meshes": [ { "name": "face", "primitives": [ { "attributes": { "POSITION": 0 } } ] } ],
        "buffers": [ { "byteLength": 36 } ], "bufferViews": [ { "buffer": 0, "byteLength": 36 } ],
        "accessors": [ { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [ 0, 0, 0 ], "max": [ 1, 1, 0 ] } ]
        """;

    private const string Older = """
        { "asset": { "version": "2.0" }, "extensionsUsed": [ "VRM" ], BODY,
          "extensions": { "VRM": { "specVersion": "0.0", "exporterVersion": "made here",
            "meta": { "title": "Old", "version": "3", "author": "Someone", "contactInformation": "a letter", "reference": "a drawing", "allowedUserName": "Everyone",
                      "violentUssageName": "Allow", "sexualUssageName": "Disallow", "commercialUssageName": "Allow", "licenseName": "CC_BY_NC" },
            "humanoid": { "humanBones": [ { "bone": "hips", "node": 0 }, { "bone": "spine", "node": 1 }, { "bone": "head", "node": 2 } ] },
            "firstPerson": { "firstPersonBone": 2, "firstPersonBoneOffset": { "x": 0, "y": 0.08, "z": 0.02 }, "lookAtTypeName": "BlendShape",
              "meshAnnotations": [ { "mesh": 0, "firstPersonFlag": "ThirdPersonOnly" } ],
              "lookAtHorizontalInner": { "xRange": 40, "yRange": 0.5 }, "lookAtHorizontalOuter": { "xRange": 50, "yRange": 1 },
              "lookAtVerticalDown": { "xRange": 60, "yRange": 1 }, "lookAtVerticalUp": { "xRange": 0, "yRange": 1 } },
            "secondaryAnimation": {
              "boneGroups": [ { "comment": "hair", "stiffiness": 0.5, "gravityPower": 0.25, "gravityDir": { "x": 0, "y": -1, "z": 0.5 }, "dragForce": 0.3,
                                "center": -1, "hitRadius": 0.03, "bones": [ 4 ], "colliderGroups": [ 0 ] } ],
              "colliderGroups": [ { "node": 2, "colliders": [ { "offset": { "x": 0.1, "y": 0.2, "z": 0.3 }, "radius": 0.15 } ] } ] } } } }
        """;

    private const string Newer = """
        { "asset": { "version": "2.0" }, "extensionsUsed": [ "VRMC_vrm", "VRMC_springBone" ], BODY,
          "extensions": {
            "VRMC_vrm": { "specVersion": "1.0",
              "meta": { "name": "New", "authors": [ "One", "Two" ], "licenseUrl": "https://vrm.dev/licenses/1.0/", "avatarPermission": "anyone at all",
                        "commercialUsage": "corporation", "creditNotation": "unnecessary", "modification": "allowModification" },
              "humanoid": { "humanBones": { "hips": { "node": 0 }, "spine": { "node": 1 }, "head": { "node": 2 } } },
              "lookAt": { "type": "expression", "rangeMapHorizontalInner": { "inputMaxValue": 0, "outputScale": 1 } },
              "firstPerson": { "meshAnnotations": [ { "node": 3, "type": "both" } ] },
              "expressions": { "preset": { "happy": { "isBinary": true, "overrideMouth": "blend" } } } },
            "VRMC_springBone": { "specVersion": "1.0",
              "colliders": [ { "node": 2, "shape": { "capsule": { "offset": [ 0, 0.1, 0 ], "radius": 0.1, "tail": [ 0, 0.2, 0 ] } } } ],
              "colliderGroups": [ { "colliders": [ 0 ] }, { "colliders": [ 0 ] } ],
              "springs": [ { "name": "hair", "joints": [ { "node": 4, "stiffness": 2 }, { "node": 6 } ], "colliderGroups": [ 0, 1 ], "center": 0 },
                           { "name": "head", "joints": [ { "node": 2 }, { "node": 4 } ] } ] } } }
        """;

    public static void Run()
    {
        OlderAvatarIsRead();
        NewerAvatarIsRead();
        OlderHairSwings();
    }

    private static ModelResource Read(string text, string source, float scale = 1)
    {
        float[] corners = [0, 0, 0, 1, 0, 0, 0, 1, 0];
        return ModelImporter.Import(ModelTests.Glb(Encoding.UTF8.GetBytes(text.Replace("BODY", Body)), MemoryMarshal.AsBytes(corners.AsSpan()).ToArray()),
                                    new ModelImportSettings { Scale = scale }, source: source);
    }

    private static void OlderAvatarIsRead()
    {
        var said = new List<string>();
        var ear = new Ear(said);
        Log.AddWriter(ear);
        using var model = Read(Older, "older.vrm", scale: 2);
        Log.RemoveWriter(ear);
        var rig = model.Rig.Humanoid!;
        var meta = rig.Meta;
        Check(meta is { Name: "Old", Version: "3", SpecVersion: "0.0", Authors: ["Someone"], Contact: "a letter", References: ["a drawing"], LicenseName: "CC_BY_NC" },
              "a VRM 0.x says who made it, of what and by what licence");
        Check(meta is { Users: AllowedUsers.Everyone, Commerce: AllowedCommerce.PersonalNonProfit, Modification: AllowedModification.AllowedAndRedistributed,
                        Redistribution: true, CreditNeeded: true, ViolentUse: true, SexualUse: false, PoliticalOrReligiousUse: null, AntisocialOrHatefulUse: null },
              "and what may be done with it, its licence's word over its own, and nothing of what 0.x has no word for");

        var look = rig.LookAt;
        Check(look is { Kind: LookAtKind.Expression, HorizontalInner: (40, 0.5f), HorizontalOuter: (50, 1), VerticalDown: (60, 1), VerticalUp: (90, 1) },
              "it looks by its expressions, as far as its maps say, one with no range mended");
        Near(new Vector3(0, 0.16f, -0.04f), look.Offset, "from its eyes, as big as the model was read", Tolerance);
        Check(rig.FirstPerson is [{ Path: "hips/spine/head/face", Kind: FirstPersonKind.ThirdPersonOnly }], "its face is for others to see");

        Check(rig.Springs is [{ Name: "hair", Joints.Length: 3, Colliders: [0], Center: null }], "its hair swings, every bone under the one named");
        var joints = rig.Springs[0].Joints;
        Check(joints[0].Place.Path == "hips/spine/head/hair" && joints[1].Place.Path.EndsWith("curl", StringComparison.Ordinal) && joints[2].Place.Path.EndsWith("lock", StringComparison.Ordinal),
              "each before those on it");
        Check(joints.All(joint => joint is { Stiffness: 0.5f, GravityPower: 0.25f, Drag: 0.3f, HitRadius: 0.06f }), "as its group says");
        Near(new Vector3(0, -1, -0.5f), joints[0].GravityDirection, "pulled its way, Unity's forward the model's back", Tolerance);
        Near(new Vector3(0.2f, 0, 0), joints[0].Tail, "one with bones on it to the first of them", Tolerance);
        Near(new Vector3(0, -0.14f, 0), joints[2].Tail, "one with none to seven centimetres past it, twice as big here", Tolerance);
        Check(rig.Colliders is [{ Place.Path: "hips/spine/head", Radius: 0.3f, Tail: null }], "a ball on its head keeps it out");
        Near(new Vector3(0.2f, 0.4f, -0.6f), rig.Colliders[0].Offset, "where the file puts it", Tolerance);
        Check(said.Exists(line => line.StartsWith("older.vrm: the look's vertical up map", StringComparison.Ordinal)), "what was mended is in the log");
    }

    private static void NewerAvatarIsRead()
    {
        using var model = Read(Newer, "newer.vrm");
        var rig = model.Rig.Humanoid!;
        Check(rig.Meta is { Name: "New", SpecVersion: "1.0", Authors: ["One", "Two"], LicenseUrl: "https://vrm.dev/licenses/1.0/", Users: AllowedUsers.OnlyAuthor,
                            Commerce: AllowedCommerce.Corporation, Modification: AllowedModification.Allowed, CreditNeeded: false, ViolentUse: false },
              "a VRM 1.0 says what it allows, and the least where it says what 1.0 has not");
        Check(rig.LookAt is { Kind: LookAtKind.Expression, HorizontalInner: (90, 1), HorizontalOuter: (90, 1) }, "a look by expressions goes to all of one where it does not say");
        Check(rig.FirstPerson is [{ Path: "hips/spine/head/face", Kind: FirstPersonKind.Both }], "all see its face");
        Check(rig.Springs is [{ Name: "head", Joints.Length: 1 }, { Name: "hair", Colliders: [0], Center.Path: "hips" }], "the spring nearest its root before the one it carries");
        Check(rig.Springs[1].Joints is [{ Stiffness: 2 }], "the last joint is where the one before it points");
        Near(new Vector3(0, -0.2f, 0), rig.Springs[1].Joints[0].Tail, "at its place", Tolerance);
        Check(rig.Colliders is [{ Tail: not null, Radius: 0.1f }], "a capsule on its head");
        Check(model.Rig.Expressions!.Expressions.First(held => held.Name == "happy") is { Binary: true, OverrideMouth: ExpressionOverride.Blend, OverrideBlink: ExpressionOverride.None },
              "and what its smile does to its mouth");
    }

    private static void OlderHairSwings()
    {
        var (application, world) = Apps.QuarterSecondApp();
        var model = Read(Older, "older.vrm");
        model.Rig.AddTo(application.Resources, "res://older.vrm", model);
        var root = ModelScenes.Spawn(world, model, "Older");
        for (var frame = 0; frame < 8; frame++) world.Step();
        var hair = root.FindPath("hips/spine/head/hair").Get<Transform3D>();
        var before = hair.Value.Rotation;
        root.Get<Transform3D>().Value.Position += new Vector3(0, 0, 0.5f);
        world.Step();
        Check(MathF.Abs(Quaternion.Dot(before, hair.Value.Rotation)) < 0.999f, "the hair of a VRM 0.x is left behind as it moves");
    }

    private sealed class Ear(List<string> said) : LogWriter
    {
        public override void Write(in LogEntry entry) => said.Add(entry.Text);
    }
}
