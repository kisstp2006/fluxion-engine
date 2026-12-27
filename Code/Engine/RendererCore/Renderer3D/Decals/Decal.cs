// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What a <see cref="Decal3D"/> lands on: the surfaces inside its box as they are drawn, the bent characters it
/// touches, drawn once into each one's own decal layer, or both.</summary>
public enum DecalTargets3D : byte
{
    Surfaces,
    /// <summary>Every bent (skinned or morphed) mesh its box reaches when it is first seen: drawn once in the mesh's
    /// pictures' space, so it moves with the body and costs nothing a frame after.</summary>
    Characters,
    Both,
}

/// <summary>A picture laid onto whatever is inside a box in the 3D world, beside a <c>Transform3D</c>: a bullet's hole
/// in a wall, a scorch on a floor, a puddle, a painted line, blood on a character. It is shone along the box's own -z,
/// its top the box's +y, onto every lit surface inside that faces it, bending over a corner as the surface does. Each
/// channel of the surface is blended on its own: the colour by <see cref="Tint"/>'s alpha, the normal, roughness,
/// metal, occlusion and emission each by its own blend; all of it by the coverage of its pictures' alpha, or a soft
/// round dot where it has none. Thousands are drawn, binned with the lights, laid in <see cref="SortOrder"/> and then in
/// the order they were first drawn. Bent meshes take a decal only through <see cref="DecalTargets3D.Characters"/>. With
/// a <see cref="Lifetime"/> it fades over its last <see cref="Fade"/> seconds and is despawned when its time is
/// up.</summary>
[Component(Name = "Decal", SnakeCaseFields = true)]
public struct Decal3D
{
    /// <summary>The colour laid on, by its alpha. None is a soft round dot of <see cref="Tint"/>.</summary>
    public Handle<Picture> Texture;
    /// <summary>The box's whole size along its own axes, in metres, before its transform's scale: how wide and tall the
    /// picture is, and how deep into what it is laid on it reaches.</summary>
    public Vector3 Size = new(1, 1, 0.5f);
    /// <summary>Multiplied into the picture; its alpha is how much of the surface's colour it covers.</summary>
    [SavedAs("color")] public Color Tint = Color.White;
    /// <summary>How long it lasts, in seconds: nought for ever.</summary>
    public float Lifetime;
    /// <summary>Over how many of its last seconds it fades away.</summary>
    public float Fade = 1;
    /// <summary>How long it has been there, in seconds: counted for one with a <see cref="Lifetime"/>.</summary>
    [Result] public float Age;
    /// <summary>A normal map laid on (linear, glTF's way up), its x along the box's +x and its y along its +y.</summary>
    public Handle<Picture> NormalTexture;
    /// <summary>How much of the surface's normal the normal map replaces where the decal covers it.</summary>
    public float NormalBlend = 1;
    /// <summary>Occlusion in red, roughness in green and metal in blue, as glTF's pictures keep them (linear): what
    /// <see cref="Roughness"/> and <see cref="Metallic"/> are multiplied by, and the occlusion laid on.</summary>
    public Handle<Picture> SurfaceTexture;
    public float Roughness = 0.5f;
    /// <summary>How much of the surface's roughness the decal's replaces: nought leaves it.</summary>
    public float RoughnessBlend;
    public float Metallic;
    /// <summary>How much of the surface's metal the decal's replaces: nought leaves it.</summary>
    public float MetallicBlend;
    /// <summary>How much of the surface's occlusion the decal's (its surface picture's red) replaces.</summary>
    public float OcclusionBlend;
    /// <summary>The light it gives off of its own, <see cref="EmissionIntensity"/> nits of this colour, times its
    /// emission picture.</summary>
    [SavedAs("emission")] public Color EmissionColor = Color.Black;
    public float EmissionIntensity;
    public Handle<Picture> EmissionTexture;
    /// <summary>How much of the surface's own emission the decal's replaces: nought leaves it.</summary>
    public float EmissionBlend;
    /// <summary>Laid over every decal of a lower order where they overlap; those of one order in the order they were
    /// first drawn.</summary>
    public int SortOrder;
    public DecalTargets3D Targets = DecalTargets3D.Surfaces;
    /// <summary>How much a surface has to face the decal to take all of it, as the cosine of the angle between them: from edge on, which
    /// takes none, up to it the decal fades in. Nought lays all of it on whatever faces its way at all, as paint round a barrel.</summary>
    [Range(0, 1)] public float AngleFade = 0.35f;
    /// <summary>The share of the box's depth, at its near and at its far end, over which the decal fades out: nought cuts it off there.</summary>
    [Range(0, 1)] public float DepthFade = 0.25f;

    public Decal3D() { }

    public readonly bool OnSurfaces => Targets != DecalTargets3D.Characters;
    public readonly bool OnCharacters => Targets != DecalTargets3D.Surfaces;

    /// <summary>How much of a decal is left, from one to nought: one until its last <see cref="Fade"/> seconds, and one
    /// always for a decal that lasts.</summary>
    public readonly float Fading
    {
        get
        {
            if (!(Lifetime > 0)) return 1;
            var left = Lifetime - Age;
            if (left <= 0) return 0;
            if (!(Fade > 0)) return 1;
            return MathF.Min(left / Fade, 1);
        }
    }
}

/// <summary>Every decal with a lifetime grows older by the frame's time, and those whose time is up are despawned with
/// what hangs from them.</summary>
[RunIn(Phase.Late, Pause = PauseBehavior.Always)]
public sealed class AgeDecals : GameSystem
{
    private readonly List<EntityId> _over = [];

    protected override void Update()
    {
        var delta = Time.Delta;
        var running = new RunningEntities(World);
        foreach (var chunk in World.Entities.Query<Decal3D>())
        {
            var decals = chunk.Column<Decal3D>(0);
            var entities = chunk.Entities;
            for (var row = 0; row < decals.Length; row++)
            {
                ref var decal = ref decals[row];
                if (!(decal.Lifetime > 0) || !running.Has(entities[row])) continue;
                decal.Age += delta;
                if (decal.Age >= decal.Lifetime) _over.Add(entities[row]);
            }
        }
        foreach (var entity in _over) World.Tree.Destroy(entity);
        _over.Clear();
    }
}
