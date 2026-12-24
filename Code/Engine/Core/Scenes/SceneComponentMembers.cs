// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>Fields stored outside a component's unmanaged value, under the same component key in a scene.</summary>
public static class SceneComponentMembers<T> where T : unmanaged
{
    public delegate bool ReadMember(SceneReader reader, EntityId entity, ref Utf8JsonReader json);
    public delegate void WriteMembers(SceneWriter writer, EntityId entity);
    public delegate void ForgetMembers(GameWorld world, EntityId entity);

    internal static ReadMember? Read { get; private set; }
    internal static WriteMembers? Write { get; private set; }
    internal static SceneField[] Fields { get; private set; } = [];
    internal static SceneFieldsBeside? Beside { get; private set; }

    /// <summary>Registers the component assembly's reader and writer for its additional fields, what puts an
    /// entity's back to their defaults, and the fields for an inspector, in the order the writer writes them.</summary>
    public static void Register(ReadMember read, WriteMembers write, ForgetMembers forget, params SceneField[] fields)
    {
        Read = read;
        Write = write;
        Fields = fields;
        Beside = new(read.Invoke, write.Invoke, forget.Invoke);
    }
}

/// <summary>The same for a tool, which knows the component by its name alone.</summary>
internal sealed record SceneFieldsBeside(SceneFieldsBeside.Reader Read, Action<SceneWriter, EntityId> Write, Action<GameWorld, EntityId> Forget)
{
    internal delegate bool Reader(SceneReader reader, EntityId entity, ref Utf8JsonReader json);
}
