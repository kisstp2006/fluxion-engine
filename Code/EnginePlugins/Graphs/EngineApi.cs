// SPDX-License-Identifier: MIT OR Apache-2.0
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
/// raises what it throws to whoever called. A part given again, by a module loaded again, takes over its slots; a call
/// whose signature changed is replaced in the core in place, and its older slot refused, so the core never calls into
/// code that was unloaded nor with the arguments of an older signature.
/// </summary>
public sealed unsafe partial class EngineApi : IDisposable
{
    /// <summary>What a graph reads in a function's flags: a pure function is a value node, and one that takes time is waited for.</summary>
    private const uint PureFlag = 1, TakesTimeFlag = 2;

    /// <summary>What the scripts' classes are registered under, as if an assembly gave them: they come of the scripts' own tables.</summary>
    private const string ScriptsPart = "the scripts";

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
    /// <summary>What <see cref="ScriptClasses.Changes"/> said when the scripts were taken.</summary>
    private int _scriptsAt = -1;
    private readonly Action<ScriptApiPart> _added;

    /// <summary>An assembly's part as it went in, and the slots of its calls and components by name, a method's by
    /// <c>Class.method</c>.</summary>
    private sealed record Registered(ScriptApiPart Part, Dictionary<string, int> Calls, Dictionary<string, int> Components);

    /// <summary>Registers every part given so far, and each given later, into <paramref name="api"/>.</summary>
    public EngineApi(ScriptApi api)
    {
        _api = api;
        _added = Register;
        ScriptApiParts.Added += _added;
        foreach (var list in GraphLists.All) DefineList(list);
        foreach (var part in ScriptApiParts.All) Register(part);
        Register(GraphLists.Described());
        TakeScripts();
    }

    /// <summary>Raised when a part given again changed the core's API in place: what links to it by name, as a graph
    /// does, links again to call the newer functions.</summary>
    public event Action? Changed;

    public void Dispose()
    {
        ScriptApiParts.Added -= _added;
        // The tables are every host's: what stayed in them would keep a game's unloaded code from going.
        foreach (var registered in _registered.Values)
        {
            foreach (var slot in registered.Calls.Values) Point(ref _calls, slot, null);
            foreach (var slot in registered.Components.Values) Point(ref _components, slot, null);
        }
    }

    /// <summary>Takes the scripts as they are now, if any came or went since they were last taken: for whoever is about to look for one in the
    /// core, as before code of another language is loaded that calls them. Their code comes in whichever order with the rest of its assembly's.</summary>
    public void TakeScripts()
    {
        var changes = ScriptClasses.Changes;
        if (changes == _scriptsAt) return;
        _scriptsAt = changes;
        Register(new ScriptApiPart(ScriptsPart, 0) { Classes = ScriptClasses.All() });
    }

    private void Register(ScriptApiPart part)
    {
        if (_registered.TryGetValue(part.Assembly, out var before))
        {
            Update(before, part);
            return;
        }
        foreach (var type in part.Types) Attempt(part, type.Name, () => Define(type));
        var calls = new Dictionary<string, int>();
        var components = new Dictionary<string, int>();
        foreach (var function in FunctionsOf(part)) AddFunction(part, function, calls);
        foreach (var owner in part.Classes) AddClass(part, owner, calls);
        foreach (var component in part.Components) AddComponent(part, component, components);
        foreach (var heard in part.Events) AddEvent(part, heard);
        foreach (var hook in part.Hooks) AddHook(part, hook);
        _registered[part.Assembly] = new(part, calls, components);
    }

