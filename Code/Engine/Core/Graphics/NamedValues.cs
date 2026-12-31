// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;

namespace Fluxion.Core.Graphics;

/// <summary>What a shader calls one of its values, a number while the game runs; a scene has the name.</summary>
public readonly record struct ValueName(int Number) : ISceneNamed<ValueName>
{
    private static readonly KeptNames Kept = new();

    public static implicit operator ValueName(string name) => new(Kept.NumberOf(name));

    public bool IsNone => Number == 0;

    public override string ToString() => Kept.TextOf(Number);

    static ValueName ISceneNamed<ValueName>.Read(SceneReader reader, ref Utf8JsonReader json, string key) => reader.Text(ref json, key);

    static void ISceneNamed<ValueName>.Write(SceneWriter writer, ValueName name) => writer.TextValue(name.ToString());
}

/// <summary>A value for a shader, by the name that the shader has for it.</summary>
public struct NamedValue
{
    public ValueName Name;
    /// <summary>A number in x; a vector, or a colour, in as many as it has.</summary>
    public Vector4 Value;
}

/// <summary>Values for a shader that a component holds. Of two with one name the later counts.</summary>
[InlineArray(Most)]
public struct NamedValues
{
    public const int Most = 8;

    private NamedValue _first;

    /// <summary>Gives the value called <paramref name="name"/>, in place of the one that it had. False where as many are given as can be.</summary>
    public bool Set(ValueName name, Vector4 value)
    {
        if (name.IsNone) return false;
        var free = -1;
        for (var at = Most - 1; at >= 0; at--)
        {
            if (this[at].Name == name)
            {
                this[at].Value = value;
                return true;
            }
            if (this[at].Name.IsNone) free = at;
        }
        if (free < 0) return false;
        this[free] = new NamedValue { Name = name, Value = value };
        return true;
    }

    /// <summary>The same for a value that is one number.</summary>
    public bool Set(ValueName name, float value) => Set(name, new Vector4(value, 0, 0, 0));

    /// <summary>Has the shader's value be as its material says again.</summary>
    public void Remove(ValueName name)
    {
        for (var at = 0; at < Most; at++)
            if (this[at].Name == name) this[at] = default;
    }

    /// <summary>What is given for a name; null where nothing is.</summary>
    public readonly Vector4? Of(ValueName name)
    {
        for (var at = Most - 1; at >= 0 && !name.IsNone; at--)
            if (this[at].Name == name) return this[at].Value;
        return null;
    }
}
