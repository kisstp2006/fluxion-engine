// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Fluxion.Graph;

namespace Fluxion.Plugins.Scripting;

/// <summary>A function of the graph on one thing, looked up once and called without garbage: <see cref="GraphScript.Function{TGiven}"/>.</summary>
/// <typeparam name="TGiven">What it takes: a struct whose fields are the function's parameters in their order, or the value of the only one.</typeparam>
public sealed unsafe class GraphFunction<[DynamicallyAccessedMembers(GraphValues.Fields)] TGiven> where TGiven : unmanaged
{
    private readonly GraphScript _script;
    private readonly string _name;
    private int[] _places = [];
    private GraphEntry? _function;
    private int _version;

    internal GraphFunction(GraphScript script, string name)
    {
        (_script, _name) = (script, name);
    }

    public void Call(in TGiven given = default)
    {
        var function = Found();
        fixed (TGiven* at = &given)
        {
            var args = stackalloc void*[_places.Length];
            _script.Run(function, Places(at, args), null);
        }
    }

    /// <summary>What a function gives that does not wait.</summary>
    public TResult Call<TResult>(in TGiven given = default)
    {
        var function = Found();
        fixed (TGiven* at = &given)
        {
            var args = stackalloc void*[_places.Length];
            var result = stackalloc ulong[GraphScript.WordsOf(function.Result)];
            return _script.Given<TResult>(function, _script.Run(function, Places(at, args), result), result);
        }
    }

    private void** Places(TGiven* at, void** args)
    {
        for (var index = 0; index < _places.Length; index++) args[index] = (byte*)at + _places[index];
        return args;
    }

    // A graph that is read again has other code and may take something else.
    private GraphEntry Found() => _function is { } found && _version == _script.Loaded().Version ? found : Find();

    private GraphEntry Find()
    {
        var graph = _script.Loaded();
        var function = _script.Known(_name) ?? throw new InvalidOperationException($"{graph} has no function \"{_name}\"");
        var parameters = function.Parameters;
        _places = new int[parameters.Count];
        var (end, alignment) = (0, 1);
        for (var index = 0; index < _places.Length; index++)
        {
            var type = parameters[index].Type;
            _places[index] = GraphValues.Aligned(end, type.Alignment);
            end = _places[index] + type.Size;
            alignment = Math.Max(alignment, type.Alignment);
        }
        // As large too: a struct may say that its fields lie closer.
        if (!GraphValues.IsMadeOf<TGiven>(parameters) || parameters.Count > 0 && GraphValues.Aligned(end, alignment) != Unsafe.SizeOf<TGiven>())
            throw new InvalidOperationException($"{graph}: {function} is not given by a {typeof(TGiven).Name}, but by a struct whose fields are of these types in their order, or by the value itself where it is one");
        (_function, _version) = (function, graph.Version);
        return function;
    }
}
