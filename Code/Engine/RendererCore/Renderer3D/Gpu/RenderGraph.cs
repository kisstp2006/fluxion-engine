// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Diagnostics;
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>A buffer or texture of a <see cref="RenderGraph"/>, by its place among the graph's resources.</summary>
public readonly record struct GraphResource(int Index)
{
    public bool IsNone => Index < 0;
    public static GraphResource None => new(-1);
}

/// <summary>Where a pass runs: on the queue that draws, or on the compute queue beside it where the device has one.
/// Work for the compute queue touches buffers alone, and nothing the drawing queue writes in the same frame.</summary>
public enum GraphQueue { Graphics, AsyncCompute }

/// <summary>The frame as passes that say what they read and write. <see cref="Compile"/> orders them so each comes
/// after what it needs, gives the short-lived textures their GPU textures (one texture serving several whose lives do
/// not overlap), and splits the frame where the compute queue's work must be done; <see cref="Execute"/> records
/// each pass with the barriers its reads and writes need, as the resources stand after the frame before, and submits
/// the lists. Built once; passes are turned on and off between frames, and nothing is allocated while it runs.</summary>
public sealed class RenderGraph
{
    /// <summary>Read as a vertex, index or indirect buffer or a sampled texture; written; drawn into; or read through a
    /// storage slot, which the RHI keeps writable, so held in storage after the writes before it.</summary>
    private enum Use : byte { Read, Write, Attachment, Bind }

    private enum Kind : byte { Buffer, Texture, Transient }

    private struct Resource
    {
        public string Name;
        public Kind Kind;
        public GpuBuffer Buffer;
        public Texture Texture;
        public TextureDesc Desc;
        /// <summary>Whether shaders write it: only such resources have accesses to move between.</summary>
        public bool Storage;
        public Access Access;
        /// <summary>Written since its last barrier.</summary>
        public bool Dirty;
        public int First, Last, Physical;
    }

    private struct UseOf
    {
        public int Resource;
        public Use Use;
    }

    private sealed class Pass
    {
        public required string Name;
        /// <summary>Its name in the report of a frame's parts (<see cref="PartsOf"/>).</summary>
        public required string Part;
        public required GraphQueue Queue;
        public required Action<CommandList> Record;
        /// <summary>The work of its own it hands to the GPU in place of commands it records (<see cref="AddWorkBetween"/>).</summary>
        public Action? Between;
        public readonly List<UseOf> Uses = [];
        public bool Enabled = true;
        public bool OnComputeQueue;
        public int Order;
    }

    private readonly Device _device;
    private readonly List<Resource> _resources = [];
    private readonly List<Pass> _passes = [];
    private readonly List<Pass> _ordered = [];
    private readonly List<(Texture Texture, TextureDesc Desc, int FreeAfter)> _physical = [];
    /// <summary>Textures no short-lived one has yet, for the next time they are given out.</summary>
    private readonly List<(Texture Texture, TextureDesc Desc)> _spare = [];
    private readonly CommandList _early = new(1024), _late = new(1024), _compute = new(256);
    private int _split;
    private bool _compiled;
    private Fence _lastFrame;
    /// <summary>Whether the frame being run has had work on the compute queue.</summary>
    private bool _computed;
    /// <summary>What the marks of a frame are of. The card tells of a frame when the next ones, with other passes, are already on their way,
    /// so those of the last few frames asked about are kept.</summary>
    private const int FramesOfNames = 4;
    private readonly string[][] _namesOfFrames = [.. Enumerable.Range(0, FramesOfNames).Select(static _ => new string[Fluxion.Rhi.Rhi.MaxTimestamps])];
    private int _framesAskedAbout;
    private bool _isMarked;
    private string[] _profiled => _namesOfFrames[_framesAskedAbout % FramesOfNames];
    private int _profiledFrom, _profiledTo, _passesSkipped;

    public RenderGraph(Device device)
    {
        _device = device;
        HasComputeQueue = (device.Caps.Features & Features.AsyncCompute) != 0;
    }

    /// <summary>Whether the device's compute queue runs beside the one that draws; without it, the compute queue's
    /// passes run on the drawing queue in their place.</summary>
    public bool HasComputeQueue { get; }

