// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>On a public method of a script: a scene may have it called when a message is sent, by an entity's
/// <c>connections</c> (<see cref="Scenes.SceneConnections"/>), and an editor offers it. What it takes is numbers, texts, enums,
/// entities and plain structs of them; what it gives back a graph has, and a scene lets go. One that gives a <see cref="Task"/> is waited for
/// by a graph.
/// <code>
/// public sealed class Door : Script
/// {
///     [Message] public readonly record struct Opened(float Speed);
///
///     [Connectable] public void Open(float speed = 1) => Entity.Send(new Opened(speed));
/// }
/// </code>
/// One that cannot be called so, as a private one, is said by the build.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ConnectableAttribute : Attribute;

/// <summary>On a script or a component that sends a message which is not declared inside it: an editor offers to connect to
/// it. A message declared inside the type that sends it needs no such mark.
/// <code>
/// [Sends(typeof(Scored))]
/// public sealed class Goal : Script { ... }
/// </code></summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = true)]
public sealed class SendsAttribute(Type message) : Attribute
{
    public Type Message { get; } = message;
}

/// <summary>What a method is given that a scene or a graph has called: a pointer to each argument, and the texts, which a scene's
/// connection makes once and not at each call, and which are read from the arguments where there are none.</summary>
public readonly unsafe ref struct ScriptAnswerArgs(void** args, ReadOnlySpan<string?> texts)
{
    private readonly void** _args = args;
    private readonly ReadOnlySpan<string?> _texts = texts;

    /// <summary>The argument at <paramref name="index"/>, in place.</summary>
    public ref T At<T>(int index) where T : unmanaged => ref *(T*)_args[index];

    /// <summary>The text at <paramref name="index"/>.</summary>
    public string Text(int index) => TextBefore(index) ?? new ApiArgs(_args).Text(index);

    /// <summary>The text at <paramref name="index"/>, for a method that takes a span.</summary>
    public ReadOnlySpan<char> Chars(int index) => TextBefore(index) is { } text ? text : new ApiArgs(_args).Chars(index);

    /// <summary>One that a scene gives; null for one that comes with the call.</summary>
    private string? TextBefore(int index) => _texts.IsEmpty ? null : _texts[index];
}

/// <summary>Calls a method of <paramref name="script"/>, whose type is the one that has it.</summary>
public delegate void ScriptAnswerCall(Script script, ScriptAnswerArgs args, ApiResult result);

/// <summary>A method of a script a scene or a graph may have called, one marked <see cref="ConnectableAttribute"/>: written down at
/// compile time, so nothing is asked by reflection.</summary>
/// <param name="parameters">What it takes. A default is a bool or a number (an enum's as its integer), a text, or 0 for no
/// entity and for a struct with nothing in it; null where it must be given.</param>
/// <param name="result">The type's name of what it gives; null for nothing, and for what no script holds.</param>
public sealed class ScriptAnswer(string name, string? doc, ApiParameter[] parameters, string? result, ScriptAnswerCall call)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public ApiParameter[] Parameters { get; } = parameters;
    public string? Result { get; } = result;
    public ScriptAnswerCall Call { get; } = call;

    /// <inheritdoc cref="ApiFunction.ResultKind"/>
    public string? ResultKind { get; init; }

    /// <inheritdoc cref="ApiFunction.TakesTime"/>
    public bool TakesTime { get; init; }

    /// <inheritdoc cref="ApiFunction.Node"/>
    public GraphNodeAttribute? Node { get; init; }

    /// <inheritdoc cref="ApiFunction.Former"/>
    public string[] Former { get; init; } = [];

    public override string ToString() => $"{Name}({string.Join(", ", Parameters.Select(static parameter => $"{parameter.Type} {parameter.Name}"))})";
}
