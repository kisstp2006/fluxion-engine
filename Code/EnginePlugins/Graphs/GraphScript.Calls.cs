// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.CodeAnalysis;
using Fluxion.Core.Assets;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Graph;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

// A graph as C# code has it: its functions called, its variables read and set, and its own messages heard.
public sealed unsafe partial class GraphScript
{
    private const int ArgumentAlignment = 16;

    /// <summary>One of its own messages was said, by its name: what is in it is in the <see cref="GraphSaying"/> that its thing is sent.</summary>
    public event Action<string>? Raised;

    /// <summary>The one on <paramref name="thing"/> that runs <paramref name="graph"/>; null where there is none.</summary>
    public static GraphScript? Of(Entity thing, AssetId graph)
    {
        var scripts = thing.Scripts;
        for (var index = 0; index < scripts.Count; index++)
            if (scripts[index] is GraphScript { IsAttached: true } found && found.Asset == graph) return found;
        return null;
    }

    /// <summary>The same, for a thing that is to have it: throws where it has not.</summary>
    public static GraphScript On(Entity thing, AssetId graph) => Of(thing, graph) ?? throw new InvalidOperationException($"{thing} has no graph {graph}");

    /// <summary>Calls one of its functions by its name, with what it takes in order; one left out has the function's default. False when it
    /// has no such function, or is given what the function does not take, which the log says.
    /// <code>
    /// door.Call("Open", 2.5f);
    /// </code>
    /// For a call in each frame there is <see cref="Function{TGiven}"/>, which makes no garbage.</summary>
    public bool Call(string function, params ReadOnlySpan<object?> given)
    {
        if (Known(function) is not { } known) return false;
        if (Call(known, given, null, null, out _) is not { } wrong) return true;
        Log.Warning($"{_graph}: {wrong}. The function is not called.");
        return false;
    }

    /// <summary>The same for one that gives a <typeparamref name="TResult"/> at once. Throws where the function is not there, fails, or waits
    /// before it gives anything: that one is for <see cref="CallAsync{TResult}"/>.</summary>
    public TResult Call<TResult>(string function, params ReadOnlySpan<object?> given)
    {
        var known = Giving<TResult>(function);
        var result = stackalloc ulong[WordsOf(known.Result)];
        if (Call(known, given, result, null, out var outcome) is { } wrong) throw new ArgumentException(wrong);
        return Given<TResult>(known, outcome, result);
    }

    /// <summary>The same for one that may wait: done with what it gives once the function has ended.</summary>
    public Task<TResult> CallAsync<TResult>(string function, params ReadOnlySpan<object?> given)
    {
        var known = Giving<TResult>(function);
        var waits = new Waiting<TResult>(this, known);
        var result = stackalloc ulong[WordsOf(known.Result)];
        if (Call(known, given, result, waits.Ended, out var outcome) is { } wrong) throw new ArgumentException(wrong);
        if (outcome != GraphOutcome.Waits) waits.Ended(outcome, (nint)result);
        return waits.Task;
    }

    /// <summary>A function looked up once, to be called without garbage: with a struct of what it takes, in the function's order.
    /// <code>
    /// private readonly record struct OpenGiven(float Speed, EntityId Who);
    ///
    /// var open = script.Function&lt;OpenGiven&gt;("Open");
    /// open.Call(new(2.5f, player.Id));
    /// </code>
    /// One that takes a single value may be given that value itself; a list is given by its <see cref="ApiCall.HandleOf"/>. It goes on through a reload
    /// of the graph, and throws where it is called with other types than the function takes.</summary>
    public GraphFunction<TGiven> Function<[DynamicallyAccessedMembers(GraphValues.Fields)] TGiven>(string function) where TGiven : unmanaged => new(this, function);

    /// <summary>The same for one that takes nothing.</summary>
    public GraphFunction<ValueTuple> Function(string function) => new(this, function);

    /// <summary>What a variable holds.</summary>
    public T Get<T>(string variable)
    {
        var known = VariableNamed(variable);
        return GraphValues.TryRead<T>(known.Type, (byte*)Made().Memory + known.Offset, World, out var read) ? read
            : throw new InvalidOperationException($"{_graph}: \"{variable}\" holds {GraphValues.Takes(_graph!.Graphs.TypeNamed(known.Type))}, and no {typeof(T).Name}");
    }

    /// <summary>Gives a variable a value: before the graph has started too, in place of what a scene gave it. A list takes what another holds. A value of the
    /// variable's own type makes no garbage.</summary>
    public void Set<T>(string variable, T value)
    {
        var known = VariableNamed(variable);
        var instance = Made();
        List<nint>? texts = null;
        var room = stackalloc ulong[WordsOf(known.Size)];
        try
        {
            if (!GraphValues.TryWrite(known.Type, value, room) && GraphValues.Write(_graph!.Graphs.TypeNamed(known.Type), value, (byte*)room, ref texts) is { } takes)
                throw new ArgumentException($"{_graph}: \"{variable}\" takes {takes}");
            if (known.List is { } list) list.Fill(World.Lists, *(ulong*)((byte*)instance.Memory + known.Offset), *room);
            else if (known.HoldsText) instance.Set(variable, room);
            else new ReadOnlySpan<byte>(room, known.Size).CopyTo(new Span<byte>((byte*)instance.Memory + known.Offset, known.Size));
        }
        finally
        {
            GraphValues.Free(texts);
        }
    }

