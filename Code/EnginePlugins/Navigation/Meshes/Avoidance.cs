// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Plugins.Navigation;

/// <summary>One of the crowd keeping out of each other's way, on the ground: x and z.</summary>
/// <param name="Velocity">What it moved with last.</param>
/// <param name="Preferred">What it wants.</param>
/// <param name="NeighbourDistance">Others further than this are not looked at, and no more than
/// <paramref name="MaxNeighbours"/> of the nearest.</param>
/// <param name="TimeHorizon">How far ahead, in seconds, it keeps clear of the others.</param>
/// <param name="Avoids">Whether it turns aside itself. One that does not (an obstacle that moves as it moves) keeps its
/// velocity, and each agent near it takes all of the turning away rather than half.</param>
public readonly record struct AvoidanceAgent(Vector2 Position, Vector2 Velocity, Vector2 Preferred, float Radius, float MaxSpeed,
                                             float NeighbourDistance = 10, int MaxNeighbours = 10, float TimeHorizon = 1, bool Avoids = true);

/// <summary>Agents keeping out of each other's way, on the ground: each says the velocity it wants, and is given the
/// nearest velocity that will not run it into another within its time horizon, with each of two taking half of the
/// turning away (optimal reciprocal collision avoidance). Each other agent near enough makes a half-plane of the
/// velocities that keep clear of it; the velocity chosen is the one in all of them, no faster than the agent goes,
/// nearest the one it wants. When there is none, the one that goes least into them. It keeps its lists between
/// calls.</summary>
public sealed class AvoidanceSolver
{
    private const float Epsilon = 1e-5f;

    private readonly record struct Line(Vector2 Point, Vector2 Direction);

    private readonly record struct Near(int Index, float DistanceSquared);

    private Line[] _lines = [];
    private Line[] _projected = [];
    private Near[] _near = [];

    /// <summary>Each agent's velocity, into <paramref name="output"/>: <paramref name="seconds"/> is the step it will
    /// move by.</summary>
    public void Solve(ReadOnlySpan<AvoidanceAgent> agents, float seconds, Span<Vector2> output)
    {
        if (_near.Length < agents.Length)
        {
            _near = new Near[agents.Length];
            _lines = new Line[agents.Length];
            _projected = new Line[agents.Length];
        }
        for (var index = 0; index < agents.Length; index++)
        {
            ref readonly var agent = ref agents[index];
            if (!agent.Avoids)
            {
                output[index] = agent.Velocity;
                continue;
            }
            var nearCount = 0;
            var reach = agent.NeighbourDistance * agent.NeighbourDistance;
            for (var other = 0; other < agents.Length; other++)
            {
                if (other == index) continue;
                var distance = Vector2.DistanceSquared(agents[other].Position, agent.Position);
                if (distance <= reach) _near[nearCount++] = new Near(other, distance);
            }
            var near = _near.AsSpan(0, nearCount);
            near.Sort(static (first, second) => first.DistanceSquared.CompareTo(second.DistanceSquared));
            var count = Math.Min(nearCount, agent.MaxNeighbours);
            var ahead = 1 / MathF.Max(agent.TimeHorizon, Epsilon);
            for (var line = 0; line < count; line++) _lines[line] = LineFor(agent, agents[near[line].Index], near[line].DistanceSquared, ahead, seconds);
            var lines = _lines.AsSpan(0, count);
            var failed = Program2(lines, agent.MaxSpeed, agent.Preferred, directionOnly: false, out var velocity);
            if (failed < lines.Length) Program3(lines, failed, agent.MaxSpeed, ref velocity);
            output[index] = velocity;
        }
    }

    /// <summary>The half-plane of velocities that keep <paramref name="agent"/> clear of <paramref name="other"/>.</summary>
    private static Line LineFor(in AvoidanceAgent agent, in AvoidanceAgent other, float distanceSquared, float ahead, float seconds)
    {
        var relativePosition = other.Position - agent.Position;
        var relativeVelocity = agent.Velocity - other.Velocity;
        var combinedRadius = agent.Radius + other.Radius;
        var combinedSquared = combinedRadius * combinedRadius;
        Vector2 direction, change;
        if (distanceSquared > combinedSquared)
        {
            // Apart: the cut-off circle's edge, or a leg of the cone.
            var away = relativeVelocity - relativePosition * ahead;
            var awaySquared = away.LengthSquared();
            var toward = Vector2.Dot(away, relativePosition);
            if (toward < 0 && toward * toward > combinedSquared * awaySquared)
            {
                var awayLength = MathF.Sqrt(awaySquared);
                var unit = away / awayLength;
                direction = new Vector2(unit.Y, -unit.X);
                change = unit * (combinedRadius * ahead - awayLength);
            }
            else
            {
                var leg = MathF.Sqrt(distanceSquared - combinedSquared);
                if (Determinant(relativePosition, away) > 0)
                    direction = new Vector2(relativePosition.X * leg - relativePosition.Y * combinedRadius,
                                            relativePosition.X * combinedRadius + relativePosition.Y * leg) / distanceSquared;
                else
                    direction = new Vector2(relativePosition.X * leg + relativePosition.Y * combinedRadius,
                                            -relativePosition.X * combinedRadius + relativePosition.Y * leg) * (-1 / distanceSquared);
                change = direction * Vector2.Dot(relativeVelocity, direction) - relativeVelocity;
            }
        }
        else
        {
            // Already touching: out within the step.
            var step = 1 / MathF.Max(seconds, Epsilon);
            var away = relativeVelocity - relativePosition * step;
            var awayLength = away.Length();
            var unit = awayLength > 0 ? away / awayLength : Vector2.UnitX;
            direction = new Vector2(unit.Y, -unit.X);
            change = unit * (combinedRadius * step - awayLength);
        }
        // Each of the two turns half of the way; all of it, past one that does not turn.
        return new Line(agent.Velocity + change * (other.Avoids ? 0.5f : 1), direction);
    }

