// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;
using System.Text.Unicode;
using Fluxion.Core.Graphics;
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>A short line that values are written into, cut off with a sign where they are longer. It takes no memory.</summary>
internal ref struct ShortLine(Span<char> room)
{
    private const char CutOff = '…';

    /// <summary>Whether nothing more of what is added would be seen.</summary>
    public readonly bool IsFull => _length == _room.Length;

    private readonly Span<char> _room = room;
    private int _length;

    public readonly ReadOnlySpan<char> Text => _room[.._length];

    public void Add(scoped ReadOnlySpan<char> text)
    {
        var fits = Math.Min(text.Length, _room.Length - _length);
        text[..fits].CopyTo(_room[_length..]);
        _length += fits;
        if (fits < text.Length) Cut();
    }

    /// <summary>There would be more of it.</summary>
    public readonly void Cut() => _room[^1] = CutOff;

    public void Add(scoped ReadOnlySpan<byte> utf8)
    {
        Span<char> read = stackalloc char[_room.Length + 1];
        Utf8.ToUtf16(utf8, read, out _, out var length);
        Add(read[..length]);
    }

    public void Add<T>(T number, scoped ReadOnlySpan<char> format = default) where T : ISpanFormattable
    {
        Span<char> written = stackalloc char[_room.Length];
        if (number.TryFormat(written, out var length, format, CultureInfo.InvariantCulture)) Add(written[..length]);
    }
}

/// <summary>How the values of one type are written for a person, in a few words: found once for each type, so that writing one takes no memory.</summary>
internal abstract unsafe class ValueText
{
    /// <summary>What is written of a value at most, in characters.</summary>
    public const int Longest = 64;

    /// <param name="Size">How many bytes a value has.</param>
    /// <param name="HoldsText">Whether it is or has a text, which lies elsewhere.</param>
    /// <param name="IsGoneAfterwards">Whether a copy of it says nothing once the call goes on, as of a list, which may be empty or another's by then.</param>
    private ValueText(ReflectType type, bool holdsText = false, bool isGoneAfterwards = false) =>
        (Size, HoldsText, IsGoneAfterwards) = (type.IsNull ? 0 : type.Size, holdsText, isGoneAfterwards);

    public int Size { get; }
    public bool HoldsText { get; }
    public bool IsGoneAfterwards { get; }

    /// <param name="world">Where the things are that it may name.</param>
    public abstract void Write(ref ShortLine line, byte* value, GameWorld? world);

    public static ValueText Of(ReflectType type, EngineApi api) =>
        type.IsNull ? new Unknown(type)
        : type.Equals(api.TypeNamed(ApiTypeNames.Handle)) ? new Thing(type)
        : GraphLists.Named(type.Name) is { } list ? new List(type, list, Of(api.TypeNamed(list.Item), api))
        : type.Name == nameof(Color) && type.Size == sizeof(Color) ? new Colour(type)
        : type.Name == nameof(AssetId) && type.Size == sizeof(AssetId) ? new Asset(type)
        : type.Kind switch
        {
            ReflectKind.Bool => new YesNo(type),
            ReflectKind.Int => new Whole(type),
            ReflectKind.Float => new Fraction(type),
            ReflectKind.Enum => new Named(type),
            ReflectKind.String => new Text(type),
            ReflectKind.Record => new Record(type, api),
            _ => new Unknown(type),
        };

    private sealed class Unknown(ReflectType type) : ValueText(type, isGoneAfterwards: !type.IsNull && type.Kind is ReflectKind.List or ReflectKind.Map)
    {
        private readonly string _name = type.IsNull ? "" : type.Name;
        public override void Write(ref ShortLine line, byte* value, GameWorld? world) => line.Add(_name);
    }

    private sealed class YesNo(ReflectType type) : ValueText(type)
    {
        public override void Write(ref ShortLine line, byte* value, GameWorld? world) => line.Add(*value != 0 ? "true" : "false");
    }

