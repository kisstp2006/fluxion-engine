// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;

namespace Fluxion.Core.Scripting;

/// <summary>What the newer code says was called something else in the older: a type, a field, an enum's member.</summary>
public sealed partial class CodeReload
{
    private const string BackingStart = "<", BackingEnd = ">k__BackingField";

    /// <summary>The newer types by the names they had, of each assembly that was asked.</summary>
    private readonly Dictionary<Assembly, Dictionary<string, Type>> _renamedTypes = [];
    /// <summary>What the members of older enums are in the newer: many things may hold one value.</summary>
    private readonly Dictionary<object, object> _members = [];

    private static IReadOnlyList<string> FormerNamesOf(MemberInfo member) => member.GetCustomAttribute<FormerNameAttribute>(inherit: false)?.Names ?? [];

    /// <summary>The type of <paramref name="next"/> that was called as <paramref name="previous"/> is.</summary>
    private Type? Renamed(Assembly next, Type previous)
    {
        if (!_renamedTypes.TryGetValue(next, out var byName))
        {
            _renamedTypes[next] = byName = new(StringComparer.Ordinal);
            foreach (var type in TypesOf(next))
                foreach (var name in FormerNamesOf(type)) byName.TryAdd(name, type);
        }
        return byName.GetValueOrDefault(SavedName(previous));
    }

    /// <summary>A field's name in the code: a property's for the field it is kept in.</summary>
    private static string NameOf(FieldInfo field) =>
        field.Name.StartsWith(BackingStart, StringComparison.Ordinal) && field.Name.EndsWith(BackingEnd, StringComparison.Ordinal) ? field.Name[BackingStart.Length..^BackingEnd.Length] : field.Name;

    /// <summary>The member of the code that a field is: itself, or the property that is kept in it.</summary>
    private static MemberInfo MemberOf(FieldInfo field) =>
        NameOf(field) is var name && name != field.Name && field.DeclaringType!.GetProperty(name, InstanceFields) is { } property ? property : field;

    /// <summary>Whether what a field is in the code may be set by anyone, so that a person knows of it.</summary>
    private static bool IsForAll(FieldInfo field) => MemberOf(field) is FieldInfo { IsPublic: true } or PropertyInfo { SetMethod.IsPublic: true };

    /// <summary>The field of the older type that <paramref name="field"/> of the newer was: the one of its name, else of a name it had.</summary>
    private static FieldInfo? OlderOf(FieldInfo field, Dictionary<string, FieldInfo> olderFields)
    {
        if (olderFields.TryGetValue(NameOf(field), out var same)) return same;
        foreach (var name in FormerNamesOf(MemberOf(field)))
            if (olderFields.TryGetValue(name, out var former)) return former;
        return null;
    }

    /// <summary>A value of an older enum as the newer enum's member of the same name, or that had it; the same number where
    /// neither is there.</summary>
    private object NewerMember(object value, Type newer)
    {
        if (_members.TryGetValue(value, out var known)) return known;
        var name = value.ToString()!;
        if (!Enum.TryParse(newer, name, ignoreCase: false, out var found) || !Enum.IsDefined(newer, found) && !newer.IsDefined(typeof(FlagsAttribute), inherit: false))
            found = newer.GetFields(BindingFlags.Static | BindingFlags.Public).FirstOrDefault(member => FormerNamesOf(member).Contains(name))?.GetValue(null)
                ?? Enum.ToObject(newer, Convert.ChangeType(value, Enum.GetUnderlyingType(newer), System.Globalization.CultureInfo.InvariantCulture));
        return _members[value] = found;
    }
}
