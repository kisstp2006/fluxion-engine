// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>When a <see cref="ReflectionProbe3D"/> sees the world.</summary>
public enum ProbeUpdate3D : byte
{
    /// <summary>Once, when it appears, and again when the renderer is asked to: light that does not change.</summary>
    Once,
    /// <summary>Over and over, a face a frame between the realtime probes.</summary>
    Realtime,
}

/// <summary>What smooth surfaces reflect, and what rough ones scatter, inside a box: the world as seen from the probe's place,
/// all round, kept as an octahedral map with a roughness level for each blur of a glossy lobe (the split sum of Karis 2013) and an
/// irradiance map. Every surface the probe's box holds takes its light in place of the sky's, fading toward the box's sides over
/// <see cref="BlendDistance"/>; with <see cref="BoxProjection"/> the reflected ray is followed to the box's side and looked up from
/// where the probe saw it (Lagarde and Zanuttini 2012), so a room's reflections stand where its walls are. Where boxes overlap
/// the higher <see cref="Priority"/> and then the smaller box weigh more. A probe sees the world without any probe's light, so
/// nothing reflects itself. The box is along the world's axes, whatever the entity's turn.</summary>
[Component(Name = "ReflectionProbe3D", SnakeCaseFields = true)]
public struct ReflectionProbe3D
{
    /// <summary>Half the box's size along the world's axes, in metres, before the transform's scale.</summary>
    public Vector3 Extents = new(5, 3, 5);
    /// <summary>Where it sees the world from, from its middle: a point clear of anything, at a person's eye in a room.</summary>
    public Vector3 CaptureOffset;
    /// <summary>Whether a reflected ray is followed to the box's side and looked up from where the probe saw it: right for a room,
    /// whose walls are its box.</summary>
    public bool BoxProjection = true;
    /// <summary>How far in from its sides its light fades in, in metres.</summary>
    public float BlendDistance = 1;
    /// <summary>What its light is multiplied by.</summary>
    public float Intensity = 1;
    /// <summary>Where boxes overlap, the higher weighs more; of two the same, the smaller box.</summary>
    public short Priority;
    public ProbeUpdate3D Update;
    /// <summary>Whether the lights' live shadows are drawn into what it sees: off is quicker, and right where a lightmap holds them.</summary>
    public bool Shadows = true;
    /// <summary>The render layers it sees.</summary>
    [LayersOf(Core.Project.LayerKind.Render3D)] public uint CullMask = uint.MaxValue;
    /// <summary>The nearest and the furthest it sees, in metres.</summary>
    public float Near = 0.1f, Far = 300;

    public ReflectionProbe3D() { }
}
