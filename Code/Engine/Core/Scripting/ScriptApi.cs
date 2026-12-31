// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using Fluxion.Core.Messages;
using Fluxion.Core.World;

namespace Fluxion.Core.Scripting;

/// <summary>
/// Puts a type into the scripting API, which a graph, or any other runtime of the scripting core, calls. Its public
/// static methods and properties become functions named by the type (<c>Physics2D.CastRay</c>). Its public instance
/// ones become, on <see cref="Entity"/> or a <c>[Component]</c> struct, the methods of a class of its name, called on
/// an entity; on <see cref="GameWorld"/>, functions on the world being stepped. On a member instead, it puts in that
/// member alone. A property's getter, and a method marked <c>[Pure]</c>, is pure: a graph works it out where its value
/// is wanted. What an instance member is called on a type says itself: a handle it is held by
/// (<see cref="IScriptHandle{TSelf}"/>), or the one in use (<see cref="IScriptCurrent{TSelf}"/>).
/// <para>The generator writes the description and the calls, with the docs of the XML comments. A member of a type no
/// script holds is left out, and the info diagnostic FXCORE006 says why. An override, and a member that implements an
/// interface's, is no call of the API.</para>
/// <code>
/// [ScriptApi]
/// public static class Physics2D
/// {
///     /// &lt;summary&gt;The first body the ray hits, or none.&lt;/summary&gt;
///     public static Entity CastRay(Vector2 from, Vector2 to) => ...;
/// }
/// </code>
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Method | AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ScriptApiAttribute : Attribute
{
    /// <summary>On a type, what its static functions are named by in place of its own name: a class of extension
    /// methods, <c>TileExtensions</c>, gives <c>Tiles.SetTile</c>.</summary>
    public string? Name { get; init; }
}

/// <summary>A method the engine calls in a script, if the script has it: a hook of the scripting API, under the
/// method's name or <see cref="Name"/>, taking its parameters and giving its result.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ScriptHookAttribute : Attribute
{
    /// <summary>The hook's name, when the method only describes it to scripts of other languages, beside the C# hook
    /// of that name whose parameters they can't hold.</summary>
    public string? Name { get; init; }
}

/// <summary>A type a script holds by a 64-bit handle, as the scripting core holds engine objects: a class of the
/// scripting API, whose instance members are called on the handle.</summary>
public interface IScriptHandle<TSelf> where TSelf : IScriptHandle<TSelf>
{
    /// <summary>What <paramref name="handle"/> names; 0 names none.</summary>
    static abstract TSelf FromHandle(ulong handle);

    /// <summary>The handle it is held by.</summary>
    ulong Handle { get; }
}

/// <summary>A type of which a script calls the one in use, such as the world being stepped: its instance members in the
/// scripting API are functions on it.</summary>
public interface IScriptCurrent<TSelf> where TSelf : class, IScriptCurrent<TSelf>
{
    /// <summary>The one in use; throws when there is none.</summary>
    static abstract TSelf Current { get; }
}

/// <summary>The stamp of an assembly's part of the scripting API, which the generator writes: what a module built
/// against the assembly carries as <see cref="BuiltAgainstAttribute"/>.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ScriptApiStampAttribute(ulong stamp) : Attribute
{
    public ulong Stamp { get; } = stamp;
}

/// <summary>The stamp of the scripting API of an assembly a module was built against, which the generator writes; a
/// module whose stamp is not the running assembly's is refused when it loads.</summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class BuiltAgainstAttribute(string assembly, ulong stamp) : Attribute
{
    public string Assembly { get; } = assembly;
    public ulong Stamp { get; } = stamp;
}

/// <summary>The names the scripting API gives the types of its own, beside C#'s numbers (<c>bool</c>, <c>int</c>,
/// <c>float</c>...) and the enums and records an assembly describes.</summary>
public static class ApiTypeNames
{
    /// <summary>Text, as <see cref="ApiText"/>: a <see cref="string"/>, or a <see cref="ReadOnlySpan{T}"/> of chars
    /// given.</summary>
    public const string Text = "text";

    /// <summary>What an <see cref="IScriptHandle{TSelf}"/> is held by: the handle a class's methods take first.</summary>
    public const string Handle = "handle";

