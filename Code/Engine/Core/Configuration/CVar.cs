// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Globalization;

namespace Fluxion.Core.Configuration;

[Flags]
public enum CVarFlags : byte
{
    None = 0,
    /// <summary>Kept in the settings file <see cref="CVars.Save"/> writes, and set again from it at the next start.</summary>
    Save = 1,
    /// <summary>Read once, as the engine starts: a change takes effect at the next start.</summary>
    RequiresRestart = 2,
}

/// <summary>A setting the engine and a game read by name and the console sets while the game runs: what a
/// <c>static readonly</c> field holds, made once.
/// <code>
/// public static readonly BoolCVar VerticalSync = new("renderer.vsync", true, "Wait for the screen between frames.", CVarFlags.Save);
/// if (VerticalSync.Value) ...
/// </code>
/// It is in <see cref="CVars"/> from the moment it is made; a value a settings file had for its name before then
/// is taken at once.</summary>
public abstract class CVar
{
    private protected CVar(string name, string description, CVarFlags flags)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
        Description = description;
        Flags = flags;
    }

    public string Name { get; }
    public string Description { get; }
    public CVarFlags Flags { get; }

    /// <summary>"bool", "int", "float" or "string": what the console shows.</summary>
    public abstract string TypeName { get; }

    /// <summary>The value as text, as the console shows and the settings file keeps it.</summary>
    public abstract string ValueText { get; }
    public abstract string DefaultText { get; }
    public abstract bool IsDefault { get; }

    /// <summary>Sets it from text; false, with why in <paramref name="problem"/>, for text that is no value of its
    /// type or is out of its range.</summary>
    public abstract bool TrySetText(string text, out string problem);

    public abstract void Reset();

    /// <summary>After the value changed, by code, the console or a settings file.</summary>
    public event Action<CVar>? Changed;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(Scripting.CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(Scripting.CodeReload.Why)]
    internal void SwapCode(Scripting.CodeReload reload) => Changed = reload.Remake(Changed);

    private protected void RaiseChanged() => Changed?.Invoke(this);

    /// <summary>Puts it in <see cref="CVars"/>: called by each concrete constructor once its value is set.</summary>
    private protected void Register() => CVars.Register(this);
}

/// <summary>A setting of one type: <see cref="Value"/> is a field read; setting it to something else raises
/// <see cref="CVar.Changed"/>.</summary>
public abstract class CVar<TValue> : CVar where TValue : IEquatable<TValue>
{
    private TValue _value;

    private protected CVar(string name, TValue defaultValue, string description, CVarFlags flags) : base(name, description, flags)
    {
        Default = defaultValue;
        _value = defaultValue;
    }

    /// <summary>What it is until somebody sets it: the engine's own choice, or the project's.</summary>
    public TValue Default { get; private set; }

    /// <summary>What it is until somebody sets it, as a project chooses it for its game. The player's own choice stays, and
    /// is kept in the settings file only where it is another.</summary>
    public void SetDefault(TValue value)
    {
        var untouched = IsDefault;
        Default = Hold(value);
        if (untouched) Value = Default;
    }

    public TValue Value
    {
        get => _value;
        set
        {
            var held = Hold(value);
            if (held.Equals(_value)) return;
            _value = held;
            RaiseChanged();
        }
    }

    public override bool IsDefault => _value.Equals(Default);
    public override string ValueText => Format(_value);
    public override string DefaultText => Format(Default);
    public override void Reset() => Value = Default;

    public override bool TrySetText(string text, out string problem)
    {
        if (!TryParse(text.Trim(), out var parsed, out problem)) return false;
        Value = parsed;
        return true;
    }

    /// <summary>What a value is held at: inside the range, for the numbers.</summary>
    private protected virtual TValue Hold(TValue value) => value;
    private protected abstract string Format(TValue value);
    private protected abstract bool TryParse(string text, out TValue value, out string problem);

    public static implicit operator TValue(CVar<TValue> cvar) => cvar.Value;
}

public sealed class BoolCVar : CVar<bool>
{
    public BoolCVar(string name, bool defaultValue, string description = "", CVarFlags flags = CVarFlags.None)
        : base(name, defaultValue, description, flags) => Register();

    public override string TypeName => "bool";

    /// <summary>Turns it over: what the console's <c>toggle</c> does.</summary>
    public void Toggle() => Value = !Value;

    private protected override string Format(bool value) => value ? "true" : "false";

    private protected override bool TryParse(string text, out bool value, out string problem)
    {
        problem = "";
        switch (text.ToLowerInvariant())
        {
            case "true" or "1" or "on" or "yes":
                value = true;
                return true;
            case "false" or "0" or "off" or "no":
                value = false;
                return true;
            default:
                value = false;
                problem = $"Invalid value for {Name}: '{text}'. Expected true or false.";
                return false;
        }
    }
}

public sealed class IntCVar : CVar<int>
{
    public IntCVar(string name, int defaultValue, string description = "", CVarFlags flags = CVarFlags.None,
                   int minimum = int.MinValue, int maximum = int.MaxValue)
        : base(name, Math.Clamp(defaultValue, minimum, maximum), description, flags)
    {
        if (minimum > maximum) throw new ArgumentException($"{name}: the least {minimum} is above the most {maximum}");
        Minimum = minimum;
        Maximum = maximum;
        Register();
    }

    public int Minimum { get; }
    public int Maximum { get; }
    public override string TypeName => "int";

    private protected override int Hold(int value) => Math.Clamp(value, Minimum, Maximum);
    private protected override string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

    private protected override bool TryParse(string text, out int value, out string problem)
    {
        problem = "";
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value >= Minimum && value <= Maximum) return true;
        problem = $"Invalid value for {Name}: '{text}'. Expected an integer from {Minimum} to {Maximum}.";
        return false;
    }
}

public sealed class FloatCVar : CVar<float>
{
    public FloatCVar(string name, float defaultValue, string description = "", CVarFlags flags = CVarFlags.None,
                     float minimum = float.MinValue, float maximum = float.MaxValue)
        : base(name, Math.Clamp(defaultValue, minimum, maximum), description, flags)
    {
        if (!(minimum <= maximum)) throw new ArgumentException($"{name}: the least {minimum} is above the most {maximum}");
        Minimum = minimum;
        Maximum = maximum;
        Register();
    }

    public float Minimum { get; }
    public float Maximum { get; }
    public override string TypeName => "float";

    /// <summary>Inside the range; NaN is the default, never a setting.</summary>
    private protected override float Hold(float value) => float.IsNaN(value) ? Default : Math.Clamp(value, Minimum, Maximum);
    private protected override string Format(float value) => value.ToString("R", CultureInfo.InvariantCulture);

    private protected override bool TryParse(string text, out float value, out string problem)
    {
        problem = "";
        if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) &&
            value >= Minimum && value <= Maximum) return true;
        problem = $"Invalid value for {Name}: '{text}'. Expected a number from {Format(Minimum)} to {Format(Maximum)}.";
        return false;
    }
}

public sealed class StringCVar : CVar<string>
{
    public StringCVar(string name, string defaultValue, string description = "", CVarFlags flags = CVarFlags.None)
        : base(name, defaultValue ?? "", description, flags) => Register();

    public override string TypeName => "string";

    private protected override string Hold(string value) => value ?? "";
    private protected override string Format(string value) => value;

    private protected override bool TryParse(string text, out string value, out string problem)
    {
        problem = "";
        value = text;
        return true;
    }
}
