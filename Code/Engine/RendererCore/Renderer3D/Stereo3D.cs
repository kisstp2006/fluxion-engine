// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>The angles from an eye's forward axis to its picture's edges, in radians; left and down negative, as OpenXR
/// gives them.</summary>
public readonly record struct FieldOfView3D(float Left, float Right, float Up, float Down);

/// <summary>One eye: where it is in the current camera's space, what it sees, the images it draws into,
/// <see cref="Width"/> × <see cref="Height"/> each, colour in any format the tone pass draws, depth
/// <see cref="Format.Depth32Float"/> or none; and what its headset's lens hides of them, or null for nothing.</summary>
public struct StereoEye3D
{
    public Vector3 Position;
    public Quaternion Rotation;
    public FieldOfView3D Lens;
    public Texture Color, Depth;
    public uint Width, Height;
    public HiddenArea3D? Hidden;
}
