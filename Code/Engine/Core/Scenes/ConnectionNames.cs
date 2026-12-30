// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Scenes;

/// <summary>A message a connection hears, and what it holds; null for nothing.</summary>
internal sealed record ConnectionMessage(ApiEvent Event, ApiType? Holds);

/// <summary>A method a connection calls: a script's, one that a file has, or a component's, which takes the entity it is on first.</summary>
internal sealed record ConnectionMethod(string Part, string Name, ApiParameter[] Parameters, ScriptApiPart? Described)
{
    public ScriptType? Script { get; init; }
    public ScriptAnswer? Answer { get; init; }
    /// <summary>The component the entity must have; null for a method of the entity itself.</summary>
    public ApiComponent? Component { get; init; }
    public ApiFunction? Function { get; init; }
    public PartMethod? InFile { get; init; }
}

/// <summary>Finds messages, methods and types by the names a scene gives them, in the tables the generators wrote. What was
/// found is kept: many entities say the same.</summary>
/// <param name="files">What finds those that are named by a file; null where nothing does.</param>
internal sealed class ConnectionNames(Func<IPartByAsset?> files)
{
    private const string EntityClass = "Entity";

    private readonly Dictionary<string, ConnectionMessage> _messages = [];
    private readonly Dictionary<string, ConnectionMethod> _methods = [];

    /// <summary>Lets go of what was found: the code it is of is about to be replaced.</summary>
    public void Forget()
    {
        _messages.Clear();
        _methods.Clear();
    }

    public ConnectionMessage? FindMessage(string name, out string wrong)
    {
        wrong = "";
        if (_messages.TryGetValue(name, out var known)) return known;
        if (IsInFile(name))
        {
            if (FileOf(name, out var file, out var inFile, out wrong) is { } parts && parts.FindMessage(file, inFile, out wrong) is { } said) return _messages[name] = new(said.Event, said.Holds);
            return null;
        }
        (ApiEvent Event, ScriptApiPart Part)? found = null;
        foreach (var part in ScriptApiParts.All)
            foreach (var message in part.Events)
            {
                if (message.Name != name && Array.IndexOf(message.Former, name) < 0) continue;
                if (found is { } other)
                {
                    wrong = $"Message '{name}' exists in both {other.Part.Assembly} and {part.Assembly}. Rename one of them";
                    return null;
                }
                found = (message, part);
            }
        if (found is { } only) return _messages[name] = new(only.Event, only.Event.Payload is { } payload ? FindType(payload, only.Part) : null);
        wrong = $"Message '{name}' does not exist";
        return null;
    }

    /// <summary>Whether a name is one of something in a file, as <c>uid://….Opened</c>.</summary>
    public static bool IsInFile(string name) => name.StartsWith(AssetId.Scheme, StringComparison.Ordinal);

    /// <summary>The file and what is meant in it, whose name stands behind the last dot, and who finds that; null, with what is wrong, where nobody can.</summary>
    private IPartByAsset? FileOf(string name, out AssetId file, out string inFile, out string wrong)
    {
        var dot = name.LastIndexOf('.');
        (file, inFile) = (default, name[(dot + 1)..]);
        if (dot < 0 || !AssetId.TryParse(name.AsSpan(0, dot), out file))
        {
            wrong = $"'{name}' is not a file ID followed by a name, for example '{AssetId.Scheme}….Opened'";
            return null;
        }
        var parts = files();
        wrong = parts is null ? "No enabled plugin can call functions of asset files, such as visual scripts" : "";
        return parts;
    }

    public ConnectionMethod? FindMethod(string call, out string wrong)
    {
        if (_methods.TryGetValue(call, out var known))
        {
            wrong = "";
            return known;
        }
        if (IsInFile(call))
        {
            if (FileOf(call, out var file, out var name, out wrong)?.FindMethod(file, name, out wrong) is not { } inFile) return null;
            return _methods[call] = new(inFile.File, name, inFile.Parameters, null) { InFile = inFile };
        }
        var dot = call.LastIndexOf('.');
        if (dot <= 0)
        {
            wrong = $"'{call}' is not a component or script followed by its method, for example 'Timer.Start'";
            return null;
        }
        var found = FindMethod(call[..dot], call[(dot + 1)..], out wrong);
        if (found is not null) _methods[call] = found;
        return found;
    }

    private static ConnectionMethod? FindMethod(string part, string name, out string wrong)
    {
        wrong = "";
        if (ScriptTypes.Find(part) is { } script)
        {
            if (script.Answer(name) is { } answer) return new(part, name, answer.Parameters, PartOf(script.Type)) { Script = script, Answer = answer };
            wrong = $"{part} has no method '{name}' marked [Connectable]";
            return null;
        }
        var component = SceneComponents.Find(part);
        if (component is null && part != EntityClass)
        {
            wrong = $"Component or script '{part}' does not exist";
            return null;
        }
        var described = PartOf(component?.Type ?? typeof(World.Entity));
        var held = component is null ? null : Array.Find(described?.Components ?? [], each => each.Component == component.Type);
        var className = component is null ? EntityClass : held?.Name;
        var methods = Array.Find(described?.Classes ?? [], each => each.Name == className)?.Methods ?? [];
        if ((Array.Find(methods, method => method.Name == name) ?? Array.Find(methods, method => Array.IndexOf(method.Former, name) >= 0)) is { } function) return new(part, name, function.Parameters, described) { Component = held, Function = function };
        wrong = $"{part} has no method '{name}' in the scripting API";
        return null;
    }

    private static ScriptApiPart? PartOf(Type type) => ScriptApiParts.Of(type.Assembly.GetName().Name ?? "");

    /// <summary>An enum or a record by its name, sought first where what names it is described.</summary>
    public static ApiType? FindType(string name, ScriptApiPart? near)
    {
        if (near is not null && Array.Find(near.Types, type => type.Name == name) is { } type) return type;
        foreach (var part in ScriptApiParts.All)
            if (Array.Find(part.Types, each => each.Name == name) is { } found) return found;
        return null;
    }
}
