// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Import;
using Fluxion.Renderer3D;

/// <summary>The avatar's skin (the model FLUXION_TEST_VRM names, its materials lit as glTF's metal and roughness say,
/// though an avatar's are drawn by MToon), its
/// face close up in a dark room lit by a flashlight from the side and in the sun: drawn with its light spread under the
/// skin and without, the spread neither making nor losing light, softening the face and leaving no checkerboard. The
/// pictures are kept in the tests' folder, for a person to look at.</summary>
static class Skin
{
    /// <summary>What a skin material's name has in it, in the exporters avatars come from.</summary>
    private const string SkinWord = "skin";
    private const float FrameSeconds = 0.1f;
    private const int Settling = 40, Gathering = 12;
    /// <summary>How far the spread picture's mean may be from the plain one's, as a share of it.</summary>
    private const float EnergyShare = 0.04f;
    /// <summary>The frames the skin's mask is drawn over, and how much brighter, of 255, a pixel of the metallic view
    /// gets when the skin is made all metal, to be skin.</summary>
    private const int MaskFrames = 4, MaskLevel = 64;
    /// <summary>How much more a checkerboard of two by two pixels the spread picture may show than the plain one, in
    /// levels of 255 on average.</summary>
    private const float CheckerLevels = 0.5f;
    /// <summary>How far the face's middle is above the head's bone, where the avatar names no eyes; how far the camera
    /// stands from it.</summary>
    private const float HeadToFace = 0.07f, CameraAway = 0.45f, HalfDegrees = MathF.PI / 180 * 15;

    /// <summary>The face's middle and the ways it looks, up and to its side.</summary>
    private readonly record struct Face(Vector3 Middle, Vector3 Front, Vector3 Up, Vector3 Side);

    private sealed record Scene(string Name, Action<Stage, Face> Light, float Ambient, Vector4 Background);

    private static readonly Scene[] Scenes =
    [
        new("dark room", Flashlight, 0.3f, new Vector4(0, 0, 0, 1)),
        new("sun", Sun, 8000, new Vector4(0.45f, 0.65f, 1, 1)),
    ];

    public static void Run(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, string file, string folder, Action<bool, string> check)
    {
        using var model = ImportedModel.Read(File.ReadAllBytes(file));
        var face = FaceOf(model);
        check(face is not null, $"{path}: the avatar has a head");
        if (face is null) return;
        Directory.CreateDirectory(Path.Combine(folder, "skin"));
        foreach (var scene in Scenes) Draw(graphics, files, path, model, face.Value, folder, scene, check);
    }

    /// <summary>The avatar's face: between its eyes' bones, or a little above its head's where it names no eyes,
    /// looking the way the avatar's front is; none where it has no head.</summary>
    private static Face? FaceOf(ImportedModel model)
    {
        if (model.Avatar is not { } avatar) return null;
        var (head, leftEye, rightEye) = (ImportedModel.None, ImportedModel.None, ImportedModel.None);
        for (var bone = 0; bone < ImportedModel.HumanBoneCount; bone++)
            switch (ImportedModel.HumanBoneName(bone))
            {
                case "head": head = avatar.HumanBones[bone]; break;
                case "leftEye": leftEye = avatar.HumanBones[bone]; break;
                case "rightEye": rightEye = avatar.HumanBones[bone]; break;
            }
        if (head == ImportedModel.None) return null;
        var middle = leftEye != ImportedModel.None && rightEye != ImportedModel.None
            ? (Models.Global(model, leftEye).Translation + Models.Global(model, rightEye).Translation) / 2
            : Models.Global(model, head).Translation + new Vector3(0, HeadToFace, 0);
        var front = Vector3.Normalize(avatar.Front);
        return new Face(middle, front, Vector3.UnitY, Vector3.Normalize(Vector3.Cross(Vector3.UnitY, front)));
    }

    private static void Draw(GraphicsDevice graphics, GameFiles files, GeometryPath3D path, ImportedModel model, Face face, string folder, Scene scene,
        Action<bool, string> check)
    {
        using var stage = new Stage(graphics, files, path, FrameSeconds);
        stage.Scene.DebugView = DebugView3D.None;
        stage.World.Spawn(new Environment3D { AmbientIntensity = scene.Ambient });
        stage.World.Spawn(new Background3D { Color = scene.Background });
        stage.Camera.Add(new Exposure3D { AdaptToBright = 6, AdaptToDark = 6 });
        stage.Camera.Get<Camera3D>().Value = Camera3D.Perspective(2 * HalfDegrees, 0.05f, 50) with { Jitter = true };
        var spawned = new Models.Spawned();
        Models.Spawn(stage, model, "avatar", spawned);
        // The face at rest: no morph pulls at it.
        foreach (var (entity, count) in spawned.Morphed) stage.Deformations.MorphWeights(entity.Id, count).Fill(0);
        var eye = face.Middle + face.Front * CameraAway;
        stage.Camera.Get<Transform3D>().Value = Transform3D.At(eye) with { Rotation = DarkAndBright.Facing(face.Middle - eye) };
        scene.Light(stage, face);
        var skins = new List<Material>();
        foreach (var handle in spawned.Meshes)
            foreach (var surface in stage.Resources.Get(handle)!.Surfaces)
            {
                if (stage.Resources.Get(surface.Material) is not { } material) continue;
                if (material.Unlit || material.Toon is not null)
                {
                    material.Unlit = false;
                    material.Toon = null;
                    material.Changed();
                }
                if (material.Name.Contains(SkinWord, StringComparison.OrdinalIgnoreCase) && !skins.Contains(material)) skins.Add(material);
            }
        var what = $"{path}, the avatar's skin in the {scene.Name}";
        check(skins.Count > 0, $"{what}: the avatar has skin ({skins.Count} materials)");
        var skin = SkinMask(stage, skins, (int)graphics.Width);
        var skinPixels = skin.Count(inside => inside);
        check(skinPixels > 0, $"{what}: the skin is seen ({skinPixels} pixels)");
        stage.Draw(Settling);
        var plain = stage.Draw(Gathering);
        graphics.SaveCapture(Path.Combine(folder, "skin", $"{graphics.Device.Backend}-{path}-{scene.Name}-plain.png"));
        foreach (var material in skins)
        {
            material.Subsurface = 1;
            material.Changed();
        }
        var spread = stage.Draw(Gathering);
        graphics.SaveCapture(Path.Combine(folder, "skin", $"{graphics.Device.Backend}-{path}-{scene.Name}-spread.png"));
        var width = (int)graphics.Width;
        var (plainMean, spreadMean) = (Mean(plain), Mean(spread));
        check(Limit.AtMost(MathF.Abs(spreadMean - plainMean), plainMean * EnergyShare),
            $"{what}: light spread under the skin is neither made nor lost: a mean of {spreadMean:0.00} against {plainMean:0.00}");
        var (plainEdges, spreadEdges) = (Edges(plain, skin, width), Edges(spread, skin, width));
        check(Limit.Below(spreadEdges, plainEdges), $"{what}: the spread light softens the skin: red changes by {spreadEdges:0.000} a pixel against {plainEdges:0.000}");
        var (plainChecker, spreadChecker) = (Checker(plain, skin, width), Checker(spread, skin, width));
        check(Limit.AtMost(spreadChecker, plainChecker + CheckerLevels), $"{what}: no checkerboard is left: {spreadChecker:0.000} against {plainChecker:0.000}");
    }

