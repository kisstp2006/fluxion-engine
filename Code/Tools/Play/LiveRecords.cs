// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Numerics;

namespace Fluxion.Play;

/// <summary>Who a game is that tells what runs in it.</summary>
/// <param name="Can">What it can be asked for: <c>tree</c>, <c>fields</c>, <c>figures</c>, <c>code</c>, … Only these are of use with it.</param>
/// <param name="Backend">What it draws with, as <c>D3D12</c>; null for one without a picture.</param>
/// <param name="Card">The LUID of the graphics card it draws on; nought where that is not known.</param>
public sealed record LiveHello(int Version, int Process, bool HasDebugger, string? Backend, IReadOnlySet<string> Can, ulong Card = 0);

/// <summary>How a game stands.</summary>
/// <param name="World">The number of the world that runs; nought while there is none. The numbers of things are good for one world alone.</param>
/// <param name="Scenes">What was loaded into that world by the scenes' paths, <c>res://levels/two.json</c>, in turn.</param>
/// <param name="IsHeld">A tool has it stand still.</param>
/// <param name="IsPaused">The game itself has its world paused.</param>
/// <param name="Speed">How fast a tool has it run: 1 is as it is played.</param>
/// <param name="IsPointerLocked">It has the pointer for itself, unseen.</param>
/// <param name="HasDebugger">A debugger holds it, so that its silence is no sign that it hangs.</param>
/// <param name="Camera">What its picture is seen by.</param>
/// <param name="IsFlat">What a hand steers of it is a world in 2D: it is slid and shown larger, and not flown about in.</param>
public sealed record LiveState(int World, IReadOnlyList<string> Scenes, bool IsHeld, bool IsPaused, double Speed, bool IsPointerLocked, bool HasDebugger, LiveCamera Camera = LiveCamera.None, bool IsFlat = false)
{
    public static LiveState None { get; } = new(0, [], false, false, 1, false, false);
}

/// <summary>What a game's picture is seen by.</summary>
public enum LiveCamera
{
    /// <summary>It has no picture of a world, or one that a headset shows all round the player: there is nothing to fly about in.</summary>
    None,
    /// <summary>The game's own.</summary>
    Own,
    /// <summary>One that is steered by hand, of which the game knows nothing. The mouse and the keys are for that then.</summary>
    Free,
}

/// <summary>A key that steers the game's picture, or something the mouse does.</summary>
/// <param name="Does">As the edited view calls it: <c>fly</c>, <c>fly-forward</c>, <c>fly-back</c>, <c>fly-left</c>, <c>fly-right</c>, <c>fly-up</c>, <c>fly-down</c>, <c>slide</c>,
/// <c>turn-about</c>, <c>nearer</c>, <c>pick-part</c>; and <c>free</c>, which has the camera fly freely, or gives the game its own back.</param>
/// <param name="Key">The key's name, as <c>F8</c>; of the mouse <c>LeftClick</c>, <c>LeftDrag</c>, <c>MiddleDrag</c>, <c>RightDrag</c>, <c>Wheel</c>.</param>
/// <param name="Held">What is held down with it: 1 Shift, 2 Control, 4 Alt, 8 the Windows key, added up.</param>
public sealed record LiveKey(string Does, string Key, int Held = 0);

/// <summary>How a game's picture is steered by hand.</summary>
/// <param name="Accent">The colour of the lines round what is picked, 0xRRGGBB.</param>
/// <param name="Title">What the title of the game's own window says beside its name while the camera flies freely.</param>
public sealed record LiveSteering(IReadOnlyList<LiveKey> Keys, uint Accent, string? Title = null);

/// <summary>What was clicked on in the game's picture, while it was held still or seen by a free camera.</summary>
/// <param name="Things">All that is seen there, what lies before the others first; none beside everything.</param>
/// <param name="Adds">It is to be picked beside what is picked already, or no more.</param>
/// <param name="IsPart">The very thing is meant and not the whole that it belongs to.</param>
/// <param name="IsAgain">It is the same place as the last time.</param>
public sealed record LiveClick(int World, IReadOnlyList<ulong> Things, bool Adds, bool IsPart, bool IsAgain);

/// <summary>From where a game's picture is seen.</summary>
/// <param name="IsFlat">It is a look at a world in 2D.</param>
/// <param name="Place">Where it is seen from; of a flat world, the middle of what is seen.</param>
/// <param name="Turn">How the look is turned that faces its own -z.</param>
/// <param name="Angle">How far a flat look is turned, in radians.</param>
/// <param name="Distance">How far before it lies what it looks at.</param>
/// <param name="Height">How much of the world is seen there from the bottom to the top.</param>
public sealed record LiveEye(bool IsFlat, Vector3 Place, Quaternion Turn, float Angle, float Distance, float Height);

/// <summary>How a game fares, over the last quarter of a second.</summary>
/// <param name="FramesPerSecond">As a clock on the wall has it, whatever speed it runs at.</param>
/// <param name="WorkMilliseconds">What a frame took of the processor, without waiting for the screen.</param>
/// <param name="LongestMilliseconds">The longest from one frame to the next.</param>
/// <param name="MemoryOfCard">Bytes of the graphics card's memory that it may use, and what of it is free yet; nought where that is not known.</param>
/// <param name="Memory">Bytes of the computer's memory.</param>
/// <param name="Things">How many entities live in its world.</param>
public readonly record struct LiveFigures(double FramesPerSecond, double WorkMilliseconds, double LongestMilliseconds, long MemoryOfCard, long FreeOfCard, long Memory, long Things);

