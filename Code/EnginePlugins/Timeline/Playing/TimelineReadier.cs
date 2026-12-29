// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Fluxion.Core.Application;
using Fluxion.Core.Scenes;

namespace Fluxion.Plugins.Timeline.Playing;

/// <summary>Has what the timelines of a scene name read while the scene is on its way, so that one that plays by itself does so from the scene's first frame.</summary>
internal sealed class TimelineReadier(GameApplication application) : ISceneReadier
{
    /// <summary>The frames in which the players of a scene that has opened take hold of what was read for them.</summary>
    private const int FramesToTakeHold = 10;

    private sealed class Leaving(TimelineAssets assets)
    {
        public readonly TimelineAssets Assets = assets;
        public int FramesLeft = FramesToTakeHold;
    }

    private readonly ConditionalWeakTable<SceneContents, TimelineAssets> _ahead = [];
    private readonly List<Leaving> _leaving = [];

    public float Ready(SceneContents scene, TimeSpan time)
    {
        if (!_ahead.TryGetValue(scene, out var assets))
        {
            if (!scene.Loaded<Timeline>().Any()) return 1;
            _ahead.Add(scene, assets = new TimelineAssets(application, readsAtOnce: false));
            scene.WhenLetGo(() => _leaving.Add(new Leaving(assets)));
        }
        foreach (var timeline in scene.Loaded<Timeline>()) assets.Take(timeline);
        for (var started = Stopwatch.GetTimestamp(); !assets.Read();)
            if (!assets.HasLater || Stopwatch.GetElapsedTime(started) >= time) return assets.Share;
        return 1;
    }

    /// <summary>Lets go of what scenes that are open by now, or are not waited for any more, had read: once a frame.</summary>
    public void Update()
    {
        for (var at = _leaving.Count - 1; at >= 0; at--)
        {
            if (--_leaving[at].FramesLeft > 0) continue;
            _leaving[at].Assets.LetGo();
            _leaving.RemoveAt(at);
        }
    }
}