    /// <summary>
    /// A part given again, by its module loaded again: each call and component the same takes the newer code in its
    /// slot. One whose signature changed is replaced in the core with a new slot, and the older slot refused, so what
    /// linked to it before never calls it with the older arguments; what is new is added, a method new to a class
    /// too, and what is gone refused. A type laid out otherwise is defined again under its name, and so is a record
    /// with a field of one; each class, component, event and hook given otherwise, or of such a type, is given again
    /// in place, and each call of such a type replaced, so what links to them again reads them as they are now.
    /// </summary>
    private void Update(Registered before, ScriptApiPart part)
    {
        var redefined = DefineTypes(before.Part, part);
        var changed = redefined.Count > 0;
        bool Otherwise(string? type) => type != null && redefined.Contains(type);

        var olderCalls = CallsOf(before.Part).ToDictionary(call => call.Name, call => call.Function);
        var olderClasses = before.Part.Classes.ToDictionary(owner => owner.Name);
        var calls = new Dictionary<string, int>();
        foreach (var (name, function, owner) in CallsOf(part))
        {
            if (before.Calls.TryGetValue(name, out var slot))
            {
                var older = olderCalls[name];
                if (SameSignature(older, function) && !Otherwise(function.Result) && !function.Parameters.Any(parameter => Otherwise(parameter.Type)))
                {
                    Point(ref _calls, slot, function.Invoke);
                    calls[name] = slot;
                    if (!SameDescription(older, function)) changed |= Attempt(part, name, () => _api.ReplaceFunction(Describe(name, function, slot)));
                    changed |= !SameLook(older.Node, older.Former, function.Node, function.Former);
                    continue;
                }
                Point(ref _calls, slot, null);
                var newer = Take(ref _calls, ref _callCount, function.Invoke);
                if (AttemptCall(part, name, newer, () => _api.ReplaceFunction(Describe(name, function, newer)))) calls[name] = newer;
                changed = true;
            }
            else if (owner == null)
            {
                changed |= AddFunction(part, function, calls);
            }
            else if (olderClasses.ContainsKey(owner))
            {
                var newer = Take(ref _calls, ref _callCount, function.Invoke);
                if (AttemptCall(part, name, newer, () => _api.AddMethod(_api.Class(owner), Describe(function.Name, function, newer)))) calls[name] = newer;
                changed = true;
            }
        }
        foreach (var owner in part.Classes)
        {
            if (!olderClasses.TryGetValue(owner.Name, out var older)) changed |= AddClass(part, owner, calls);
            else if (older.Type != owner.Type || older.Doc != owner.Doc || Otherwise(owner.Type))
                changed |= Attempt(part, owner.Name, () => _api.ReplaceClass(owner.Name, ClassType(owner), doc: owner.Doc));
            else changed |= !SameLook(older.Node, older.Former, owner.Node, owner.Former) || !older.Fields.SequenceEqual(owner.Fields);
        }
        foreach (var (name, slot) in before.Calls)
            if (!calls.ContainsKey(name)) Point(ref _calls, slot, null);

        var olderComponents = before.Part.Components.ToDictionary(component => component.Name);
        var components = new Dictionary<string, int>();
        foreach (var component in part.Components)
        {
            if (!before.Components.TryGetValue(component.Name, out var slot))
            {
                changed |= AddComponent(part, component, components);
                continue;
            }
            Point(ref _components, slot, component);
            components[component.Name] = slot;
            var older = olderComponents[component.Name];
            if (older.Type != component.Type || older.Doc != component.Doc || Otherwise(component.Type))
                changed |= Attempt(part, component.Name, () => _api.ReplaceComponent(component.Name, TypeNamed(component.Type), &Find, &Add, &Remove, (void*)slot, component.Doc));
            else changed |= !SameLook(older.Node, older.Former, component.Node, component.Former);
        }
        foreach (var (name, slot) in before.Components)
            if (!components.ContainsKey(name)) Point(ref _components, slot, null);

        var olderEvents = before.Part.Events.ToDictionary(heard => heard.Name);
        foreach (var heard in part.Events)
        {
            if (!olderEvents.TryGetValue(heard.Name, out var older)) changed |= AddEvent(part, heard);
            else if (older.Payload != heard.Payload || older.Doc != heard.Doc || Otherwise(heard.Payload))
                changed |= Attempt(part, heard.Name, () => _api.ReplaceEvent(heard.Name, PayloadOf(heard), heard.Doc));
            else changed |= !SameLook(older.Node, older.Former, heard.Node, heard.Former);
        }
        var olderHooks = before.Part.Hooks.ToDictionary(hook => hook.Name);
        foreach (var hook in part.Hooks)
        {
            if (!olderHooks.TryGetValue(hook.Name, out var older)) changed |= AddHook(part, hook);
            else if (older.Result != hook.Result || older.Doc != hook.Doc || !older.Parameters.SequenceEqual(hook.Parameters)
                     || Otherwise(hook.Result) || hook.Parameters.Any(parameter => Otherwise(parameter.Type)))
                changed |= Attempt(part, hook.Name, () => _api.ReplaceHook(hook.Name, ResultOf(hook), ParametersOf(hook), NamesOf(hook), hook.Doc));
        }

        _registered[part.Assembly] = new(part, calls, components);
        if (changed) Changed?.Invoke();
    }

    /// <summary>Defines each type new to the part, and again each laid out otherwise than it was and each record with a
    /// field of a type defined again, here or by a part given again before: the older type stays for what holds it, and
    /// the name is the newer one's. A part lists a type after those its fields are of. The names defined again.</summary>
    private HashSet<string> DefineTypes(ScriptApiPart older, ScriptApiPart part)
    {
        var olderTypes = older.Types.ToDictionary(type => type.Name);
        var redefined = new HashSet<string>();
        foreach (var type in part.Types)
        {
            var found = _api.Types.Find(type.Name);
            if (found.IsNull)
            {
                Attempt(part, type.Name, () => Define(type));
                continue;
            }
            if (olderTypes.TryGetValue(type.Name, out var was) && SameType(was, type) && !HoldsOlder(found)) continue;
            if (Attempt(part, type.Name, () =>
                {
                    _api.Types.Retire(type.Name);
                    Define(type);
                }))
                redefined.Add(type.Name);
        }
        return redefined;
    }

