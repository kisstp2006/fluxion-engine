// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;
using Fluxion.Core.Files;
using Fluxion.Core.Graphics;
using Fluxion.Core.Resources;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Renderer3D;

/// <summary>The distance field told which instances changed, against the same world whose every instance is looked at each
/// frame: things move, drift and come to rest, hide, come and go, change their mesh and material, bend, and glow at random;
/// new meshes' fields come frames after them, frames go by without the light from everywhere, and another world is drawn in
/// between. The bricks composed and what is near each, what is left out, the box round what moved and what glows are the
/// same in every frame.</summary>
static class FieldFollowing
{
    private const int Things = 260, Parents = 12, Frames = 420, ChangesAFrame = 4, Seed = 7;
    private const float Voxel = 0.125f, Reach = 18, Drift = 0.004f;
    /// <summary>Of so many frames one draws without the field, one draws another world, and one takes the fields made.</summary>
    private const int SkipsOneIn = 9, OtherWorldOneIn = 60, TakesFieldsOneIn = 23;

    public static void Run(GraphicsDevice graphics, GameFiles files, Action<bool, string> check)
    {
        using var listed = new Twin(graphics, files, walksAll: false);
        using var walked = new Twin(graphics, files, walksAll: true);
        var (compared, near, moved, parts) = (0, 0L, 0, 0);
        string? apart = null;
        for (var frame = 0; frame < Frames && apart is null; frame++)
        {
            if (listed.Next() != walked.Next()) throw new InvalidOperationException("the two worlds took different ways");
            if (!listed.Followed) continue;
            var (one, other) = (listed.Fields, walked.Fields);
            apart = Apart(one, other, listed.Renderer.Scene.Count) is { } what ? $"{what} in frame {frame}" : WrongJob(one, listed.Renderer.Scene.Count);
            compared++;
            near += one.JobInstances.Length;
            moved += one.MovedLow.X <= one.MovedHigh.X ? 1 : 0;
            parts = Math.Max(parts, one.Glows.Parts.Count);
        }
        check(apart is null && near > 0 && moved > compared / 2 && parts > 0,
            $"{graphics.Device.Backend}, the field told what changed is as one whose every instance is looked at ({compared} frames, {near} things near bricks, {parts} glowing parts{(apart is null ? "" : $": {apart} otherwise")})");
    }

    private static string? Apart(DistanceFields3D one, DistanceFields3D other, int count)
    {
        if (!one.Jobs.SequenceEqual(other.Jobs)) return "the bricks composed are";
        if (!one.JobInstances.SequenceEqual(other.JobInstances)) return "what is near the bricks is";
        if (!one.LeftOut.SequenceEqual(other.LeftOut)) return "what is left out is";
        if (one.MovedLow != other.MovedLow || one.MovedHigh != other.MovedHigh) return "the box round what moved is";
        if (one.Following != other.Following || one.Waiting != other.Waiting) return "how many bricks wait is";
        if (!one.Glows.Parts.Items.SequenceEqual(other.Glows.Parts.Items)) return "what glows is";
        if (one.Glows.RelitLow != other.Glows.RelitLow || one.Glows.RelitHigh != other.Glows.RelitHigh) return "the box round what is relit is";
        for (var slot = 0; slot < count; slot++)
            if (one.Takes(slot) != other.Takes(slot) || one.Takes(slot) && (one.KeptBox(slot) != other.KeptBox(slot) || !one.Instances[slot].Equals(other.Instances[slot])))
                return $"slot {slot} is";
        return null;
    }

