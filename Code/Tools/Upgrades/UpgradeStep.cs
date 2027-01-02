// SPDX-License-Identifier: MIT OR Apache-2.0
namespace Fluxion.Upgrades;

/// <summary>One thing of the engine that is no longer as projects made before it know it. It comes in the same commit as the change itself, is added to <see cref="UpgradeSteps.All"/>,
/// and changes a project so that it fits:
/// <code>
/// internal sealed class SpriteColor() : UpgradeStep("1.0.0-alpha.2", "Sprite.Tint is now Sprite.Color", "The property has the same name as in the other components. Its values stay the same.")
/// {
///     public override void Run(UpgradeJob job)
///     {
///         job.RenameMember("Fluxion.Renderer2D.Sprite", "Tint", "Color");
///         job.RenameField("Sprite", "tint", "color");
///         job.ByHand(".fxs", "u_tint", "use u_color");
///     }
/// }
/// </code></summary>
/// <param name="version">The engine's number that has the change first.</param>
/// <param name="title">What changed, in a few words.</param>
/// <param name="why">What that means for the project, in a sentence or two.</param>
public abstract class UpgradeStep(string version, string title, string why)
{
    public string Version { get; } = version;
    public string Title { get; } = title;
    public string Why { get; } = why;
    /// <summary>What translations know the step by.</summary>
    public string Id => GetType().Name;

    /// <summary>Changes the files of a project, which are written only once all steps have run and somebody agreed.</summary>
    public abstract void Run(UpgradeJob job);
}
