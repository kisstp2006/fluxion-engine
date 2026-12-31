// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Spatial;
using Fluxion.Renderer2D;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Id;

namespace Fluxion.Plugins.Timeline;

/// <summary>Writes the things' movement down at the end of each frame, when all that moves them has done so. It is in a world only meanwhile.</summary>
[RunIn(Phase.Ui, Band = SystemBand.EngineLast)]
internal sealed class WriteMovement(IReadOnlyList<MovedThing> things) : GameSystem
{
    private double _begun, _begunStep;

    public IReadOnlyList<MovedThing> Things => things;
    /// <summary>The seconds of each frame since the first.</summary>
    public List<float> Times { get; } = [];
    /// <summary>Those of the last fixed step before each frame, since the one before the first: when what moves in the steps was where it is then.</summary>
    public List<float> Steps { get; } = [];
    public double Seconds => Times is [.., var last] ? last : 0;
    /// <summary>How many there are of all things together.</summary>
    public long Numbers { get; private set; }

    protected override void Update()
    {
        var (elapsed, step) = (World.Time.Elapsed, World.Time.Elapsed - World.Time.Accumulator);
        if (Times.Count == 0) (_begun, _begunStep) = (elapsed, step);
        var now = (float)(elapsed - _begun);
        // Held or slowed down so far that the time is the same.
        if (Times.Count > 0 && now <= Times[^1]) return;
        Times.Add(now);
        Steps.Add((float)(step - _begunStep));
        Numbers = 0;
        foreach (var thing in things) Numbers += thing.Take(World);
    }
}

/// <summary>Sees how the things stand after each fixed step, so that what moves in the steps alone is known from what moves in the frames.</summary>
[RunIn(Phase.Fixed, Band = SystemBand.EngineLast)]
internal sealed class SeeSteps(IReadOnlyList<MovedThing> things) : GameSystem
{
    protected override void Update()
    {
        foreach (var thing in things) thing.See(World);
    }
}

/// <summary>Numbers of each frame. As long as they are those of the first, only these are kept.</summary>
internal sealed class MovedLine(int width)
{
    private readonly float[] _first = new float[width], _seen = new float[width];
    private int _stoodStill;
    private bool _isSeen, _movesInFrames;

    /// <summary>All frames behind each other; none of what stood still.</summary>
    public List<float> Values { get; } = [];
    public bool HasMoved => Values.Count > 0;
    /// <summary>Whether nothing but the fixed steps moves it, as bodies are: at a frame's end it is where it was at the last step, not where it would be by then.</summary>
    public bool MovesInSteps => HasMoved && !_movesInFrames;

    /// <summary>It is so after a fixed step.</summary>
    public void See(ReadOnlySpan<float> numbers)
    {
        numbers.CopyTo(_seen);
        _isSeen = true;
    }

    /// <summary>It is so at a frame's end.</summary>
    public void Add(ReadOnlySpan<float> numbers)
    {
        _movesInFrames |= _isSeen && !numbers.SequenceEqual(_seen);
        See(numbers);
        if (!HasMoved)
        {
            if (_stoodStill == 0) numbers.CopyTo(_first);
            if (numbers.SequenceEqual(_first))
            {
                _stoodStill++;
                return;
            }
            for (var frame = 0; frame < _stoodStill; frame++) Values.AddRange(_first);
        }
        Values.AddRange(numbers);
    }

    /// <summary>It is as it was in the frame before.</summary>
    public void Repeat()
    {
        Span<float> last = stackalloc float[width];
        if (HasMoved) CollectionsMarshal.AsSpan(Values)[^width..].CopyTo(last);
        else _first.CopyTo(last);
        Add(last);
    }
}

/// <summary>What one thing did.</summary>
internal sealed class MovedThing
{
    private const int NumbersOfPlace = 3, NumbersOfTurn = 4, NumbersOnPlane = 2;
    /// <summary>What hangs from the root of a whole level is not what somebody means.</summary>
    private const int MostBelow = 400;

    private readonly MovedLine _place, _turn, _size;
    /// <summary>None for what has no skeleton.</summary>
    private readonly (string Name, MovedLine Place, MovedLine Turn)[] _bones;

    private MovedThing(Entity entity, bool isFlat, SkeletonPose? pose, int? under, string path)
    {
        (Id, Uuid, Name, IsFlat, Under, Path) = (entity.Id, entity.Uuid, entity.Name ?? "", isFlat, under, path);
        (_place, _turn, _size) = (new(isFlat ? NumbersOnPlane : NumbersOfPlace), new(isFlat ? 1 : NumbersOfTurn), new(isFlat ? NumbersOnPlane : NumbersOfPlace));
        _bones = new (string, MovedLine, MovedLine)[pose?.Skeleton.Bones.Length ?? 0];
        for (var index = 0; index < _bones.Length; index++) _bones[index] = (pose!.Skeleton.Bones[index].Name, new(NumbersOfPlace), new(NumbersOfTurn));
    }

