// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Files;
using Fluxion.Core.Resources;
using Fluxion.Core.Scripting;
using Fluxion.Core.Spatial;
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Plugins.Navigation;

/// <summary>Agents finding their way across a world's navigation regions.
///
/// The regions that have a mesh are one map, each mesh where its region is now (a region moved carries its floor with
/// it), joined where their edges meet, within <see cref="Settings"/>' edge margin, and by every
/// <see cref="NavigationLink3D"/>: a jump, a drop, a ladder. A way is A* from polygon to polygon across all of it,
/// pulled tight through the doorways, its corners on the floor. The map is made again when a region, its mesh or where
/// it is changes, or a link does.
///
/// A <see cref="NavigationAgent3D"/>'s way is found when it is asked where to go next (<see cref="NextPathPosition"/>)
/// and found again when its target moves, it strays further than its path max distance from it, an obstacle that
/// affects ways has moved, or the map has changed under it. One that ended short of its target is tried again whenever the
/// map changes: a region come, a link opened. Corners nearer than its path desired distance are passed, a link's start with
/// <see cref="NavigationAgent3D.LinkReached"/>; within its target desired distance of the end it has finished.
/// Distances are on the ground: an agent's middle is above the floor its way is on.
///
/// An agent with avoidance gives the velocity it wants to <see cref="SetVelocity"/>; at the end of each fixed step each
/// is given the nearest velocity that keeps out of the others' way, and out of the way of each
/// <see cref="NavigationObstacle3D"/>, which does not turn for it, in <see cref="NavigationAgent3D.VelocityComputed"/>,
/// before the physics step.</summary>
public sealed partial class NavigationWorld3D : WorldModule, IScriptCurrent<NavigationWorld3D>
{
    internal const float UsualRefindSeconds = 0.5f, UsualObstacleMoveDistance = 0.25f;
    private const float TargetMoved = 1e-4f;
    private const float SameLink = 0.05f;
    private const float Still = 1e-4f;

    private sealed class AgentState(EntityId entity)
    {
        public readonly EntityId Entity = entity;
        /// <summary>Its way, in the world, from where it was when found, and what each corner is.</summary>
        public readonly List<Vector3> Path = [];
        public readonly List<PathMark> Marks = [];
        /// <summary>The corner it is heading for.</summary>
        public int Next;
        /// <summary>The target the way was found for.</summary>
        public Vector3 Target;
        public bool Found, Partial, ReachedSaid, FinishedSaid;
        /// <summary>The obstacles' moves its way was found with, and when.</summary>
        public uint MovesSeen;
        /// <summary>The map its way was found on, or found to be good on since.</summary>
        public uint MapSeen;
        public double FoundAt;
        /// <summary>The link it was told it is at, until it is past its end: said once however often its way is found
        /// again on the way.</summary>
        public (Vector3 Start, Vector3 End)? Crossing;
        /// <summary>What it wants this step, and what it last moved with.</summary>
        public Vector3? Wanted;
        public Vector3 Velocity;
        /// <summary>Where it is in this step's crowd, or -1.</summary>
        public int CrowdIndex = -1;
    }

    /// <summary>Where an obstacle was at the last step, and where ways were last found round.</summary>
    private record struct ObstacleState(Vector3 Last, Vector3 FoundAt);

    private readonly record struct RegionKey(EntityId Entity, NavigationMesh Mesh, Matrix4x4 ToWorld);

    private readonly record struct LinkKey(EntityId Entity, NavigationJump Jump, float SearchRadius);

    private readonly Dictionary<EntityId, AgentState> _agents = [];
    private readonly List<AgentState> _agentOrder = [];
    private readonly Dictionary<EntityId, ObstacleState> _obstacles = [];
    private readonly List<EntityId> _gone = [];
    /// <summary>Counts up each time an obstacle that affects ways has moved far enough for the ways round it to be found
    /// again.</summary>
    private uint _obstacleMoves;
    private readonly List<Vector3> _asked = [];
    private readonly NavigationPath _scratch = new();
    // The map, and what it was made from.
    private NavigationMap? _map;
    private NavigationMapSettings _madeWith;
    private List<RegionKey> _regions = [], _regionsNow = [];
    private List<LinkKey> _links = [], _linksNow = [];
    private readonly List<NavigationMapPart> _parts = [];
    private readonly List<NavigationJump> _jumps = [];
    private NavigationBlocker[] _blockers = [];
    private int _blockerCount;
    // The crowd of a step's avoidance.
    private readonly AvoidanceSolver _solver = new();
    private AvoidanceAgent[] _crowd = [];
    private Vector2[] _safe = [];

