// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Reflection;

namespace Fluxion.Plugins.Kernel;

// Making what the rows are of.
public sealed partial class PluginHost
{
    private RowTable Table
    {
        get
        {
            if (_rows is { } known) return known;
            var on = Order.Started.Where(card => !IsPutOff(card.Id)).ToArray();
            var rows = _rows = new([.. on.SelectMany(card => card.Rows.Select(row => new PluginRow(card.Id, row))), .. _added.Select(added => added.Row)], on.SelectMany(card => card.Hides));
            foreach (var (row, why) in rows.Refused) NoteOnce(row.PluginId, "adding " + row.Card.Id, new InvalidOperationException(why));
            return rows;
        }
    }

    private PluginRow? Giving(Type wanted) => Table.OfKind(ServiceAttribute.Kind).FirstOrDefault(row =>
        Added(row) is { } added ? wanted.IsInstanceOfType(added) : row.Card.Gives == wanted.ToString());

    /// <summary>As <see cref="Giving"/>, for a service whose class may be of code that has gone.</summary>
    private bool IsGiven(string service) => Table.OfKind(ServiceAttribute.Kind).Any(row =>
        Added(row) is { } added ? Is(added.GetType(), service) : row.Card.Gives == service);

    /// <summary>Whether a class is, derives from or implements the one of that name.</summary>
    private static bool Is(Type type, string name)
    {
        for (var each = type; each is not null; each = each.BaseType)
            if (each.ToString() == name) return true;
        return type.GetInterfaces().Any(each => each.ToString() == name);
    }

    private object? Added(PluginRow row) => _added.Find(added => added.Row == row).Made;

    /// <summary>The rows that a service is made of now, or what a row wraps, from the inside out.</summary>
    private IReadOnlyList<PluginRow> RowsOf(Type? service, PluginRow? wrapping) =>
        wrapping is not null ? Table.Under(wrapping) : Giving(service!) is { } row ? [row, .. Table.RoundIt(row)] : [];

    /// <summary>Writes down that a plugin holds a service, for it to be started again when that is made otherwise.</summary>
    private void Uses(PluginScope holder, Type? service, PluginRow? wrapping)
    {
        var rows = RowsOf(service, wrapping);
        holder.Used.RemoveAll(use => use.Service == service && use.Wrapping == wrapping);
        holder.Used.Add(new(service, wrapping, rows, [.. rows.Select(row => Running(row.PluginId)).OfType<PluginScope>().Where(giver => giver != _program && giver != holder)]));
    }

    /// <summary>What a row is of, with all round it that wraps it. One of those that fails is left out.</summary>
    private object? Built(PluginScope asking, PluginRow row, Type wanted)
    {
        if (row.Card.Kind == ServiceAttribute.Kind) return Outermost([row, .. Table.RoundIt(row)]) is { } shared ? Fitting(asking, row, wanted, shared) : null;
        var made = Fresh(asking, row, wanted, null);
        if (made is null) return null;
        foreach (var round in Table.RoundIt(row)) made = Fresh(asking, round, wanted, made) ?? made;
        return made;
    }

    /// <summary>The service that the last of these rows is of, or the one before where that fails.</summary>
    private object? Outermost(IReadOnlyList<PluginRow> rows) => rows.Reverse().Select(Shared).FirstOrDefault(made => made is not null);

    /// <summary>The one object of a service's row, made when it is first asked for.</summary>
    private object? Shared(PluginRow row)
    {
        if (Added(row) is { } added) return added;
        if (Running(row.PluginId) is not { } scope) return null;
        if (scope.Services.TryGetValue(row.Card.Id, out var shared)) return shared;
        var under = Table.Under(row);
        var inner = Outermost(under);
        if (inner is null && under.Count > 0) return null;
        var made = Made(scope, row, madeForOthers: false, () =>
        {
            var type = ClassOf(scope, row.Card.Type);
            // What else a generic one can do for, .NET knows.
            if (row.Card.Gives is { } gives && !gives.Contains('[') && !Is(type, gives)) throw new InvalidCastException($"{type} is no {gives}, and is given as one");
            return New(scope, type, row, inner);
        });
        if (made is null) return null;
        if (inner is not null) Uses(scope, null, row);
        return scope.Services[row.Card.Id] = made;
    }

    /// <summary>A new object or delegate of a row that is no service.</summary>
    /// <param name="inner">What it wraps, for a row that does.</param>
    private object? Fresh(PluginScope asking, PluginRow row, Type wanted, object? inner)
    {
        if (Added(row) is { } added) return Fitting(asking, row, wanted, added);
        // A row without a class is only data, as a theme.
        if (row.Card.Type.Length == 0 || Running(row.PluginId) is not { } scope) return null;
        var fits = true;
        var made = Made(scope, row, madeForOthers: true, () =>
        {
            if (scope.Code?.Find(row.Card.Type) is not { } type) return OnMethod(scope, row, wanted, inner, out fits);
            fits = type.IsAssignableTo(wanted);
            return fits ? New(scope, type, row, inner) : null;
        });
        return fits ? made : Fitting(asking, row, wanted, null);
    }

