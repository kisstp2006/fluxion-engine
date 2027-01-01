// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Animation.Skeletons;
using Fluxion.Import;
using Fluxion.Renderer3D;

namespace Fluxion.Plugins.Import;

/// <summary>A part of a body that a bone carries, in the bone's own space: every place at most <paramref name="Radius"/> from the line between two.</summary>
internal readonly record struct BodyCapsule(int Bone, Vector3 From, Vector3 To, float Radius)
{
    public float Volume => MathF.PI * Radius * Radius * (Vector3.Distance(From, To) + Radius * 4 / 3);
}

/// <summary>About where the meshes that one skeleton bends are, clothes and hair and all: a few capsules, one for each bone that carries
/// enough of them. Fitted once, as the model is loaded.</summary>
internal sealed class BodyShape
{
    /// <summary>A bone whose vertices reach no farther than this share of the whole body is a part of its parent's: fingers of their hand,
    /// and a hand of its arm.</summary>
    private const float OwnPartFrom = 0.1f;
    /// <summary>A capsule smaller than this share of the largest shades nothing that is seen.</summary>
    private const float LeastShare = 0.01f;
    /// <summary>The share of a part's vertices that may stand out at each end of its capsule, so that no lock of hair makes it long.</summary>
    private const float LeftOutAtEnd = 0.04f;
    /// <summary>A capsule needs no more vertices than these of a whole body, and some at least.</summary>
    private const int MostRead = 40_000, LeastVertices = 8;
    private const int JointsPerVertex = 4;
    /// <summary>Turns of the power method: enough for a way that only has to look right.</summary>
    private const int AxisSteps = 12;

    private readonly BodyCapsule[] _capsules;

    private BodyShape(BodyCapsule[] capsules) => _capsules = capsules;

    internal ReadOnlySpan<BodyCapsule> Capsules => _capsules;

    /// <summary>Tells where the body is, its bones where <paramref name="globals"/> has them in the skeleton's space, and that
    /// <paramref name="placed"/> in the world.</summary>
    public void Tell(Bodies3D bodies, ReadOnlySpan<Matrix4x4> globals, in Matrix4x4 placed)
    {
        Span<BodyPart3D> parts = stackalloc BodyPart3D[Bodies3D.MostParts];
        var count = 0;
        foreach (ref readonly var capsule in _capsules.AsSpan())
        {
            if (capsule.Bone >= globals.Length) continue;
            var bone = globals[capsule.Bone] * placed;
            parts[count++] = new BodyPart3D(Vector3.Transform(capsule.From, bone), Vector3.Transform(capsule.To, bone), capsule.Radius * SizeOf(bone));
        }
        bodies.Add(parts[..count]);
    }

    /// <summary>Gives each of <paramref name="rig"/>'s skeletons the shape of what it bends of <paramref name="meshes"/>.</summary>
    public static void Fit(ModelRig rig, ImportedModel model, IReadOnlyList<Mesh3D> meshes)
    {
        for (var skeleton = 0; skeleton < rig.Skeletons.Count; skeleton++)
        {
            var bones = rig.Skeletons[skeleton].Skeleton;
            var rests = new Matrix4x4[bones.Count];
            bones.RestGlobals(rests);
            var carried = new List<Vector3>[bones.Count];
            for (var bone = 0; bone < carried.Length; bone++) carried[bone] = [];
            foreach (var node in model.Nodes)
                if (node.Skin >= 0 && node.Skin < rig.SkeletonOfSkin.Length && rig.SkeletonOfSkin[node.Skin] == skeleton && node.Mesh >= 0 && node.Mesh < meshes.Count)
                    Gather(carried, meshes[node.Mesh], rig.BonesOf(model, node.Skin), model.Skins[node.Skin].InverseBinds, rests);
            rig.Skeletons[skeleton].Body = Of(bones, rests, carried);
        }
    }

    /// <summary>Gives each bone the mesh's vertices it carries most of, where they are at rest in the skeleton's space.</summary>
    private static void Gather(List<Vector3>[] carried, Mesh3D mesh, int[] bones, ReadOnlySpan<Matrix4x4> inverseBinds, Matrix4x4[] rests)
    {
        if (mesh.Joints is not { } joints || mesh.Weights is not { } weights) return;
        var toRest = new Matrix4x4[bones.Length];
        for (var joint = 0; joint < bones.Length; joint++)
            if (bones[joint] >= 0) toRest[joint] = inverseBinds[joint] * rests[bones[joint]];
        var step = Math.Max(mesh.VertexCount / MostRead, 1);
        for (var vertex = 0; vertex < mesh.VertexCount; vertex += step)
        {
            var (heaviest, most) = (-1, 0f);
            for (var at = 0; at < JointsPerVertex; at++)
                if (weights[vertex][at] > most) (heaviest, most) = (joints[vertex * JointsPerVertex + at], weights[vertex][at]);
            if ((uint)heaviest < (uint)bones.Length && bones[heaviest] >= 0) carried[bones[heaviest]].Add(Vector3.Transform(mesh.Positions[vertex], toRest[heaviest]));
        }
    }

