// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Application;
using Fluxion.Core.Credits;
using Fluxion.Core.Graphics;
using Fluxion.Gui;
using Fluxion.Rhi;

namespace Fluxion.Plugins.ImmediateUI;

using Gui = Fluxion.Gui.Gui;

/// <summary>What the engine is, and whose work it is made with: every part someone else made, its licence a click
/// away.</summary>
public sealed class AboutWindow : ToolWindow
{
    private const string LogoFile = "Fluxion.ImmediateUI.Logo.png";
    /// <summary>The logo's width in lines of text, and the window's size in them.</summary>
    private const float LogoLines = 20, WidthInLines = 44, HeightInLines = 34;
    private static readonly string Version = "Version " + GameApplication.EngineVersion;
    private const string Asked = "Made with the work of", Free = "And of those who gave theirs to everyone, asking for no credit";

    private Texture _logo;
    private Vector2 _logoSize;
    private GraphicsDevice? _graphics;

    public override string Title => "About Fluxion";
    public override string Icon => Icons.InfoCircle;
    /// <summary>In the middle of the screen, and never larger than it.</summary>
    protected internal override Vector2 FirstPlace => (Gui.GetIO().DisplaySize - FirstSize) / 2;
    protected internal override Vector2 FirstSize => Vector2.Min(new Vector2(WidthInLines, HeightInLines) * Gui.GetFontSize(), Gui.GetIO().DisplaySize);

    /// <summary>Where the window was last drawn.</summary>
    internal Vector2 Place { get; private set; }
    internal Vector2 Size { get; private set; }

    protected internal override void DrawContents(GameApplication application)
    {
        (Place, Size) = (Gui.GetWindowPos(), Gui.GetWindowSize());
        DrawLogo(application.Graphics);
        var engine = EngineCredits.Engine;
        Gui.TextWrapped(engine.Use);
        Gui.TextLinkOpenURL(engine.Link);
        Gui.SameLine();
        Gui.TextDisabled(Version);
        DrawLicence(engine);
        var free = false;
        Gui.SeparatorText(Asked);
        // By index: walking the list would take memory each frame.
        for (var index = 0; index < EngineCredits.All.Count; index++)
        {
            var credit = EngineCredits.All[index];
            if (credit.IsPublicDomain && !free)
            {
                free = true;
                Gui.SeparatorText(Free);
            }
            Gui.Spacing();
            Gui.PushID(credit.Name);
            Gui.TextLinkOpenURL(credit.Name, credit.Link);
            Gui.SameLine();
            Gui.TextDisabled("by");
            Gui.SameLine();
            Gui.TextUnformatted(credit.Author);
            Gui.TextWrapped(credit.Use);
            DrawLicence(credit);
            Gui.PopID();
        }
    }

    /// <summary>The licence's name, and its text when that is opened.</summary>
    private static void DrawLicence(Credit credit)
    {
        if (!Gui.TreeNode(credit.Licence)) return;
        Gui.TextWrapped(credit.Text);
        Gui.TreePop();
    }

    private void DrawLogo(GraphicsDevice? graphics)
    {
        if (graphics is null) return;
        if (_logo.IsNone)
        {
            using var stream = typeof(AboutWindow).Assembly.GetManifestResourceStream(LogoFile)!;
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var picture = Image.Image.Decode(bytes);
            _logoSize = new(picture.Width, picture.Height);
            _graphics = graphics;
            _logo = graphics.Device.CreateTexture(new TextureDesc
            {
                Width = (uint)picture.Width, Height = (uint)picture.Height, Format = Format.Rgba8Unorm, Usage = Usage.Sampled,
            }, picture.Pixels, LogoFile);
        }
        var room = Gui.GetContentRegionAvail().X;
        var width = Math.Min(LogoLines * Gui.GetFontSize(), room);
        Gui.SetCursorPosX(Gui.GetCursorPosX() + (room - width) / 2);
        Gui.Image(GuiRhiRenderer.TextureId(_logo), _logoSize * (width / _logoSize.X));
    }

    /// <summary>Lets the logo go.</summary>
    internal void Release()
    {
        if (!_logo.IsNone) _graphics!.Device.Destroy(_logo);
        _logo = default;
    }
}
