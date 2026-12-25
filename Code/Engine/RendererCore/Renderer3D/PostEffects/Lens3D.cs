// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>What a camera's lens and film do to its picture, on a camera's entity: nothing until a strength is set, and then it is
/// done to the finished light as it becomes the picture. A headset's eyes and reflection probes are left without.</summary>
[Component(Name = "Lens3D", SnakeCaseFields = true)]
public struct Lens3D
{
    /// <summary>The most each may be: past it, it is taken as this.</summary>
    private const float MostVignette = 1, MostAberration = 0.5f, MostStrength = 4;
    /// <summary>The furthest a pincushion bends before the picture would fold over itself.</summary>
    private const float LeastDistortion = -1f / 3;

    /// <summary>How much darker the picture is toward its corners, from nought to one.</summary>
    [Range(0, MostVignette)] public float Vignette;
    /// <summary>What the corners turn to: black as with a lens, another for a game's own reason, as red where the player is hurt.</summary>
    public Color VignetteColor = Color.Black;
    /// <summary>How far in from the corners it reaches, as a multiple of a lens's: at one and full strength the middles of the picture's sides
    /// keep less than half their light.</summary>
    [Usual(0, 4)] public float VignetteReach = 1;
    /// <summary>How strong a film's grain is, another each frame: at one, up to a fifteenth of white either way in the
    /// middle tones.</summary>
    [Range(0, MostStrength)] public float FilmGrain;
    /// <summary>How far the colours fall apart between the picture's middle and its corners: 0.1 is much.</summary>
    [Range(0, MostAberration)] public float ChromaticAberration;
    /// <summary>A wide lens's bend: above nought a barrel's, the middle larger and the corners where they are; below it, a
    /// pincushion's, the middle as it is and the corners larger. A ray through the pointer
    /// (<see cref="Scene3D.RayThrough"/>) goes to what is shown under it; what is drawn over the world is not bent.</summary>
    [Range(LeastDistortion, MostStrength)] public float Distortion;
    /// <summary>How much edges are sharpened: how many times a pixel's difference from its neighbours is added to it.</summary>
    [Range(0, MostStrength)] public float Sharpen;
    /// <summary>How strong the flare is that the sun and the brightest lamps in view make: a halo and a streak at each, and
    /// ghosts across the picture's middle from it. It takes a lamp that is seen, a sky's sun or a surface that glows where
    /// the light is.</summary>
    [Range(0, MostStrength)] public float Flare;
    /// <summary>Multiplied into the whole flare, over the lamp's own colour.</summary>
    public Color FlareColor = Color.White;
    /// <summary>How strong each part of the flare is against the others: the ghosts across the picture, the halo round the lamp, the streak
    /// across it, whose colour and length are its own, and the thin ring.</summary>
    [Usual(0, 4)] public float FlareGhosts = 1, FlareHalo = 1, FlareStreak = 1, FlareRing = 1;
    public Color FlareStreakColor = Color.White;
    /// <summary>How long the streak is, as a multiple of a usual lens's.</summary>
    [Usual(0.1, 10)] public float FlareStreakLength = 1;

    public Lens3D() { }

    /// <summary>Whether any of it changes the picture.</summary>
    internal readonly bool Any => Vignette > 0 || FilmGrain > 0 || ChromaticAberration > 0 || Distortion != 0 || Sharpen > 0 || Flare > 0;

    /// <summary>Each within what it may be.</summary>
    internal readonly Lens3D Clamped => this with
    {
        Vignette = Math.Clamp(Vignette, 0, MostVignette), FilmGrain = Math.Clamp(FilmGrain, 0, MostStrength),
        ChromaticAberration = Math.Clamp(ChromaticAberration, 0, MostAberration), Distortion = Math.Clamp(Distortion, LeastDistortion, MostStrength),
        Sharpen = Math.Clamp(Sharpen, 0, MostStrength), Flare = Math.Clamp(Flare, 0, MostStrength),
        VignetteReach = MathF.Max(VignetteReach, 0), FlareGhosts = MathF.Max(FlareGhosts, 0), FlareHalo = MathF.Max(FlareHalo, 0), FlareStreak = MathF.Max(FlareStreak, 0),
        FlareRing = MathF.Max(FlareRing, 0), FlareStreakLength = MathF.Max(FlareStreakLength, Least.Size),
    };

    /// <summary>How a colour bent by <paramref name="apart"/> more than the middle one is read (lens.fxs, <c>bent</c>): its
    /// distance from the middle times one and the curve times that distance squared, all times the scale, which keeps a
    /// barrel's corners where they are.</summary>
    internal readonly (float Curve, float Scale) Bend(float apart = 0) => (Distortion + apart, 1 / (1 + MathF.Max(Distortion, 0) + apart));

    /// <summary>Where on the picture as the camera sees it a <paramref name="pixel"/> of the one shown, both of
    /// <paramref name="size"/>, is from.</summary>
    internal readonly Vector2 Place(Vector2 pixel, Vector2 size)
    {
        if (Distortion == 0 || pixel.X < 0 || pixel.Y < 0 || pixel.X > size.X || pixel.Y > size.Y || size.X <= 0 || size.Y <= 0) return pixel;
        var (curve, scale) = Bend();
        var fromMiddle = pixel / size - new Vector2(0.5f);
        var aspect = size.X / size.Y;
        var outSquared = (fromMiddle * new Vector2(aspect, 1)).LengthSquared() / (0.25f * (aspect * aspect + 1));
        return (new Vector2(0.5f) + fromMiddle * ((1 + curve * outSquared) * scale)) * size;
    }
}
