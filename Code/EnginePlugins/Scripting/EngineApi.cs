// SPDX-License-Identifier: BSD-3-Clause
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Scripting;
using Fluxion.Reflect;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>
/// The engine's scripting API in the scripting core: every assembly's part (<see cref="ScriptApiParts"/>), its enums
/// and records defined in the reflection registry, then its functions, classes, components, events and hooks added.
/// The core calls each through one function of this, which finds the part's call by the slot its context holds and
/// raises what it throws to whoever called. A part given again, by a module loaded again, takes over its slots when its
/// stamp is the same; when not, its calls are refused until the game runs again, so the core never calls into code
/// that was unloaded.
/// </summary>
public sealed unsafe class EngineApi : IDisposable
{
    /// <summary>What a graph reads in a function's flags: a pure function is a value node.</summary>
    private const uint PureFlag = 1;

    /// <summary>The code an exception thrown by a call is raised with.</summary>
    private const int ThrownCode = 1;

    private const int FirstSlots = 256;
    private static readonly Lock Guard = new();
    private static ApiInvoke?[] _calls = new ApiInvoke?[FirstSlots];
    private static int _callCount;
    private static ApiComponent?[] _components = new ApiComponent?[FirstSlots];
    private static int _componentCount;

    private readonly ScriptApi _api;
    private readonly Dictionary<string, Registered> _registered = [];
    private readonly Action<ScriptApiPart> _added;

    /// <summary>An assembly's part as it went in: its stamp, and the slots of its calls and components, in order.</summary>
    private sealed record Registered(ulong Stamp, int[] Calls, int[] Components);

    /// <summary>Registers every part given so far, and each given later, into <paramref name="api"/>.</summary>
    public EngineApi(ScriptApi api)
    {
        _api = api;
        _added = Register;
        ScriptApiParts.Added += _added;
        foreach (var part in ScriptApiParts.All) Register(part);
    }

    public void Dispose() => ScriptApiParts.Added -= _added;

    private void Register(ScriptApiPart part)
    {
        if (_registered.TryGetValue(part.Assembly, out var before))
        {
            Repoint(before, part);
            return;
        }
        foreach (var type in part.Types) Attempt(part, type.Name, () => Define(type));
        var calls = new List<int>();
        var components = new List<int>();
        foreach (var function in part.Functions) Attempt(part, function.Name, () => _api.AddFunction(Describe(function, calls)));
        foreach (var owner in part.Classes)
        {
            var methods = owner.Methods.Select(method => Describe(method, calls)).ToArray();
            Attempt(part, owner.Name, () => _api.AddClass(owner.Name, owner.Type is { } record ? TypeNamed(record) : Opaque(owner.Name), doc: owner.Doc, methods: methods));
        }
        foreach (var component in part.Components)
        {
            var slot = Take(ref _components, ref _componentCount, component);
            components.Add(slot);
            Attempt(part, component.Name, () => _api.AddComponent(component.Name, TypeNamed(component.Type), &Find, &Add, &Remove, (void*)slot, component.Doc));
        }
        foreach (var heard in part.Events)
            Attempt(part, heard.Name, () => _api.AddEvent(heard.Name, heard.Payload is { } payload ? TypeNamed(payload) : default, heard.Doc));
        foreach (var hook in part.Hooks)
            Attempt(part, hook.Name, () => _api.AddHook(hook.Name, hook.Result is { } result ? TypeNamed(result) : default,
                                                        [.. hook.Parameters.Select(parameter => TypeNamed(parameter.Type))],
                                                        [.. hook.Parameters.Select(parameter => parameter.Name)], hook.Doc));
        _registered[part.Assembly] = new(part.Stamp, [.. calls], [.. components]);
    }

    /// <summary>Points a part's slots at the calls of the same part loaded again; with another stamp, at none.</summary>
    private static void Repoint(Registered before, ScriptApiPart part)
    {
        var same = before.Stamp == part.Stamp;
        if (!same) Log.Warning($"{part.Assembly}'s scripting API changed in a reload: what scripts call of it is refused until the game runs again");
        var calls = part.Functions.Concat(part.Classes.SelectMany(owner => owner.Methods)).ToArray();
        lock (Guard)
        {
            for (var index = 0; index < before.Calls.Length; index++) _calls[before.Calls[index]] = same ? calls[index].Invoke : null;
            for (var index = 0; index < before.Components.Length; index++) _components[before.Components[index]] = same ? part.Components[index] : null;
        }
    }