    /// <summary>The name of one of C#'s numbers, of a bool or a character; null for another type.</summary>
    public static string? OfNumber(Type type) => type.IsEnum ? null : Type.GetTypeCode(type) switch
    {
        TypeCode.Boolean => "bool",
        TypeCode.Char => "char",
        TypeCode.SByte => "sbyte",
        TypeCode.Byte => "byte",
        TypeCode.Int16 => "short",
        TypeCode.UInt16 => "ushort",
        TypeCode.Int32 => "int",
        TypeCode.UInt32 => "uint",
        TypeCode.Int64 => "long",
        TypeCode.UInt64 => "ulong",
        TypeCode.Single => "float",
        TypeCode.Double => "double",
        _ => null,
    };
}

/// <summary>Whether a type an assembly describes is an enum or a record.</summary>
public enum ApiTypeKind
{
    Enum,
    Record,
}

/// <summary>A type of the scripting API an assembly describes: an enum by its members, or a struct read and written in
/// place as a record of its fields.</summary>
/// <param name="fields">Gives <see cref="Fields"/> once somebody looks at them: where each is takes a call of its own to find.</param>
public sealed class ApiType(string name, ApiTypeKind kind, int size, int alignment, Func<ApiField[]>? fields = null)
{
    private readonly Lazy<ApiField[]>? _fields = fields is null ? null : new(fields);

    public string Name { get; } = name;
    public ApiTypeKind Kind { get; } = kind;
    public int Size { get; } = size;
    public int Alignment { get; } = alignment;

    /// <summary>A record's fields, at their offsets.</summary>
    public ApiField[] Fields { get => _fields?.Value ?? field; init; } = [];

    /// <summary>An enum's members.</summary>
    public ApiMember[] Members { get; init; } = [];

    /// <summary>An enum's integer type.</summary>
    public string Underlying { get; init; } = "int";

    /// <summary>Whether an enum's members are flags.</summary>
    public bool IsFlags { get; init; }
}

/// <summary>A field of a record, or of a script: its name, its type's name and where it is.</summary>
/// <param name="Offset">In a record, in bytes; nought for a script's, which is read and set by calls.</param>
public readonly record struct ApiField(string Name, string Type, int Offset)
{
    /// <inheritdoc cref="ApiParameter.Kind"/>
    public string? Kind { get; init; }

    /// <inheritdoc cref="ApiParameter.Endings"/>
    public string? Endings { get; init; }

    /// <summary>Whether it is shown and not set: what the code works out by itself.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Whether the engine keeps it for itself and nobody is shown it, as <c>[Browsable(false)]</c> says.</summary>
    public bool Hidden { get; init; }

    /// <summary>What a script's says of itself; a component's are described with it elsewhere.</summary>
    public string? Doc { get; init; }

    /// <inheritdoc cref="ApiFunction.Node"/>
    public GraphNodeAttribute? Node { get; init; }

    /// <summary>The names it had before, with commas between; null for none.</summary>
    public string? Former { get; init; }
}

/// <summary>An enum's member.</summary>
public readonly record struct ApiMember(string Name, long Value);

/// <summary>A parameter: its name, its type's name, and what a script that leaves it out is given: a bool or a number
/// (an enum's as its integer), or null when a script must give it.</summary>
public readonly record struct ApiParameter(string Name, string Type, object? Default = null)
{
    /// <summary>What a handle is of, where it is no entity's: a class of the API, as <c>InputAction</c>, or the full name of a resource's type,
    /// as an inspector has it for a field.</summary>
    public string? Kind { get; init; }

    /// <summary>What the files end in that an asset may be (<see cref="AssetFilterAttribute"/>), with commas between; null for one that may be any.</summary>
    public string? Endings { get; init; }

    /// <summary>What a graph calls it (<see cref="GraphNodeAttribute"/>); null for the words of its name.</summary>
    public string? Title { get; init; }

    /// <summary>Whether it is the thing that the function is written on (<c>this Entity</c>): a graph gives its own where none is wired.</summary>
    public bool IsOwn { get; init; }
}

/// <summary>A call of the scripting API: its arguments, a method's handle first, and where its result goes.</summary>
public delegate void ApiInvoke(ApiArgs args, ApiResult result);

