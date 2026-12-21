// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Animation.Clips;

/// <summary>What a key's value is.</summary>
public enum ValueKind : byte { None, Number, Vector2, Vector3, Rotation, Color, Flag, Name }

/// <summary>
/// A key's value, and what a pose holds of what a track moves: a number, a 2D or 3D vector, a rotation, a colour,
/// true or false, or a name. Plain data in sixteen bytes and a kind, so a pose of a thousand of them is one array; a
/// name is kept by its number in <see cref="AnimationNames"/>.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TrackValue : IEquatable<TrackValue>
{
    /// <summary>The numbers: x, y, z and w; a colour's r, g, b and a; a flag's 1 or 0; a name's number in x.</summary>
    public readonly Vector4 Data;
    public readonly ValueKind Kind;

    private TrackValue(ValueKind kind, Vector4 data)
    {
        Kind = kind;
        Data = data;
    }

    public static TrackValue Of(float number) => new(ValueKind.Number, new Vector4(number, 0, 0, 0));
    public static TrackValue Of(Vector2 vector) => new(ValueKind.Vector2, new Vector4(vector, 0, 0));
    public static TrackValue Of(Vector3 vector) => new(ValueKind.Vector3, new Vector4(vector, 0));
    public static TrackValue Of(Quaternion rotation) => new(ValueKind.Rotation, new Vector4(rotation.X, rotation.Y, rotation.Z, rotation.W));
    public static TrackValue Of(bool flag) => new(ValueKind.Flag, new Vector4(flag ? 1 : 0, 0, 0, 0));
    public static TrackValue OfColor(Vector4 rgba) => new(ValueKind.Color, rgba);
    public static TrackValue OfName(string name) => new(ValueKind.Name, new Vector4(AnimationNames.Intern(name), 0, 0, 0));

    /// <summary>A value of <paramref name="kind"/> made of <paramref name="data"/> as it is.</summary>
    public static TrackValue Raw(ValueKind kind, Vector4 data) => new(kind, data);

    public bool IsNone => Kind == ValueKind.None;
    public float Number => Data.X;
    public Vector2 Vector2 => new(Data.X, Data.Y);
    public Vector3 Vector3 => new(Data.X, Data.Y, Data.Z);
    public Quaternion Rotation => new(Data.X, Data.Y, Data.Z, Data.W);
    public Vector4 Color => Data;
    public bool Flag => Data.X != 0;
    public int NameNumber => (int)Data.X;
    public string Name => AnimationNames.TextOf((int)Data.X);

    /// <summary>Part <paramref name="amount"/> of the way from <paramref name="from"/> to <paramref name="to"/>, the
    /// amount as a curve shaped it and so perhaps past either end. A rotation goes the shorter way; a flag or a name is
    /// <paramref name="from"/> until the end; a value of another kind than <paramref name="from"/>'s is
    /// <paramref name="to"/>.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TrackValue Lerp(in TrackValue from, in TrackValue to, float amount)
    {
        if (from.Kind != to.Kind) return to;
        return from.Kind switch
        {
            ValueKind.Rotation => new(ValueKind.Rotation, Rotations.Slerp(from.Data, to.Data, amount)),
            ValueKind.Flag or ValueKind.Name or ValueKind.None => amount >= 1 ? to : from,
            _ => new(from.Kind, from.Data + (to.Data - from.Data) * amount),
        };
    }

    /// <summary>How far apart two values are, their largest difference in any part: a rotation by the nearer of its
    /// two ways of being written. Infinite for two of different kinds, or a flag or a name that differs.</summary>
    public static float Apart(in TrackValue first, in TrackValue second)
    {
        if (first.Kind != second.Kind) return float.PositiveInfinity;
        switch (first.Kind)
        {
            case ValueKind.Flag:
            case ValueKind.Name:
                return first.Data.X == second.Data.X ? 0 : float.PositiveInfinity;
            case ValueKind.Rotation:
                return MathF.Min(Largest(first.Data - second.Data), Largest(first.Data + second.Data));
            default:
                return Largest(first.Data - second.Data);
        }
    }

    private static float Largest(Vector4 difference)
    {
        var size = Vector4.Abs(difference);
        return MathF.Max(MathF.Max(size.X, size.Y), MathF.Max(size.Z, size.W));
    }

    public bool Equals(TrackValue other) => Kind == other.Kind && Data == other.Data;
    public override bool Equals(object? other) => other is TrackValue value && Equals(value);
    public override int GetHashCode() => HashCode.Combine(Kind, Data);
    public static bool operator ==(TrackValue left, TrackValue right) => left.Equals(right);
    public static bool operator !=(TrackValue left, TrackValue right) => !left.Equals(right);

    public override string ToString() => Kind switch
    {
        ValueKind.Number => Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ValueKind.Vector2 => Vector2.ToString(),
        ValueKind.Vector3 => Vector3.ToString(),
        ValueKind.Flag => Flag ? "true" : "false",
        ValueKind.Name => Name,
        ValueKind.None => "none",
        _ => Data.ToString(),
    };
}

/// <summary>Every name a key or a player has held, each kept once by a number: what lets a value and a component
/// hold one as plain data. Numbers are never reused; nought is no name.</summary>
public static class AnimationNames
{
    private static readonly Lock Guard = new();
    private static readonly Dictionary<string, int> Numbers = new(StringComparer.Ordinal) { [""] = 0 };
    private static string[] _texts = new string[64];
    private static int _count = 1;

