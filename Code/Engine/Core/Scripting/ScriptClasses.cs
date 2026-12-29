// SPDX-License-Identifier: MIT OR Apache-2.0
using System.ComponentModel;
using Fluxion.Core.Resources;
using Fluxion.Core.Scenes;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scripting;

/// <summary>
/// Scripts as classes of the scripting API, named as scenes name them (<c>Game.Door</c>) and held by the entity they are on: their
/// <c>[Connectable]</c> methods, and for each field a scene saves a method that gives it (<c>get_Loud</c>) and one that sets it
/// (<c>set_Loud</c>). They are made of the tables that scripts have for scenes, when somebody asks: a game whose scripts no other
/// language calls has nothing more of them.
/// </summary>
public static class ScriptClasses
{
    /// <summary>What the names of the methods begin with that give a field and set it.</summary>
    public const string GetterStart = "get_", SetterStart = "set_";

    /// <summary>Another number each time a script type came or went: whoever holds <see cref="All"/> asks again then.</summary>
    public static int Changes => ScriptTypes.Changes;

    /// <summary>A class for each script a scene can name. A closed generic one has none, as no other language writes its name, nor has one
    /// whose fields are not C#'s, as a graph.</summary>
    public static ApiClass[] All() => [.. ScriptTypes.All.Where(static script => !script.Type.IsGenericType && !script.Type.IsAssignableTo(typeof(IScriptVariables))).Select(Of)];

    private static ApiClass Of(ScriptType script)
    {
        var node = script.Hints.Get<GraphNodeAttribute>();
        var near = ScriptApiParts.Of(script.Type.Assembly.GetName().Name ?? "");
        var methods = script.Answers.Select(answer => new ApiFunction(answer.Name, answer.Doc, answer.Parameters, answer.Result,
            (args, result) => answer.Call(On(args.At<ulong>(0), script), args.AfterFirst, result))
        {
            ResultKind = answer.ResultKind, TakesTime = answer.TakesTime, Node = GraphNodeAttribute.Within(answer.Node, node), Former = answer.Former,
        }).ToList();
        var fields = new List<ApiField>();
        foreach (var field in script.Fields)
        {
            if (TypeOf(field.ValueType, near) is not { } type) continue;
            var hints = field.Hints;
            var isReadOnly = type.IsPart || hints.Get<ResultAttribute>() is not null || hints.Get<ReadOnlyAttribute>()?.IsReadOnly == true;
            var endings = hints.Get<AssetFilterAttribute>() is { } files ? string.Join(',', files.Endings) : null;
            fields.Add(new(field.Member, type.Name, 0)
            {
                Kind = type.Kind, Endings = endings, ReadOnly = isReadOnly, Hidden = hints.Get<BrowsableAttribute>()?.Browsable == false,
                Former = hints.Get<FormerNameAttribute>() is { } former ? string.Join(',', former.Names) : null, Doc = hints.Doc, Node = GraphNodeAttribute.Within(hints.Get<GraphNodeAttribute>(), node),
            });
            methods.Add(new(GetterStart + field.Member, null, [], type.Name, (args, result) => field.Give(On(args.At<ulong>(0), script), result), pure: true) { ResultKind = type.Kind });
            if (isReadOnly) continue;
            methods.Add(new(SetterStart + field.Member, null, [new("value", type.Name) { Kind = type.Kind, Endings = endings }], null, (args, _) => field.Take(On(args.At<ulong>(0), script), args, 1)));
        }
        return new(script.Name, script.Hints.Doc, null, [.. methods])
        {
            IsScript = true, Fields = [.. fields], Node = node, Former = [.. script.Hints.Get<FormerNameAttribute>()?.Names ?? []],
        };
    }

    /// <summary>The script on the entity a handle names; throws where it has none, which is the error at the node that asked.</summary>
    private static Script On(ulong handle, ScriptType type)
    {
        var entity = ApiCall.FromHandle<Entity>(handle);
        if (!entity.IsNone && entity.World.TryGetModule<Scripts>(out var scripts) && scripts.Find(entity.Id, type) is { } script) return script;
        throw new InvalidOperationException($"{entity} has no {type.Name}");
    }

    /// <param name="Kind">What a handle is of, as <see cref="ApiParameter.Kind"/> says it.</param>
    /// <param name="IsPart">An entity's part: given as the entity it is on.</param>
    private readonly record struct ValueType(string Name, string? Kind = null, bool IsPart = false);

    /// <summary>What the API calls a field's type; null for one no other language holds, as a list.</summary>
    private static ValueType? TypeOf(Type type, ScriptApiPart? near)
    {
        if (type == typeof(string)) return new(ApiTypeNames.Text);
        if (type == typeof(Entity) || type == typeof(EntityId)) return new(ApiTypeNames.Handle);
        if (type.IsAssignableTo(typeof(IComponentHandle))) return new(ApiTypeNames.Handle, IsPart: true);
        if (type.IsGenericType) return type.GetGenericTypeDefinition() == typeof(Handle<>) ? new(ApiTypeNames.Handle, $"{type.GenericTypeArguments[0].Namespace}.{NameOf(type.GenericTypeArguments[0])}") : null;
        var name = ApiTypeNames.OfNumber(type);
        if (name is not null) return new(name);
        name = NameOf(type);
        return ConnectionNames.FindType(name, near) is null ? null : new(name);
    }

    /// <summary>A type as the API names it: after what it is in, <c>Door.Mood</c>.</summary>
    private static string NameOf(Type type) => type.DeclaringType is { } outer ? $"{NameOf(outer)}.{type.Name}" : type.Name;
}