    public EntityId Id { get; }
    public Uuid Uuid { get; }
    public string Name { get; }
    public bool IsFlat { get; }
    /// <summary>The place, among all, of what somebody picked and this hangs from; null for that itself.</summary>
    public int? Under { get; }
    /// <summary>The names on the way down to it from there.</summary>
    public string Path { get; }

    /// <summary>Adds a thing and all below it that is somewhere.</summary>
    public static void AddAll(List<MovedThing> to, GameWorld world, Entity entity)
    {
        var (root, most) = (to.Count, to.Count + MostBelow);
        if (!Add(entity, under: null, "")) return;
        AddBelow(entity, "");

        bool Add(Entity thing, int? under, string path)
        {
            var isFlat = thing.Has<Transform2D>();
            if (!isFlat && !thing.Has<Transform3D>()) return false;
            to.Add(new(thing, isFlat, PoseOf(world, thing.Id), under, path));
            return true;
        }
        void AddBelow(Entity above, string way)
        {
            foreach (var child in above.Children)
            {
                if (to.Count >= most) return;
                var path = way + child.Name;
                Add(child, root, path);
                AddBelow(child, path + "/");
            }
        }
    }

    private static SkeletonPose? PoseOf(GameWorld world, EntityId entity) => world.TryGetModule<SkeletonPoses>(out var poses) ? poses.Of(entity) : null;

    /// <summary>Writes down how it is now, at a frame's end. What is gone stays as it was.</summary>
    /// <returns>How many numbers there are by now.</returns>
    public long Take(GameWorld world)
    {
        Read(world, static (line, numbers) => line.Add(numbers), static line => line.Repeat());
        long count = _place.Values.Count + _turn.Values.Count + _size.Values.Count;
        foreach (var (_, place, turn) in _bones) count += place.Values.Count + turn.Values.Count;
        return count;
    }

    /// <summary>Sees how it is after a fixed step.</summary>
    public void See(GameWorld world) => Read(world, static (line, numbers) => line.See(numbers), static _ => { });

    /// <summary>Says how each line is now, or that what it is of is gone.</summary>
    private void Read(GameWorld world, Action<MovedLine, ReadOnlySpan<float>> isSo, Action<MovedLine> isGone)
    {
        var entity = world.EntityOf(Id);
        if (IsFlat && entity.IsAlive && entity.TryGet<Transform2D>(out var onPlane))
        {
            ref var flat = ref onPlane.Value;
            isSo(_place, [flat.X, flat.Y]);
            isSo(_turn, [flat.Rotation]);
            isSo(_size, [flat.ScaleX, flat.ScaleY]);
        }
        else if (!IsFlat && entity.IsAlive && entity.TryGet<Transform3D>(out var inSpace))
        {
            ref var space = ref inSpace.Value;
            isSo(_place, [space.Position.X, space.Position.Y, space.Position.Z]);
            isSo(_turn, [space.Rotation.X, space.Rotation.Y, space.Rotation.Z, space.Rotation.W]);
            isSo(_size, [space.Scale.X, space.Scale.Y, space.Scale.Z]);
        }
        else
        {
            isGone(_place);
            isGone(_turn);
            isGone(_size);
        }
        if (_bones.Length == 0) return;
        var pose = entity.IsAlive ? PoseOf(world, Id) : null;
        for (var index = 0; index < _bones.Length; index++)
        {
            var (_, place, turn) = _bones[index];
            if (pose is null || index >= pose.Locals.Length)
            {
                isGone(place);
                isGone(turn);
                continue;
            }
            ref readonly var bone = ref pose.Locals[index];
            isSo(place, [bone.Translation.X, bone.Translation.Y, bone.Translation.Z]);
            isSo(turn, [bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W]);
        }
    }

    /// <summary>All that was written down: of which bone, or of the thing itself, and what.</summary>
    public IEnumerable<(string? Bone, string What, MovedLine Line)> Lines()
    {
        yield return (null, "place", _place);
        yield return (null, "turn", _turn);
        yield return (null, "size", _size);
        foreach (var (name, place, turn) in _bones)
        {
            yield return (name, "place", place);
            yield return (name, "turn", turn);
        }
    }
}
