// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Animators;
using Fluxion.Animation.Avatars;
using Fluxion.Animation.Clips;
using Fluxion.Animation.Humanoid;
using Fluxion.Animation.Players;
using Fluxion.Animation.Skeletons;
using Fluxion.Core.Application;
using Fluxion.Core.Plugins;
using Fluxion.Core.Resources;
using Fluxion.Core.World;

namespace Fluxion.Animation;

/// <summary>Clips played on entities, skeletons, morphs and avatars. Turned on by <c>"Animation"</c> in
/// <c>plugins.enabled</c>; a world's <see cref="AnimationPlayers"/> plays them, its <see cref="SkeletonPoses"/> holds
/// each skeleton's bones.</summary>
[Plugin("Animation", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "Animation clips, blend spaces, masks and layers, humanoid retargeting, VRM avatars and tweens.")]
public sealed class AnimationPlugin : GamePlugin;

/// <summary>Reads <c>.anim</c> files: what a player's library handle loads.</summary>
public sealed class AnimationLibraryLoader : ResourceLoader<AnimationLibrary, AnimationLibrary>
{
    /// <summary>A library took the place of another, of a file read again or of a model's clips: the players of each world go on by its names.</summary>
    internal event Action<AnimationLibrary, AnimationLibrary>? HasExchanged;

    public override IReadOnlyList<string> Endings => [AnimationFile.Extension];
    public override bool Reloads(string part) => part.Length == 0;
    public override void Exchanged(AnimationLibrary now, AnimationLibrary before) => HasExchanged?.Invoke(now, before);

    protected override AnimationLibrary Decode(byte[] bytes, string path) => AnimationFile.Read(bytes, path);

    protected override AnimationLibrary Create(AnimationLibrary decoded, string path) => decoded;
}

/// <summary>What keeps a resource made in code, by an import or a test, and read from no file of its own: a morph set, a
/// person's rig, an avatar's expressions.</summary>
public sealed class MadeInCodeLoader<T> : ResourceLoader<T, T> where T : class
{
    protected override T Decode(byte[] bytes, string path) =>
        throw new InvalidDataException($"{path}: a {typeof(T).Name} is made with its model, not read from a file of its own");

    protected override T Create(T decoded, string path) => decoded;
}

/// <summary>Makes animation libraries and skeletons loadable, and gives each world's players and poses the resources
/// they find them through and the project's <see cref="AnimationSettings"/>.</summary>
public sealed class AnimationResources : GameService
{
    private readonly GameApplication _application;
    private readonly AnimatorLive _live;
    private readonly AnimationSettings _settings;
    private readonly AnimationLibraryLoader _libraries = new();

    public AnimationResources(GameApplication application, AnimationSettings settings)
    {
        _application = application;
        _settings = settings;
        _live = new AnimatorLive(application);
        application.Resources.AddLoader(_libraries);
        application.Resources.AddKind<AnimationLibrary>(AnimationFile.Extension);
        application.Resources.AddLoader(new SkeletonLoader());
        application.Resources.AddLoader(new AnimatorControllerLoader());
        application.Resources.AddLoader(new MadeInCodeLoader<MorphSet>());
        application.Resources.AddLoader(new MadeInCodeLoader<HumanoidRig>());
        application.Resources.AddLoader(new MadeInCodeLoader<ExpressionSet>());
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _live.Close();
        base.Dispose(disposing);
    }

    protected override void WorldMade(GameWorld world)
    {
        world.ModuleOrAdd<SkeletonPoses>().Resources = _application.Resources;
        var players = world.ModuleOrAdd<AnimationPlayers>();
        (players.Resources, players.Libraries) = (_application.Resources, _libraries);
        var avatars = world.ModuleOrAdd<AvatarWorld>();
        (avatars.Resources, avatars.SpringStepsPerSecond) = (_application.Resources, _settings.SpringStepsPerSecond);
        var animators = world.ModuleOrAdd<AnimatorWorld>();
        (animators.Resources, animators.Live) = (_application.Resources, _live);
        (animators.FullRateDistance, animators.HalfRateDistance) = (_settings.FullRateDistance, _settings.HalfRateDistance);
    }
}