    private static BodyShape? Of(Skeleton skeleton, Matrix4x4[] rests, List<Vector3>[] carried)
    {
        var whole = ReachOf(carried.SelectMany(static places => places));
        var order = skeleton.Order;
        for (var at = order.Length - 1; at >= 0; at--)
        {
            var (places, parent) = (carried[order[at]], skeleton.Bones[order[at]].Parent);
            if (parent < 0 || places.Count == 0 || (places.Count >= LeastVertices && ReachOf(places) >= whole * OwnPartFrom)) continue;
            carried[parent].AddRange(places);
            places.Clear();
        }
        var found = new List<BodyCapsule>();
        for (var bone = 0; bone < carried.Length; bone++)
        {
            if (carried[bone].Count < LeastVertices || !Matrix4x4.Invert(rests[bone], out var toBone)) continue;
            var (from, to, radius) = Round(CollectionsMarshal.AsSpan(carried[bone]));
            if (radius > 0) found.Add(new BodyCapsule(bone, Vector3.Transform(from, toBone), Vector3.Transform(to, toBone), radius * SizeOf(toBone)));
        }
        if (found.Count == 0) return null;
        // In the skeleton's space, where all are as large as each other's sizes say.
        found.Sort((one, other) => VolumeAtRest(other).CompareTo(VolumeAtRest(one)));
        var least = VolumeAtRest(found[0]) * LeastShare;
        return new BodyShape([.. found.Take(Bodies3D.MostParts).Where(capsule => VolumeAtRest(capsule) > least)]);

        float VolumeAtRest(BodyCapsule capsule) => capsule.Volume * MathF.Pow(SizeOf(rests[capsule.Bone]), 3);
    }

    /// <summary>How far from their middle places reach.</summary>
    private static float ReachOf(IEnumerable<Vector3> places)
    {
        var (low, high) = (new Vector3(float.MaxValue), new Vector3(float.MinValue));
        foreach (var place in places) (low, high) = (Vector3.Min(low, place), Vector3.Max(high, place));
        return low.X > high.X ? 0 : Vector3.Distance(low, high) / 2;
    }

    /// <summary>The capsule along the way the places are spread the most, as thick as they are far from it on average.</summary>
    private static (Vector3 From, Vector3 To, float Radius) Round(ReadOnlySpan<Vector3> places)
    {
        var middle = Vector3.Zero;
        foreach (var place in places) middle += place;
        middle /= places.Length;
        var axis = LongestWay(places, middle);
        var along = new float[places.Length];
        var apart = 0f;
        for (var at = 0; at < along.Length; at++)
        {
            var from = places[at] - middle;
            along[at] = Vector3.Dot(from, axis);
            apart += (from - axis * along[at]).LengthSquared();
        }
        Array.Sort(along);
        var radius = MathF.Sqrt(apart / along.Length);
        var leftOut = (int)(along.Length * LeftOutAtEnd);
        var (low, high) = (along[leftOut] + radius, along[along.Length - 1 - leftOut] - radius);
        if (low > high) low = high = (low + high) / 2;
        return (middle + axis * low, middle + axis * high, radius);
    }

    private static Vector3 LongestWay(ReadOnlySpan<Vector3> places, Vector3 middle)
    {
        var (x, y, z) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
        foreach (var place in places)
        {
            var from = place - middle;
            (x, y, z) = (x + from * from.X, y + from * from.Y, z + from * from.Z);
        }
        // The spread's own widest row is never at right angles to the way looked for.
        var way = x.LengthSquared() > y.LengthSquared() ? x : y;
        if (z.LengthSquared() > way.LengthSquared()) way = z;
        for (var step = 0; step < AxisSteps && way.LengthSquared() > 0; step++)
        {
            way = Vector3.Normalize(way);
            way = new Vector3(Vector3.Dot(x, way), Vector3.Dot(y, way), Vector3.Dot(z, way));
        }
        return way.LengthSquared() > 0 ? Vector3.Normalize(way) : Vector3.UnitY;
    }

    /// <summary>How many times as large a matrix makes a thing, over its three ways.</summary>
    private static float SizeOf(in Matrix4x4 matrix) => MathF.Cbrt(MathF.Abs(matrix.GetDeterminant()));
}
