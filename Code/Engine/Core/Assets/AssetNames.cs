// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Resources;

namespace Fluxion.Core.Assets;

/// <summary>Handles that stand for files by their names, with no resource behind them: for who makes a described object on a loading thread, to
/// write it down as a file (<see cref="AssetFieldsDescriptor.ChangesOf"/>).
/// <code>
/// var names = new AssetNames();
/// var bark = new Material { Picture = names.Give&lt;Picture&gt;("res://trees/bark.png") };
/// var file = Material.Fields.ChangesOf(bark, names);   // { "albedo_texture": "res://trees/bark.png" }
/// </code></summary>
public sealed class AssetNames
{
    private readonly List<string> _names = [];

    /// <summary>The handle that stands for the file <paramref name="name"/>, a path or an id.</summary>
    public Handle<T> Give<T>(string name) where T : class
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var at = _names.IndexOf(name);
        if (at < 0)
        {
            at = _names.Count;
            _names.Add(name);
        }
        return new Handle<T>((uint)at, generation: 1);
    }

    /// <summary>What <paramref name="asset"/> stands for; null for none, and for one that was not given here.</summary>
    public string? NameOf<T>(Handle<T> asset) where T : class => !asset.IsNone && asset.Index < _names.Count ? _names[(int)asset.Index] : null;
}
