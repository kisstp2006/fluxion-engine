// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Scripting;

namespace Fluxion.MaterialGraphs;

/// <summary>What an input takes from where it is drawn while nothing is joined to it and it has no value.</summary>
public enum GivenValue : byte { None, Place, Position, Normal, Tangent, Bitangent, View, Time }

/// <summary>What a parameter of a node's function is given.</summary>
internal abstract record NodeArgument
{
    /// <summary>An input of the node.</summary>
    /// <param name="IsKept">Of an end's: whether the material's file says it as well, for more than what is written.</param>
    public sealed record OfInput(string Input, bool IsKept = false) : NodeArgument;

    /// <summary>What the engine calls by a word: <c>TIME</c>.</summary>
    public sealed record OfWord(string Word) : NodeArgument;

    /// <summary>The number of an input in the pixel to the right and in the one below: what a slope is made of.</summary>
    public sealed record OfNext(string Input) : NodeArgument;

    /// <summary>What an input that nobody gave a value would be given from where it is drawn.</summary>
    public sealed record OfPlace(GivenValue Given) : NodeArgument;

    /// <summary>A texel of the picture that an input names, or of one of the engine's.</summary>
    /// <param name="Place">The function that says where, and what it is given; null for where the thing's pictures lie.</param>
    public sealed record OfPicture(string Picture, bool IsEngines, string? Place, IReadOnlyList<NodeArgument> PlaceArguments) : NodeArgument;
}

/// <summary>What an end writes: a word of the engine's, by a function of the end's inputs.</summary>
internal sealed record NodeWrite(string Word, string Function, IReadOnlyList<NodeArgument> Arguments, GraphType Gives)
{
    /// <summary>The word that it is always written with, as the engine would work it out of that one otherwise.</summary>
    public string? Beside { get; init; }

    /// <summary>The end's inputs that it is made of.</summary>
    public IEnumerable<string> Inputs => Arguments.OfType<NodeArgument.OfInput>().Where(static argument => !argument.IsKept).Select(static argument => argument.Input);
}

/// <summary>An input of a kind of nodes.</summary>
/// <param name="Name">As documents have it.</param>
/// <param name="Type">What it takes; <see cref="GraphType.None"/> for the type that the node was made for.</param>
/// <param name="Hints">What an inspector knows of a field: its name, its range, its section, what it is for.</param>
public sealed record NodeInput(string Name, GraphType Type, FieldHints Hints)
{
    /// <summary>What it is while it says nothing: one number stands for all of a vector's.</summary>
    public IReadOnlyList<float> Usual { get; init; } = [0];
    /// <summary>What a person's new node says where that is another than <see cref="Usual"/>: documents of others mean the usual by saying nothing, and
    /// that is not always a good beginning.</summary>
    public IReadOnlyList<float>? Start { get; init; }
    /// <summary>What a picture that is joined to it is read as: a normal map's is not a picture of colours.</summary>
    internal ShaderPictureReading? Reading => Hints.Get<ShaderPictureAttribute>()?.Reading;
    /// <summary>What it takes from where it is drawn instead.</summary>
    public GivenValue Given { get; init; }
    /// <summary>What it can be, where that is one of a few words; its number is the word's place.</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];
    /// <summary>Whether it takes a value of any type.</summary>
    public bool TakesAny { get; init; }
    /// <summary>Whether it is seldom changed, and stands folded away until it is.</summary>
    public bool IsSeldom { get; init; }
    /// <summary>Whether MaterialX has no such input: other programs do not know it.</summary>
    public bool IsOurs { get; init; }
    /// <summary>Of an end's: the key of the material's file that has it, <c>toon/shade_color</c>, where the file can say a number, and the key of a picture.</summary>
    public string? Key { get; init; }
    public string? PictureKey { get; init; }
    /// <summary>Whether it is only ever typed: a wire to it would mean nothing.</summary>
    public bool IsTyped { get; init; }
    /// <summary>Whether it stands beside the element's name and not in an element of its own: MaterialX knows nothing of it.</summary>
    public bool IsAttribute { get; init; }

    /// <summary>What it takes in a node that was made for <paramref name="node"/>.</summary>
    public GraphType TypeIn(GraphType node) => Type == GraphType.None ? node : Type;

