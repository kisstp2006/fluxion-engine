// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Core.Assets;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>How an inverted-hull outline's width is said.</summary>
public enum OutlineWidth3D : byte
{
    None,
    /// <summary>In metres in the world, thinner as it goes away.</summary>
    World,
    /// <summary>As a share of the screen's height, the same at every distance.</summary>
    Screen,
}

/// <summary>The part of a character a toon surface is, which says what its extras do: a face's skin takes its face
/// shadow from an SDF map or from normals made round the head, hair takes highlights along its strands and casts a
/// shadow on the face.</summary>
public enum ToonPart3D : byte
{
    Body,
    Face,
    /// <summary>Eyes, brows, lashes and the mouth: shaded as the face is, without its shadow shape.</summary>
    FaceDetail,
    Hair,
}

/// <summary>A surface drawn by VRM's MToon 1.0, by the specification's names, so that an avatar looks as UniVRM and
/// three-vrm draw it, with the anime extras over it. The material's colour, picture, normal map, emission and alpha are
/// MToon's base colour, normal and emissive. The light of every lamp is stepped between the shade colour and the lit
/// colour by the shading shift and the toony factor; the light from everywhere is evened out by the GI equalization;
/// the matcap and the parametric rim are added over it, lit as the rim lighting mix says; an outline is drawn round it
/// as wide as the outline width says. A colour here is linear.</summary>
[AssetGroup]
public sealed class ToonSurface
{
    private const string ShadeSection = "Shade", RimSection = "Rim", MatcapSection = "Matcap", OutlineSection = "Outline", CharacterSection = "Face and hair",
        MovingSection = "Moving pictures";

    /// <summary>How bright a plain material's shade is, of its colour.</summary>
    private const float UsualShade = 0.5f;

    /// <summary>The toon surface a plain material is: its colour in the light, and half as bright in the shade. Its metal, its
    /// coat and what goes through it do not show.</summary>
    public static ToonSurface Of(Material material) => new()
    {
        ShadeColor = new Vector3(material.Color.X, material.Color.Y, material.Color.Z) * UsualShade, ShadeMultiplyPicture = material.Picture,
    };

    /// <summary>What part of a character it is.</summary>
    [Category(CharacterSection)] public ToonPart3D Part { get; set; }