    private Ecs.World _entities = null!;
    private Transforms3D _transforms = null!;
    private ushort _agentId, _obstacleId, _regionId;

    static NavigationWorld3D IScriptCurrent<NavigationWorld3D>.Current => ApiCall.Current<GameWorld>().ModuleOrAdd<NavigationWorld3D>();

    /// <summary>How the map is made: how far apart two regions' edges may be and still meet, and how far from a mesh a
    /// link's ends may be.</summary>
    public NavigationMapSettings Settings { get; set; } = new();

    /// <summary>How often an agent's way is found again while obstacles that affect ways move, though none stands on
    /// it.</summary>
    public float RefindSeconds { get; set; } = UsualRefindSeconds;
    /// <summary>How far an obstacle that affects ways moves before the ways round it are found again.</summary>
    public float ObstacleMoveDistance { get; set; } = UsualObstacleMoveDistance;
    /// <summary>How many sides round colliders are baked with: see <see cref="NavigationBakeInput.RoundSides"/>.</summary>
    public int RoundSides { get => _input.RoundSides; set => _input.RoundSides = value; }

    /// <summary>What the regions' meshes are loaded and kept through, and where a bake is written: given by the
    /// navigation plugin's service as the world is made, the game's own; an editor gives files that write the
    /// project.</summary>
    public ResourceManager? Resources { get; set; }
    public GameFiles? Files { get; set; }

    protected override void Initialize()
    {
        _entities = World.Entities;
        _transforms = World.ModuleOrAdd<Transforms3D>();
        _agentId = _entities.Id<NavigationAgent3D>();
        _obstacleId = _entities.Id<NavigationObstacle3D>();
        _regionId = _entities.Id<NavigationRegion3D>();
    }

    /// <summary>Forgets every agent, obstacle and the map: a world emptied.</summary>
    public void Clear()
    {
        _agents.Clear();
        _agentOrder.Clear();
        _obstacles.Clear();
        _map = null;
        _regions.Clear();
        _links.Clear();
    }

    /// <summary>Forgets the agents and obstacles whose entities are gone, or no longer are what they were.</summary>
    public void ForgetDead()
    {
        for (var index = _agentOrder.Count - 1; index >= 0; index--)
        {
            var entity = _agentOrder[index].Entity;
            if (_entities.IsAlive(entity) && _entities.Has<NavigationAgent3D>(entity)) continue;
            _agents.Remove(entity);
            _agentOrder.RemoveAt(index);
        }
        _gone.Clear();
        foreach (var entity in _obstacles.Keys)
            if (!_entities.IsAlive(entity) || !_entities.Has<NavigationObstacle3D>(entity)) _gone.Add(entity);
        foreach (var entity in _gone) _obstacles.Remove(entity);
    }

    // ---- The map ---------------------------------------------------------------------------------

    private Vector3 WorldPosition(EntityId entity) => _transforms.TryWorldTransform(entity, out var placed) ? placed.Position : Vector3.Zero;

    private bool TryWorldPosition(EntityId entity, out Vector3 position)
    {
        var found = _transforms.TryWorldTransform(entity, out var placed);
        position = placed.Position;
        return found;
    }

    /// <summary>A region's mesh, if it has one with floor.</summary>
    public NavigationMesh? MeshOf(in NavigationRegion3D region) =>
        Resources?.Get(region.NavigationMesh) is { Polygons.Length: > 0 } mesh ? mesh : null;