    /// <summary>Whether a record has a field of a type its name no longer stands for.</summary>
    private bool HoldsOlder(ReflectType record)
    {
        for (var index = 0; index < record.FieldCount; index++)
        {
            var type = record.Field(index).Type;
            var now = _api.Types.Find(type.Name);
            if (!now.IsNull && !type.Equals(now)) return true;
        }
        return false;
    }

    /// <summary>A part's functions, and what sends each of its messages.</summary>
    private static IEnumerable<ApiFunction> FunctionsOf(ScriptApiPart part) => part.Functions.Concat(part.Events.Select(heard => heard.Sender).OfType<ApiFunction>());

    /// <summary>A part's functions and its classes' methods, each by its name in the core and its class, if any.</summary>
    private static IEnumerable<(string Name, ApiFunction Function, string? Owner)> CallsOf(ScriptApiPart part) =>
        FunctionsOf(part).Select(function => (function.Name, function, (string?)null))
            .Concat(part.Classes.SelectMany(owner => owner.Methods.Select(method => ($"{owner.Name}.{method.Name}", method, (string?)owner.Name))));

    /// <summary>Whether a call takes and gives the same types: what linked to the older one calls the newer one
    /// right.</summary>
    private static bool SameSignature(ApiFunction older, ApiFunction newer) =>
        older.Result == newer.Result && older.Parameters.Select(parameter => parameter.Type).SequenceEqual(newer.Parameters.Select(parameter => parameter.Type));

    private static bool SameDescription(ApiFunction older, ApiFunction newer) =>
        older.Doc == newer.Doc && older.Pure == newer.Pure && older.TakesTime == newer.TakesTime && older.ResultKind == newer.ResultKind && older.Parameters.SequenceEqual(newer.Parameters);

    /// <summary>Whether a graph shows the two alike and finds them by the same names.</summary>
    private static bool SameLook(GraphNodeAttribute? older, string[] olderNames, GraphNodeAttribute? newer, string[] newerNames) =>
        Equals(older, newer) && olderNames.SequenceEqual(newerNames);

    private static bool SameType(ApiType older, ApiType newer) =>
        older.Kind == newer.Kind && older.Size == newer.Size && older.Alignment == newer.Alignment && older.Underlying == newer.Underlying
        && older.IsFlags == newer.IsFlags && older.Fields.SequenceEqual(newer.Fields) && older.Members.SequenceEqual(newer.Members);

    private bool AddFunction(ScriptApiPart part, ApiFunction function, Dictionary<string, int> calls)
    {
        var slot = Take(ref _calls, ref _callCount, function.Invoke);
        if (!AttemptCall(part, function.Name, slot, () => _api.AddFunction(Describe(function.Name, function, slot)))) return false;
        calls.TryAdd(function.Name, slot);
        return true;
    }

    private bool AddClass(ScriptApiPart part, ApiClass owner, Dictionary<string, int> calls)
    {
        var slots = owner.Methods.Select(method => Take(ref _calls, ref _callCount, method.Invoke)).ToArray();
        var methods = owner.Methods.Select((method, index) => Describe(method.Name, method, slots[index])).ToArray();
        if (!Attempt(part, owner.Name, () => _api.AddClass(owner.Name, ClassType(owner), doc: owner.Doc, methods: methods)))
        {
            foreach (var slot in slots) Point(ref _calls, slot, null);
            return false;
        }
        for (var index = 0; index < slots.Length; index++) calls.TryAdd($"{owner.Name}.{owner.Methods[index].Name}", slots[index]);
        return true;
    }

    private bool AddComponent(ScriptApiPart part, ApiComponent component, Dictionary<string, int> components)
    {
        var slot = Take(ref _components, ref _componentCount, component);
        if (!Attempt(part, component.Name, () => _api.AddComponent(component.Name, TypeNamed(component.Type), &Find, &Add, &Remove, (void*)slot, component.Doc)))
        {
            Point(ref _components, slot, null);
            return false;
        }
        components.TryAdd(component.Name, slot);
        return true;
    }

    private bool AddEvent(ScriptApiPart part, ApiEvent heard) => Attempt(part, heard.Name, () => _api.AddEvent(heard.Name, PayloadOf(heard), heard.Doc));

    private bool AddHook(ScriptApiPart part, ApiHook hook) =>
        Attempt(part, hook.Name, () => _api.AddHook(hook.Name, ResultOf(hook), ParametersOf(hook), NamesOf(hook), hook.Doc));

