// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;

namespace Fluxion.Core.Scenes;

/// <summary>A small value a plugin gives out, a number while the game runs, that a scene names instead: a sound by its
/// asset, <c>uid://…</c>, a bus by its name. A component or a script's field may hold one, alone or, in a script, in a
/// list.</summary>
public interface ISceneNamed<TSelf> where TSelf : struct, ISceneNamed<TSelf>
{
    /// <summary>Whether the name is an asset's, for a tool to offer the files there are.</summary>
    static virtual bool NamesAsset => false;

    /// <summary>What the token <paramref name="json"/> is at names; <see cref="SceneReader.Fail"/> says that it names
    /// nothing.</summary>
    static abstract TSelf Read(SceneReader reader, ref Utf8JsonReader json, string key);

    /// <summary>Writes the name, with no key.</summary>
    static abstract void Write(SceneWriter writer, TSelf value);
}
