// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.World;
using Fluxion.Rhi;

namespace Fluxion.Films.Tests;

/// <summary>A game whose whole picture gets brighter with its time, from black to white in <see cref="Length"/> seconds, and which hums ever louder in the same way.</summary>
internal static class FilmedGame
{
    public const double Length = 4;

    public static int Run(string[] args)
    {
        using var game = new GameApplication(GameApplicationOptions.FromArguments(args));
        Console.WriteLine($"filmed: {game.IsFilmed}, a window: {game.Window is not null}");
        game.Filmed.Add(new Hum());
        game.SetState(new Dawn());
        while (game.RunFrame()) { }
        return 0;
    }

    /// <summary>How bright it is at a time.</summary>
    public static double At(double seconds) => Math.Clamp(seconds / Length, 0, 1);

    private sealed class Dawn : GameState
    {
        protected override void OnActivated() => World.AddSystem(new Brighten(Application));
    }

    [RunIn(Phase.Update)]
    internal sealed class Brighten(GameApplication game) : GameSystem
    {
        protected override void Update()
        {
            var bright = (float)At(World.Time.Elapsed);
            game.Graphics!.ClearColor = new Color4(bright, bright, bright, 1);
        }
    }

    /// <summary>Its first samples come while the scene is still being made ready: from when the film's time begins they count.</summary>
    private sealed class Hum : IFilmed
    {
        private const int StepsSaid = 5;
        private long _samples;
        private int _begun;

        public void BeginStep(int step, int steps)
        {
            if (_begun++ < StepsSaid) Console.WriteLine($"step {step} of {steps}");
        }

        public void AddSound(int channels, int rate, Span<float> into)
        {
            for (var at = 0; at < into.Length; at += channels, _samples++)
            {
                into[at] += (float)At(_samples / (double)rate);
                into[at + 1] -= (float)At(_samples / (double)rate);
            }
        }
    }
}
