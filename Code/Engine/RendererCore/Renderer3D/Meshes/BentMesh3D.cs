// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Collections.Concurrent;

namespace Fluxion.Renderer3D;

/// <summary>A mesh moved by its morphs and then its bones on the processor, as skin.fxs moves it on the card.</summary>
internal static class BentMesh3D
{
    private const int JointsPerVertex = 4;
    /// <summary>What one thread takes at a time.</summary>
    private const int VerticesAtOnce = 1024;

    /// <summary>Its corners in the world.</summary>
    /// <param name="into">Has a place for each corner of the mesh.</param>
    public static void Place(Mesh3D mesh, Matrix4x4 toWorld, Deformations3D.Entry? bent, Vector3[] into)
    {
        mesh.Positions.CopyTo(into, 0);
        Morph(mesh, bent, into, null);
        var isSkinned = IsSkinned(mesh, bent);
        InParts(mesh.Positions.Length, (from, to) =>
        {
            for (var vertex = from; vertex < to; vertex++) into[vertex] = Vector3.Transform(into[vertex], isSkinned ? BonesAt(mesh, vertex, bent!) * toWorld : toWorld);
        });
    }

    /// <summary>Its corners and normals in the world.</summary>
    public static (Vector3[] Positions, Vector3[] Normals) InWorld(Mesh3D mesh, Matrix4x4 toWorld, Deformations3D.Entry? bent)
    {
        var positions = (Vector3[])mesh.Positions.Clone();
        var normals = (Vector3[])mesh.Normals.Clone();
        Morph(mesh, bent, positions, normals);
        var isSkinned = IsSkinned(mesh, bent);
        InParts(positions.Length, (from, to) =>
        {
            for (var vertex = from; vertex < to; vertex++)
            {
                var matrix = isSkinned ? BonesAt(mesh, vertex, bent!) * toWorld : toWorld;
                positions[vertex] = Vector3.Transform(positions[vertex], matrix);
                // Normals turn by the inverse's transpose, so that they stand upright on a surface stretched one way.
                normals[vertex] = Matrix4x4.Invert(matrix, out var inverse)
                    ? Vector3.Normalize(Vector3.TransformNormal(normals[vertex], Matrix4x4.Transpose(inverse)))
                    : normals[vertex];
            }
        });
        return (positions, normals);
    }

    /// <summary>Whether bones or morphs move it from how it was made.</summary>
    public static bool IsBent(Mesh3D mesh, Deformations3D.Entry? bent) =>
        IsSkinned(mesh, bent) || mesh.MorphCount > 0 && bent is not null && bent.Weights.AsSpan(0, bent.WeightCount).ContainsAnyExcept(0f);

    private static bool IsSkinned(Mesh3D mesh, Deformations3D.Entry? bent) => mesh.Skinned && bent is { BoneCount: > 0 };

    private static void Morph(Mesh3D mesh, Deformations3D.Entry? bent, Vector3[] positions, Vector3[]? normals)
    {
        for (var morph = 0; morph < Math.Min(bent?.WeightCount ?? 0, mesh.MorphCount); morph++)
        {
            var weight = bent!.Weights[morph];
            if (weight == 0) continue;
            foreach (var delta in mesh.Morphs![morph])
            {
                positions[delta.Vertex] += delta.Position * weight;
                if (normals is not null) normals[delta.Vertex] += delta.Normal * weight;
            }
        }
    }

    private static void InParts(int count, Action<int, int> work)
    {
        if (count <= VerticesAtOnce) work(0, count);
        else Parallel.ForEach(Partitioner.Create(0, count, VerticesAtOnce), part => work(part.Item1, part.Item2));
    }

    private static Matrix4x4 BonesAt(Mesh3D mesh, int vertex, Deformations3D.Entry bent)
    {
        var weights = mesh.Weights![vertex];
        var sum = default(Matrix4x4);
        var total = 0f;
        for (var joint = 0; joint < JointsPerVertex; joint++)
        {
            var bone = mesh.Joints![vertex * JointsPerVertex + joint];
            if (weights[joint] <= 0 || bone >= bent.BoneCount) continue;
            sum += bent.Bones[bone] * weights[joint];
            total += weights[joint];
        }
        return total > 0 ? sum * (1 / total) : Matrix4x4.Identity;
    }
}
