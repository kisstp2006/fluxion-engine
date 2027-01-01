// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Renderer3D;

/// <summary>The box round a thing where it stands, turned as it is: its middle, and the way from there to three of its sides.</summary>
internal readonly record struct PlacedBox(Vector3 Middle, Vector3 Across, Vector3 Up, Vector3 Along)
{
    /// <param name="box">The box in the thing's own space.</param>
    /// <param name="more">How much farther out each side is, in that space.</param>
    public static PlacedBox Of((Vector3 Low, Vector3 High) box, float more, in Matrix4x4 world)
    {
        var half = (box.High - box.Low) / 2 + new Vector3(more);
        return new(Vector3.Transform((box.Low + box.High) / 2, world), Vector3.TransformNormal(Vector3.UnitX * half.X, world), Vector3.TransformNormal(Vector3.UnitY * half.Y, world),
            Vector3.TransformNormal(Vector3.UnitZ * half.Z, world));
    }
}