    /// <summary>A brick whose list is not each instance whose box, its band round it, reaches it, in order.</summary>
    private static string? WrongJob(DistanceFields3D fields, int count)
    {
        foreach (var job in fields.Jobs)
        {
            var voxel = fields.VoxelOf((int)job.Cascade);
            var (side, band) = (voxel * DistanceFields3D.Brick, new Vector3(voxel * DistanceFields3D.Band));
            var brick = new Vector3(job.BrickX, job.BrickY, job.BrickZ);
            var at = (int)job.First;
            for (var slot = 0; slot < count; slot++)
            {
                if (!fields.Takes(slot)) continue;
                var (low, high) = fields.KeptBox(slot);
                if (Vector3.GreaterThanAny(Floor((low - band) / side), brick) || Vector3.LessThanAny(Floor((high + band) / side), brick)) continue;
                if (at >= job.First + job.Count || fields.JobInstances[at++] != slot) return $"slot {slot} in the list of a brick of cascade {job.Cascade} is";
            }
            if (at != job.First + job.Count) return $"the length of the list of a brick of cascade {job.Cascade} is";
        }
        return null;
        static Vector3 Floor(Vector3 value) => new(MathF.Floor(value.X), MathF.Floor(value.Y), MathF.Floor(value.Z));
    }

    /// <summary>One of the two worlds: both change by the same random numbers.</summary>
    private sealed class Twin : IDisposable
    {
        private readonly Stage _stage;
        private readonly GameWorld _elsewhere = new();
        private readonly Random _random = new(Seed);
        private readonly List<Entity> _things = [], _parents = [];
        private readonly List<(Entity Entity, Vector3 Step, int Left)> _drifting = [];
        private readonly Handle<Mesh3D>[] _meshes;
        private readonly Handle<Material>[] _materials;
        private readonly Handle<Mesh3D> _bending;
        private Vector3 _eye = new(0, 2, 5);
        private int _made;

        public Twin(GraphicsDevice graphics, GameFiles files, bool walksAll)
        {
            _stage = new Stage(graphics, files, GeometryPath3D.Compute);
            Fields = new DistanceFields3D(graphics.Device, new ShaderLibrary3D(graphics.Device)) { WalksAll = walksAll, HoldMade = true };
            _materials = [.. Enumerable.Range(0, 6).Select(at => _stage.Resources.Add($"material {at}", new Material { Color = Vector4.One, Emission = at < 2 ? new Vector3(at + 1) : Vector3.Zero }))];
            _meshes = [_stage.Mesh("box", Mesh3D.Box(Vector3.One, _materials[3])), _stage.Mesh("ball", Mesh3D.Sphere(0.5f, 8, 6, _materials[4])), _stage.Mesh("lamp", Mesh3D.Box(new Vector3(0.3f), _materials[0]))];
            var box = Mesh3D.Box(Vector3.One);
            _bending = _stage.Mesh("bending", new Mesh3D(box.Positions, box.Normals, box.Uvs, box.Indices, box.Surfaces)
            {
                Joints = new ushort[box.VertexCount * 4], Weights = [.. Enumerable.Repeat(Vector4.UnitX, box.VertexCount)],
            });
            for (var at = 0; at < Parents; at++) _parents.Add(_stage.World.Spawn(Transform3D.At(Place())));
            for (var at = 0; at < Things; at++) Come();
            for (var at = 0; at < 3; at++) _elsewhere.Spawn(Transform3D.At(at, 0, 0), MeshInstance3D.Of(_meshes[at]));
        }

        public DistanceFields3D Fields { get; }
        public SceneRenderer3D Renderer => _stage.Renderer;
        public bool Followed { get; private set; }

        private Vector3 Place() => new((_random.NextSingle() - 0.5f) * Reach * 2, _random.NextSingle() * 4, (_random.NextSingle() - 0.5f) * Reach * 2);

        private Entity Any() => _things[_random.Next(_things.Count)];

        private void Come()
        {
            var bends = _random.Next(12) == 0;
            var thing = _stage.World.Spawn(Transform3D.At(Place()) with { Scale = new Vector3(0.3f + _random.NextSingle()) }, MeshInstance3D.Of(bends ? _bending : _meshes[_random.Next(_meshes.Length)]));
            if (_random.Next(3) == 0) thing.SetParent(_parents[_random.Next(Parents)]);
            if (bends) _stage.Deformations.Bones(thing.Id, 1)[0] = Matrix4x4.Identity;
            _things.Add(thing);
        }

