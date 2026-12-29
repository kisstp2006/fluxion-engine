// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Graph;
using Fluxion.Reflect;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>What a graph's function takes, or what one of its messages holds.</summary>
/// <param name="initial">What it is where nothing is given for it, as its type lies in memory: a text as its letters.</param>
public sealed unsafe class GraphParameter(string name, ReflectType type, bool holdsText, ReadOnlySpan<byte> initial)
{
    // In memory that does not move, so that a call may point at it.
    private readonly byte[] _initial = Pinned(initial);

    public string Name { get; } = name;

    public ReflectType Type { get; } = type;
    internal string TypeName { get; } = type.Name;

    public int Size { get; } = type.Size;

    /// <summary>Whether it is or has text, which lies elsewhere.</summary>
    internal bool HoldsText { get; } = holdsText;

    internal ReadOnlySpan<byte> Initial => _initial;

    /// <summary>Puts what it is where nothing is given for it over <paramref name="into"/>.</summary>
    internal void Default(byte* into)
    {
        if (Type.Kind == ReflectKind.String) *(ReflectStr*)into = new ReflectStr((byte*)Marshal.UnsafeAddrOfPinnedArrayElement(_initial, 0), (nuint)Initial.Length);
        else _initial.CopyTo(new Span<byte>(into, Size));
    }

    private static byte[] Pinned(ReadOnlySpan<byte> bytes)
    {
        var pinned = GC.AllocateUninitializedArray<byte>(bytes.Length, pinned: true);
        bytes.CopyTo(pinned);
        return pinned;
    }

    public override string ToString() => $"{Name}: {TypeName}";
}

/// <summary>A function of a graph's that code and scenes call by its name.</summary>
/// <param name="Result">What it gives; none for nothing.</param>
/// <param name="IsConnectable">Whether its author offers it to scenes, to be called when something happens.</param>
public sealed record GraphEntry(string Name, ScriptEntry Entry, IReadOnlyList<GraphParameter> Parameters, ReflectType Result, bool IsConnectable)
{
    internal string ResultName { get; } = Result.IsNull ? "" : Result.Name;

    public override string ToString() => $"{Name}({string.Join(", ", Parameters)})";
}

/// <summary>A message of a graph's own, which it says about its thing to who listens.</summary>
public sealed class GraphMessage
{
    internal GraphMessage(string name, GraphParameter[] parameters)
    {
        (Name, Parameters, Places) = (name, parameters, new int[parameters.Length]);
        for (var index = 0; index < parameters.Length; index++)
        {
            Places[index] = GraphValues.Aligned(Size, parameters[index].Type.Alignment);
            Size = Places[index] + parameters[index].Size;
        }
    }

    public string Name { get; }
    public IReadOnlyList<GraphParameter> Parameters { get; }

    /// <summary>Where each of its values lies among them all, one after another as in a struct, and how many bytes that is.</summary>
    internal int[] Places { get; }
    internal int Size { get; }

    public override string ToString() => $"{Name}({string.Join(", ", Parameters)})";
}

internal static unsafe partial class GraphImage
{
    /// <summary>The graph's own functions by their names, without its handlers and what the engine calls by itself.</summary>
    public static Dictionary<string, GraphEntry> Entries(byte[] image, ScriptHost host, ulong module)
    {
        var read = new Dictionary<string, GraphEntry>();
        if (image.Length == 0) return read;
        fixed (byte* at = image)
        {
            var section = ((ImageHeader*)at)->Functions;
            for (var index = 0; index < section.Count; index++)
            {
                ref readonly var function = ref ((ImageFunction*)(at + section.Offset))[index];
                var name = Text(at, function.Name);
                if ((function.Flags & ImageFormat.FunctionHandler) != 0 || Graphs.IsHook(name) || host.Entry(module, name) is not { IsNull: false } entry) continue;
                var (types, result) = Signature(at, function.Signature, host.Api.Types);
                read[name] = new(name, entry, Parameters(at, function.Params, types), result, (function.Flags & ImageFormat.FunctionConnectable) != 0);
            }
            return read;
        }
    }

    /// <summary>The messages of its own that a graph says, in the order that <see cref="GraphSaid.Message"/> numbers them.</summary>
    public static GraphMessage[] Messages(byte[] image, Registry registry)
    {
        if (image.Length == 0) return [];
        fixed (byte* at = image)
        {
            var section = ((ImageHeader*)at)->Messages;
            var read = new GraphMessage[section.Count];
            for (var index = 0; index < read.Length; index++)
            {
                ref readonly var message = ref ((ImageMessage*)(at + section.Offset))[index];
                read[index] = new(Text(at, message.Name), Parameters(at, message.Params, Signature(at, message.Signature, registry).Types));
            }
            return read;
        }
    }

    /// <summary>The types that a signature names, as <c>float,Vector2:bool</c>, and what is given behind the colon.</summary>
    private static (ReflectType[] Types, ReflectType Result) Signature(byte* image, ImageName signature, Registry registry)
    {
        var text = Text(image, signature);
        var colon = text.IndexOf(':');
        var result = text[(colon + 1)..];
        return (colon == 0 ? [] : [.. text[..colon].Split(',').Select(registry.Find)], result.Length == 0 ? default : registry.Find(result));
    }

    private static GraphParameter[] Parameters(byte* image, uint first, ReflectType[] types)
    {
        var header = (ImageHeader*)image;
        var slots = (ImageSlot*)(image + header->Slots.Offset) + first;
        var read = new GraphParameter[types.Length];
        for (var index = 0; index < read.Length; index++)
        {
            ref readonly var slot = ref slots[index];
            var type = types[index];
            var (isText, holdsText) = (type.Kind == ReflectKind.String, HoldsText(type));
            var constant = image + header->Constants.Offset + slot.Initial;
            // A record with a text in it has no default a file could give.
            var initial = slot.Initial == ImageFormat.None || holdsText && !isText ? new byte[isText ? 0 : type.Size]
                : isText ? Letters(image, *(ImageName*)constant) : new ReadOnlySpan<byte>(constant, type.Size);
            read[index] = new(Text(image, slot.Name), type, holdsText, initial);
        }
        return read;
    }
}