    /// <summary>Its value while it says nothing, as a document writes it.</summary>
    public string UsualText(GraphType node)
    {
        if (Choices.Count > 0) return Choices[(int)Usual[0]];
        var type = TypeIn(node);
        return type.Count() == 0 ? "" : GraphTypes.Text(UsualNumbers(node), type);
    }

    public float[] UsualNumbers(GraphType node)
    {
        var numbers = new float[TypeIn(node).Count()];
        for (var index = 0; index < numbers.Length; index++) numbers[index] = Usual[Usual.Count == 1 ? 0 : Math.Min(index, Usual.Count - 1)];
        return numbers;
    }
}

/// <summary>An output of a kind of nodes.</summary>
/// <param name="Name">As documents have it.</param>
/// <param name="Type">What it gives; <see cref="GraphType.None"/> for the type that the node was made for.</param>
public sealed record NodeOutput(string Name, GraphType Type)
{
    /// <summary>What a node with one output calls it.</summary>
    public const string Only = "out";

    /// <summary>The numbers it is of what the function gives, <c>x</c>; empty for all of them.</summary>
    internal string Lanes { get; init; } = "";
    /// <summary>What a document that makes the kind says of it: its name for people, and what it is.</summary>
    public FieldHints Hints { get; init; } = FieldHints.None;

    public GraphType TypeIn(GraphType node) => Type == GraphType.None ? node : Type;

    /// <summary>What a document calls it: the parts of a colour are <c>outr</c>, <c>outg</c>, <c>outb</c>, <c>outa</c>, and those of another vector
    /// <c>outx</c> to <c>outw</c>.</summary>
    /// <param name="of">What it is a part of.</param>
    public string NameIn(GraphType of) => of.IsColour() && Lanes.Length == 1 && Name.EndsWith(Lanes[0]) ? Name[..^1] + "rgba"["xyzw".IndexOf(Lanes[0])] : Name;
}

/// <summary>A kind of nodes: a function of a shader file (<see cref="NodeLibrary"/>), or an end, what a graph is made for.</summary>
/// <param name="Name">What documents call it: <c>mix</c>.</param>
public sealed record NodeKind(string Name, FieldHints Hints)
{
    public IReadOnlyList<NodeInput> Inputs { get; init; } = [];
    public IReadOnlyList<NodeOutput> Outputs { get; init; } = [];
    /// <summary>What it can be made for; one for most.</summary>
    public IReadOnlyList<GraphType> Types { get; init; } = [];
    /// <summary>Where it is listed: <c>mixing</c>. Its colour is by the same word.</summary>
    public string Group { get; init; } = "other";
    /// <summary>The group of what a project or a document makes for itself.</summary>
    public const string OwnGroup = "own";
    public string? Icon { get; init; }
    /// <summary>What other programs call it, for whoever looks for that.</summary>
    public IReadOnlyList<string> AlsoCalled { get; init; } = [];
    /// <summary>Whether it is offered before anybody typed a word.</summary>
    public bool IsEveryday { get; init; }
    /// <summary>Whether what it gives is worth being seen on it.</summary>
    public bool HasPicture { get; init; }
    /// <summary>Whether it gives a way in space: that is seen as normal maps have it.</summary>
    public bool IsDirection { get; init; }
    /// <summary>Whether it is what a graph is made for: nothing goes on from it.</summary>
    public bool IsEnd { get; init; }
    /// <summary>The kinds of graphs it is there in, by their endings; empty for all.</summary>
    public IReadOnlyList<string> OnlyIn { get; init; } = [];
    /// <summary>The file its function is in, and the function; a file of a project by its path.</summary>
    public string File { get; init; } = "";
    public string Function { get; init; } = "";
    /// <summary>Whether it is written as a function of the project's own, with the file's id, and not by its name.</summary>
    public bool IsOwn { get; init; }

    /// <summary>The same for other types, by functions of their own: MaterialX has one name for all of them.</summary>
    internal IReadOnlyList<NodeKind> Others { get; init; } = [];