    static AnimationNames() => _texts[0] = "";

    /// <summary>The number <paramref name="name"/> is kept by, kept now if it was not.</summary>
    public static int Intern(string name)
    {
        lock (Guard)
        {
            if (Numbers.TryGetValue(name, out var known)) return known;
            if (_count == _texts.Length) Array.Resize(ref _texts, _count * 2);
            _texts[_count] = name;
            Numbers[name] = _count;
            return _count++;
        }
    }

    /// <summary>The name kept by <paramref name="number"/>; empty for none, or one never given.</summary>
    public static string TextOf(int number)
    {
        var texts = Volatile.Read(ref _texts);
        return (uint)number < (uint)texts.Length ? texts[number] ?? "" : "";
    }
}

/// <summary>Rotations as four numbers, turned between the way the math core does: along the shorter arc.</summary>
public static class Rotations
{
    /// <summary>How near the two must be for a straight line between them, put back on the sphere, to do.</summary>
    private const float NearlyTheSame = 0.9995f;

    // The arc cosine of x in [0, 1] as the root of 1 - x times this series in x, to within 2e-8 (Abramowitz and
    // Stegun, 4.4.46).
    private const float ArcCosine0 = 1.5707963050f, ArcCosine1 = -0.2145988016f, ArcCosine2 = 0.0889789874f;
    private const float ArcCosine3 = -0.0501743046f, ArcCosine4 = 0.0308918810f, ArcCosine5 = -0.0170881256f;
    private const float ArcCosine6 = 0.0066700901f, ArcCosine7 = -0.0012624911f;

    // The sine's series up to the eleventh power: to within 6e-8 up to a right angle.
    private const float Sine3 = -1f / 6, Sine5 = 1f / 120, Sine7 = -1f / 5040, Sine9 = 1f / 362880, Sine11 = -1f / 39916800;

    /// <summary>Part <paramref name="amount"/> of the way from <paramref name="from"/> to <paramref name="to"/> along
    /// the shorter arc, at an even speed. Between the two ends the arc's angle and the sines of its parts are series,
    /// which keep it to what the math core gives within the last digit a float holds, without its calls.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Vector4 Slerp(Vector4 from, Vector4 to, float amount)
    {
        var cosine = Vector4.Dot(from, to);
        if (cosine < 0)
        {
            to = -to;
            cosine = -cosine;
        }
        if (cosine > NearlyTheSame) return Vector4.Normalize(Vector4.Lerp(from, to, amount));
        if (amount is >= 0 and <= 1)
        {
            var arc = ArcCosine(cosine);
            var across = 1 / MathF.Sqrt((1 - cosine) * (1 + cosine));
            return Vector4.Normalize(from * (SineUpToARightAngle((1 - amount) * arc) * across) + to * (SineUpToARightAngle(amount * arc) * across));
        }
        // Past either end, as a curve can take it: the angles go past a right angle.
        var angle = MathF.Acos(MathF.Min(cosine, 1));
        var sine = MathF.Sin(angle);
        return Vector4.Normalize(from * (MathF.Sin((1 - amount) * angle) / sine) + to * (MathF.Sin(amount * angle) / sine));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ArcCosine(float cosine)
    {
        var series = ArcCosine0 + cosine * (ArcCosine1 + cosine * (ArcCosine2 + cosine * (ArcCosine3 + cosine * (ArcCosine4
            + cosine * (ArcCosine5 + cosine * (ArcCosine6 + cosine * ArcCosine7))))));
        return series * MathF.Sqrt(1 - cosine);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SineUpToARightAngle(float angle)
    {
        var square = angle * angle;
        return angle + angle * square * (Sine3 + square * (Sine5 + square * (Sine7 + square * (Sine9 + square * Sine11))));
    }

    /// <summary><see cref="Slerp(Vector4, Vector4, float)"/> of two rotations.</summary>
    public static Quaternion Slerp(Quaternion from, Quaternion to, float amount)
    {
        var turned = Slerp(new Vector4(from.X, from.Y, from.Z, from.W), new Vector4(to.X, to.Y, to.Z, to.W), amount);
        return new Quaternion(turned.X, turned.Y, turned.Z, turned.W);
    }

    /// <summary>A rotation of length one; the identity for one of none.</summary>
    public static Quaternion Normalized(Quaternion rotation)
    {
        var length = rotation.Length();
        return length > 0 ? rotation * (1 / length) : Quaternion.Identity;
    }

    /// <summary>The rotation that turns direction <paramref name="from"/> onto <paramref name="to"/> the shortest
    /// way; both of length one.</summary>
    public static Quaternion FromTo(Vector3 from, Vector3 to)
    {
        const float Opposite = -0.999999f;
        var cosine = Vector3.Dot(from, to);
        if (cosine < Opposite)
        {
            var axis = Vector3.Cross(Vector3.UnitX, from);
            if (axis.LengthSquared() < 1e-6f) axis = Vector3.Cross(Vector3.UnitY, from);
            return Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), MathF.PI);
        }
        var cross = Vector3.Cross(from, to);
        return Normalized(new Quaternion(cross, 1 + cosine));
    }
}
