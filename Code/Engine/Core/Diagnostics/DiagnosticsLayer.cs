// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.DebugDraw;
using Fluxion.Rhi;
using DebugFont = Fluxion.DebugDraw.Font;
using DebugRenderer = Fluxion.DebugDraw.Renderer;
using DebugColor = Fluxion.DebugDraw.Color;

namespace Fluxion.Core.Diagnostics;

/// <summary>The engine's own picture over everything: the <see cref="ErrorDisplay"/> while the developer console is
/// closed, or the whole window black with the error that stopped the game. Its renderer is made the first time it has
/// something to draw, so a game with no errors pays nothing for it.</summary>
internal sealed class DiagnosticsLayer(GraphicsDevice graphics, ErrorDisplay errors, Func<bool> consoleShown) : RenderLayer, IDisposable
{
    private const float HeadingScale = 3, MessageScale = 2, TraceScale = 1, Margin = 24, Gap = 12;
    private static readonly DebugColor Heading = DebugColor.Hex(0xFF5040), Message = DebugColor.White, Trace = DebugColor.Hex(0xA0A0A0), Hint = DebugColor.Hex(0x808080);

    private readonly Canvas _canvas = new();
    private readonly List<(string Text, LogLevel Level)> _lines = [];
    private DebugRenderer? _renderer;

    /// <summary>The error that stopped the game, drawn alone over a black window; null while it runs.</summary>
    public Exception? Fatal { get; set; }

    public override int Order => RenderOrder.Diagnostics;
    public override bool CoversWindow => true;
    public override bool MovesOnItsOwn => ErrorDisplay.ShowErrors.Value && errors.MessageCount > 0;

    public override void Render(GraphicsDevice device, in RenderTarget target)
    {
        _canvas.Clear();
        var screen = _canvas.Pen().Screen();
        float width = target.Width, height = target.Height;
        var drawn = Fatal is { } fatal ? DrawFatal(screen, fatal, width, height) : !consoleShown() && errors.Draw(screen, width, height);
        if (!drawn && target.Clear is null) return;
        _renderer ??= new DebugRenderer(graphics.Device, new RendererOptions(GraphicsDevice.ColorFormat));
        _renderer.Draw(_canvas, new Target(target.Texture, target.Surface, default, target.Clear), new View(System.Numerics.Matrix4x4.Identity, width, height));
    }

    private bool DrawFatal(Pen screen, Exception fatal, float width, float height)
    {
        var y = Margin;
        y = Write(screen, "The game stopped", HeadingScale, Heading, y, width, height);
        y = Write(screen, $"{fatal.GetType().Name}: {fatal.Message}", MessageScale, Message, y + Gap, width, height);
        if (fatal.StackTrace is { } trace) Write(screen, trace, TraceScale, Trace, y + Gap, width, height - DebugFont.LineHeight * MessageScale - Margin);
        screen.With(textScale: MessageScale, textShadow: false)
            .Text(new(Margin, height - Margin - DebugFont.LineHeight * MessageScale, 0), "Close the window to quit. The log has it all.", Hint);
        return true;
    }

    /// <summary>Text wrapped to the window from <paramref name="y"/> down, as far as <paramref name="bottom"/>;
    /// gives where the next line goes.</summary>
    private float Write(Pen screen, string text, float scale, DebugColor color, float y, float width, float bottom)
    {
        var columns = Math.Max((int)((width - 2 * Margin) / (DebugFont.Advance * scale)), 1);
        _lines.Clear();
        ErrorDisplay.Wrap(text, LogLevel.Error, columns, _lines);
        var pen = screen.With(textScale: scale, textShadow: false);
        var lineHeight = DebugFont.LineHeight * scale;
        foreach (var (line, _) in _lines)
        {
            if (y + lineHeight > bottom) break;
            pen.Text(new(Margin, y, 0), line, color);
            y += lineHeight;
        }
        return y;
    }

    /// <summary>Lets go of the renderer; the device does it too, with every layer of its own, so twice is nothing.</summary>
    public void Dispose()
    {
        _renderer?.Dispose();
        _renderer = null;
    }
}
