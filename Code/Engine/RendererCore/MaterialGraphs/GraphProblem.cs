// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.MaterialGraphs;

/// <summary>What can be wrong with a graph.</summary>
public enum GraphFault : byte
{
    /// <summary>No node is known by a name.</summary>
    UnknownNode,
    /// <summary>A node of the project's own is in no file, or its file has none of the name.</summary>
    LostFunction,
    /// <summary>A node's file cannot be read by the compiler.</summary>
    BadFunction,
    /// <summary>A wire comes from a node that is not there.</summary>
    LostWire,
    /// <summary>A wire brings what the input does not take.</summary>
    WrongType,
    /// <summary>Nodes lead back into themselves.</summary>
    Circle,
    /// <summary>Functions that are made of functions, too many of them or too deep to be written out.</summary>
    TooManyFunctions,
    /// <summary>Two nodes have one name.</summary>
    SameName,
    /// <summary>An input has a value that is none of its type.</summary>
    WrongValue,
    /// <summary>An input is given that the node does not have.</summary>
    LostInput,
    /// <summary>A picture that was moved: its id finds it, and its path, which other programs read, is that of before.</summary>
    OldPath,
    /// <summary>A picture is not there.</summary>
    LostPicture,
    /// <summary>A picture in tiles, or outside the project.</summary>
    StrangePicture,
    /// <summary>A colour space that is not known.</summary>
    UnknownSpace,
    /// <summary>An input of the surface takes a number or a picture, and no more.</summary>
    NotDrawn,
    /// <summary>A node that means nothing where corners are moved.</summary>
    NotForCorners,
    /// <summary>The graph has no end.</summary>
    NoEnd,
    /// <summary>More pictures than a shader can read.</summary>
    TooManyPictures,
    /// <summary>More offered values than a shader can have.</summary>
    TooManyValues,
}

/// <summary>Something wrong with a graph, and where.</summary>
/// <param name="About">The names it speaks of, in the order of its sentence.</param>
/// <param name="Line">The line in the file, from one.</param>
/// <param name="IsFault">Whether what hangs from it is not drawn as it was meant; else it is only told.</param>
public sealed record GraphProblem(GraphFault Fault, int Line, GraphNode? Node, string? Input, IReadOnlyList<string> About, bool IsFault = true)
{
    /// <summary>In English, for the log of a game.</summary>
    public string Message => string.Format(System.Globalization.CultureInfo.InvariantCulture, Fault switch
    {
        GraphFault.UnknownNode => "no node is called \"{0}\" here: nought is taken in its place",
        GraphFault.LostFunction => "the node \"{0}\" is not in {1}",
        GraphFault.BadFunction => "{0}: {1}",
        GraphFault.LostWire => "{0} is joined to \"{1}\", which is not there",
        GraphFault.WrongType => "{0} takes a {1}, and is given a {2}",
        GraphFault.Circle => "these nodes lead back into themselves: {0}",
        GraphFault.TooManyFunctions => "\"{0}\" is made of more functions than a shader has room for: nought is taken in its place",
        GraphFault.SameName => "two nodes are called \"{0}\"",
        GraphFault.WrongValue => "{0} is \"{1}\", which is no {2}",
        GraphFault.LostInput => "{0} has no input \"{1}\"",
        GraphFault.OldPath => "the path says \"{0}\", and the picture is now at \"{1}\"",
        GraphFault.LostPicture => "the picture \"{0}\" is not there",
        GraphFault.StrangePicture => "the picture \"{0}\" is in tiles or outside the project, and is not read",
        GraphFault.UnknownSpace => "the colour space \"{0}\" is not known: its numbers are taken as they stand",
        GraphFault.NotDrawn => "{0} takes a number or a picture, and nothing that is worked out",
        GraphFault.NotForCorners => "\"{0}\" is known where pixels are drawn, and not where corners are moved",
        GraphFault.NoEnd => "it has no surface: nothing is drawn by it",
        GraphFault.TooManyPictures => "it reads {0} pictures, and a shader reads {1}: the last are left out",
        GraphFault.TooManyValues => "it offers {0} values, and a shader has {1}: the last cannot be changed",
        _ => "",
    }, [.. About.Cast<object>()]);

    public override string ToString() => $"{Line}: {(Node is null ? "" : Node.Name + ": ")}{Message}";
}