    /// <summary>The pixels of skin, a pixel in from its edges so that what borders it is left out: those the metallic
    /// view shows brighter when the skin's materials are made all metal for a moment.</summary>
    private static bool[] SkinMask(Stage stage, List<Material> skins, int width)
    {
        var view = stage.Scene.DebugView;
        stage.Scene.DebugView = DebugView3D.Metallic;
        var before = stage.Draw(MaskFrames);
        var metallic = skins.Select(material => material.Metallic).ToArray();
        foreach (var material in skins)
        {
            material.Metallic = 1;
            material.Changed();
        }
        var after = stage.Draw(MaskFrames);
        for (var at = 0; at < skins.Count; at++)
        {
            skins[at].Metallic = metallic[at];
            skins[at].Changed();
        }
        stage.Scene.DebugView = view;
        var height = before.Length / 4 / width;
        var metal = new bool[width * height];
        for (var pixel = 0; pixel < metal.Length; pixel++) metal[pixel] = after[pixel * 4] - before[pixel * 4] >= MaskLevel;
        var inside = new bool[metal.Length];
        for (var y = 1; y < height - 1; y++)
            for (var x = 1; x < width - 1; x++)
            {
                var pixel = y * width + x;
                inside[pixel] = metal[pixel] && metal[pixel - 1] && metal[pixel + 1] && metal[pixel - width] && metal[pixel + width];
            }
        return inside;
    }

    /// <summary>A flashlight from the face's side, a little above and in front.</summary>
    private static void Flashlight(Stage stage, Face face)
    {
        var from = face.Middle + face.Side * 0.6f + face.Up * 0.15f + face.Front * 0.5f;
        stage.World.Spawn(Transform3D.At(from) with { Rotation = DarkAndBright.Facing(face.Middle - from) },
            new SpotLight3D { Intensity = 300, Angle = 0.4f, Blend = 0.3f, Range = 10, Radius = 0.03f });
    }

    /// <summary>The sun high on the face's side and in front of it.</summary>
    private static void Sun(Stage stage, Face face) =>
        stage.World.Spawn(Transform3D.At(0, 10, 0) with { Rotation = DarkAndBright.Facing(-(face.Side * 0.7f + face.Up * 0.55f + face.Front * 0.45f)) },
            new DirectionalLight3D { Illuminance = 100_000, Color = new Color(1, 0.97f, 0.92f) });

    private static float Mean(byte[] picture)
    {
        long sum = 0;
        for (var at = 0; at < picture.Length; at += 4) sum += picture[at] + picture[at + 1] + picture[at + 2];
        return sum / (picture.Length / 4f * 3);
    }

    /// <summary>How much red changes from a pixel to the next across and down, on average over the skin.</summary>
    private static float Edges(byte[] picture, bool[] skin, int width)
    {
        var height = picture.Length / 4 / width;
        var (sum, count) = (0L, 0);
        for (var y = 0; y < height - 1; y++)
            for (var x = 0; x < width - 1; x++)
            {
                if (!skin[y * width + x]) continue;
                var at = (y * width + x) * 4;
                sum += Math.Abs(picture[at] - picture[at + 4]) + Math.Abs(picture[at] - picture[at + width * 4]);
                count++;
            }
        return count == 0 ? 0 : sum / (float)count;
    }

    /// <summary>How much of a checkerboard of two by two pixels red shows, on average over the skin.</summary>
    private static float Checker(byte[] picture, bool[] skin, int width)
    {
        var height = picture.Length / 4 / width;
        var (sum, count) = (0L, 0);
        for (var y = 0; y < height - 1; y++)
            for (var x = 0; x < width - 1; x++)
            {
                if (!skin[y * width + x]) continue;
                var at = (y * width + x) * 4;
                sum += Math.Abs(picture[at] + picture[at + width * 4 + 4] - picture[at + 4] - picture[at + width * 4]);
                count++;
            }
        return count == 0 ? 0 : sum / (float)count;
    }
}