    private sealed class Whole(ReflectType type) : ValueText(type)
    {
        private readonly bool _isSigned = type.Name is "sbyte" or "short" or "int" or "long";

        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            if (_isSigned) line.Add(SignedAt(value, Size));
            else line.Add(UnsignedAt(value, Size));
        }
    }

    private static ulong UnsignedAt(byte* value, int size) => size switch
    {
        sizeof(byte) => *value,
        sizeof(ushort) => *(ushort*)value,
        sizeof(uint) => *(uint*)value,
        _ => *(ulong*)value,
    };

    private static long SignedAt(byte* value, int size) => size switch
    {
        sizeof(sbyte) => *(sbyte*)value,
        sizeof(short) => *(short*)value,
        sizeof(int) => *(int*)value,
        _ => *(long*)value,
    };

    private sealed class Fraction(ReflectType type) : ValueText(type)
    {
        private const string SixDigits = "G6";
        public override void Write(ref ShortLine line, byte* value, GameWorld? world) => line.Add(Size == sizeof(double) ? *(double*)value : Size == sizeof(float) ? *(float*)value : (double)*(Half*)value, SixDigits);
    }

    private sealed class Named(ReflectType type) : ValueText(type)
    {
        private readonly (string Name, long Value)[] _members = [.. Enumerable.Range(0, type.MemberCount).Select(type.Member)];
        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            var number = SignedAt(value, Size);
            foreach (var (name, its) in _members)
                if (its == number)
                {
                    line.Add(name);
                    return;
                }
            line.Add(number);
        }
    }

    private sealed class Text(ReflectType type) : ValueText(type, holdsText: true)
    {
        public override void Write(ref ShortLine line, byte* value, GameWorld? world) => line.Add(((ReflectStr*)value)->Utf8);
    }

    private sealed class Colour(ReflectType type) : ValueText(type)
    {
        /// <summary>As everybody writes a colour, and how many times as bright it is where it is brighter than a screen's white.</summary>
        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            var colour = *(Color*)value;
            var brightest = Math.Max(colour.R, Math.Max(colour.G, colour.B));
            if (brightest > 1) (colour.R, colour.G, colour.B) = (colour.R / brightest, colour.G / brightest, colour.B / brightest);
            Span<char> hex = stackalloc char[Color.LongestHex];
            line.Add(hex[..colour.WriteHex(hex)]);
            if (brightest <= 1) return;
            line.Add(" × ");
            line.Add(brightest, "0.##");
        }
    }

    private sealed class Asset(ReflectType type) : ValueText(type)
    {
        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            line.Add(AssetId.Scheme);
            line.Add(((AssetId*)value)->Uuid.ToGuid());
        }
    }

    private sealed class Thing(ReflectType type) : ValueText(type)
    {
        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            var handle = *(ulong*)value;
            if (handle == 0) return;
            // What is no entity is held by a number whose upper half is nought.
            if (handle > uint.MaxValue)
            {
                var thing = new EntityId(handle);
                if (world?.EntityOf(thing) is not { IsAlive: true } there) line.Add("† ");
                else if (there.Name is { Length: > 0 } name)
                {
                    line.Add(name);
                    line.Add(" ");
                }
            }
            line.Add("#");
            line.Add(handle);
        }
    }

    /// <summary>How many there are, and the first of them: <c>3: Lamp #12, Lamp #14, Door #9</c>.</summary>
    private sealed class List(ReflectType type, GraphLists list, ValueText item) : ValueText(type, isGoneAfterwards: true)
    {
        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            if (world is not null) list.Write(ref line, world.Lists, *(ulong*)value, item);
        }
    }

    private sealed class Record : ValueText
    {
        private readonly (string Name, int Offset, ValueText Text)[] _fields;
        /// <summary>One of numbers alone, as a vector is, is written without the names of its fields.</summary>
        private readonly bool _isPlain;

        public Record(ReflectType type, EngineApi api) : this(type, [.. Enumerable.Range(0, type.FieldCount).Select(type.Field).Where(field => !field.IsProperty)
            .Select(field => (field.Name, field.Offset, Of(field.Type, api)))]) { }

        private Record(ReflectType type, (string, int, ValueText Text)[] fields) : 
            base(type, Array.Exists(fields, field => field.Text.HoldsText), Array.Exists(fields, field => field.Text.IsGoneAfterwards)) =>
            (_fields, _isPlain) = (fields, Array.TrueForAll(fields, field => field.Text is Fraction or Whole));

        public override void Write(ref ShortLine line, byte* value, GameWorld? world)
        {
            for (var index = 0; index < _fields.Length; index++)
            {
                var (name, offset, text) = _fields[index];
                if (index > 0) line.Add(", ");
                if (!_isPlain)
                {
                    line.Add(name);
                    line.Add(": ");
                }
                text.Write(ref line, value + offset, world);
            }
        }
    }
}
