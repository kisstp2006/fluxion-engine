// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>Fields stored outside a component's unmanaged value, under the same component key in a scene.</summary>
public static class SceneComponentMembers<T> where T : unmanaged
{
    public delegate bool ReadMember(SceneReader reader, EntityId entity, ref Utf8JsonReader json);
    public delegate void WriteMembers(SceneWriter writer, EntityId entity);

    internal static ReadMember? Read { get; private set; }
    internal static WriteMembers? Write { get; private set; }

    /// <summary>Registers the component assembly's reader and writer for its additional fields.</summary>
    public static void Register(ReadMember read, WriteMembers write)
    {
        Read = read;
        Write = write;
    }
}
