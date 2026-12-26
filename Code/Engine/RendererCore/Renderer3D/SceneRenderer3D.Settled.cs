// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;

namespace Fluxion.Renderer3D;

// When a picture that is looked at rather than played need not be drawn again.
public sealed partial class SceneRenderer3D
{
    /// <summary>The frames the smoothing of edges and the exposure take to come to rest, and those the light that gathers
    /// takes. Neither ever stands still to the last bit, so they are counted.</summary>
    private const int FramesToSmooth = 64, FramesToGather = 240;

    private int _quietFrames;
    private (int Meshes, int Materials, int Pictures, int Light) _lastRevisions;

    /// <summary>Whether the picture has come to rest: all it needs is read and compiled, nothing in it moved, and enough
    /// frames were drawn since for its edges to be smooth and its light to gather. It tells of the frames drawn: a tool draws
    /// one when it changes something, and goes on until this is true. Seen through a <see cref="ViewCamera3D"/>, a changed
    /// light, sky or environment is noticed as a moved mesh is; a setting of the renderer's own is told with
    /// <see cref="Disturb"/>.</summary>
    public bool Settled => _quietFrames >= FramesToSettle;

    /// <summary>How many frames without a change <see cref="Settled"/> takes, as the world was last drawn.</summary>
    public int FramesToSettle => _debugView != DebugView3D.None ? 1 : _gi is { Active: true } ? FramesToGather : FramesToSmooth;

    /// <summary>The frames drawn since something last changed or was on its way: what is too small or too short to see for all of <see cref="Settled"/> does with
    /// fewer.</summary>
    public int QuietFrames => _quietFrames;

    /// <summary>Something of the picture changed: it is not <see cref="Settled"/> until it has come to rest again.</summary>
    public void Disturb() => _quietFrames = 0;

    /// <summary>Whether shaders that the last frame asked for are still being compiled. Until they are there a surface is drawn by the one it had before, or
    /// plain, so there is a picture all the while.</summary>
    public bool IsCompiling { get; private set; }

    private (int Meshes, int Materials, int Pictures, int Lights) _mirroredBefore;

    /// <summary>Counts the frames in which neither the view nor anything a reflection shows changed: a reflection keeps light that its rays do
    /// not meet now only as long as nothing went that they could have met.</summary>
    private void CountUnchangedFrames()
    {
        if (_gi is not { ScreenReflections: true })
        {
            _unchangedFrames = 0;
            return;
        }
        var mirrored = (Pool.Revision, Materials.WrittenRevision, Materials.PicturesMoved, _lights.Told());
        var changed = _stillFrames == 0 || Scene.ChangedThisFrame || mirrored != _mirroredBefore;
        _mirroredBefore = mirrored;
        _unchangedFrames = changed ? 0 : Math.Min(_unchangedFrames + 1, MostTemporalFrames);
    }

    private void CountQuietFrames(GameWorld world, Transforms3D transforms, ViewCamera3D? through)
    {
        var light = through is null ? 0 : LightOf(world, transforms, through);
        var revisions = (Pool.Revision, Materials.WrittenRevision, Materials.PicturesMoved, light);
        // The first frame at a place has none before it to have stood still since.
        var moved = _stillFrames == 0 || Scene.ChangedThisFrame || revisions != _lastRevisions;
        IsCompiling = _litNext is not null || !ShadesAsAsked || !CustomShadersRun || _cameraPasses.IsComing;
        var coming = IsCompiling || !Repeatable && (CustomShadersImprove || _lit.Outdone) || _resources.Loading.Pending > 0 || _resources.IsReloading || _sky.Settling
            || Pool.Streaming.Stats.Missing > 0 || Materials.Streaming.Stats is { Missing: > 0 } or { Finer: > 0 }
            || _gi is { Active: true } && _gi.Fields.Pending > 0 || _probes is { CapturingOnce: true };
        _lastRevisions = revisions;
        _quietFrames = moved || coming ? 0 : _quietFrames + 1;
    }

    /// <summary>One number of all that lights a world, that stands on it without a mesh and that the picture is shown by:
    /// another once any of it changed.</summary>
    private int LightOf(GameWorld world, Transforms3D transforms, ViewCamera3D through)
    {
        var told = new HashCode();
        told.Add((through.DebugView, through.Headlamp, through.LooksLike, through.Backdrop, _outWidth, _outHeight));
        Tell<DirectionalLight3D>(ref told, world, transforms);
        Tell<PointLight3D>(ref told, world, transforms);
        Tell<SpotLight3D>(ref told, world, transforms);
        Tell<AreaLight3D>(ref told, world, transforms);
        Tell<Shadow3D>(ref told, world, transforms);
        Tell<Sky3D>(ref told, world, transforms);
        Tell<SkyPicture3D>(ref told, world, transforms);
        Tell<Environment3D>(ref told, world, transforms);
        Tell<Background3D>(ref told, world, transforms);
        Tell<Exposure3D>(ref told, world, transforms);
        Tell<GlobalIllumination3D>(ref told, world, transforms);
        Tell<ProbeVolume3D>(ref told, world, transforms);
        Tell<LightmapGI3D>(ref told, world, transforms);
        Tell<ReflectionProbe3D>(ref told, world, transforms);
        Tell<FogVolume3D>(ref told, world, transforms);
        Tell<Decal3D>(ref told, world, transforms);
        Tell<MeshDecal3D>(ref told, world, transforms);
        Tell<Mirror3D>(ref told, world, transforms);
        Tell<Sprite3D>(ref told, world, transforms);
        Tell<Text3D>(ref told, world, transforms);
        Tell<PicturePasses3D>(ref told, world, transforms);
        _cameraPasses.Tell(ref told, (float)world.Time.Elapsed);
        return told.ToHashCode();
    }

    /// <summary>Every <typeparamref name="T"/> of the world and where it stands.</summary>
    private static void Tell<T>(ref HashCode told, GameWorld world, Transforms3D transforms) where T : unmanaged
    {
        foreach (var chunk in world.Entities.Query<T>())
        {
            told.AddBytes(MemoryMarshal.AsBytes(chunk.Column<T>(0)));
            var places = chunk.Optional<Transform3D>();
            for (var row = 0; row < places.Length; row++)
                if (transforms.TryResolve(chunk.Entities[row], places[row], world.Time.Alpha, out var placed))
                    told.AddBytes(MemoryMarshal.AsBytes(new ReadOnlySpan<Transform3D>(in placed)));
        }
    }
}
