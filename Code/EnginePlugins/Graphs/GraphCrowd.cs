// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Graph;
using Fluxion.Scripting;

namespace Fluxion.Plugins.Scripting;

/// <summary>Runs all the things of one graph with one call of the machine, or, where some of them wait or fail, with one more for each of those. A member is a
/// thing's <see cref="GraphInstance.Pointer"/>.</summary>
internal sealed unsafe class GraphCrowd(Graph graph) : ScriptCrowd
{
    private ScriptEntry _update, _fixedUpdate;

    /// <summary>The graph's code is there, or is another, which may have other hooks.</summary>
    public void TakeCode() => (_update, _fixedUpdate) = (graph.Host.Entry(graph.Module, Graphs.UpdateHook), graph.Host.Entry(graph.Module, Graphs.FixedUpdateHook));

    protected override void Update(ReadOnlySpan<nint> members, float delta) => Call(members, ref _update, delta);

    protected override void FixedUpdate(ReadOnlySpan<nint> members, float delta) => Call(members, ref _fixedUpdate, delta);

    protected override void Switched(Script script) => ((GraphScript)script).TakeTime();

    /// <param name="entry">Read again for each call: what a graph calls may load its code anew.</param>
    private void Call(ReadOnlySpan<nint> members, ref ScriptEntry entry, float delta)
    {
        void* arguments = &delta;
        for (var done = 0; done < members.Length && !entry.IsNull;)
        {
            var calls = graph.Graphs.Runtime.CallEach(members[done..], entry, &arguments);
            done += calls.Done;
            if (calls.Error is { } error) graph.Report(error);
        }
    }
}
