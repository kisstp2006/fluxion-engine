// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.DebugDraw;
using Color = Fluxion.Core.Graphics.Color;

namespace Fluxion.Plugins.DebugDraw;

/// <summary>The engine's own drawings of what it holds: each off until a game, or a tool's View menu, turns it on.</summary>
public struct DebugViews
{
    /// <summary>Every collider's shape, in its body's colour: green static, blue kinematic, orange moving, grey
    /// asleep, cyan a sensor.</summary>
    public bool Colliders;
    /// <summary>Each moving body's centre of mass, with an arrow as long as a tenth of a second of its travel.</summary>
    public bool Bodies;
    /// <summary>Each transform's axes, x red, y green and z blue, and a line to what it hangs from.</summary>
    public bool Transforms;
    /// <summary>Each visible sprite's outline.</summary>
    public bool Sprites;
    /// <summary>What the camera shows, and the area a camera fits.</summary>
    public bool Cameras;
    /// <summary>The frame's rate and length and what is in the world, in pixels at the top left.</summary>
    public bool Stats;
    /// <summary>The floor that navigation walks: each region's polygons.</summary>
    public bool Navigation;

    public readonly bool Any => Colliders || Bodies || Transforms || Sprites || Cameras || Stats || Navigation;
}

/// <summary>Writes a part of the stats view's second line: what a plugin counts.</summary>
public delegate void StatsWriter(ref TextBuilder line);

/// <summary>A world's debug drawing: pens for the world and the screen that keep a shape for the frame, or for as
/// many seconds as their style says; a pen for the fixed systems, whose shapes last until the next step; text in the
/// screen's corners; and messages that stay for a while. Drawn over the world, in the order drawn, when
/// <see cref="Visible"/>.</summary>
public sealed class DebugDrawing : WorldModule, IScriptCurrent<DebugDrawing>
{
    /// <summary>The most messages shown at once: a new one past that pushes out the oldest.</summary>
    public const int MostMessages = 16;
    private const int MessageGroup = 1000;

    private struct Message
    {
        public char[] Text;
        public int Length;
        public float Left;
        public Fluxion.DebugDraw.Color Color;
    }

    private readonly Message[] _messages = new Message[MostMessages];
    private int _messageCount;
    private DebugViews _views;

    /// <summary>What the frame drew; aged at the start of each frame.</summary>
    public Canvas Frame { get; } = new();
    /// <summary>What the fixed steps drew; aged at the start of each step, so a shape stays between steps.</summary>
    public Canvas Steps { get; } = new();
    /// <summary>Lines of text for the screen's corners, forgotten once drawn.</summary>
    public Overlay Overlay { get; } = new();

    /// <summary>Draws in the world, for this frame: through the world's camera.</summary>
    public Pen World2D => Frame.Pen();
    /// <summary>Draws in a 3D world, for this frame: through its camera, hidden by what it drew in front as the pen's
    /// depth says.</summary>
    public Pen World3D => Frame.Pen();
    /// <summary>Draws in screen pixels from the top left, for this frame.</summary>
    public Pen Screen => Frame.Pen().Screen();
    /// <summary>Draws in the world from a fixed system: until the next fixed step.</summary>
    public Pen Step => Steps.Pen();

    /// <summary>Whether anything is drawn: off hides it all, and keeps drawing cheap.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Which of the engine's views are on.</summary>
    public ref DebugViews Views => ref _views;

    /// <summary>What the stats view's second line says after the entity count.</summary>
    public List<StatsWriter> StatsWriters { get; } = [];

    protected override void Initialize() { }

    static DebugDrawing IScriptCurrent<DebugDrawing>.Current => ApiCall.Current<GameWorld>().ModuleOrAdd<DebugDrawing>();

    // The engine's colours here, as a game holds them; the pens take debug drawing's own, a byte a channel.

    /// <summary>A line in the world, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a line in 2D", "Drawing", Icon = "pen", Words = "debug show")]
    public void Line(Vector2 from, Vector2 to, Color color) => World2D.Line2D(from, to, color);

    /// <summary>An arrow in the world, its head at <paramref name="to"/>, for this frame.</summary>
    [ScriptApi, GraphNode("Draw an arrow in 2D", "Drawing", Icon = "pen", Words = "debug show")]
    public void Arrow(Vector2 from, Vector2 to, Color color) => World2D.Arrow2D(from, to, color);

    /// <summary>A circle's outline in the world, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a circle in 2D", "Drawing", Icon = "pen", Words = "debug show")]
    public void Circle(Vector2 center, float radius, Color color) => World2D.Circle2D(center, radius, color);

    /// <summary>A rectangle's outline in the world from its top left <paramref name="corner"/>, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a rectangle in 2D", "Drawing", Icon = "pen", Words = "debug show box")]
    public void Rect(Vector2 corner, Vector2 size, Color color) => World2D.Rect2D(corner, size, color);

    /// <summary>A dot in the world, <paramref name="size"/> pixels across on the screen, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a dot in 2D", "Drawing", Icon = "pen", Words = "debug show point")]
    public void Point(Vector2 at, float size, Color color) => World2D.Point2D(at, size, color);