    private static float Determinant(Vector2 first, Vector2 second) => first.X * second.Y - first.Y * second.X;

    /// <summary>The best velocity on line <paramref name="index"/>, within the others before it and the speed
    /// limit.</summary>
    private static bool Program1(ReadOnlySpan<Line> lines, int index, float radius, Vector2 preferred, bool directionOnly, ref Vector2 result)
    {
        var line = lines[index];
        var along = Vector2.Dot(line.Point, line.Direction);
        var discriminant = along * along + radius * radius - line.Point.LengthSquared();
        if (discriminant < 0) return false;
        var root = MathF.Sqrt(discriminant);
        var leftmost = -along - root;
        var rightmost = -along + root;
        foreach (var other in lines[..index])
        {
            var denominator = Determinant(line.Direction, other.Direction);
            var numerator = Determinant(other.Direction, line.Point - other.Point);
            if (MathF.Abs(denominator) <= Epsilon)
            {
                if (numerator < 0) return false;
                continue;
            }
            var meets = numerator / denominator;
            if (denominator >= 0) rightmost = MathF.Min(rightmost, meets);
            else leftmost = MathF.Max(leftmost, meets);
            if (leftmost > rightmost) return false;
        }
        if (directionOnly) result = line.Point + line.Direction * (Vector2.Dot(preferred, line.Direction) > 0 ? rightmost : leftmost);
        else result = line.Point + line.Direction * Math.Clamp(Vector2.Dot(line.Direction, preferred - line.Point), leftmost, rightmost);
        return true;
    }

    /// <summary>The velocity in every half-plane nearest the one wanted: the index of the first line that could not be
    /// kept, or the count when all were.</summary>
    private static int Program2(ReadOnlySpan<Line> lines, float radius, Vector2 preferred, bool directionOnly, out Vector2 result)
    {
        if (directionOnly) result = preferred * radius;
        else if (preferred.LengthSquared() > radius * radius) result = Normalized(preferred) * radius;
        else result = preferred;
        for (var index = 0; index < lines.Length; index++)
        {
            if (Determinant(lines[index].Direction, lines[index].Point - result) <= 0) continue;
            var kept = result;
            if (Program1(lines, index, radius, preferred, directionOnly, ref result)) continue;
            result = kept;
            return index;
        }
        return lines.Length;
    }

    /// <summary>With no velocity in all of them: the one that goes least far into any.</summary>
    private void Program3(ReadOnlySpan<Line> lines, int begin, float radius, ref Vector2 result)
    {
        var distance = 0f;
        for (var index = begin; index < lines.Length; index++)
        {
            var line = lines[index];
            if (Determinant(line.Direction, line.Point - result) <= distance) continue;
            var projectedCount = 0;
            foreach (var other in lines[..index])
            {
                var determinant = Determinant(line.Direction, other.Direction);
                Vector2 point;
                if (MathF.Abs(determinant) <= Epsilon)
                {
                    if (Vector2.Dot(line.Direction, other.Direction) > 0) continue;
                    point = (line.Point + other.Point) * 0.5f;
                }
                else point = line.Point + line.Direction * (Determinant(other.Direction, line.Point - other.Point) / determinant);
                _projected[projectedCount++] = new Line(point, Normalized(other.Direction - line.Direction));
            }
            var kept = result;
            var projected = _projected.AsSpan(0, projectedCount);
            if (Program2(projected, radius, new Vector2(-line.Direction.Y, line.Direction.X), directionOnly: true, out result) < projected.Length) result = kept;
            distance = Determinant(line.Direction, line.Point - result);
        }
    }

    private static Vector2 Normalized(Vector2 vector)
    {
        var length = vector.Length();
        return length > 0 ? vector / length : vector;
    }
}
