// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Threading;
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>
/// Shadings with the code for just those of the rare things (<see cref="MaterialFeatures.FrameExtras"/>) that frames have, as only a decal and no area light:
/// code that is not run still takes registers, and with fewer of them a card shades more pixels at a time. Which of them go together only a
/// game knows, so each is made once frames ask for it, beside them; until then they are drawn with the code for all, which gives the same picture.
/// </summary>
/// <param name="readied">Has the shader of one compiled beside the frames, and ends once it is.</param>
/// <param name="setupOf">The pipeline a shading is, its shader compiled by then.</param>
internal sealed class ExactShadings3D(Device device, Func<ExactShadings3D.Asked, Task> readied, Func<ExactShadings3D.Asked, PipelineSetup> setupOf) : IDisposable
{
    /// <summary>What passes through a view for a moment is not worth a shader of its own.</summary>
    private const int FramesAsked = 30;
    private const int Most = 32;

    /// <param name="Shader">The name of the shader.</param>
    /// <param name="Features">What it draws, and which rare things with it.</param>
    internal readonly record struct Asked(string Shader, MaterialFeatures Features)
    {
        public ShaderLibrary3D.Variant Variant => new(Shader, (uint)(Features & (MaterialFeatures.Compiled | MaterialFeatures.FrameExtras)));
    }

    private sealed class Shading
    {
        public int Frames;
        public Task? Readied;
        public BegunPipeline? Begun;
        public Pipeline Made;
    }

    private readonly Dictionary<Asked, Shading> _shadings = [];
    /// <summary>The shader that is being compiled. One at a time: none is urgent, and a driver that compiles several at once keeps the frames waiting for the card.</summary>
    private Task _readying = Task.CompletedTask;

    /// <summary>Has each made and waited for as it is first asked for, as a test wants it.</summary>
    public bool Waits { get; set; }
    /// <summary>How many are drawn with, or could be.</summary>
    public int Count => _shadings.Values.Count(static shading => !shading.Made.IsNone);

    /// <summary>The shading a frame asks for; none until it is made.</summary>
    public Pipeline Of(Asked asked)
    {
        if (!_shadings.TryGetValue(asked, out var shading))
        {
            if (_shadings.Count == Most) return default;
            _shadings.Add(asked, shading = new());
        }
        if (shading.Made.IsNone) Go(asked, shading);
        return shading.Made;
    }

    private void Go(Asked asked, Shading shading)
    {
        if (shading.Readied is null)
        {
            if ((++shading.Frames < FramesAsked || !_readying.IsCompleted) && !Waits) return;
            _readying = shading.Readied = readied(asked);
        }
        if (Waits) WorkInTurns.Await(shading.Readied);
        if (!shading.Readied.IsCompleted) return;
        shading.Begun ??= BegunPipeline.Begin(device, setupOf(asked));
        if (!Waits && !shading.Begun.Value.IsReady) return;
        shading.Made = shading.Begun.Value.Take(device);
        shading.Begun = null;
    }

    public void Dispose()
    {
        foreach (var shading in _shadings.Values)
        {
            shading.Begun?.LetGo(device);
            if (!shading.Made.IsNone) device.Destroy(shading.Made);
        }
        _shadings.Clear();
    }
}