/// <summary>Something a script calls: a function, or a class's method, which takes the handle first.</summary>
/// <param name="parameters">Its parameters, past a method's handle.</param>
/// <param name="result">The result's type name, or null for none.</param>
/// <param name="pure">Whether it has no effect.</param>
public sealed class ApiFunction(string name, string? doc, ApiParameter[] parameters, string? result, ApiInvoke invoke, bool pure = false)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public ApiParameter[] Parameters { get; } = parameters;
    public string? Result { get; } = result;
    public ApiInvoke Invoke { get; } = invoke;
    public bool Pure { get; } = pure;

    /// <summary>What a handle it gives is of, as <see cref="ApiParameter.Kind"/> says it.</summary>
    public string? ResultKind { get; init; }

    /// <summary>Whether what it gives may come later, on the game's thread, by the <see cref="ITimedCaller"/> that calls it.</summary>
    public bool TakesTime { get; init; }

    /// <summary>How a graph shows it; null where nothing is said.</summary>
    public GraphNodeAttribute? Node { get; init; }

    /// <summary>The names it had before (<see cref="FormerNameAttribute"/>), by which older graphs and scenes find it.</summary>
    public string[] Former { get; init; } = [];
}

/// <summary>A class of things a script holds by an entity: <c>Entity</c> itself, a component, or a script.</summary>
/// <param name="type">What the handle reaches: a record's type name, or null for none a script reads.</param>
public sealed class ApiClass(string name, string? doc, string? type, ApiFunction[] methods)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public string? Type { get; } = type;
    public ApiFunction[] Methods { get; } = methods;

    /// <summary>Whether it is a script's, whose methods fail on an entity that has no such script.</summary>
    public bool IsScript { get; init; }

    /// <summary>A script's fields that a scene saves: each is read by the method called <c>get_</c> and its name, and set by <c>set_</c> and its
    /// name, where it may be.</summary>
    public ApiField[] Fields { get; init; } = [];

    /// <inheritdoc cref="ApiFunction.Node"/>
    public GraphNodeAttribute? Node { get; init; }

    /// <inheritdoc cref="ApiFunction.Former"/>
    public string[] Former { get; init; } = [];
}

/// <summary>A component, read and written in place on an entity's handle.</summary>
/// <param name="type">Its record's type name.</param>
public abstract class ApiComponent(string name, string? doc, string type)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public string Type { get; } = type;

    /// <inheritdoc cref="ApiFunction.Node"/>
    public GraphNodeAttribute? Node { get; init; }

    /// <inheritdoc cref="ApiFunction.Former"/>
    public string[] Former { get; init; } = [];

    /// <summary>The struct itself.</summary>
    public abstract Type Component { get; }

    /// <summary>The bytes of a new one, as it is added.</summary>
    public abstract byte[] New();

    /// <summary>Where the entity's component is in its storage, or 0 when it has none.</summary>
    public abstract nint Find(ulong entity);

    /// <summary>Where the entity's component is in its storage, added as a new one when it had none.</summary>
    public abstract nint Add(ulong entity);

    /// <summary>Whether the entity had the component, which is taken off.</summary>
    public abstract bool Remove(ulong entity);
}

/// <summary>The component <typeparamref name="T"/> on the entity of a handle.</summary>
public sealed unsafe class ApiComponent<T>(string name, string? doc, string type) : ApiComponent(name, doc, type) where T : unmanaged
{
    public override Type Component => typeof(T);

    public override byte[] New()
    {
        var fresh = new T();
        return MemoryMarshal.AsBytes(new ReadOnlySpan<T>(in fresh)).ToArray();
    }

    public override nint Find(ulong entity) =>
        ApiCall.FromHandle<Entity>(entity).TryGet<T>(out var component) ? (nint)Unsafe.AsPointer(ref component.Value) : 0;

    public override nint Add(ulong entity)
    {
        var on = ApiCall.FromHandle<Entity>(entity);
        var component = on.TryGet<T>(out var had) ? had : on.Add(new T());
        return (nint)Unsafe.AsPointer(ref component.Value);
    }

    public override bool Remove(ulong entity) => ApiCall.FromHandle<Entity>(entity).Remove<T>();
}

