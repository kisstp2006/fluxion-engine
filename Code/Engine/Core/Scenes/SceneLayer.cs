// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Assets;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Core.Scenes;

/// <summary>When a scene's layer is there.</summary>
public enum LayerLoad : byte
{
    /// <summary>While a viewpoint is near.</summary>
    Near,
    /// <summary>With the scene and as long as it.</summary>
    Always,
    /// <summary>While the game's code says so: <see cref="LoadedLayer.IsWanted"/>.</summary>
    ByCode,
}

/// <summary>A part of a large scene that is made when a viewpoint comes near and let go when all are far, in 2D and 3D. On an
/// instance of a prefab or a model it says when that is made; on another entity, with <see cref="Scene"/>, a scene file of its
/// own hangs from it, whose entities keep the UUIDs of that file.
/// <code>
/// { "uuid": "…", "name": "Harbour", "instance": "uid://…",
///   "SceneLayer": { "within": 60, "beyond": 75, "size": { "x": 40, "y": 10, "z": 40 } } }
/// </code>
/// Until it comes, the entity itself is there, with its name and its place and nothing else, and links into the layer are
/// empty. <see cref="SceneLayers"/> tells how far it is. A tool opens a scene with all its layers there.</summary>
[Component(Name = "SceneLayer", SnakeCaseFields = true)]
public struct SceneLayer
{
    private const float NearDistance = 100;
    /// <summary>How much farther a layer is let go than it is made, where nothing is said of it.</summary>
    private const float UsualMargin = 1.1f;

    /// <summary>The scene file of the layer; none where the entity is an instance.</summary>
    public AssetId Scene;
    public LayerLoad Load;
    /// <summary>Made with the scene, though nothing may be near; let go once a viewpoint has come near and gone.</summary>
    public bool FromStart;
    /// <summary>Made when a viewpoint is this near to its box, in units of the world.</summary>
    public float Within = NearDistance;
    /// <summary>Let go when every viewpoint is farther than this from its box; at least <see cref="Within"/>. A little more, so
    /// that a step to and fro does not make it anew; nought for a tenth more.</summary>
    public float Beyond;
    /// <summary>The middle and the size of the box the distances count from, in the entity's own space; no size is a point.
    /// In 2D only the first two count.</summary>
    public Vector3 Middle, Size;

    public SceneLayer() { }

    internal readonly float LetGoDistance => Beyond > 0 ? MathF.Max(Within, Beyond) : Within * UsualMargin;

    /// <summary>How far the point <paramref name="at"/> is from the box around an entity that stands at
    /// <paramref name="position"/>; nought inside.</summary>
    internal readonly float DistanceTo(Vector3 at, Vector3 position, Quaternion rotation, Vector3 scale)
    {
        var inside = Vector3.Transform(at - position, Quaternion.Conjugate(rotation)) - Middle * scale;
        return Vector3.Max(Vector3.Abs(inside) - Vector3.Abs(Size * scale) / 2, Vector3.Zero).Length();
    }
}

/// <summary>Sent to a layer's entity when all of the layer is there, and the links into it are filled.</summary>
[Message, GraphNode("A layer of the scene comes", "Scenes", Icon = "film", Words = "loaded layer")]
public readonly record struct LayerCame;

/// <summary>Sent to a layer's entity a frame before the layer goes: what the game wants kept of it goes into
/// <see cref="LoadedLayer.Kept"/>, and is there when it comes again.</summary>
[Message, GraphNode("A layer of the scene goes", "Scenes", Icon = "film", Words = "unloaded layer")]
public readonly record struct LayerGoing;
