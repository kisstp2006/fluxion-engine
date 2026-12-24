// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

// When a picture that is looked at rather than played need not be drawn again.
public sealed partial class SceneRenderer3D
{
    /// <summary>The frames the smoothing of edges and the exposure take to come to rest, and those the light that gathers
    /// takes. Neither ever stands still to the last bit, so they are counted.</summary>
    private const int FramesToSmooth = 64, FramesToGather = 240;

    /// <summary>The frames drawn since something last changed or was on its way.</summary>
    private int _quietFrames;
    private (int Meshes, int Materials, int Pictures) _lastRevisions;

    /// <summary>Whether the picture has come to rest: all it needs is read and compiled, nothing in it moved, and enough
    /// frames were drawn since for its edges to be smooth and its light to gather. A tool then shows the picture it has until
    /// something changes. A change the renderer does not see for itself, a light's or a setting's, is told with
    /// <see cref="Disturb"/>.</summary>
    public bool Settled => _quietFrames >= FramesToSettle;

    /// <summary>How many frames without a change <see cref="Settled"/> takes, as the world was last drawn.</summary>
    public int FramesToSettle => _debugView != DebugView3D.None ? 1 : _gi is { Active: true } ? FramesToGather : FramesToSmooth;

    /// <summary>Something of the picture changed: it is not <see cref="Settled"/> until it has come to rest again.</summary>
    public void Disturb() => _quietFrames = 0;

    private void CountQuietFrames(GameWorld world)
    {
        var revisions = (Pool.Revision, Materials.WrittenRevision, Materials.PicturesMoved);
        // The first frame at a place has none before it to have stood still since.
        var moved = _stillFrames == 0 || Scene.Written > 0 || revisions != _lastRevisions;
        var coming = _litNext is not null || !ShadesAsAsked || !Repeatable && _lit.Outdone || _resources.Loading.Pending > 0 || _sky.Settling
            || Pool.Streaming.Stats.Missing > 0 || Materials.Streaming.Stats is { Missing: > 0 } or { Finer: > 0 }
            || _gi is { Active: true } && _gi.Fields.Pending > 0 || _probes is { CapturingOnce: true };
        _lastRevisions = revisions;
        _quietFrames = moved || coming ? 0 : _quietFrames + 1;
    }
}