/// <summary>What hears a message for a script of another language: a pointer to the message, as its record lays it
/// out.</summary>
public unsafe delegate void ApiHeard(void* message);

/// <summary>A message, which a script hears and sends: an event of the scripting core.</summary>
/// <param name="payload">Its record's type name.</param>
public class ApiEvent(string name, string? doc, string? payload)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public string? Payload { get; } = payload;

    /// <inheritdoc cref="ApiFunction.Node"/>
    public GraphNodeAttribute? Node { get; init; }

    /// <inheritdoc cref="ApiFunction.Former"/>
    public string[] Former { get; init; } = [];

    /// <summary>What sends it to an entity, which it takes first and the message after, if it holds anything; null for one no entity hears.</summary>
    public virtual ApiFunction? Sender => null;

    /// <summary>Calls <paramref name="heard"/> with each one sent to <paramref name="entity"/>, as
    /// <see cref="Entity.Connect{TMessage}"/> does, until <see cref="Disconnect"/> is given what this returns; null
    /// when it is no message an entity hears.</summary>
    public virtual object? Connect(Entity entity, ApiHeard heard) => null;

    public virtual void Disconnect(Entity entity, object connection) { }

    /// <summary>As <see cref="Connect"/>, called after all that code has connected; let go of by <see cref="DisconnectLast"/>.</summary>
    public virtual object? ConnectLast(Entity entity, ApiHeard heard) => null;

    public virtual void DisconnectLast(Entity entity, object connection) { }
}

/// <summary>The message <typeparamref name="T"/>, heard on entities.</summary>
public sealed unsafe class ApiEvent<T>(string name, string? doc, string? payload) : ApiEvent(name, doc, payload) where T : unmanaged
{
    private ApiFunction? _sender;

    public override ApiFunction Sender => _sender ??=
        new($"{Name}.send", null, Payload is null ? [new("thing", ApiTypeNames.Handle)] : [new("thing", ApiTypeNames.Handle), new("message", Payload)], null, Send);

    private void Send(ApiArgs args, ApiResult _) => ApiCall.FromHandle<Entity>(args.At<ulong>(0)).Send(Payload is null ? default : args.At<T>(1));

    public override object Connect(Entity entity, ApiHeard heard)
    {
        var handler = HandlerOf(heard);
        entity.Connect(handler);
        return handler;
    }

    public override void Disconnect(Entity entity, object connection) => entity.Disconnect((MessageHandler<T>)connection);

    public override object ConnectLast(Entity entity, ApiHeard heard)
    {
        var handler = HandlerOf(heard);
        entity.World.Messages.ConnectLast(entity.Id, handler);
        return handler;
    }

    public override void DisconnectLast(Entity entity, object connection) => entity.World.Messages.DisconnectLast(entity.Id, (MessageHandler<T>)connection);

    // A copy on the stack, which stays where it is while it is pointed at: the queue of messages may be moved.
    private static MessageHandler<T> HandlerOf(ApiHeard heard) => (Entity _, in T message) =>
    {
        var copy = message;
        heard(&copy);
    };
}

/// <summary>Something the engine calls in a script, if the script has it.</summary>
public sealed class ApiHook(string name, string? doc, ApiParameter[] parameters, string? result = null)
{
    public string Name { get; } = name;
    public string? Doc { get; } = doc;
    public ApiParameter[] Parameters { get; } = parameters;
    public string? Result { get; } = result;

    /// <inheritdoc cref="ApiFunction.Node"/>
    public GraphNodeAttribute? Node { get; init; }
}

