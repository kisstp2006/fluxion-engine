// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.Diagnostics;

namespace Fluxion.Animation.Players;

// A library whose file was read again while its clips are played: a player holds places in it, which are other ones now.
public sealed partial class AnimationPlayers
{
    /// <summary>What the look of a player never is: its group is posed again though it stands still.</summary>
    private const ulong NoLook = 2;

    /// <summary>What reads the libraries, and tells of one that took another's place.</summary>
    internal AnimationLibraryLoader? Libraries
    {
        get;
        set
        {
            field?.HasExchanged -= GoOnWith;
            field = value;
            field?.HasExchanged += GoOnWith;
        }
    }

    /// <summary>Has every player of <paramref name="before"/> go on in <paramref name="now"/> with what it plays, by its name and from where it is.
    /// What is there no more stops.</summary>
    private void GoOnWith(AnimationLibrary now, AnimationLibrary before)
    {
        foreach (var rig in _rigs.Values) rig.Forget(before);
        var gone = new SortedSet<string>(StringComparer.Ordinal);
        // Those switched off too: they go on from there once they are on.
        foreach (var chunk in World.Entities.Query<AnimationPlayer>(all: true))
            foreach (ref var player in chunk.Column<AnimationPlayer>(0))
            {
                if (!ReferenceEquals(LibraryOf(player), now)) continue;
                var played = before.NameOf(player.Current);
                player.Current = PlaceIn(now, before, player.Current);
                player.Autoplay = PlaceIn(now, before, player.Autoplay);
                player.Wanted = PlaceIn(now, before, player.Wanted);
                player.Next = PlaceIn(now, before, player.Next);
                player.Fading = PlaceIn(now, before, player.Fading);
                player.Mask = player.Mask < 0 || player.Mask >= before.Masks.Count ? player.Mask : (short)now.MaskIndexOf(before.Masks[player.Mask].Name);
                if (player.Fading == AnimationPlayer.NoAnimation && player.Over.IsNone) player.FadeLength = 0;
                if (player.PosedLook != 0) player.PosedLook = NoLook;
                if (!player.Playing || played.Length == 0 || player.Current != AnimationPlayer.NoAnimation) continue;
                player.Playing = false;
                gone.Add(played);
            }
        if (gone.Count > 0) Log.Warning($"{now.Source}: Animations no longer in the file: {string.Join(", ", gone)}. Their playback has stopped.");
    }

    private static short PlaceIn(AnimationLibrary now, AnimationLibrary before, short place)
    {
        if (place < 0 || before.NameOf(place) is not { Length: > 0 } name) return place;
        var found = now.PlayableIndex(name);
        return found < 0 ? AnimationPlayer.NoAnimation : (short)found;
    }

    public override void Dispose()
    {
        Libraries = null;
        base.Dispose();
    }
}