    internal NodeFile? Source { get; init; }
    /// <summary>Inputs that documents give it and that change nothing here.</summary>
    internal IReadOnlyList<string> Ignored { get; init; } = [];
    internal bool IsNamedOurs { get; init; }
    /// <summary>Whether other programs do not know it: a function of the project's own, a node that MaterialX does not have, or what is made of one.</summary>
    public bool IsOurs => IsOwn || IsNamedOurs || Made?.Nodes.Any(static node => node.Kind is { IsOurs: true }) == true;
    /// <summary>Whether it compares a pixel with those beside it, which a corner has none of.</summary>
    internal bool IsForPixels { get; init; }
    /// <summary>Whether it hands on its first input as it is.</summary>
    internal bool Passes { get; init; }
    /// <summary>The number of values that its function gives.</summary>
    internal GraphType Gives { get; init; }
    /// <summary>What its function is given, in the order of its parameters.</summary>
    internal IReadOnlyList<NodeArgument> Arguments { get; init; } = [];
    /// <summary>The nodes that it is made of, where a document says so.</summary>
    public GraphFunction? Made { get; internal init; }
    /// <summary>The engine's words that it reads: a kind of graphs whose shaders have none of them has no such node.</summary>
    internal IReadOnlyList<string> Words { get; init; } = [];
    /// <summary>Of an end: what it writes for the engine, and what its material's file always says.</summary>
    internal IReadOnlyList<NodeWrite> Writes { get; init; } = [];
    public IReadOnlyList<(string Key, string Value)> Fixed { get; init; } = [];

    /// <summary>This one with the inputs that its function for a type has: what the others are for stays one kind to people.</summary>
    internal NodeKind WithInputsFor(GraphType type) => _with is null ? this : _with[(int)type];

    /// <summary>What <see cref="WithInputsFor"/> gives, by the type: made once, as each node of a graph asks.</summary>
    private NodeKind[]? _with;

    /// <summary>One name for several functions, each for types of its own.</summary>
    internal NodeKind And(NodeKind other)
    {
        var both = this with { Types = [.. Types, .. other.Types], Others = [.. Others, other], _with = null };
        both._with = [.. Enum.GetValues<GraphType>().Select(type => both.For(type) is var one && one == both ? both : both with { Inputs = one.Inputs })];
        return both;
    }

    /// <summary>Whether what it is made for stands at its inputs: a distance is a number, whether it is that of two places on a picture or in space.</summary>
    internal bool IsToldByInputs => !IsEnd && Outputs is [{ Type: not GraphType.None }] && Types is not [GraphType.Several] && Inputs.Any(static input => input is { Type: GraphType.None, TakesAny: false });

    /// <summary>What a document calls the type of a node that is made for one: the type of what it gives.</summary>
    internal GraphType Written(GraphType made) => IsToldByInputs ? Outputs[0].Type : made;

    /// <summary>What a node is made for whose inputs tell it.</summary>
    /// <param name="typeOf">What a document says of the type of an input; none where it does not say anything of that input.</param>
    /// <param name="said">What it calls the type of the node.</param>
    internal GraphType ToldBy(Func<string, GraphType> typeOf, GraphType said)
    {
        foreach (var input in Inputs)
            if (input.Type == GraphType.None && MadeFor(typeOf(input.Name)) is var type && type != GraphType.None) return type;
        return Types.Contains(said) ? said : Types[0];
    }

    /// <summary>Which of its types a node is made for that is given a value of one: a colour is as many numbers as a vector. None where that says nothing.</summary>
    private GraphType MadeFor(GraphType given)
    {
        if (Types.Contains(given)) return given;
        foreach (var type in Types)
            if (given.Count() > 1 && type.Count() == given.Count()) return type;
        return GraphType.None;
    }

    /// <summary>The one that is made for a type; this one where none is.</summary>
    internal NodeKind For(GraphType type)
    {
        foreach (var other in Others)
            if (other.Types.Contains(type)) return other;
        return this;
    }

    public NodeInput? Input(string name)
    {
        foreach (var input in Inputs)
            if (input.Name == name) return input;
        return null;
    }

    public NodeOutput? Output(string? name)
    {
        if (name is null) return Outputs.Count > 0 ? Outputs[0] : null;
        foreach (var output in Outputs)
            if (output.Name == name || output.NameIn(GraphType.Colour) == name) return output;
        return Outputs.Count == 1 && name == NodeOutput.Only ? Outputs[0] : null;
    }
}