/// <summary>What one assembly gives the scripting API, as its generator described it.</summary>
/// <param name="assembly">The assembly's name.</param>
/// <param name="stamp">A hash of the description, which a module built against the assembly carries and is checked
/// by when it loads.</param>
/// <param name="types">Gives <see cref="Types"/> once somebody looks into them, as the others give theirs: .NET makes each of the
/// hundreds of calls they hold ready to be called by machine code, which a program without another language's scripts needs few of.</param>
public sealed class ScriptApiPart(string assembly, ulong stamp, Func<ApiType[]>? types = null, Func<ApiFunction[]>? functions = null, Func<ApiClass[]>? classes = null,
                                  Func<ApiComponent[]>? components = null, Func<ApiEvent[]>? events = null, Func<ApiHook[]>? hooks = null)
{
    private readonly Lazy<ApiType[]>? _types = Later(types);
    private readonly Lazy<ApiFunction[]>? _functions = Later(functions);
    private readonly Lazy<ApiClass[]>? _classes = Later(classes);
    private readonly Lazy<ApiComponent[]>? _components = Later(components);
    private readonly Lazy<ApiEvent[]>? _events = Later(events);
    private readonly Lazy<ApiHook[]>? _hooks = Later(hooks);

    public string Assembly { get; } = assembly;
    public ulong Stamp { get; } = stamp;
    public ApiType[] Types { get => _types?.Value ?? field; init; } = [];
    public ApiFunction[] Functions { get => _functions?.Value ?? field; init; } = [];
    public ApiClass[] Classes { get => _classes?.Value ?? field; init; } = [];
    public ApiComponent[] Components { get => _components?.Value ?? field; init; } = [];
    public ApiEvent[] Events { get => _events?.Value ?? field; init; } = [];
    public ApiHook[] Hooks { get => _hooks?.Value ?? field; init; } = [];

    private static Lazy<TItem[]>? Later<TItem>(Func<TItem[]>? given) => given is null ? null : new(given);
}

/// <summary>
/// Every assembly's part of the scripting API, handed in by the module initializers the generator writes. The
/// scripting plugin registers them into the scripting core.
/// </summary>
public static class ScriptApiParts
{
    private static readonly Lock Guard = new();
    private static readonly List<ScriptApiPart> Parts = [];

    /// <summary>The parts given so far.</summary>
    public static IReadOnlyList<ScriptApiPart> All
    {
        get
        {
            lock (Guard) return [.. Parts];
        }
    }

    /// <summary>A part given after the ones in <see cref="All"/>: an assembly loaded later, or loaded again.</summary>
    public static event Action<ScriptApiPart>? Added;

    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode(CodeReload.Why)]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode(CodeReload.Why)]
    internal static void SwapAdded(CodeReload reload) => Added = reload.Remake(Added);

    /// <summary>The part of the assembly called <paramref name="assembly"/>, or null.</summary>
    public static ScriptApiPart? Of(string assembly)
    {
        lock (Guard) return Parts.Find(part => part.Assembly == assembly);
    }

    /// <summary>Hands in a part, in place of the one an assembly of its name gave before; the generator's module
    /// initializer calls this.</summary>
    public static void Add(ScriptApiPart part)
    {
        lock (Guard)
        {
            var before = Parts.FindIndex(given => given.Assembly == part.Assembly);
            if (before >= 0) Parts[before] = part;
            else Parts.Add(part);
        }
        Added?.Invoke(part);
    }

    /// <summary>Takes back a part whose assembly is unloaded, unless a newer one of that name took its place.</summary>
    public static void Remove(ScriptApiPart part)
    {
        lock (Guard) Parts.Remove(part);
    }
}

/// <summary>A call's arguments, as the scripting core gives them: a pointer to each.</summary>
public readonly unsafe struct ApiArgs(void** args)
{
    private const int FirstRoom = 64, FirstArguments = 8;
    [ThreadStatic] private static char[]?[]? _rooms;

    private readonly void** _args = args;

    /// <summary>The argument at <paramref name="index"/>, in place.</summary>
    public ref T At<T>(int index) where T : unmanaged => ref *(T*)_args[index];

    /// <summary>The same for a type that is known to hold no reference where this is called alone.</summary>
    internal T Copy<T>(int index) => Unsafe.Read<T>(_args[index]);

    /// <summary>Those past the handle a method takes first, for a script's.</summary>
    internal ScriptAnswerArgs AfterFirst => new(_args + 1, default);

    /// <summary>The text at <paramref name="index"/>, as a string.</summary>
    public string Text(int index) => ((ApiText*)_args[index])->ToString();

    /// <summary>The text at <paramref name="index"/>, decoded into this thread's room for that argument: no string is
    /// made, and it lasts until a call decodes that argument again.</summary>
    public ReadOnlySpan<char> Chars(int index)
    {
        var text = (ApiText*)_args[index];
        var bytes = new ReadOnlySpan<byte>(text->Bytes, (int)text->Length);
        var rooms = _rooms ??= new char[]?[FirstArguments];
        if (index >= rooms.Length) Array.Resize(ref rooms, Math.Max(index + 1, rooms.Length * 2));
        _rooms = rooms;
        // No text has more chars than bytes.
        var room = rooms[index];
        if (room is null || room.Length < bytes.Length) room = rooms[index] = new char[Math.Max(bytes.Length, FirstRoom)];
        // Names are plain letters nearly always, for which the general way took longer than what most calls do.
        if (Ascii.ToUtf16(bytes, room, out var written) != OperationStatus.Done) written = Encoding.UTF8.GetChars(bytes, room);
        return room.AsSpan(0, written);
    }
}

