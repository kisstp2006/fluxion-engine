// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.World;
using Fluxion.Ecs;

namespace Fluxion.Core.Spatial;

/// <summary>Which camera a world is seen through while somebody says so, as a film does with each of its shots: whatever the cameras say of themselves, in 2D and in 3D. Once nobody
/// does, the current camera of the highest priority sees again. What a renderer gathers from picture to picture begins anew with each cut.
/// <code>
/// World.ModuleOrAdd&lt;CameraCuts&gt;().CutTo(closeUp.Id);
/// </code></summary>
public sealed class CameraCuts : WorldModule
{
    /// <summary>The camera that sees; none where the cameras' priorities say it. One that is gone or switched off sees nothing, and they say it then too.</summary>
    public EntityId Camera { get; private set; }

    /// <summary>Another number with each cut.</summary>
    public int Shot { get; private set; }

    /// <summary>Has the world be seen through a camera. It is a cut too where that saw before, as it may stand somewhere else at once.</summary>
    public void CutTo(EntityId camera) => (Camera, Shot) = (camera, Shot + 1);

    /// <summary>Leaves it to the cameras again.</summary>
    public void LetGo()
    {
        if (!Camera.IsNone) CutTo(default);
    }

    protected override void Initialize() { }
}
