// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;

namespace Fluxion.Animation.Animators;

/// <summary>One clip a state plays, as its motion's trees say: how much of it, how fast it goes through its tree, its
/// own cycle offset, and whether a person's clip is mirrored.</summary>
internal struct Leaf
{
    public int Clip;
    public float Weight;
    public float TimeScale;
    public float CycleOffset;
    public bool Mirror;
}

/// <summary>How far each child of a blend tree is played for where its parameters are.</summary>
public static class BlendTrees
{
    /// <summary>Weights below this are not played.</summary>
    internal const float LeastWeight = 1e-4f;
    /// <summary>The most children a tree weighs: those after are passed over.</summary>
    public const int MostChildren = 64;
    /// <summary>A place nearer the middle than this is at it.</summary>
    private const float Nearness = 1e-5f;
    /// <summary>How much an angle counts against a length across a freeform directional tree's bands.</summary>
    private const float AngleWeight = 2;

    /// <summary>The clips <paramref name="motion"/> plays and how much of each, into <paramref name="leaves"/>; its
    /// trees weighed by the parameters' values.</summary>
    internal static void Collect(AnimatorController controller, int motion, float weight, float timeScale, float cycleOffset, bool mirror,
                               ReadOnlySpan<float> values, Span<Leaf> leaves, ref int count, int depth = 0)
    {
        if ((uint)motion >= (uint)controller.Motions.Length || !(weight > LeastWeight) || depth > AnimatorFile.DeepestTree) return;
        ref readonly var held = ref controller.Motions[motion];
        if (held.Kind == MotionKind.Clip)
        {
            if (count < leaves.Length)
                leaves[count++] = new Leaf { Clip = held.Clip, Weight = weight, TimeScale = timeScale, CycleOffset = cycleOffset, Mirror = mirror };
            return;
        }
        var children = controller.Children.AsSpan(held.Children.First, Math.Min(held.Children.Count, MostChildren));
        if (children.Length == 0) return;
        Span<float> weights = stackalloc float[children.Length];
        var x = held.ParameterX >= 0 ? values[held.ParameterX] : 0;
        var y = held.ParameterY >= 0 ? values[held.ParameterY] : 0;
        if (held.Kind == MotionKind.Direct)
            for (var at = 0; at < children.Length; at++) weights[at] = children[at].DirectParameter >= 0 ? MathF.Max(values[children[at].DirectParameter], 0) : 0;
        else
        {
            Span<Vector2> points = stackalloc Vector2[children.Length];
            for (var at = 0; at < children.Length; at++) points[at] = held.Kind == MotionKind.Blend1D ? new(children[at].Threshold, 0) : children[at].Position;
            Weigh(held.Kind, points, new(x, y), weights);
        }
        for (var at = 0; at < children.Length; at++)
        {
            ref readonly var child = ref children[at];
            Collect(controller, child.Motion, weight * weights[at], timeScale * child.TimeScale, cycleOffset + child.CycleOffset, mirror != child.Mirror,
                    values, leaves, ref count, depth + 1);
        }
    }

    /// <summary>How much of each child of a tree is played where its parameters are at a place: what a page that shows the tree draws too.</summary>
    /// <param name="points">Where the children are. Along one parameter that is their X, and they are in its order.</param>
    /// <param name="weights">One for each of them, and one together. Left as it is for a tree whose children each have a parameter of their own.</param>
    public static void Weigh(MotionKind kind, ReadOnlySpan<Vector2> points, Vector2 at, Span<float> weights)
    {
        if (points.Length == 0) return;
        switch (kind)
        {
            case MotionKind.Blend1D: AlongOne(points, at.X, weights); break;
            case MotionKind.SimpleDirectional2D: SimpleDirectional(points, at, weights); break;
            case MotionKind.FreeformDirectional2D: FreeformDirectional(points, at, weights); break;
            case MotionKind.FreeformCartesian2D: BlendSpace.BandWeights(points, at, weights); break;
        }
    }

    /// <summary>Between the two children nearest along the parameter, in the order of their thresholds; past either
    /// end, the end one all the way.</summary>
    private static void AlongOne(ReadOnlySpan<Vector2> points, float at, Span<float> weights)
    {
        weights.Clear();
        if (at <= points[0].X)
        {
            weights[0] = 1;
            return;
        }
        for (var above = 1; above < points.Length; above++)
        {
            var high = points[above].X;
            if (at > high) continue;
            var low = points[above - 1].X;
            var amount = high > low ? (at - low) / (high - low) : 1;
            weights[above - 1] = 1 - amount;
            weights[above] = amount;
            return;
        }
        weights[^1] = 1;
    }