    /// <summary>How many GPU textures the short-lived ones were given: fewer than there are of them where some share.</summary>
    public int PhysicalTextureCount => _physical.Count;

    /// <summary>The passes in the order they run.</summary>
    public IEnumerable<string> Order => _ordered.Select(pass => pass.Name);

    /// <summary>The passes turned on for the frame, in the order they run.</summary>
    public IEnumerable<string> Enabled => _ordered.Where(pass => pass.Enabled).Select(pass => pass.Name);

    /// <summary>Whether the passes and their targets are laid out as they are now: false after a pass or a target is
    /// added or a target resized, until <see cref="Compile"/>.</summary>
    public bool Compiled => _compiled;

    /// <summary>The picture whose passes these are, where it is not the main one: the report of a frame's parts names it before each, as every picture has
    /// passes of the same names.</summary>
    public string PartsOf
    {
        get;
        set
        {
            field = value;
            foreach (var pass in _passes) pass.Part = PartOf(pass.Name);
        }
    } = "";

    private string PartOf(string pass) => PartsOf.Length == 0 ? pass : $"{PartsOf}: {pass}";

    /// <summary>A timestamp after each pass on the drawing queue, from mark <paramref name="firstMark"/> on, for
    /// <see cref="PassTimings"/>; none for -1. A frame has marks for so many passes: <paramref name="skipped"/> leaves out
    /// the first of the drawing queue's, so that the later ones are timed in other frames.</summary>
    public void Profile(int firstMark, int skipped = 0) => (_profiledFrom, _profiledTo, _passesSkipped) = (firstMark, firstMark, skipped);

    /// <summary>How many passes a frame times at most.</summary>
    public int MostProfiled => _profiled.Length - _profiledFrom - 1;

    /// <summary>Whether the frame had as many passes as it has marks for, so that there may be more.</summary>
    public bool RanOutOfMarks => _profiledTo == _profiled.Length;

    /// <summary>The marks written since the last time are now asked for (<see cref="Device.TryGetTimings"/>), and those of the next frame are others.</summary>
    public void MarksAskedFor()
    {
        if (_isMarked) _framesAskedAbout++;
        _isMarked = false;
    }

    /// <summary>The frames asked about before are no longer this graph's: another's passes were timed meanwhile.</summary>
    public void ForgetMarks() => (_framesAskedAbout, _isMarked) = (0, false);

    /// <summary>The GPU's time over each pass <paramref name="marks"/> holds, from the mark before it: the first from
    /// the mark written just before it, in its own list. To be asked before the next frame is recorded.</summary>
    public List<(string Pass, double Milliseconds)> PassTimings(in Timings marks)
    {
        const double NanosecondsPerMillisecond = 1e6;
        var timings = new List<(string, double)>();
        if (_profiledFrom <= 0 || (marks.Kept & (1u << _profiledFrom)) == 0 || marks.FramesSince >= Math.Min(FramesOfNames, _framesAskedAbout)) return timings;
        var names = _namesOfFrames[(_framesAskedAbout - 1 - (int)marks.FramesSince) % FramesOfNames];
        var before = marks.Marks[_profiledFrom];
        for (var mark = _profiledFrom + 1; mark < names.Length; mark++)
        {
            if ((marks.Kept & (1u << mark)) == 0) continue;
            if (names[mark].Length > 0) timings.Add((names[mark], (marks.Marks[mark] - before) / NanosecondsPerMillisecond));
            before = marks.Marks[mark];
        }
        return timings;
    }

    public GraphResource Import(GpuBuffer buffer, string name, bool storage = true) =>
        AddResource(new Resource { Name = name, Kind = Kind.Buffer, Buffer = buffer, Storage = storage, Access = Access.Read });

    public GraphResource Import(Texture texture, string name, bool storage = false) =>
        AddResource(new Resource { Name = name, Kind = Kind.Texture, Texture = texture, Storage = storage, Access = Access.Read });

