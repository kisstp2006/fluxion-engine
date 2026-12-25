// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation;
using Fluxion.Core.Application;
using Fluxion.Core.Commands;
using Fluxion.Core.Plugins;
using Fluxion.Core.World;
using Fluxion.Plugins.Import;
using Fluxion.Plugins.XR;

namespace Fluxion.Plugins.XRBody;

/// <summary>The player's avatar as their body. Turned on by <c>"XRBody"</c> in <c>plugins.enabled</c>: an
/// <see cref="XrBody3D"/> beside the play space's <see cref="XrOrigin3D"/> wears it.</summary>
[Plugin("VR avatar body", Version = "1.0.0", MinimumEngine = "0.5",
        Description = "A VRM avatar as the player's body in a headset: its head, arms and fingers follow theirs, and its legs step after them.")]
[DependsOn(typeof(XRPlugin))]
[DependsOn(typeof(ImportPlugin))]
[DependsOn(typeof(AnimationPlugin))]
public sealed class XRBodyPlugin : GamePlugin;

/// <summary>Keeps who the player is over every game, and gives each world the system that dresses them. The console's
/// <c>avatar FILE.vrm</c> chooses the avatar once for all games.</summary>
public sealed class XrBodyService : GameService
{
    /// <summary>For the tests: the folder the player's profile is kept in, in place of the player's own.</summary>
    internal static string? ProfileFolderForTests;

    private readonly GameApplication _application;

    public XrBodyService(GameApplication application)
    {
        _application = application;
        Player = PlayerProfile.Read(ProfileFolderForTests ?? PlayerProfile.DefaultFolder);
        application.Console.Add(new ConsoleCommand("avatar", "Wears a VRM file in every game played in a headset: avatar <file.vrm>, or avatar alone for none",
            (_, arguments) => ChooseAvatar(string.Join(' ', arguments))));
    }

    /// <summary>The player's avatar and height, the same in every game.</summary>
    public PlayerProfile Player { get; }

    /// <summary>Wears the VRM at <paramref name="file"/> from now on, here and in every other game; none with "".</summary>
    public void ChooseAvatar(string file)
    {
        Player.Avatar = file.Length == 0 ? "" : Path.GetFullPath(file);
        Player.Write();
    }

    protected override void WorldMade(GameWorld world) => world.AddSystem(new WearXrBody(_application.Resources, Player));
}