    /// <summary>A simple directional tree: the two children whose directions are either side of the place, as far as
    /// the place is made of them, and the one in the middle, if there is one, the rest of the way.</summary>
    public static void SimpleDirectional(ReadOnlySpan<Vector2> points, Vector2 at, Span<float> weights)
    {
        weights.Clear();
        var middle = -1;
        for (var index = 0; index < points.Length; index++)
            if (points[index].LengthSquared() < Nearness) middle = index;
        if (at.LengthSquared() < Nearness)
        {
            if (middle >= 0) weights[middle] = 1;
            else EvenlyOver(points, weights);
            return;
        }
        // The nearest direction turning one way from the place, and the nearest turning the other.
        var angle = MathF.Atan2(at.Y, at.X);
        int before = -1, after = -1;
        float leastBefore = float.MaxValue, leastAfter = float.MaxValue;
        for (var index = 0; index < points.Length; index++)
        {
            if (index == middle) continue;
            var turn = Angles.Wrapped(MathF.Atan2(points[index].Y, points[index].X) - angle);
            if (turn <= 0 && -turn < leastBefore)
            {
                leastBefore = -turn;
                before = index;
            }
            if (turn >= 0 && turn < leastAfter)
            {
                leastAfter = turn;
                after = index;
            }
        }
        if (before < 0) before = after;
        if (after < 0) after = before;
        if (before < 0)
        {
            if (middle >= 0) weights[middle] = 1;
            return;
        }
        // The place as so much of one direction and so much of the other.
        var first = points[before];
        var second = points[after];
        var across = first.X * second.Y - first.Y * second.X;
        float amountFirst, amountSecond;
        if (before == after || MathF.Abs(across) < Nearness)
        {
            amountFirst = MathF.Max(Vector2.Dot(at, first) / first.LengthSquared(), 0);
            amountSecond = 0;
        }
        else
        {
            amountFirst = MathF.Max((at.X * second.Y - at.Y * second.X) / across, 0);
            amountSecond = MathF.Max((first.X * at.Y - first.Y * at.X) / across, 0);
        }
        var made = amountFirst + amountSecond;
        if (middle >= 0 && made < 1)
        {
            weights[middle] = 1 - made;
            weights[before] += amountFirst;
            weights[after] += amountSecond;
            return;
        }
        if (!(made > 0))
        {
            weights[before] = 1;
            return;
        }
        weights[before] += amountFirst / made;
        weights[after] += amountSecond / made;
    }

    /// <summary>A freeform directional tree: gradient bands in polar space, each child's the least, over every other,
    /// of how far short of it the place is on the way from this one to it, in length and in angle; then all made one.
    /// Between two directions the way turns rather than cuts across, so speed and direction blend apart.</summary>
    public static void FreeformDirectional(ReadOnlySpan<Vector2> points, Vector2 at, Span<float> weights)
    {
        var total = 0f;
        var atLength = at.Length();
        for (var from = 0; from < points.Length; from++)
        {
            var least = 1f;
            var fromLength = points[from].Length();
            for (var to = 0; to < points.Length; to++)
            {
                if (from == to) continue;
                var toLength = points[to].Length();
                Vector2 way, gone;
                if (fromLength < Nearness || toLength < Nearness)
                {
                    way = points[to] - points[from];
                    gone = at - points[from];
                }
                else
                {
                    var average = (fromLength + toLength) * 0.5f;
                    way = new Vector2((toLength - fromLength) / average, AngleWeight * SignedAngle(points[from], points[to]));
                    gone = new Vector2((atLength - fromLength) / average, atLength < Nearness ? 0 : AngleWeight * SignedAngle(points[from], at));
                }
                var length = way.LengthSquared();
                if (!(length > 0)) continue;
                least = MathF.Min(least, Math.Clamp(1 - Vector2.Dot(gone, way) / length, 0, 1));
            }
            weights[from] = least;
            total += least;
        }
        if (total > 0)
        {
            foreach (ref var weight in weights) weight /= total;
            return;
        }
        EvenlyOver(points, weights);
    }

    private static void EvenlyOver(ReadOnlySpan<Vector2> points, Span<float> weights)
    {
        var share = 1f / points.Length;
        weights.Fill(share);
    }

    /// <summary>The angle from <paramref name="from"/> to <paramref name="to"/>, between minus and plus half a turn.</summary>
    private static float SignedAngle(Vector2 from, Vector2 to) => MathF.Atan2(from.X * to.Y - from.Y * to.X, Vector2.Dot(from, to));
}