    /// <summary>The map as the regions and links are now, made again if they changed; none with no region that has a
    /// mesh.</summary>
    public NavigationMap? Map
    {
        get
        {
            _regionsNow.Clear();
            foreach (var chunk in _entities.Query<NavigationRegion3D>())
            {
                var regions = chunk.Column<NavigationRegion3D>(0);
                var entities = chunk.Entities;
                for (var row = 0; row < regions.Length; row++)
                {
                    if (MeshOf(regions[row]) is not { } mesh) continue;
                    var placed = _transforms.TryWorldTransform(entities[row], out var at) ? at : new Transform3D();
                    _regionsNow.Add(new RegionKey(entities[row], mesh, placed.Matrix));
                }
            }
            _linksNow.Clear();
            foreach (var chunk in _entities.Query<Transform3D, NavigationLink3D>())
            {
                var links = chunk.Column<NavigationLink3D>(1);
                var entities = chunk.Entities;
                for (var row = 0; row < links.Length; row++)
                {
                    if (!_transforms.TryWorldTransform(entities[row], out var placed)) continue;
                    ref readonly var link = ref links[row];
                    var matrix = placed.Matrix;
                    var jump = new NavigationJump(Vector3.Transform(link.StartPosition, matrix), Vector3.Transform(link.EndPosition, matrix),
                                                  link.Bidirectional, link.TravelCost, link.EnterCost, (uint)_linksNow.Count);
                    _linksNow.Add(new LinkKey(entities[row], jump, link.SearchRadius));
                }
            }
            var same = _map is not null && _madeWith == Settings && CollectionsMarshal.AsSpan(_regionsNow).SequenceEqual(CollectionsMarshal.AsSpan(_regions))
                       && CollectionsMarshal.AsSpan(_linksNow).SequenceEqual(CollectionsMarshal.AsSpan(_links));
            if (same || (_regionsNow.Count == 0 && _regions.Count == 0 && _map is null)) return _map;
            (_regions, _regionsNow) = (_regionsNow, _regions);
            (_links, _linksNow) = (_linksNow, _links);
            NoteChanges(_regionsNow, _linksNow, everywhere: _map is not null && _madeWith != Settings);
            _madeWith = Settings;
            _map = null;
            if (_regions.Count == 0) return null;
            _parts.Clear();
            foreach (var region in _regions)
            {
                if (!Matrix4x4.Invert(region.ToWorld, out var toLocal)) continue;
                _parts.Add(new NavigationMapPart(region.Mesh, region.ToWorld, toLocal));
            }
            if (_parts.Count == 0) return null;
            _jumps.Clear();
            var settings = Settings;
            foreach (var link in _links)
            {
                _jumps.Add(link.Jump);
                // A link's own reach for its ends.
                settings = settings with { JumpSearch = MathF.Max(settings.JumpSearch, link.SearchRadius) };
            }
            _map = new NavigationMap(CollectionsMarshal.AsSpan(_parts), CollectionsMarshal.AsSpan(_jumps), settings);
            return _map;
        }
    }

