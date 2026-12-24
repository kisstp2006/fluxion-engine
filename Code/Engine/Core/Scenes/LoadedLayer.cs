// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Core.Scenes;

/// <summary>What is there of a layer.</summary>
public enum LayerState : byte
{
    Away,
    /// <summary>Its files are read beside the frames.</summary>
    Reading,
    /// <summary>Its entities are made, a few a frame, and hidden until all are there.</summary>
    Making,
    Here,
    /// <summary>It goes with the next frame.</summary>
    Going,
}

/// <summary>A scene's layer in a running world: whether it is there, and what the game wants of it.</summary>
public sealed class LoadedLayer
{
    /// <summary>How much of <see cref="Progress"/> is the reading of its files.</summary>
    private const float ReadingShare = 0.5f;

    internal LoadedLayer(Entity entity, SceneScope scope, string text) => (Entity, Scope, Text) = (entity, scope, text);

    /// <summary>The entity the layer hangs from, which is always there.</summary>
    public Entity Entity { get; }

    public LayerState State { get; internal set; }

    /// <summary>Whether all of it is there.</summary>
    public bool IsHere => State is LayerState.Here or LayerState.Going;

    /// <summary>How much of it is read and made, nought to one.</summary>
    public float Progress => State switch
    {
        LayerState.Away => 0,
        LayerState.Reading => (Files?.Progress ?? 0) * ReadingShare,
        LayerState.Making => ReadingShare + MadeShare * (1 - ReadingShare),
        _ => 1,
    };

    /// <summary>Why it could not be made; null while nothing is wrong. It is tried again when a viewpoint has left and come back.</summary>
    public string? Error { get; internal set; }

    /// <summary>Whether the game's code wants it there, for one that is loaded by code, or though nothing is near.</summary>
    public bool IsWanted { get; set; }

    /// <summary>What the game keeps of the layer while it is away, as it likes: see <see cref="LayerGoing"/>.</summary>
    public object? Kept { get; set; }

    /// <summary>How far the nearest viewpoint was from its box; infinite for none.</summary>
    public float Distance { get; internal set; } = float.PositiveInfinity;

    internal SceneScope Scope { get; }
    /// <summary>The entity's object in its scene, which the layer is made from each time.</summary>
    internal string Text { get; }
    internal Uuid FileUuid { get; init; }
    /// <summary>The scene file that hangs from the entity; null for an instance.</summary>
    internal string? SceneFile { get; init; }

    /// <summary>What the entity had while nothing of the layer was there, to have again when it goes: which groups, whether it was
    /// on, and where it stood.</summary>
    internal string[] Groups = [];
    internal bool WasOn = true;
    internal Dictionary<string, string> Places = [];

    /// <summary>Whether the file has the entity on, read while it is hidden.</summary>
    internal bool IsOn = true;
    /// <summary>Where the game put the entity while the layer was away, and whether it switched it.</summary>
    internal Dictionary<string, string> MovedTo = [];
    internal bool IsSwitched;

    /// <summary>Where the entity stood in the world when the making began, and its own places then.</summary>
    internal LayerStanding Stands;
    internal Dictionary<string, string> PlacesBefore = [];

    /// <summary>What the entity's component said when the distances were last looked at.</summary>
    internal SceneLayer Said;
    internal bool WasNear;
    internal float MadeShare;
    internal FilesOnTheirWay? Files;
    internal IEnumerator<float>? Steps;
    internal List<EntityId> Made = [];
    internal HeldResources Held = new();
    /// <summary>Whether the scene it is of is not all there yet: until then it neither comes nor goes.</summary>
    internal bool IsHeldBack;

    /// <summary>Its scene is there, and its entity as the scene has it.</summary>
    internal void LetComeAndGo() => (IsHeldBack, IsOn, WasOn) = (false, Entity.Enabled, Entity.Enabled);
}

/// <summary>Where the box of a layer stands in the world.</summary>
internal readonly record struct LayerStanding(bool IsIn2D, Vector3 Position, Quaternion Rotation, Vector3 Scale);
