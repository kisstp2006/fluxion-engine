// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Graph;

namespace Fluxion.Plugins.Scripting;

/// <summary>Ends the calls graphs wait for: a function of the engine's or of a game's that gives a <see cref="Task"/> or a wait lets the
/// graph go on with what it gives, or ends it at its node with what went wrong.</summary>
internal sealed unsafe class GraphCalls(GraphRuntime runtime) : ITimedCaller
{
    public ulong Later() => runtime.Later();

    // A graph that is gone or was loaded again meanwhile waits no more, and nothing is left to tell.
    public void Finish(ulong number, void* result) => runtime.Finish(number, result);

    public void Fail(ulong number, string message) => runtime.Fail(number, message);
}