    /// <summary>One thing of a part added, or why not logged: a name another part took already.</summary>
    private static void Attempt(ScriptApiPart part, string name, Action add)
    {
        try
        {
            add();
        }
        catch (Exception failure) when (failure is ScriptingException or ReflectException or InvalidOperationException)
        {
            Log.Warning($"{part.Assembly}'s {name} is not in the scripting API: {failure.Message}");
        }
    }

    private ScriptFunction Describe(ApiFunction function, List<int> calls)
    {
        var slot = Take(ref _calls, ref _callCount, function.Invoke);
        calls.Add(slot);
        return new(function.Name, &Invoke, function.Result is { } result ? TypeNamed(result) : default,
                   [.. function.Parameters.Select(parameter => TypeNamed(parameter.Type))], [.. function.Parameters.Select(parameter => parameter.Name)],
                   function.Doc, (void*)slot, function.Pure ? PureFlag : 0);
    }

    private void Define(ApiType type)
    {
        // Another part's, or this one's before a reload.
        if (!_api.Types.Find(type.Name).IsNull) return;
        if (type.Kind == ApiTypeKind.Enum)
            _api.Types.DefineEnum(type.Name, TypeNamed(type.Underlying), [.. type.Members.Select(member => new EnumMember(member.Name, member.Value))], type.IsFlags);
        else
            _api.Types.DefineRecord(type.Name, type.Size, type.Alignment, [.. type.Fields.Select(field => new RecordField(field.Name, TypeNamed(field.Type), field.Offset))]);
    }

    /// <summary>What a class held by a handle alone points at: nothing a script reads.</summary>
    private ReflectType Opaque(string name)
    {
        var found = _api.Types.Find(name);
        return found.IsNull ? _api.Types.DefineOpaque(name, 0, 1) : found;
    }

    private ReflectType TypeNamed(string name)
    {
        if (name == ApiTypeNames.Handle) return _api.HandleType;
        if (name == ApiTypeNames.Text) return _api.Types.Of<ReflectStr>();
        var found = _api.Types.Find(name);
        return found.IsNull ? throw new InvalidOperationException($"it names a type {name} nothing describes") : found;
    }

    /// <summary>A new slot holding <paramref name="value"/>, the table grown when full.</summary>
    private static int Take<T>(ref T[] table, ref int count, T value)
    {
        lock (Guard)
        {
            if (count == table.Length)
            {
                var grown = new T[table.Length * 2];
                table.CopyTo(grown, 0);
                Volatile.Write(ref table, grown);
            }
            table[count] = value;
            return count++;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Invoke(void* context, void** args, void* result)
    {
        try
        {
            var call = Volatile.Read(ref _calls)[(int)(nint)context] ?? throw new InvalidOperationException(Refused);
            call(new ApiArgs(args), new ApiResult(result));
        }
        catch (Exception failure)
        {
            FluxionScripting.Raise(ThrownCode, failure.Message);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* Find(void* context, ulong entity)
    {
        try
        {
            return (void*)Of(context).Find(entity);
        }
        catch (Exception failure)
        {
            FluxionScripting.Raise(ThrownCode, failure.Message);
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void* Add(void* context, ulong entity)
    {
        try
        {
            return (void*)Of(context).Add(entity);
        }
        catch (Exception failure)
        {
            FluxionScripting.Raise(ThrownCode, failure.Message);
            return null;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static byte Remove(void* context, ulong entity)
    {
        try
        {
            return (byte)(Of(context).Remove(entity) ? 1 : 0);
        }
        catch (Exception failure)
        {
            FluxionScripting.Raise(ThrownCode, failure.Message);
            return 0;
        }
    }

    private const string Refused = "its code was loaded again with another scripting API: run the game again to call it";

    private static ApiComponent Of(void* context) => Volatile.Read(ref _components)[(int)(nint)context] ?? throw new InvalidOperationException(Refused);
}
