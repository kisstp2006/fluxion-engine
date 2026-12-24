// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>On a public method of a script: a scene may have it called when a message is sent, by an entity's
/// <c>connections</c> (<see cref="Scenes.SceneConnections"/>), and an editor offers it. What it takes is numbers, texts, enums,
/// entities and plain structs of them; what it gives back is let go.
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

/// <summary>What a method is given that a scene has called: a pointer to each argument, and the texts, which are made once
/// and not at each call.</summary>
public readonly unsafe ref struct ScriptAnswerArgs(void** args, ReadOnlySpan<string?> texts)
{
    private readonly void** _args = args;
    private readonly ReadOnlySpan<string?> _texts = texts;

    /// <summary>The argument at <paramref name="index"/>, in place.</summary>
    public ref T At<T>(int index) where T : unmanaged => ref *(T*)_args[index];

    /// <summary>The text at <paramref name="index"/>.</summary>
    public string Text(int index) => _texts[index] ?? "";

    /// <summary>The text at <paramref name="index"/>, for a method that takes a span.</summary>
    public ReadOnlySpan<char> Chars(int index) => _texts[index];
}

/// <summary>Calls a method of <paramref name="script"/>, whose type is the one that has it.</summary>
public delegate void ScriptAnswerCall(Script script, ScriptAnswerArgs args);

/// <summary>A method of a script a scene may have called, one marked <see cref="ConnectableAttribute"/>: written down at
/// compile time, so nothing is asked by reflection.</summary>
/// <param name="parameters">What it takes. A default is a bool or a number (an enum's as its integer), a text, or 0 for no
/// entity and for a struct with nothing in it; null where it must be given.</param>
public sealed class ScriptAnswer(string name, string? doc, ApiParameter[] parameters, ScriptAnswerCall call)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public ApiParameter[] Parameters { get; } = parameters;
    public ScriptAnswerCall Call { get; } = call;

    public override string ToString() => $"{Name}({string.Join(", ", Parameters.Select(static parameter => $"{parameter.Type} {parameter.Name}"))})";
}
