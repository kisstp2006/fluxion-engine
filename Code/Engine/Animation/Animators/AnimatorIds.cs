// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Animators;

/// <summary>What an animator's parameter holds: a number, a whole number, a flag, or a trigger, which is a flag that a
/// transition it lets through turns off again.</summary>
public enum AnimatorParameterKind : byte { Float, Int, Bool, Trigger }

/// <summary>A float parameter of a controller, by its place among the controller's parameters. The generator writes one
/// for each, as <c>GameAnimators.Locomotion.Parameters.Speed</c>.</summary>
public readonly record struct AnimatorFloat(int Index);

/// <summary>An int parameter of a controller, by its place.</summary>
public readonly record struct AnimatorInt(int Index);

/// <summary>A bool parameter of a controller, by its place.</summary>
public readonly record struct AnimatorBool(int Index);

/// <summary>A trigger of a controller, by its place.</summary>
public readonly record struct AnimatorTrigger(int Index);

/// <summary>A layer of a controller, by its place: the first is the base layer.</summary>
public readonly record struct AnimatorLayer(int Index)
{
    public static AnimatorLayer Base => default;
}

/// <summary>A state of a controller, by the hash of its path from its layer, <c>Base/Airborne/Fall</c>: the layer's
/// name, the sub-state machines it is in and its own name.</summary>
public readonly record struct AnimatorState(int Hash)
{
    public static AnimatorState Of(string path) => new(AnimatorHash.Of(path));
}

/// <summary>The hash a state's path is known by, which the generator works out the same way: FNV-1a over the path's
/// UTF-16 code units.</summary>
public static class AnimatorHash
{
    private const uint OffsetBasis = 2166136261;
    private const uint Prime = 16777619;

    public static int Of(ReadOnlySpan<char> text) => unchecked((int)GoOn(OffsetBasis, text));

    /// <summary>The hash of <c>layer/path</c>, which is not put together for it.</summary>
    public static int Of(ReadOnlySpan<char> layer, ReadOnlySpan<char> path) => unchecked((int)GoOn(GoOn(GoOn(OffsetBasis, layer), "/"), path));

    private static uint GoOn(uint hash, ReadOnlySpan<char> text)
    {
        foreach (var letter in text)
        {
            hash ^= letter;
            hash *= Prime;
        }
        return hash;
    }
}
