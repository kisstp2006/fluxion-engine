// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;

namespace Fluxion.Core.Scenes;

/// <summary>Maps a legacy scene's script asset to a C# script supplied by the game. Existing scene files may keep
/// the asset path while the implementation is migrated. The factory can read the legacy object's saved fields.</summary>
public sealed class SceneScriptSources : WorldModule
{
    private readonly Dictionary<string, Func<JsonElement, Script>> _migrations = new(StringComparer.Ordinal);

    protected override void Initialize() { }

    public void Map(string assetPath, Func<JsonElement, Script> create)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetPath);
        ArgumentNullException.ThrowIfNull(create);
        _migrations[assetPath] = create;
    }

    public void Map<T>(string assetPath) where T : Script, new() => Map(assetPath, static _ => new T());

    internal Func<JsonElement, Script>? Find(string assetPath) => _migrations.GetValueOrDefault(assetPath);
}