    /// <summary>A texture that lives from its first pass to its last in a frame, its contents not kept between frames.</summary>
    public GraphResource Transient(TextureDesc desc, string name)
    {
        _compiled = false;
        return AddResource(new Resource { Name = name, Kind = Kind.Transient, Desc = desc, Storage = (desc.Usage & Usage.Storage) != 0, Access = Access.Read });
    }

    /// <summary>A resource's buffer made again, larger: its access starts over.</summary>
    public void Replace(GraphResource resource, GpuBuffer buffer)
    {
        var entry = _resources[resource.Index];
        (entry.Buffer, entry.Access) = (buffer, Access.Read);
        _resources[resource.Index] = entry;
    }

    public void Replace(GraphResource resource, Texture texture)
    {
        var entry = _resources[resource.Index];
        (entry.Texture, entry.Access) = (texture, Access.Read);
        _resources[resource.Index] = entry;
    }

    /// <summary>A short-lived texture's new shape or uses: the frame's textures are given out again before it next runs.</summary>
    public void Resize(GraphResource resource, TextureDesc desc)
    {
        var entry = _resources[resource.Index];
        (entry.Desc, entry.Storage) = (desc, (desc.Usage & Usage.Storage) != 0);
        _resources[resource.Index] = entry;
        _compiled = false;
    }

    public GpuBuffer BufferOf(GraphResource resource) => _resources[resource.Index].Buffer;

    public Texture TextureOf(GraphResource resource)
    {
        var entry = _resources[resource.Index];
        return entry.Kind == Kind.Transient ? _physical[entry.Physical].Texture : entry.Texture;
    }

    private GraphResource AddResource(Resource resource)
    {
        _resources.Add(resource);
        return new GraphResource(_resources.Count - 1);
    }

    /// <summary>A pass that <paramref name="record"/>s its commands into the list it is given, each time it runs.</summary>
    public PassBuilder AddPass(string name, Action<CommandList> record, GraphQueue queue = GraphQueue.Graphics)
    {
        WorkInTurns.MayPause();
        _passes.Add(new Pass { Name = name, Part = PartOf(name), Queue = queue, Record = record });
        _compiled = false;
        return new PassBuilder(this, _passes.Count - 1);
    }

    /// <summary>A pass that hands work of its own to the GPU, as another renderer's frame is: what the passes before it recorded is
    /// submitted before <paramref name="work"/> runs, with all it imports left being read, and what those after it record later.</summary>
    public PassBuilder AddWorkBetween(string name, Action work)
    {
        var pass = AddPass(name, _ => { });
        _passes[pass.Index].Between = work;
        return pass;
    }

    /// <summary>What a pass is said to read and write.</summary>
    public readonly struct PassBuilder(RenderGraph graph, int pass)
    {
        public int Index => pass;

        /// <summary>Read as a vertex, index or indirect buffer, or sampled.</summary>
        public PassBuilder Reads(GraphResource resource) => Add(resource, Use.Read);

        /// <summary>The same of each of them.</summary>
        public PassBuilder ReadsAll(ReadOnlySpan<GraphResource> resources)
        {
            foreach (var resource in resources) Reads(resource);
            return this;
        }

        /// <summary>Read through a storage slot.</summary>
        public PassBuilder Binds(GraphResource resource) => Add(resource, Use.Bind);

        public PassBuilder Writes(GraphResource resource) => Add(resource, Use.Write);

        /// <summary>Drawn into as a colour or depth target.</summary>
        public PassBuilder Draws(GraphResource resource) => Add(resource, Use.Attachment);

        private PassBuilder Add(GraphResource resource, Use use)
        {
            if (!resource.IsNone) graph._passes[pass].Uses.Add(new UseOf { Resource = resource.Index, Use = use });
            return this;
        }
    }

    public void SetEnabled(int pass, bool enabled) => _passes[pass].Enabled = enabled;

    /// <summary>Orders the passes, gives the short-lived textures theirs and splits the frame for the compute queue.</summary>
    public void Compile()
    {
        WorkInTurns.MayPause();
        OrderPasses();
        PlaceOnQueues();
        AliasTransients();
        _compiled = true;
    }

