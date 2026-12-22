// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Assets;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>A small value a plugin gives out for an asset it loaded, as a sound's number is: a component or a script's
/// field that holds one, alone or in a list, is saved in a scene as the asset, <c>uid://…</c>, and loaded by it.</summary>
public interface ISceneAsset<TSelf> where TSelf : struct, ISceneAsset<TSelf>
{
    /// <summary>The value for <paramref name="asset"/>, loaded now when it is not yet; false when
    /// <paramref name="world"/> has nothing that loads it.</summary>
    static abstract bool TryLoad(GameWorld world, AssetId asset, out TSelf value);

    /// <summary>The asset <paramref name="value"/> was loaded from; none for one made in memory.</summary>
    static abstract AssetId AssetOf(GameWorld world, TSelf value);
}