/// <summary>A thing of the running world, as a row of its tree.</summary>
/// <param name="Id">Its number in the world; it is another thing's in another world.</param>
/// <param name="Uuid">What a scene calls it by; null for one made while it ran.</param>
/// <param name="Parts">The names of its components, with a space between them.</param>
/// <param name="Children">How many hang from it.</param>
/// <param name="IsOff">It is switched off itself.</param>
/// <param name="IsScripted">It has scripts.</param>
/// <param name="InstanceOf">The scene or model it is made of, as the scene around names it; null for none.</param>
/// <param name="Depth">In what was found: how many it hangs below, from the top.</param>
/// <param name="IsPassed">In what was found: it is only there for what hangs from it.</param>
/// <param name="At">In a <see cref="LiveWay"/>: its place among all that hangs from the same.</param>
public sealed record LiveRow(ulong Id, Guid? Uuid, string? Name, string Parts, int Children, bool IsOff, bool IsScripted, string? InstanceOf, int Depth = 0, bool IsPassed = false, int At = 0);

/// <summary>What hangs from a thing: a window of it, as there may be very many.</summary>
/// <param name="Parent">Nought for the top of the world.</param>
/// <param name="From">The place of the first row among all of them.</param>
/// <param name="Count">How many there are in all.</param>
public sealed record LiveRows(int World, ulong Parent, int From, int Count, IReadOnlyList<LiveRow> Rows);

/// <summary>What was found, in the order of the tree, each behind all that it hangs from.</summary>
/// <param name="HasMore">There are more than were asked for, or it is still being looked for.</param>
/// <param name="IsDone">All of the world was looked through, or as many are there as were asked for.</param>
public sealed record LiveFound(int World, string Text, bool HasMore, bool IsDone, IReadOnlyList<LiveRow> Rows);

/// <summary>Where a thing hangs: all from the top of the tree down to it. None for one that is not there.</summary>
public sealed record LiveWay(int World, IReadOnlyList<LiveRow> Rows)
{
    /// <summary>The thing itself; null for one that is not there.</summary>
    public LiveRow? Thing => Rows is [.., var last] ? last : null;
}

/// <summary>What a picked thing has.</summary>
/// <param name="Json">Its object as a scene has it, with every field; null for one that is gone.</param>
/// <param name="Own">What its scripts hold beside that, as words: an object for each script, by its place.</param>
public sealed record LiveThing(int World, ulong Id, string? Json, string? Own = null);

/// <summary>What became of newer code that a game was to go on in.</summary>
/// <param name="IsNewer">It was other than what ran, and the game goes on in it.</param>
/// <param name="Seconds">From when the game heard of it until it went on.</param>
/// <param name="Objects">How many objects of its code, as scripts and systems, were made again.</param>
/// <param name="Components">How many components of its entities were, as their fields changed.</param>
/// <param name="Lost">What could not be carried over, in English: a field that is gone, a script without a type, a wait that ended.</param>
/// <param name="Wrong">Why the game runs on in its older code, in English; with <paramref name="IsNewer"/>, what went wrong within.</param>
/// <param name="IsGone">The game ended before it answered.</param>
public sealed record LiveCode(bool IsNewer, double Seconds, int Objects, int Components, IReadOnlyList<string> Lost, string? Wrong = null, bool IsGone = false);

/// <summary>What became of files that a game was told to read again, by their <c>res://</c> paths. One that it holds nothing of is in no list.</summary>
/// <param name="Seconds">From when the game heard of them until it had drawn what is made of them.</param>
/// <param name="Read">All that it holds of these is as they are now.</param>
/// <param name="Kept">It made something of these that is made only once, as a skeleton, and stays as it was.</param>
/// <param name="Wrong">These could not be read: what was read of them before stays, and the game's log says why.</param>
/// <param name="Loaded">Scenes that run already, each as it was when it was loaded.</param>
/// <param name="Placed">Scenes and models that things of its world were made of: those stay as they are, and what is made from now on is as the file is.</param>
/// <param name="IsGone">The game ended before it answered.</param>
public sealed record LiveFiles(double Seconds, IReadOnlyList<string> Read, IReadOnlyList<string> Kept, IReadOnlyList<string> Wrong, IReadOnlyList<string> Loaded, IReadOnlyList<string> Placed, bool IsGone = false);

/// <summary>Textures of another program for a game to draw its frames into, by turns: <c>Fluxion.PlayPicture</c> makes them and hears of the frames.</summary>
/// <param name="Set">Another number for each; the game lets go of those it had before.</param>
/// <param name="Scale">How large the game's writing is: 1 at 96 dots an inch.</param>
/// <param name="IsFocused">Whether the person's keys go to the game.</param>
/// <param name="Images">Their handles in the game's process, which closes them.</param>
/// <param name="Fence">The handle of the fence that says how far the game's card is.</param>
/// <param name="Frames">The pipe by which is said which is ready and which is free, and what the person does.</param>
public sealed record LivePictures(int Set, uint Width, uint Height, float Scale, bool IsFocused, IReadOnlyList<nint> Images, nint Fence, string Frames);

/// <summary>The picture a game gave the pointer in place of the arrow.</summary>
/// <param name="Pixels">Red, green, blue and alpha, a byte each, row by row.</param>
/// <param name="HotX">The pixel that points.</param>
public sealed record LiveCursor(byte[] Pixels, int Width, int Height, int HotX, int HotY);

/// <summary>What became of a change.</summary>
/// <param name="Was">The JSON that was there before; null for nothing.</param>
/// <param name="Now">What is there now, which may be less than was asked for.</param>
/// <param name="Wrong">Why it was not done, in English; null where it was.</param>
/// <param name="IsGone">It was not done, as the thing is gone, or the game.</param>
public sealed record LiveAnswer(string? Was, string? Now, string? Wrong = null, bool IsGone = false);