    /// <summary>Each pass after every one it depends on: whoever last wrote what it reads or writes, and whoever read
    /// what it writes since; among those ready, the one added first.</summary>
    private void OrderPasses()
    {
        var count = _passes.Count;
        var after = new List<int>[count];
        var waiting = new int[count];
        for (var pass = 0; pass < count; pass++) after[pass] = [];
        var lastWriter = new int[_resources.Count];
        var readers = new List<int>[_resources.Count];
        Array.Fill(lastWriter, -1);
        for (var resource = 0; resource < _resources.Count; resource++) readers[resource] = [];
        for (var pass = 0; pass < count; pass++)
        {
            foreach (var use in _passes[pass].Uses)
            {
                var writer = lastWriter[use.Resource];
                if (writer >= 0 && writer != pass) Link(writer, pass);
                if (use.Use is Use.Read or Use.Bind)
                {
                    readers[use.Resource].Add(pass);
                    continue;
                }
                foreach (var reader in readers[use.Resource])
                    if (reader != pass) Link(reader, pass);
                readers[use.Resource].Clear();
                lastWriter[use.Resource] = pass;
            }
        }
        _ordered.Clear();
        var ready = new PriorityQueue<int, int>();
        for (var pass = 0; pass < count; pass++)
            if (waiting[pass] == 0) ready.Enqueue(pass, pass);
        while (ready.TryDequeue(out var pass, out _))
        {
            _passes[pass].Order = _ordered.Count;
            _ordered.Add(_passes[pass]);
            foreach (var next in after[pass])
                if (--waiting[next] == 0) ready.Enqueue(next, next);
        }
        if (_ordered.Count != count) throw new InvalidOperationException("the render graph's passes depend on each other in a circle");

        void Link(int before, int later)
        {
            if (after[before].Contains(later)) return;
            after[before].Add(later);
            waiting[later]++;
        }
    }

    /// <summary>The compute queue's passes stay there when they touch buffers alone, read nothing the drawing queue
    /// wrote this frame and write nothing it used before them; the drawing queue's work is split before the first of
    /// its passes that touches anything theirs wrote.</summary>
    private void PlaceOnQueues()
    {
        var writtenByGraphics = new bool[_resources.Count];
        var usedByGraphics = new bool[_resources.Count];
        var writtenByCompute = new bool[_resources.Count];
        _split = _ordered.Count;
        for (var at = 0; at < _ordered.Count; at++)
        {
            var pass = _ordered[at];
            var beside = HasComputeQueue && pass.Queue == GraphQueue.AsyncCompute;
            foreach (var use in pass.Uses)
                if (_resources[use.Resource].Kind != Kind.Buffer || writtenByGraphics[use.Resource] || (Writing(use.Use) && usedByGraphics[use.Resource]))
                    beside = false;
            pass.OnComputeQueue = beside;
            foreach (var use in pass.Uses)
            {
                if (!beside && writtenByCompute[use.Resource] && _split == _ordered.Count) _split = at;
                if (beside)
                {
                    if (Writing(use.Use)) writtenByCompute[use.Resource] = true;
                }
                else
                {
                    usedByGraphics[use.Resource] = true;
                    if (Writing(use.Use)) writtenByGraphics[use.Resource] = true;
                }
            }
        }
    }

    private static bool Writing(Use use) => use is Use.Write or Use.Attachment;