    /// <summary>The colour where the light does not reach, times <see cref="ShadeMultiplyPicture"/>.</summary>
    [Category(ShadeSection), LinearColor] public Vector3 ShadeColor { get; set; }
    /// <summary>Times the shade colour.</summary>
    [Category(ShadeSection), SavedAs("shade_multiply_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(ShadeColor))] public Handle<Picture> ShadeMultiplyPicture { get; set; }
    /// <summary>Moves where light turns to shade, from minus one to one, plus
    /// <see cref="ShadingShiftPicture"/> times <see cref="ShadingShiftPictureScale"/>.</summary>
    [Category(ShadeSection), Range(-1, 1)] public float ShadingShift { get; set; }
    /// <summary>Moves the line from light to shade where it is not black.</summary>
    [Category(ShadeSection), SavedAs("shading_shift_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(ShadingShiftPictureScale)), SavedWith(Material.ChannelKey, nameof(ShadingShiftChannel))]
    public Handle<Picture> ShadingShiftPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel ShadingShiftChannel { get; set; }
    /// <summary>How far its picture moves that line.</summary>
    [Category(ShadeSection), SavedAs("shading_shift_texture_scale"), Usual(0, 1)] public float ShadingShiftPictureScale { get; set; } = 1;
    /// <summary>How sharp the step from light to shade is: nought as smooth as Lambert's, one a hard line.</summary>
    [Category(ShadeSection), Range(0, 1)] public float ShadingToony { get; set; } = 0.9f;
    /// <summary>How evenly the light from everywhere falls: nought as it comes, one the same from every side.</summary>
    [Category(ShadeSection), Range(0, 1)] public float GiEqualization { get; set; } = 0.9f;
    /// <summary>A sphere's picture, read where the normal faces as the eye sees it and added, times its colour.</summary>
    [Category(MatcapSection), SavedAs("matcap_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(MatcapColor))] public Handle<Picture> MatcapPicture { get; set; }
    /// <summary>Times the matcap; black for none.</summary>
    [Category(MatcapSection), LinearColor] public Vector3 MatcapColor { get; set; } = Vector3.One;
    /// <summary>A rim of light where the surface turns away from the eye: its colour, how fast it falls off toward the
    /// middle, and how far in it is lifted.</summary>
    [Category(RimSection), LinearColor] public Vector3 ParametricRimColor { get; set; }
    /// <summary>How fast the rim falls off toward the middle: more is a thinner rim.</summary>
    [Category(RimSection), Usual(0, 20)] public float ParametricRimFresnelPower { get; set; } = 5;
    /// <summary>How far in the rim is lifted.</summary>
    [Category(RimSection), Usual(0, 1)] public float ParametricRimLift { get; set; }
    /// <summary>Times the matcap and the rim.</summary>
    [Category(RimSection), SavedAs("rim_multiply_texture"), UsedAs(PictureUse.Colour), Multiplies(nameof(ParametricRimColor))] public Handle<Picture> RimMultiplyPicture { get; set; }
    /// <summary>How much the matcap and the rim are lit by the light that reaches the surface rather than shown as
    /// they are.</summary>
    [Category(RimSection), Range(0, 1)] public float RimLightingMix { get; set; } = 1;

    /// <summary>Whether it has an outline, and how its width is said.</summary>
    [Category(OutlineSection)] public OutlineWidth3D OutlineWidthMode { get; set; }
    /// <summary>Metres, or a share of the screen's height, times <see cref="OutlineWidthPicture"/>. A
    /// screen outline widens with the distance only until the view is two metres tall there, as UniVRM draws it.</summary>
    [Category(OutlineSection), Usual(0, 0.02, IsCurved = true), UsedWhen(nameof(OutlineWidthMode), nameof(OutlineWidth3D.World), nameof(OutlineWidth3D.Screen))] public float OutlineWidth { get; set; }
    /// <summary>Times the outline's width.</summary>
    [Category(OutlineSection), SavedAs("outline_width_texture"), UsedAs(PictureUse.Data), Multiplies(nameof(OutlineWidth)), SavedWith(Material.ChannelKey, nameof(OutlineWidthChannel)), UsedWhen(nameof(OutlineWidthMode), nameof(OutlineWidth3D.World), nameof(OutlineWidth3D.Screen))]
    public Handle<Picture> OutlineWidthPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel OutlineWidthChannel { get; set; } = PictureChannel.Green;
    /// <summary>The outline's colour. Linear.</summary>
    [Category(OutlineSection), LinearColor, UsedWhen(nameof(OutlineWidthMode), nameof(OutlineWidth3D.World), nameof(OutlineWidth3D.Screen))] public Vector3 OutlineColor { get; set; }
    /// <summary>How much the outline takes the surface's lit colour.</summary>
    [Category(OutlineSection), Range(0, 1), UsedWhen(nameof(OutlineWidthMode), nameof(OutlineWidth3D.World), nameof(OutlineWidth3D.Screen))] public float OutlineLightingMix { get; set; } = 1;

    /// <summary>Where the pictures move, as far as the mask says: turned round their middle by radians a second, then
    /// moved across and down by a share of the picture a second, before the texture transform, as the MToon 1.0
    /// specification orders it. UniVRM scrolls before it turns, in whole turns a second, so a picture that both scrolls
    /// and turns moves otherwise there, ever faster.</summary>
    [Category(MovingSection), SavedAs("uv_animation_mask_texture"), UsedAs(PictureUse.Data), SavedWith(Material.ChannelKey, nameof(UvAnimationMaskChannel))]
    public Handle<Picture> UvAnimationMaskPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel UvAnimationMaskChannel { get; set; } = PictureChannel.Blue;
    /// <summary>How far across the pictures move in a second, in shares of one.</summary>
    [Category(MovingSection), Usual(-1, 1)] public float UvAnimationScrollXSpeed { get; set; }
    /// <summary>How far down the pictures move in a second, in shares of one.</summary>
    [Category(MovingSection), Usual(-1, 1)] public float UvAnimationScrollYSpeed { get; set; }
    /// <summary>How fast the pictures turn round their middle.</summary>
    [Category(MovingSection), Unit("°/s")] public float UvAnimationRotationSpeed { get; set; }

    /// <summary>A colour ramp read across by how lit the surface is, in place of the step from shade to lit colour;
    /// times the base colour; its edges clamped, whatever its sampling. The night ramp is taken as the sun goes
    /// down.</summary>
    [Category(ShadeSection), SavedAs("ramp_texture"), UsedAs(PictureUse.Colour)] public Handle<Picture> RampPicture { get; set; }
    /// <summary>The ramp taken as the sun goes down.</summary>
    [Category(ShadeSection), SavedAs("night_ramp_texture"), UsedAs(PictureUse.Colour)] public Handle<Picture> NightRampPicture { get; set; }
    /// <summary>A control map, as anime shaders paint them: red masks the highlight, green moves the shadow's line
    /// (half is none), blue paints inner lines where it is dark, and alpha picks a ramp's row.</summary>
    [Category(ShadeSection), SavedAs("control_texture"), UsedAs(PictureUse.Data)] public Handle<Picture> ControlPicture { get; set; }
    /// <summary>The colour the control map's inner lines are drawn in, as the screen shows it.</summary>
    [Category(ShadeSection), LinearColor] public Vector3 InnerLineColor { get; set; } = new(0.1f, 0.06f, 0.06f);
    /// <summary>A face's shadow painted as a distance field: each texel how far round the head from its front the light
    /// may be for it to be lit (nought only from the front, one up to the side), painted for light from the head's
    /// side axis and read mirrored for light from the other side.</summary>
    [Category(CharacterSection), SavedAs("face_shadow_texture"), UsedAs(PictureUse.Data), SavedWith(Material.ChannelKey, nameof(FaceShadowChannel)), UsedWhen(nameof(Part), nameof(ToonPart3D.Face))]
    public Handle<Picture> FaceShadowPicture { get; set; }
    /// <summary>Which of the picture's channels it is read from.</summary>
    [NotInFiles] public PictureChannel FaceShadowChannel { get; set; }
    /// <summary>How soft the face shadow's edge is, in the map's units.</summary>
    [Category(CharacterSection), Range(0, 1), UsedWhen(nameof(Part), nameof(ToonPart3D.Face))] public float FaceShadowSoftness { get; set; } = 0.02f;
    /// <summary>A gloss drawn as a band: along the hair's strands (Kajiya and Kay), shifted along the normal by
    /// <see cref="HairHighlightShift"/>; on other surfaces a step of a highlight. Black for none.</summary>
    [Category(CharacterSection), LinearColor] public Vector3 HighlightColor { get; set; }
    /// <summary>How narrow the highlight is: more is narrower.</summary>
    [Category(CharacterSection), Usual(1, 500, IsCurved = true)] public float HighlightGloss { get; set; } = 80;
    /// <summary>How far along the strands the highlight is shifted.</summary>
    [Category(CharacterSection), Usual(-1, 1), UsedWhen(nameof(Part), nameof(ToonPart3D.Hair))] public float HairHighlightShift { get; set; } = 0.1f;
    /// <summary>The hair's ring of light where its strands face the eye, as anime draws it; black for none.</summary>
    [Category(CharacterSection), LinearColor, UsedWhen(nameof(Part), nameof(ToonPart3D.Hair))] public Vector3 AngelRingColor { get; set; }
    /// <summary>How narrow the ring is: more is narrower.</summary>
    [Category(CharacterSection), Usual(1, 1000, IsCurved = true), UsedWhen(nameof(Part), nameof(ToonPart3D.Hair))] public float AngelRingGloss { get; set; } = 300;
    /// <summary>Whether the hair's strands run along its pictures' v rather than u.</summary>
    [Category(CharacterSection), UsedWhen(nameof(Part), nameof(ToonPart3D.Hair))] public bool StrandsAlongV { get; set; } = true;

    /// <summary>Whether it has anything to draw an outline with.</summary>
    internal bool Outlined => OutlineWidthMode != OutlineWidth3D.None && OutlineWidth > 0;
}