    /// <summary>A function of its graph by its name; null where it has none.</summary>
    internal GraphEntry? Known(string function) => Loaded().Functions.GetValueOrDefault(function);

    private GraphEntry Giving<TResult>(string function)
    {
        var known = Known(function) ?? throw new ArgumentException($"{_graph} has no function \"{function}\"");
        return !known.Result.IsNull ? known : throw new ArgumentException($"{_graph}: {function} gives nothing");
    }

    private GraphVariable VariableNamed(string name)
    {
        // By their places: a list behind an interface is gone over with garbage.
        var variables = Loaded().Variables;
        for (var index = 0; index < variables.Count; index++)
            if (variables[index].Name == name) return variables[index];
        throw NoVariable(name);
    }

    private ArgumentException NoVariable(string name) => new($"{_graph} has no variable \"{name}\"");

    internal static int WordsOf(Reflect.ReflectType type) => type.IsNull ? 1 : WordsOf(type.Size);

    private static int WordsOf(int size) => (size + sizeof(ulong) - 1) / sizeof(ulong);

    internal void Raise(string message) => Raised?.Invoke(message);

    /// <summary>Calls a function with values of C#'s: null, or what is wrong with them.</summary>
    private string? Call(GraphEntry function, ReadOnlySpan<object?> given, void* result, Action<GraphOutcome, nint>? ended, out GraphOutcome outcome)
    {
        outcome = GraphOutcome.Raised;
        var parameters = function.Parameters;
        if (given.Length > parameters.Count) return $"{function} accepts {parameters.Count} values, but {given.Length} were given";
        var room = 0;
        foreach (var parameter in parameters) room += GraphValues.Aligned(parameter.Size, ArgumentAlignment);
        var values = stackalloc byte[room + ArgumentAlignment];
        values += ArgumentAlignment - (nint)values % ArgumentAlignment;
        var args = stackalloc void*[parameters.Count];
        List<nint>? texts = null;
        try
        {
            for (var index = 0; index < parameters.Count; index++)
            {
                var parameter = parameters[index];
                args[index] = values;
                if (index >= given.Length) parameter.Default(values);
                else if (GraphValues.Write(parameter.Type, given[index], values, ref texts) is { } takes) return $"{function.Name} requires {takes} for '{parameter.Name}'";
                values += GraphValues.Aligned(parameter.Size, ArgumentAlignment);
            }
            outcome = Run(function, args, result, ended);
            return null;
        }
        finally
        {
            GraphValues.Free(texts);
        }
    }

    /// <summary>Runs a function with its arguments as its types lay them out. What goes wrong is told of at its node.</summary>
    /// <param name="result">Room for what it gives; null where nobody wants it.</param>
    internal GraphOutcome Run(GraphEntry function, void** args, void* result, Action<GraphOutcome, nint>? ended = null)
    {
        var instance = Made();
        if (result is null && !function.Result.IsNull)
        {
            var unused = stackalloc ulong[WordsOf(function.Result)];
            result = unused;
        }
        using var running = World.Enter();
        var outcome = instance.Call(function.Entry, args, result, ended);
        if (outcome == GraphOutcome.Raised) Report(instance.Error);
        return outcome;
    }

    /// <summary>Says what ended a call of the graph's, at its node.</summary>
    private void Report(ScriptError? failed)
    {
        if (failed is { } error) _graph!.Report(error);
    }

    internal TResult Given<TResult>(GraphEntry function, GraphOutcome outcome, void* result) => outcome switch
    {
        GraphOutcome.Returned => GraphValues.TryRead<TResult>(function.ResultName, result, World, out var value) ? value
            : throw new InvalidOperationException($"{_graph}: {function.Name} gives {GraphValues.Takes(function.Result)}, and no {typeof(TResult).Name}"),
        GraphOutcome.Waits => throw new InvalidOperationException($"{_graph}: {function.Name} waits before it gives anything, and goes on: CallAsync waits for what it gives"),
        _ => throw new InvalidOperationException($"{_graph}: {function.Name} did not come to its end"),
    };

    /// <summary>What a call of a function that waits gives in the end.</summary>
    internal sealed class Waiting<TResult>(GraphScript script, GraphEntry function)
    {
        // Who waits comes back by the scripts' context, not in the middle of the graph's call.
        private readonly TaskCompletionSource<TResult> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<TResult> Task => _done.Task;

        public void Ended(GraphOutcome outcome, nint result)
        {
            if (outcome == GraphOutcome.Cancelled)
            {
                _done.TrySetCanceled();
                return;
            }
            try
            {
                _done.TrySetResult(script.Given<TResult>(function, outcome, (void*)result));
            }
            catch (InvalidOperationException wrong)
            {
                _done.TrySetException(wrong);
            }
        }
    }
}