    /// <summary>Each short-lived texture's life, from its first pass to its last, and a GPU texture of its shape that
    /// is free by then: one another texture finished with, or a new one.</summary>
    private void AliasTransients()
    {
        // Those of the frames before go on where their shape is still wanted. One a storage slot may have left written is made anew, as
        // nobody knows how it was left.
        foreach (var made in _physical)
            if ((made.Desc.Usage & Usage.Storage) == 0) _spare.Add((made.Texture, made.Desc));
            else _device.Destroy(made.Texture);
        _physical.Clear();
        for (var resource = 0; resource < _resources.Count; resource++)
        {
            var entry = _resources[resource];
            (entry.First, entry.Last) = (int.MaxValue, -1);
            _resources[resource] = entry;
        }
        foreach (var pass in _ordered)
            foreach (var use in pass.Uses)
            {
                var entry = _resources[use.Resource];
                (entry.First, entry.Last) = (Math.Min(entry.First, pass.Order), Math.Max(entry.Last, pass.Order));
                _resources[use.Resource] = entry;
            }
        var transients = Enumerable.Range(0, _resources.Count).Where(index => _resources[index].Kind == Kind.Transient && _resources[index].Last >= 0)
            .OrderBy(index => _resources[index].First).ToList();
        foreach (var index in transients)
        {
            var entry = _resources[index];
            var chosen = -1;
            for (var physical = 0; physical < _physical.Count && chosen < 0; physical++)
                if (_physical[physical].FreeAfter < entry.First && SameShape(_physical[physical].Desc, entry.Desc)) chosen = physical;
            if (chosen < 0)
            {
                WorkInTurns.MayPause();
                var spare = _spare.FindIndex(made => SameShape(made.Desc, entry.Desc));
                _physical.Add((spare >= 0 ? _spare[spare].Texture : _device.CreateTexture(entry.Desc, label: entry.Name), entry.Desc, -1));
                if (spare >= 0) _spare.RemoveAt(spare);
                chosen = _physical.Count - 1;
            }
            _physical[chosen] = _physical[chosen] with { FreeAfter = entry.Last };
            entry.Physical = chosen;
            entry.Access = Access.Read;
            _resources[index] = entry;
        }
        foreach (var (texture, _) in _spare) _device.Destroy(texture);
        _spare.Clear();
    }

    /// <summary>Hands over a texture of a shape a short-lived one is about to have, made beforehand, so that nothing waits for it when the
    /// frame's textures are next given out.</summary>
    public void Adopt(Texture texture, in TextureDesc desc) => _spare.Add((texture, desc));

    private static bool SameShape(in TextureDesc a, in TextureDesc b) =>
        a.Dimension == b.Dimension && a.Width == b.Width && a.Height == b.Height && a.DepthOrLayers == b.DepthOrLayers && a.MipLevels == b.MipLevels
        && a.Samples == b.Samples && a.Format == b.Format && a.Usage == b.Usage;

    /// <summary>Records and submits the frame: the compute queue's list, then the drawing queue's work before the split
    /// and after it, the second waiting for the compute queue. Timing marks <paramref name="firstMark"/> and
    /// <paramref name="lastMark"/>, where not -1, go before the drawing queue's first pass and after its last.</summary>
    public void Execute(int firstMark = -1, int lastMark = -1)
    {
        if (!_compiled) Compile();
        _early.Clear();
        _late.Clear();
        _compute.Clear();
        if (firstMark >= 0) _early.Timestamp((uint)firstMark);
        (_profiledTo, _isMarked) = (_profiledFrom, true);
        var (anyCompute, toSkip) = (false, _passesSkipped);
        _computed = false;
        for (var at = 0; at < _ordered.Count; at++)
        {
            var pass = _ordered[at];
            if (!pass.Enabled) continue;
            var list = pass.OnComputeQueue ? _compute : at < _split ? _early : _late;
            anyCompute |= pass.OnComputeQueue;
            var profiled = !pass.OnComputeQueue && _profiledFrom > 0 && toSkip-- <= 0;
            if (profiled && _profiledTo == _profiledFrom)
            {
                // Where the first timed pass begins: a mark the frame wrote earlier may be in a list that runs after it.
                _profiled[_profiledTo] = string.Empty;
                list.Timestamp((uint)_profiledTo++);
            }
            // Should the card stop, the error says by this name what it was at.
            list.Name(pass.Name);
            PlaceBarriers(list, pass);
            WorkInTurns.MayPause();
            if (pass.Between is { } work)
            {
                Rest(list);
                SubmitRecorded(anyCompute);
                anyCompute = false;
                using (FrameParts.Of(pass.Part)) work();
                // What it took is told by the other renderer's own passes, not by the next one here.
                if (profiled && _profiledTo < _profiled.Length)
                {
                    _profiled[_profiledTo] = string.Empty;
                    list.Timestamp((uint)_profiledTo++);
                }
                continue;
            }
            using (FrameParts.Of(pass.Part)) pass.Record(list);
            if (pass.OnComputeQueue) HandOver(list, pass);
            else if (profiled && _profiledTo < _profiled.Length)
            {
                _profiled[_profiledTo] = pass.Part;
                list.Timestamp((uint)_profiledTo++);
            }
        }
        if (RestsImports) Rest(_late);
        if (lastMark >= 0) _late.Timestamp((uint)lastMark);
        SubmitRecorded(anyCompute);
    }

