// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Graph;
using Fluxion.Reflect;

namespace Fluxion.Plugins.Scripting;

/// <summary>What the engine reads of a compiled graph, which the VM has loaded and so found whole.</summary>
internal static unsafe partial class GraphImage
{
    /// <summary>Whether a graph's file holds what the VM loads rather than the graph's text: the first four bytes say.</summary>
    public static bool Is(ReadOnlySpan<byte> file) => MemoryMarshal.TryRead<uint>(file, out var first) && first == ImageFormat.Magic;

    /// <summary>The graph's variables; those the compiler made for its nodes are nobody's to see.</summary>
    public static GraphVariable[] Variables(byte[] image, Registry types)
    {
        fixed (byte* at = image)
        {
            var header = (ImageHeader*)at;
            var variables = (ImageVariable*)(at + header->Variables.Offset);
            var read = new List<GraphVariable>((int)header->Variables.Count);
            for (var index = 0; index < header->Variables.Count; index++)
            {
                var variable = variables[index];
                if ((variable.Flags & ImageFormat.VariableHidden) != 0) continue;
                var initial = new byte[variable.Size];
                if (variable.Initial != ImageFormat.None)
                    new ReadOnlySpan<byte>(at + header->Constants.Offset + variable.Initial, initial.Length).CopyTo(initial);
                var type = Text(at, variable.Type);
                read.Add(new GraphVariable(Text(at, variable.Name), type, (int)variable.Offset, initial,
                                           (variable.Flags & ImageFormat.VariableExported) != 0, HoldsText(types.Find(type))));
            }
            return [.. read];
        }
    }

    /// <summary>The graph's functions that hear a message, each with the message's name.</summary>
    public static (string Function, string Message)[] Handlers(byte[] image)
    {
        fixed (byte* at = image)
        {
            var header = (ImageHeader*)at;
            var functions = (ImageFunction*)(at + header->Functions.Offset);
            var imports = (ImageImport*)(at + header->Imports.Offset);
            var read = new List<(string, string)>();
            for (var index = 0; index < header->Functions.Count; index++)
                if ((functions[index].Flags & ImageFormat.FunctionHandler) != 0)
                    read.Add((Text(at, functions[index].Name), Text(at, imports[functions[index].Event].Name)));
            return [.. read];
        }
    }

    /// <summary>What the graph's functions are called, by their places in its file.</summary>
    public static string[] Functions(byte[] image)
    {
        if (image.Length == 0) return [];
        fixed (byte* at = image)
        {
            var section = ((ImageHeader*)at)->Functions;
            var names = new string[section.Count];
            for (var index = 0; index < names.Length; index++) names[index] = Text(at, ((ImageFunction*)(at + section.Offset))[index].Name);
            return names;
        }
    }

    /// <summary>What the marks of a graph compiled to be watched show, by the numbers they name it with: a pin's name, its type, and where in a call's frame it is.</summary>
    public static (string Pin, string Type, int Offset)[] Sockets(byte[] image)
    {
        fixed (byte* at = image)
        {
            var section = ((ImageHeader*)at)->Sockets;
            var sockets = new (string, string, int)[section.Count];
            for (var index = 0; index < sockets.Length; index++)
            {
                var socket = ((ImageSocket*)(at + section.Offset))[index];
                sockets[index] = (Text(at, socket.Pin), Text(at, socket.Type), (int)socket.Offset);
            }
            return sockets;
        }
    }

    private static bool HoldsText(ReflectType type)
    {
        if (type.IsNull || type.Kind != ReflectKind.Record) return !type.IsNull && type.Kind == ReflectKind.String;
        for (var index = 0; index < type.FieldCount; index++)
            if (HoldsText(type.Field(index).Type)) return true;
        return false;
    }

    private static string Text(byte* image, ImageName name) => Encoding.UTF8.GetString(Letters(image, name));

    private static ReadOnlySpan<byte> Letters(byte* image, ImageName name) => new(image + ((ImageHeader*)image)->Strings.Offset + name.Offset, (int)name.Length);
}