/// <summary>Where a call's result goes.</summary>
public readonly unsafe struct ApiResult(void* at)
{
    private readonly void* _at = at;

    public void Set<T>(T value) where T : unmanaged => *(T*)_at = value;

    /// <summary>The same for a type that is known to hold no reference where this is called alone.</summary>
    internal void Copy<T>(T value) => Unsafe.Write(_at, value);

    /// <summary>Text, held for the caller until this thread returns text again.</summary>
    public void SetText(string? text) => *(ApiText*)_at = ApiText.Returned(text);
}

/// <summary>What the calls the generator writes are made of: what a handle names and the one in use, a component on an
/// entity's handle, and a record's layout.</summary>
public static unsafe class ApiCall
{
    // Inlined so a call site's exact type resolves the static member: through the generic code a class shares, it is
    // looked up each call.

    /// <summary>What <paramref name="handle"/> names.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T FromHandle<T>(ulong handle) where T : IScriptHandle<T> => T.FromHandle(handle);

    /// <summary>The handle <paramref name="value"/> is held by; 0 for none.</summary>
    public static ulong HandleOf<T>(T? value) where T : IScriptHandle<T> => value is null ? 0 : value.Handle;

    /// <summary>The <typeparamref name="T"/> in use.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static T Current<T>() where T : class, IScriptCurrent<T> => T.Current;

    /// <summary>The entity's component, in place; throws when it has none.</summary>
    public static ref T ComponentOf<T>(ulong entity) where T : unmanaged => ref FromHandle<Entity>(entity).Get<T>().Value;

    /// <summary>What a <typeparamref name="T"/> lies at a multiple of.</summary>
    public static int AlignmentOf<T>() where T : unmanaged => sizeof(Padded<T>) - sizeof(T);

    /// <summary>Where <paramref name="field"/> is in <paramref name="record"/>, in bytes.</summary>
    public static int OffsetOf<TRecord, TField>(ref TRecord record, ref TField field) =>
        (int)Unsafe.ByteOffset(ref Unsafe.As<TRecord, byte>(ref record), ref Unsafe.As<TField, byte>(ref field));

    private struct Padded<T> where T : unmanaged
    {
#pragma warning disable CS0649 // only measured
        public byte First;
        public T Value;
#pragma warning restore CS0649
    }
}

/// <summary>Text as the scripting core passes it: UTF-8 bytes and their count, owned by whoever gave it.</summary>
[StructLayout(LayoutKind.Sequential)]
public readonly unsafe struct ApiText(byte* bytes, nuint length)
{
    private const int FirstRoom = 256;
    [ThreadStatic] private static byte* _room;
    [ThreadStatic] private static int _roomSize;

    public byte* Bytes { get; } = bytes;
    public nuint Length { get; } = length;

    public override string ToString() => Bytes == null ? "" : Encoding.UTF8.GetString(Bytes, (int)Length);

    /// <summary>A result's text: written into this thread's room, which holds it until the next call that returns
    /// text.</summary>
    public static ApiText Returned(string? text)
    {
        text ??= "";
        var needed = Encoding.UTF8.GetMaxByteCount(text.Length);
        if (needed > _roomSize)
        {
            _roomSize = Math.Max(needed, Math.Max(FirstRoom, _roomSize * 2));
            _room = (byte*)NativeMemory.Realloc(_room, (nuint)_roomSize);
        }
        fixed (char* chars = text) return new(_room, (nuint)Encoding.UTF8.GetBytes(chars, text.Length, _room, _roomSize));
    }
}