    private ReflectType ClassType(ApiClass owner) => owner.Type is { } record ? TypeNamed(record) : Opaque(owner.Name);

    private ReflectType PayloadOf(ApiEvent heard) => heard.Payload is { } payload ? TypeNamed(payload) : default;

    private ReflectType ResultOf(ApiHook hook) => hook.Result is { } result ? TypeNamed(result) : default;

    private ReflectType[] ParametersOf(ApiHook hook) => [.. hook.Parameters.Select(parameter => TypeNamed(parameter.Type))];

    private static string[] NamesOf(ApiHook hook) => [.. hook.Parameters.Select(parameter => parameter.Name)];

    /// <summary>As <see cref="Attempt"/>, for a call that has its slot already: one that was not added leaves it, or the slot would hold the
    /// part's code for good.</summary>
    private bool AttemptCall(ScriptApiPart part, string name, int slot, Action add)
    {
        if (Attempt(part, name, add)) return true;
        Point(ref _calls, slot, null);
        return false;
    }

    /// <summary>One thing of a part added, or why not logged: a name another part took already. Whether it was.</summary>
    private static bool Attempt(ScriptApiPart part, string name, Action add)
    {
        try
        {
            add();
            return true;
        }
        catch (Exception failure) when (failure is ScriptingException or ReflectException or InvalidOperationException)
        {
            Log.Warning($"{name} of {part.Assembly} is not available in the scripting API: {failure.Message}");
            return false;
        }
    }

    /// <summary>A call as the core takes it, named <paramref name="name"/>, calling what <paramref name="slot"/>
    /// holds, with its parameters' defaults.</summary>
    private ScriptFunction Describe(string name, ApiFunction function, int slot)
    {
        var parameters = function.Parameters;
        var defaults = parameters.Any(parameter => parameter.Default != null) ? parameters.Select(parameter => Encoded(parameter.Default)).ToArray() : null;
        return new(name, &Invoke, function.Result is { } result ? TypeNamed(result) : default, [.. parameters.Select(parameter => TypeNamed(parameter.Type))],
                   [.. parameters.Select(parameter => parameter.Name)], function.Doc, (void*)slot, (function.Pure ? PureFlag : 0) | (function.TakesTime ? TakesTimeFlag : 0), defaults);
    }

    /// <summary>A default as the bytes of its type: a bool's one byte, a number's own.</summary>
    private static byte[]? Encoded(object? value) => value switch
    {
        bool flag => [(byte)(flag ? 1 : 0)],
        byte number => [number],
        sbyte number => [(byte)number],
        short number => BitConverter.GetBytes(number),
        ushort number => BitConverter.GetBytes(number),
        int number => BitConverter.GetBytes(number),
        uint number => BitConverter.GetBytes(number),
        long number => BitConverter.GetBytes(number),
        ulong number => BitConverter.GetBytes(number),
        float number => BitConverter.GetBytes(number),
        double number => BitConverter.GetBytes(number),
        _ => null,
    };

    private void Define(ApiType type)
    {
        // Another part's, or this one's before a reload.
        if (!_api.Types.Find(type.Name).IsNull) return;
        if (type.Kind == ApiTypeKind.Enum)
            _api.Types.DefineEnum(type.Name, TypeNamed(type.Underlying), [.. type.Members.Select(member => new EnumMember(member.Name, member.Value))], type.IsFlags);
        else
            _api.Types.DefineRecord(type.Name, type.Size, type.Alignment, [.. type.Fields.Select(field => new RecordField(field.Name, TypeNamed(field.Type), field.Offset))]);
    }

    /// <summary>A sort of list is a whole number that names one of the world's.</summary>
    private void DefineList(GraphLists list)
    {
        if (_api.Types.Find(list.Name).IsNull) _api.Types.DefineScalar(list.Name, ReflectKind.Int, 8 * sizeof(ulong), isSigned: false);
    }

    /// <summary>What a class held by a handle alone points at: nothing a script reads.</summary>
    private ReflectType Opaque(string name)
    {
        var found = _api.Types.Find(name);
        return found.IsNull ? _api.Types.DefineOpaque(name, 0, 1) : found;
    }

    internal ReflectType TypeNamed(string name)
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

    /// <summary>A slot given what it calls now, or null to refuse its calls.</summary>
    private static void Point<T>(ref T[] table, int slot, T value) where T : class?
    {
        lock (Guard) Volatile.Write(ref table[slot], value);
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

    private const string Refused = "its code was loaded again without it as it was linked: reload what calls it, or run the game again to call it";

    private static ApiComponent Of(void* context) => Volatile.Read(ref _components)[(int)(nint)context] ?? throw new InvalidOperationException(Refused);
}
