// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>Finds the messages and the methods that are written in files rather than in code, as those of a graph. A scene's
/// connections name them by the file's identity, <c>uid://….Opened</c>, so that they are found though the file goes by another name.
/// The world's module that runs such files is one.</summary>
public interface IPartByAsset
{
    /// <summary>A message that something with this file on it says; null, with what is wrong, where there is none.</summary>
    PartMessage? FindMessage(AssetId file, string name, out string wrong);

    /// <summary>What can be called on something with this file on it; null, with what is wrong, where there is none.</summary>
    PartMethod? FindMethod(AssetId file, string name, out string wrong);
}

/// <summary>A message that is written in a file.</summary>
/// <param name="Holds">The record that who hears it is given; null for one that holds nothing.</param>
public sealed record PartMessage(ApiEvent Event, ApiType? Holds);

/// <summary>A method that is written in a file.</summary>
/// <param name="File">The file's name, to be said.</param>
/// <param name="Parameters">What it takes. A default is a value as its type lies in memory, or a text.</param>
/// <param name="ResultSize">How many bytes it gives.</param>
/// <param name="On">The script on an entity that runs the file; null where none does.</param>
public sealed record PartMethod(string File, string Name, ApiParameter[] Parameters, int ResultSize, Func<Entity, Script?> On, PartCall Call);

/// <summary>Calls a method on what runs its file, with a pointer to each argument and room for what it gives.</summary>
public unsafe delegate void PartCall(Script script, void** given, void* result);
