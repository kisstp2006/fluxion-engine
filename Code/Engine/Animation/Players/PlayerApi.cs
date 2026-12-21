// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Animation.Clips;
using Fluxion.Core.World;

namespace Fluxion.Animation.Players;

/// <summary>A player's operations by the names of what it plays, on the component's handle.
/// <code>
/// var player = world.Spawn(AnimationPlayer.Of(library)).Get&lt;AnimationPlayer&gt;();
/// player.Play("walk", blend: 0.25f);
/// player.Queue("idle");
/// </code></summary>
public static class AnimationPlayerComponents
{
    private static AnimationLibrary? LibraryOf(Component<AnimationPlayer> player) =>
        player.Entity.World.ModuleOrAdd<AnimationPlayers>().LibraryOf(player.Value);

    /// <summary>The place of what the player's library plays by <paramref name="name"/>: none for the empty name, and
    /// unknown for one it has not.</summary>
    private static short PlaceOf(Component<AnimationPlayer> player, string name)
    {
        if (name.Length == 0) return AnimationPlayer.NoAnimation;
        var place = LibraryOf(player)?.PlayableIndex(name) ?? -1;
        return place < 0 ? AnimationPlayer.UnknownAnimation : (short)place;
    }

    extension(Component<AnimationPlayer> player)
    {
        /// <summary>Plays <paramref name="name"/> from its start at the next pass, fading in over
        /// <paramref name="blend"/> seconds, or its default below nought; the empty name goes on with what it played.</summary>
        public void Play(string name = "", float blend = AnimationPlayer.DefaultFade) => player.Value.Play(PlaceOf(player, name), blend);

        public void PlayBackwards(string name) => player.Value.PlayBackwards(PlaceOf(player, name));

        public void Queue(string name) => player.Value.Queue(PlaceOf(player, name));

        public void Pause() => player.Value.Pause();

        public void Stop() => player.Value.Stop();

        public void Seek(float seconds) => player.Value.Seek(seconds);

        public void ClearQueue() => player.Value.ClearQueue();

        public bool IsPlaying => player.Value.IsPlaying;

        /// <summary>What it plays, or played last, by its name: empty for none.</summary>
        public string CurrentName => LibraryOf(player)?.NameOf(player.Value.Current) ?? "";

        public string AutoplayName => LibraryOf(player)?.NameOf(player.Value.Autoplay) ?? "";

        public void SetAutoplay(string name) => player.Value.Autoplay = PlaceOf(player, name);

        /// <summary>The mask a layer moves only what is in, by its name: empty for all it moves; one its library has
        /// not moves nothing.</summary>
        public void SetMask(string name)
        {
            if (name.Length == 0)
            {
                player.Value.Mask = AnimationPlayer.NoAnimation;
                return;
            }
            var place = LibraryOf(player)?.MaskIndexOf(name) ?? -1;
            player.Value.Mask = place < 0 ? AnimationPlayer.UnknownAnimation : (short)place;
        }

        public string MaskName
        {
            get
            {
                var place = player.Value.Mask;
                var masks = LibraryOf(player)?.Masks;
                return masks != null && (uint)place < (uint)masks.Count ? masks[place].Name : "";
            }
        }

        /// <summary>The names of what it plays: its clips, then its blend spaces.</summary>
        public IReadOnlyList<string> Names
        {
            get
            {
                if (LibraryOf(player) is not { } library) return [];
                var names = new string[library.PlayableCount];
                for (var at = 0; at < names.Length; at++) names[at] = library.NameOf(at);
                return names;
            }
        }

        /// <summary>Whether it has something to play by <paramref name="name"/>.</summary>
        public bool Has(string name) => LibraryOf(player)?.PlayableIndex(name) >= 0;

        /// <summary>How many seconds what it plays by <paramref name="name"/> lasts: a blend space's clips, each as far
        /// as the player's blend plays it; nought for none.</summary>
        public float LengthOf(string name) => LibraryOf(player) is { } library
            ? library.SecondsOf(library.PlayableAt(library.PlayableIndex(name)), new Vector2(player.Value.BlendX, player.Value.BlendY))
            : 0;
    }
}