    /// <summary>What was made, where it is what was asked for. Else whoever asked is told, and the row's plugin stays on.</summary>
    private object? Fitting(PluginScope asking, PluginRow row, Type wanted, object? made)
    {
        if (wanted.IsInstanceOfType(made)) return made;
        NoteOnce(asking.PluginId, "making " + row.Card.Id, new InvalidCastException($"{row.Card.Type} is no {wanted}, or that of another copy of its DLL"));
        return null;
    }

    /// <summary>Makes something of a plugin's under its guard: null where it fails.</summary>
    private object? Made(PluginScope scope, PluginRow row, bool madeForOthers, Func<object?> make)
    {
        if (!_beingMade.Add(row.Card.Id)) throw new InvalidOperationException($"making {row.Card.Id} asks for {row.Card.Id} itself: {string.Join(", ", _beingMade)}");
        object? made = null;
        using var timed = _options.Timed?.Invoke(row.Card.Id);
        Guard(scope, "making " + row.Card.Id, () =>
        {
            object? part = null;
            scope.Making(() => part = make());
            if (part is not null) scope.DisposeWithIt(part, madeForOthers);
            made = part;
        });
        _beingMade.Remove(row.Card.Id);
        return made;
    }

    /// <summary>A delegate for a row on a method, whose type is its class and after the last dot the method.</summary>
    /// <param name="fits">False where the method cannot be called as such a delegate.</param>
    private Delegate? OnMethod(PluginScope scope, PluginRow row, Type wanted, object? inner, out bool fits)
    {
        var dot = row.Card.Type.LastIndexOf('.');
        if (dot < 0 || scope.Code?.Find(row.Card.Type[..dot]) is not { } owner) throw NoClass(scope, row.Card.Type);
        var method = MethodOf(owner, row.Card.Type[(dot + 1)..], row);
        fits = wanted.BaseType == typeof(MulticastDelegate);
        if (!fits) return null;
        // A service is there once; any other class is made for the row.
        var service = scope.Card!.Rows.FirstOrDefault(other => other.Kind == ServiceAttribute.Kind && other.Type == row.Card.Type[..dot]);
        if (inner is not null && row.Card.Wraps is not null && (method.IsStatic || service is not null)) throw NotHanded(row);
        Delegate? made;
        if (method.IsStatic) made = Delegate.CreateDelegate(wanted, method, throwOnBindFailure: false);
        else
        {
            var target = service is null ? New(scope, owner, row, inner) : Shared(new(scope.PluginId, service)) ?? throw new ServiceMissingException(service.Gives ?? service.Id);
            if (service is null) scope.DisposeWithIt(target, madeForOthers: true);
            made = Delegate.CreateDelegate(wanted, target, method, throwOnBindFailure: false);
        }
        fits = made is not null;
        return made;
    }

    /// <summary>The method of a row. Of several with one name it is the one whose attribute gives the row.</summary>
    private static MethodInfo MethodOf(Type owner, string name, PluginRow row)
    {
        MethodInfo[] called = [.. owner.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Where(method => method.Name == name)];
        return called is [var only] ? only
            : called.FirstOrDefault(method => method.GetCustomAttributes<RowAttribute>().Any(mark => RowCard.FullId(row.PluginId, mark.Id.Length > 0 ? mark.Id : Names.WithDashes(name)) == row.Card.Id))
                ?? throw new MissingMethodException(owner.FullName, name);
    }

    private static Type ClassOf(PluginScope scope, string name) => scope.Code?.Find(name) ?? throw NoClass(scope, name);

    private static TypeLoadException NoClass(PluginScope scope, string name) => new($"{scope.Card!.Dll ?? scope.PluginId} has no class {name}: its card may be older than it");

    private static MissingMethodException NotHanded(PluginRow row) => new($"{row.Card.Id} wraps {row.Card.Wraps}, and the constructor of its class is to ask for that");

    /// <summary>A new object of a plugin's class, its constructor handed what it asks for: the plugin's context, what it
    /// wraps, or a service. A parameter with a default value keeps that where nobody gives such a service.</summary>
    /// <param name="row">The row it is made for; null for the plugin's own class.</param>
    private object New(PluginScope scope, Type type, PluginRow? row, object? inner)
    {
        if (type.GetConstructors() is not [var constructor]) throw new MissingMethodException($"{type.FullName} is to have one public constructor, so that it is clear what it needs");
        var handed = false;
        var values = constructor.GetParameters().Select(parameter =>
        {
            var wanted = parameter.ParameterType;
            if (wanted == typeof(IEditorContext)) return scope;
            if (inner is null || !wanted.IsInstanceOfType(inner)) return Service(scope, wanted, needed: !parameter.HasDefaultValue) ?? parameter.DefaultValue;
            handed = true;
            return inner;
        }).ToArray();
        // It would take the place of what it wraps without a word.
        if (inner is not null && !handed && row?.Card.Wraps is not null) throw NotHanded(row);
        return constructor.Invoke(BindingFlags.DoNotWrapExceptions, null, values, null);
    }
}
