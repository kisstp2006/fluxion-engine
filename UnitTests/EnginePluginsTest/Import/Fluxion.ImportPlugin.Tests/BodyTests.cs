// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Animation.Skeletons;
using Fluxion.Plugins.Import;
using Fluxion.Renderer3D;

/// <summary>A skinned mesh's body as a few capsules: where its vertices are, carried by its bones, as thick and as long whatever its units.</summary>
static class BodyTests
{
    /// <summary>The arm is a square bar: the corners at its ends stand this far out of a capsule as long and as thick, in its thickness, and no vertex farther.</summary>
    private static readonly float CornerOut = MathF.Sqrt(2) - 1 + 0.01f;

    public static void Run(ModelResource model, Action<bool, string> check)
    {
        var drawing = ModelMeshes3D.Prepare(model.Model);
        BodyShape.Fit(model.Rig, model.Model, drawing.Meshes);
        var held = model.Rig.Skeletons[0];
        check(held.Body is not null, "a skinned arm has a body");
        var capsules = held.Body!.Capsules.ToArray();
        check(capsules.Length is > 0 and <= Bodies3D.MostParts, $"of a few capsules ({capsules.Length})");
        var rests = new Matrix4x4[held.Skeleton.Count];
        held.Skeleton.RestGlobals(rests);
        var skinned = model.Model.Nodes.First(static node => node.Skin >= 0);
        var mesh = drawing.Meshes[skinned.Mesh];
        var bones = model.Rig.BonesOf(model.Model, skinned.Skin);
        var inverseBinds = model.Model.Skins[skinned.Skin].InverseBinds;
        var (farthest, widest) = (0f, 0f);
        foreach (var capsule in capsules) widest = MathF.Max(widest, capsule.Radius * MathF.Cbrt(MathF.Abs(rests[capsule.Bone].GetDeterminant())));
        for (var vertex = 0; vertex < mesh.VertexCount; vertex++)
        {
            var joint = mesh.Joints![vertex * 4];
            var place = Vector3.Transform(mesh.Positions[vertex], inverseBinds[joint] * rests[bones[joint]]);
            farthest = MathF.Max(farthest, capsules.Min(capsule => MathF.Abs(OffSide(place, capsule, rests[capsule.Bone]))));
        }
        check(farthest < widest * CornerOut, $"whose sides are where its vertices are: {farthest:0.000} apart at most, the widest {widest:0.000}");

        // A pose turned, moved and made twice as large, told to the world.
        var bodies = new Fluxion.Core.World.GameWorld(new Fluxion.Core.Time.FrameTime(null)).ModuleOrAdd<Bodies3D>();
        held.Body.Tell(bodies, rests, Matrix4x4.CreateScale(2) * Matrix4x4.CreateTranslation(5, 0, 0));
        var told = bodies.PartsOf(0)[0];
        var (largest, rest) = (capsules[0], rests[capsules[0].Bone]);
        check(bodies.Count == 1 && Vector3.Distance(told.From, Vector3.Transform(largest.From, rest) * 2 + new Vector3(5, 0, 0)) < 1e-3f
              && MathF.Abs(told.Radius - 2 * largest.Radius * MathF.Cbrt(MathF.Abs(rest.GetDeterminant()))) < 1e-3f, "and go and grow with the figure");
    }

    /// <summary>How far a place at rest is from a capsule's side.</summary>
    private static float OffSide(Vector3 place, in BodyCapsule capsule, in Matrix4x4 rest)
    {
        var (from, to) = (Vector3.Transform(capsule.From, rest), Vector3.Transform(capsule.To, rest));
        var along = to - from;
        var share = along.LengthSquared() > 0 ? Math.Clamp(Vector3.Dot(place - from, along) / along.LengthSquared(), 0, 1) : 0;
        return Vector3.Distance(place, from + along * share) - capsule.Radius * MathF.Cbrt(MathF.Abs(rest.GetDeterminant()));
    }
}