        /// <summary>A frame gone on by; a number that tells which way it took.</summary>
        public int Next()
        {
            for (var change = _random.Next(ChangesAFrame); change >= 0; change--) Change();
            for (var at = _drifting.Count - 1; at >= 0; at--)
            {
                var (entity, step, left) = _drifting[at];
                if (entity.IsAlive) entity.Get<Transform3D>().Value.Position += step;
                if (left == 0 || !entity.IsAlive) _drifting.RemoveAt(at);
                else _drifting[at] = (entity, step, left - 1);
            }
            if (_random.Next(5) == 0) _eye += (Place() - Place()) * 0.05f;
            var elsewhere = _random.Next(OtherWorldOneIn) == 0;
            Renderer.Scene.Gather(elsewhere ? _elsewhere : _stage.World, 1);
            Followed = _random.Next(SkipsOneIn) != 0;
            var takes = _random.Next(TakesFieldsOneIn) == 0;
            if (takes) SpinWait.SpinUntil(() => Fields.BeingMade == 0);
            Fields.HoldMade = !takes;
            if (Followed) Fields.Update(Renderer.Scene, Renderer.Pool, Renderer.Materials, _eye, Voxel);
            return _random.Next();
        }

        private void Change()
        {
            var thing = Any();
            ref var place = ref thing.Get<Transform3D>().Value;
            ref var mesh = ref thing.Get<MeshInstance3D>().Value;
            switch (_random.Next(15))
            {
                case 0: place.Position = Place(); break;
                case 1: place.Rotation = Quaternion.CreateFromYawPitchRoll(_random.NextSingle() * MathF.Tau, _random.NextSingle(), 0); break;
                case 2 or 3 or 4: _drifting.Add((thing, new Vector3(_random.NextSingle(), _random.NextSingle(), 0) * Drift, _random.Next(40))); break;
                case 5: mesh.Visible = !mesh.Visible; break;
                case 6: mesh.GiMode = mesh.GiMode == GiMode3D.Off ? GiMode3D.Static : GiMode3D.Off; break;
                case 7: mesh.Mesh = _meshes[_random.Next(_meshes.Length)]; break;
                case 8:
                    if (thing.Has<Material3D>()) thing.Remove<Material3D>();
                    else thing.Add(new Material3D { Material = _materials[_random.Next(_materials.Length)] });
                    break;
                case 9: thing.Enabled = !thing.Enabled; break;
                case 10:
                    _things.Remove(thing);
                    thing.Despawn();
                    Come();
                    break;
                case 11: _parents[_random.Next(Parents)].Get<Transform3D>().Value.Position += new Vector3(_random.NextSingle() * 0.2f, 0, 0); break;
                case 12: _meshes[_random.Next(2)] = _stage.Mesh($"made {_made++}", Mesh3D.Box(new Vector3(0.4f + _random.NextSingle()), _materials[_random.Next(_materials.Length)])); break;
                case 13:
                    var material = _stage.Resources.Get(_materials[_random.Next(_materials.Length)])!;
                    if (_random.Next(3) == 0) material.DoubleSided = !material.DoubleSided;
                    else if (_random.Next(2) == 0) material.Emission = material.Emission == Vector3.Zero ? new Vector3(2) : Vector3.Zero;
                    break;
                case 14:
                    if (mesh.Mesh == _bending) _stage.Deformations.Bones(thing.Id, 1)[0] = Matrix4x4.CreateTranslation(0, _random.NextSingle(), 0);
                    break;
            }
        }

        public void Dispose()
        {
            Fields.Dispose();
            _elsewhere.Dispose();
            _stage.Dispose();
        }
    }
}
