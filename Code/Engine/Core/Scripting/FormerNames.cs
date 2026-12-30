// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;

namespace Fluxion.Core.Scripting;

/// <summary>The types of one of the engine's tables, by the names <see cref="FormerNameAttribute"/> says they had: asked
/// only where no type has the name now.</summary>
internal sealed class FormerNames<TKnown> where TKnown : class
{
    private readonly Dictionary<string, (string Name, Type Type, TKnown Known)> _byFormerName = new(StringComparer.Ordinal);

    /// <summary>Takes the former names of <paramref name="known"/>, a <paramref name="type"/> which is called <paramref name="name"/> now. One that
    /// another type took stays that one's, and it is said.</summary>
    public void Add(string name, FieldHints hints, Type type, TKnown known)
    {
        if (hints.Get<FormerNameAttribute>() is not { } former) return;
        // A generic script's name says what closes it, and so did the name it had.
        var closedWith = name.IndexOf('<') is var at and >= 0 ? name[at..] : "";
        foreach (var given in former.Names)
        {
            var before = given + closedWith;
            if (_byFormerName.TryGetValue(before, out var taken) && taken.Name != name && !IsNewer(type, taken.Type))
                Log.Error($"{name} and {taken.Name} both declare the former name '{before}'. Data saved under this name is read as {taken.Name}.");
            else _byFormerName[before] = (name, type, known);
        }
    }

    public TKnown? Find(string name) => _byFormerName.TryGetValue(name, out var found) ? found.Known : null;

    /// <summary>Whether a hot reload loaded <paramref name="type"/> beside the older code that <paramref name="other"/> is of.</summary>
    private static bool IsNewer(Type type, Type other) =>
        type.Assembly != other.Assembly && type.Assembly.GetName().Name == other.Assembly.GetName().Name;

    public void Clear() => _byFormerName.Clear();
}