    /// <summary>A line in the 3D world, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a line in 3D", "Drawing", Icon = "pen", Words = "debug show")]
    public void Line3D(Vector3 from, Vector3 to, Color color) => World3D.Line(from, to, color);

    /// <summary>An arrow in the 3D world, its head at <paramref name="to"/>, for this frame.</summary>
    [ScriptApi, GraphNode("Draw an arrow in 3D", "Drawing", Icon = "pen", Words = "debug show")]
    public void Arrow3D(Vector3 from, Vector3 to, Color color) => World3D.Arrow(from, to, color);

    /// <summary>A box's edges in the 3D world, from its least corner to its greatest, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a box in 3D", "Drawing", Icon = "pen", Words = "debug show")]
    public void Box3D(Vector3 min, Vector3 max, Color color) => World3D.Box(min, max, color);

    /// <summary>A ball's three great circles in the 3D world, for this frame.</summary>
    [ScriptApi, GraphNode("Draw a ball in 3D", "Drawing", Icon = "pen", Words = "debug show sphere")]
    public void Sphere3D(Vector3 center, float radius, Color color) => World3D.Sphere(center, radius, color);

    /// <summary>Writes <paramref name="text"/> at a place in the 3D world, the same size in pixels however far, for this
    /// frame.</summary>
    [ScriptApi, GraphNode("Write at a place in 3D", "Drawing", Icon = "pen", Words = "debug show text")]
    public void Text3D(Vector3 at, ReadOnlySpan<char> text, Color color) => World3D.Text(at, text, color);

    /// <summary>Writes <paramref name="text"/> on the screen at <paramref name="at"/> pixels from the top left,
    /// <paramref name="scale"/> times the font's size, for this frame.</summary>
    [ScriptApi, GraphNode("Write on the screen", "Drawing", Icon = "pen", Words = "debug show text print")]
    public void Text(Vector2 at, ReadOnlySpan<char> text, Color color, float scale = 1) =>
        Screen.With(textScale: scale).Text2D(at, text, color);

    /// <summary>Writes formatted text on the screen for this frame: <c>debug.Print(new(12, 12), Color.White, $"{fps} fps")</c>.</summary>
    public void Print(Vector2 at, Color color, ref TextBuilder text) => Screen.Text2D(at, text.Text, color);

    /// <summary>Writes a line in a corner of the screen for this frame, stacked with the others there.</summary>
    [ScriptApi, GraphNode("Write in a corner of the screen", "Drawing", Icon = "pen", Words = "debug show text print log watch", IsCommon = true)]
    public void Corner(ScreenCorner corner, ReadOnlySpan<char> text, Color color, int group = 0) => Overlay.Write(corner, group, text, color);

    /// <summary>Shows <paramref name="text"/> under the other messages at the top left for
    /// <paramref name="seconds"/>, then lets it go.</summary>
    public void Show(ReadOnlySpan<char> text, float seconds = 3, Color? color = null)
    {
        if (_messageCount == MostMessages)
        {
            // The oldest goes; its text is kept for the newest to write over.
            var oldest = _messages[0];
            Array.Copy(_messages, 1, _messages, 0, MostMessages - 1);
            _messages[MostMessages - 1] = oldest;
            _messageCount--;
        }
        ref var message = ref _messages[_messageCount++];
        if (message.Text is null || message.Text.Length < text.Length) message.Text = new char[Math.Max(text.Length, TextBuilder.Capacity)];
        text.CopyTo(message.Text);
        message.Length = text.Length;
        message.Left = seconds;
        message.Color = color ?? Color.White;
    }

    /// <summary>Shows formatted text for a while: <c>debug.Show($"saved {count} files")</c>.</summary>
    public void Show(ref TextBuilder text, float seconds = 3, Color? color = null) => Show(text.Text, seconds, color);

    /// <summary>Ages the frame's shapes and messages by <paramref name="seconds"/>: what had none left is gone.</summary>
    internal void BeginFrame(float seconds)
    {
        // Text written for a frame that was not drawn - no GPU, a hidden window - is let go of with it.
        if (!Overlay.IsEmpty) Overlay.Draw(Screen, 1, 1);
        Frame.Advance(seconds);
        var kept = 0;
        for (var at = 0; at < _messageCount; at++)
        {
            var message = _messages[at];
            message.Left -= seconds;
            if (message.Left <= 0) continue;
            // Moved down over what went, the gone one's text kept for the next message.
            (_messages[at], _messages[kept]) = (_messages[kept], message);
            kept++;
        }
        _messageCount = kept;
    }

    internal void BeginStep(float seconds) => Steps.Advance(seconds);

    /// <summary>The messages and the corners' text into the frame, for a screen <paramref name="width"/> by
    /// <paramref name="height"/>.</summary>
    internal void Settle(float width, float height)
    {
        for (var at = 0; at < _messageCount; at++)
        {
            ref readonly var message = ref _messages[at];
            Overlay.Write(ScreenCorner.TopLeft, MessageGroup, message.Text.AsSpan(0, message.Length), message.Color);
        }
        if (!Overlay.IsEmpty) Overlay.Draw(Screen, width, height);
    }
}