    /// <summary>What stands in the way of a way now: the obstacles that affect ways.</summary>
    private ReadOnlyMemory<NavigationBlocker> Blockers()
    {
        _blockerCount = 0;
        foreach (var chunk in _entities.Query<Transform3D, NavigationObstacle3D>())
        {
            var obstacles = chunk.Column<NavigationObstacle3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < obstacles.Length; row++)
            {
                ref readonly var obstacle = ref obstacles[row];
                if (!obstacle.AffectPaths || !TryWorldPosition(entities[row], out var at)) continue;
                if (_blockerCount == _blockers.Length) Array.Resize(ref _blockers, Math.Max(_blockerCount * 2, 4));
                _blockers[_blockerCount++] = new NavigationBlocker(at, obstacle.Radius, obstacle.Height);
            }
        }
        return new ReadOnlyMemory<NavigationBlocker>(_blockers, 0, _blockerCount);
    }

    /// <summary>The point of the map nearest <paramref name="point"/>; the point itself with no map.</summary>
    [ScriptApi, GraphNode("Nearest place one can walk", "Finding the way", Icon = "gps", Words = "closest point navigation")]
    public Vector3 ClosestPoint(Vector3 point) => Map?.ClosestPoint(point) is { } near ? near.Point : point;

    /// <summary>The way from <paramref name="from"/> to <paramref name="to"/> into the scratch path: whether it gets all
    /// the way.</summary>
    private bool Way(Vector3 from, Vector3 to, float clearance)
    {
        _scratch.Clear();
        if (Map is not { } map) return false;
        map.FindPath(from, to, _scratch, new NavigationQuery(Blockers(), clearance));
        return !_scratch.Partial && _scratch.Points.Count > 0;
    }

    /// <summary>The way from <paramref name="from"/> to <paramref name="to"/>, its corners from the start to the end, on
    /// the region nearest the start: good until the next call. Empty with no region.</summary>
    public ReadOnlySpan<Vector3> FindPath(Vector3 from, Vector3 to)
    {
        Way(from, to, 0);
        _asked.Clear();
        _asked.AddRange(_scratch.Points);
        return CollectionsMarshal.AsSpan(_asked);
    }

    /// <summary>Finds the way from <paramref name="from"/> to <paramref name="to"/>: how many corners it has, each told
    /// by <see cref="FoundPathPoint"/> until the next.</summary>
    [ScriptApi, GraphNode("Find a way between two places", "Finding the way", Icon = "gps", Words = "path corners count")]
    public int FindPathPoints(Vector3 from, Vector3 to) => FindPath(from, to).Length;

    /// <summary>A corner of the way <see cref="FindPathPoints"/> found last, from the start.</summary>
    [ScriptApi, GraphNode("Corner of the found way", "Finding the way", Icon = "gps", Words = "path point")]
    public Vector3 FoundPathPoint(int index) => (uint)index < (uint)_asked.Count ? _asked[index] : Vector3.Zero;

    // ---- Agents ----------------------------------------------------------------------------------

    private static float Ground(Vector3 first, Vector3 second)
    {
        var acrossX = first.X - second.X;
        var acrossZ = first.Z - second.Z;
        return MathF.Sqrt(acrossX * acrossX + acrossZ * acrossZ);
    }

    /// <summary>How far <paramref name="point"/> is on the ground from the leg between two corners.</summary>
    private static float OffLeg(Vector3 point, Vector3 start, Vector3 end)
    {
        var along = new Vector2(end.X - start.X, end.Z - start.Z);
        var toward = new Vector2(point.X - start.X, point.Z - start.Z);
        var length = along.LengthSquared();
        var share = length > 0 ? Math.Clamp(Vector2.Dot(toward, along) / length, 0, 1) : 0;
        return (toward - along * share).Length();
    }

    private AgentState StateOf(EntityId entity)
    {
        ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(_agents, entity, out var known);
        if (known) return state!;
        state = new AgentState(entity);
        _agentOrder.Add(state);
        return state;
    }

    private ref NavigationAgent3D AgentOf(EntityId entity)
    {
        ref var agent = ref _entities.Find<NavigationAgent3D>(entity, _agentId);
        if (Unsafe.IsNullRef(ref agent)) throw new ArgumentException($"{entity} is no navigation agent", nameof(entity));
        return ref agent;
    }

    /// <summary>The way found again for the agent where it is now.</summary>
    private void Refind(EntityId entity, ref NavigationAgent3D agent, AgentState state, Vector3 at)
    {
        var whole = Way(at, agent.TargetPosition, agent.Radius);
        state.Path.Clear();
        state.Marks.Clear();
        state.Path.AddRange(_scratch.Points);
        state.Marks.AddRange(_scratch.Marks);
        // A target off the floor is led to as near as the floor goes, which a floor come there may better.
        state.Partial = !whole || state.Path.Count > 0 && Ground(state.Path[^1], agent.TargetPosition) > agent.TargetDesiredDistance;
        state.Target = agent.TargetPosition;
        state.Found = true;
        state.MovesSeen = _obstacleMoves;
        state.MapSeen = _mapVersion;
        state.FoundAt = World.Time.Elapsed;
        state.Next = Math.Min(1, state.Path.Count);
        state.ReachedSaid = false;
        state.FinishedSaid = false;
        agent.Reached = false;
        agent.Finished = state.Path.Count == 0;
        World.Messages.Send(entity, new NavigationAgent3D.PathChanged());
    }

    /// <summary>Where the agent on <paramref name="entity"/> should head next: the next corner of its way, or where it
    /// is once it has finished.</summary>
    public Vector3 NextPathPosition(EntityId entity)
    {
        ref var agent = ref AgentOf(entity);
        if (!TryWorldPosition(entity, out var at)) throw new ArgumentException($"{entity} has no 3D transform", nameof(entity));
        LookAtMap();
        var state = StateOf(entity);
        var stale = !state.Found || Vector3.Distance(state.Target, agent.TargetPosition) > TargetMoved;
        if (!stale && state.Next > 0 && state.Next < state.Path.Count && !agent.Finished)
            stale = OffLeg(at, state.Path[state.Next - 1], state.Path[state.Next]) > agent.MaxPathDistance;
        // An obstacle that affects ways has moved: found again at once where one stands on what is left of the way,
        // and now and then otherwise, for a shorter way where one has gone.
        if (!stale && state.MovesSeen != _obstacleMoves)
            stale = World.Time.Elapsed - state.FoundAt > RefindSeconds || Blocks(state, at, agent.Radius);
        // The floor under what is left of it has changed, or a way that ended short may go on now.
        if (!stale && ChangedUnder(state, at, agent.Radius)) stale = TakeRefind();
        if (stale) Refind(entity, ref agent, state, at);
        var path = CollectionsMarshal.AsSpan(state.Path);
        if (path.IsEmpty) return Finish(entity, ref agent, state, at);
        while (state.Next < path.Length - 1 && Ground(at, path[state.Next]) <= agent.PathDesiredDistance)
        {
            var mark = state.Marks[state.Next];
            // At a link's start: what walks the way makes the jump.
            if (mark.Kind == PathMarkKind.LinkStart)
            {
                var link = (Start: path[state.Next], End: path[state.Next + 1]);
                var said = state.Crossing is { } crossing && Vector3.Distance(crossing.Start, link.Start) < SameLink
                           && Vector3.Distance(crossing.End, link.End) < SameLink;
                if (!said) World.Messages.Send(entity, new NavigationAgent3D.LinkReached(link.Start, link.End));
                state.Crossing = link;
            }
            if (mark.Kind == PathMarkKind.LinkEnd) state.Crossing = null;
            state.Next++;
        }
        var last = path[^1];
        if (state.Next >= path.Length - 1 && Ground(at, last) <= agent.TargetDesiredDistance) return Finish(entity, ref agent, state, at);
        return path[Math.Min(state.Next, path.Length - 1)];
    }

    /// <summary>Whether an obstacle that affects ways stands on what is left of the agent's way.</summary>
    private bool Blocks(AgentState state, Vector3 at, float clearance)
    {
        var path = CollectionsMarshal.AsSpan(state.Path);
        if (state.Next >= path.Length) return false;
        foreach (var blocker in Blockers().Span)
        {
            var from = at;
            foreach (var to in path[state.Next..])
            {
                if (OffLeg(blocker.Center, from, to) < blocker.Radius + clearance) return true;
                from = to;
            }
        }
        return false;
    }

    private Vector3 Finish(EntityId entity, ref NavigationAgent3D agent, AgentState state, Vector3 at)
    {
        var reached = Ground(at, agent.TargetPosition) <= agent.TargetDesiredDistance;
        agent.Finished = true;
        if (reached) agent.Reached = true;
        if (reached && !state.ReachedSaid)
        {
            state.ReachedSaid = true;
            World.Messages.Send(entity, new NavigationAgent3D.TargetReached());
        }
        if (!state.FinishedSaid)
        {
            state.FinishedSaid = true;
            World.Messages.Send(entity, new NavigationAgent3D.NavigationFinished());
        }
        return at;
    }

    /// <summary>Whether the agent has stopped: there, or as near as its way goes. One whose target has moved since it
    /// was last asked has not, nor has one that ended short while the map has changed since: it may get on now.</summary>
    public bool IsFinished(EntityId entity)
    {
        ref var agent = ref _entities.Find<NavigationAgent3D>(entity, _agentId);
        if (Unsafe.IsNullRef(ref agent)) return true;
        if (!_agents.TryGetValue(entity, out var state)) return false;
        if (!state.Found || Vector3.Distance(state.Target, agent.TargetPosition) > TargetMoved) return false;
        LookAtMap();
        if (state.Partial && state.MapSeen != _mapVersion) return false;
        return agent.Finished;
    }

    /// <summary>Whether the agent got to its target.</summary>
    public bool IsTargetReached(EntityId entity) => IsFinished(entity) && _entities.Find<NavigationAgent3D>(entity, _agentId).Reached;

    /// <summary>How far the agent is from its target, straight.</summary>
    public float DistanceToTarget(EntityId entity)
    {
        ref var agent = ref _entities.Find<NavigationAgent3D>(entity, _agentId);
        if (Unsafe.IsNullRef(ref agent) || !TryWorldPosition(entity, out var at)) return 0;
        return Vector3.Distance(agent.TargetPosition, at);
    }

    /// <summary>The agent's way as it was found, its corners from where it was then.</summary>
    public ReadOnlySpan<Vector3> PathOf(EntityId entity) =>
        _agents.TryGetValue(entity, out var state) ? CollectionsMarshal.AsSpan(state.Path) : [];

    /// <summary>The agent wants to go at <paramref name="velocity"/>: what keeps it out of the others' way comes back in
    /// <see cref="NavigationAgent3D.VelocityComputed"/> at the end of this fixed step, the same velocity when it has no
    /// avoidance.</summary>
    public void SetVelocity(EntityId entity, Vector3 velocity)
    {
        AgentOf(entity);
        StateOf(entity).Wanted = velocity;
    }

    /// <summary>Each obstacle's velocity from where it was a step before; an obstacle that affects ways and has moved far
    /// enough has the ways round it found again.</summary>
    private void TrackObstacles(float seconds)
    {
        foreach (var chunk in _entities.Query<Transform3D, NavigationObstacle3D>())
        {
            var obstacles = chunk.Column<NavigationObstacle3D>(1);
            var entities = chunk.Entities;
            for (var row = 0; row < obstacles.Length; row++)
            {
                if (!TryWorldPosition(entities[row], out var at)) continue;
                ref var obstacle = ref obstacles[row];
                ref var held = ref CollectionsMarshal.GetValueRefOrAddDefault(_obstacles, entities[row], out var known);
                if (!known)
                {
                    held = new ObstacleState(at, at);
                    if (obstacle.AffectPaths) _obstacleMoves++;
                    continue;
                }
                obstacle.Velocity = seconds > 0 ? (at - held.Last) / seconds : Vector3.Zero;
                held.Last = at;
                if (!obstacle.AffectPaths || Vector3.Distance(at, held.FoundAt) <= ObstacleMoveDistance) continue;
                held.FoundAt = at;
                _obstacleMoves++;
            }
        }
    }

    /// <summary>Each agent that said what velocity it wants is told what it gets: the nearest that keeps out of the way
    /// of the other agents with avoidance and of the obstacles, or the same where it has none.</summary>
    public void Avoid(float seconds)
    {
        ForgetDead();
        TrackObstacles(seconds);
        var count = 0;
        foreach (var state in _agentOrder)
        {
            state.CrowdIndex = -1;
            ref var agent = ref _entities.Find<NavigationAgent3D>(state.Entity, _agentId);
            if (Unsafe.IsNullRef(ref agent) || !agent.AvoidanceEnabled || !TryWorldPosition(state.Entity, out var at)) continue;
            var wanted = state.Wanted ?? Vector3.Zero;
            Room(count + 1);
            state.CrowdIndex = count;
            _crowd[count++] = new AvoidanceAgent(new Vector2(at.X, at.Z), new Vector2(state.Velocity.X, state.Velocity.Z), new Vector2(wanted.X, wanted.Z),
                                                 agent.Radius, agent.MaxSpeed, agent.NeighborDistance, (int)agent.MaxNeighbors, agent.TimeHorizon);
        }
        // The obstacles, which keep on as they go.
        if (count > 0)
            foreach (var chunk in _entities.Query<Transform3D, NavigationObstacle3D>())
            {
                var obstacles = chunk.Column<NavigationObstacle3D>(1);
                var entities = chunk.Entities;
                for (var row = 0; row < obstacles.Length; row++)
                {
                    ref readonly var obstacle = ref obstacles[row];
                    if (!obstacle.AvoidanceEnabled || !TryWorldPosition(entities[row], out var at)) continue;
                    var going = new Vector2(obstacle.Velocity.X, obstacle.Velocity.Z);
                    Room(count + 1);
                    _crowd[count++] = new AvoidanceAgent(new Vector2(at.X, at.Z), going, going, obstacle.Radius, obstacle.Velocity.Length(), Avoids: false);
                }
            }
        _solver.Solve(_crowd.AsSpan(0, count), seconds, _safe.AsSpan(0, count));
        foreach (var state in _agentOrder)
        {
            if (state.Wanted is not { } wanted)
            {
                if (state.CrowdIndex >= 0) state.Velocity = new Vector3(_safe[state.CrowdIndex].X, 0, _safe[state.CrowdIndex].Y);
                continue;
            }
            state.Wanted = null;
            var velocity = state.CrowdIndex >= 0 ? new Vector3(_safe[state.CrowdIndex].X, wanted.Y, _safe[state.CrowdIndex].Y) : wanted;
            state.Velocity = velocity;
            World.Messages.Send(state.Entity, new NavigationAgent3D.VelocityComputed(velocity));
        }
    }

    private void Room(int count)
    {
        if (count <= _crowd.Length) return;
        var size = Math.Max(count, _crowd.Length * 2);
        Array.Resize(ref _crowd, size);
        Array.Resize(ref _safe, size);
    }
}