    /// <summary>What was recorded since the last time submitted, some of it for the compute queue where <paramref name="anyCompute"/>,
    /// and the lists emptied for what comes after.</summary>
    private void SubmitRecorded(bool anyCompute)
    {
        using var part = FrameParts.Of("handed to the card");
        _computed |= anyCompute;
        if (anyCompute)
        {
            // The compute queue waits for the frame before to be drawn, so what it writes is read by no frame still
            // on its way but this one.
            var done = _device.SubmitTo(Queue.Compute, _compute, _lastFrame);
            _device.SubmitTo(Queue.Graphics, _early);
            _lastFrame = _device.SubmitTo(Queue.Graphics, _late, done);
        }
        else
        {
            _device.Submit(_early);
            // Where the compute queue had work earlier in the frame, the next frame's waits for the last of this one.
            if (_computed) _lastFrame = _device.SubmitTo(Queue.Graphics, _late);
            else _device.Submit(_late);
        }
        _early.Clear();
        _late.Clear();
        _compute.Clear();
    }

    /// <summary>Every resource a pass writes moved to storage, from storage too so the writes and reads before it are
    /// done; every one it reads through a storage slot to storage, or past the writes before it; every one it reads
    /// otherwise or draws into back to reading.</summary>
    private void PlaceBarriers(CommandList list, Pass pass)
    {
        foreach (var use in pass.Uses)
        {
            var entry = _resources[use.Resource];
            if (!entry.Storage) continue;
            var wanted = use.Use is Use.Write or Use.Bind ? Access.Storage : Access.Read;
            var needed = use.Use == Use.Write || entry.Access != wanted || (use.Use == Use.Bind && entry.Dirty);
            if (needed)
            {
                if (entry.Kind == Kind.Buffer) list.Barrier(entry.Buffer, wanted);
                else list.Barrier(TextureOf(new GraphResource(use.Resource)), wanted);
            }
            (entry.Access, entry.Dirty) = (wanted, use.Use == Use.Write || (entry.Dirty && !needed));
            _resources[use.Resource] = entry;
        }
    }

    /// <summary>Whether what was imported is left being read at the end of each frame: where another graph uses it
    /// too, and finds it as this one leaves it.</summary>
    public bool RestsImports { get; set; }

    /// <summary>Every imported resource a storage slot left written, back to reading.</summary>
    private void Rest(CommandList list)
    {
        for (var index = 0; index < _resources.Count; index++)
        {
            var entry = _resources[index];
            if (entry.Kind == Kind.Transient || !entry.Storage || entry.Access == Access.Read) continue;
            if (entry.Kind == Kind.Buffer) list.Barrier(entry.Buffer, Access.Read);
            else list.Barrier(entry.Texture, Access.Read);
            (entry.Access, entry.Dirty) = (Access.Read, false);
            _resources[index] = entry;
        }
    }

    /// <summary>What the compute queue wrote, back to reading before the drawing queue takes it.</summary>
    private void HandOver(CommandList list, Pass pass)
    {
        foreach (var use in pass.Uses)
        {
            var entry = _resources[use.Resource];
            if (!entry.Storage || use.Use != Use.Write || entry.Access == Access.Read) continue;
            list.Barrier(entry.Buffer, Access.Read);
            (entry.Access, entry.Dirty) = (Access.Read, false);
            _resources[use.Resource] = entry;
        }
    }

    /// <summary>Lets go of the short-lived textures' GPU textures.</summary>
    public void Dispose()
    {
        foreach (var (texture, _, _) in _physical) _device.Destroy(texture);
        foreach (var (texture, _) in _spare) _device.Destroy(texture);
        _physical.Clear();
        _spare.Clear();
    }
}
