// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Ecs;

namespace Fluxion.Plugins.UI;

public enum ControlSizeMode : byte { Fit, Fixed, Grow, Percent, Ratio }
public enum ControlPosition : byte { Flow, Anchored }
public enum ControlGrow : byte { Begin, End, Both }
public enum MouseFilter : byte { Stop, Pass, Ignore }
public enum HorizontalAlignment : byte { Left, Center, Right }
public enum VerticalAlignment : byte { Top, Center, Bottom }
public enum BoxDirection : byte { Horizontal, Vertical }
public enum ControlWrap : byte { Words, Newline, None }
public enum FocusMode : byte { None, Click, All }
public enum ViewportSpace : byte { Screen, World }
public enum TextureStretch : byte { Fill, Contain, Cover }
public enum CursorShape : byte { Arrow, Ibeam, Crosshair, PointingHand, ResizeEw, ResizeNs, ResizeNwse, ResizeNesw, ResizeAll, NotAllowed }

public struct ControlSize
{
    public ControlSizeMode Mode;
    public float Value, Min, Max, Weight = 1;

    public ControlSize() { }
    public static ControlSize Fixed(float pixels) => new() { Mode = ControlSizeMode.Fixed, Value = pixels };
    public static ControlSize Grow(float weight = 1) => new() { Mode = ControlSizeMode.Grow, Weight = weight };
    public static ControlSize Percent(float fraction) => new() { Mode = ControlSizeMode.Percent, Value = fraction };
}

public struct Insets
{
    public ushort Left, Top, Right, Bottom;

    public static Insets All(ushort space) => new() { Left = space, Top = space, Right = space, Bottom = space };
}

/// <summary>The layout and input properties of a scene UI entity.</summary>
[Component(Name = "Control", SnakeCaseFields = true)]
[ScriptApi, GraphNode("Control", "Interface", Icon = "crop", Words = "place size on screen")]
public struct Control
{
    public ControlSize Width = new(), Height = new();
    [SavedAs("position")] public ControlPosition Placement;
    public float AnchorLeft, AnchorTop, AnchorRight, AnchorBottom;
    public float OffsetLeft, OffsetTop, OffsetRight, OffsetBottom;
    public ControlGrow GrowHorizontal = ControlGrow.End, GrowVertical = ControlGrow.End;
    public bool Visible = true, Clip;
    public MouseFilter MouseFilter = MouseFilter.Pass;
    [SavedAs("z_index")] public short SortOrder;
    public float Scale = 1;

    public Control() { }

    public static Control Fill() => new() { Placement = ControlPosition.Anchored, AnchorRight = 1, AnchorBottom = 1 };

    [GraphNode("The pointer comes over it", "Interface", Icon = "target", Words = "mouse hover enter", IsCommon = true)]
    [Message] public readonly record struct PointerEntered;

    [GraphNode("The pointer leaves it", "Interface", Icon = "target", Words = "mouse hover exit")]
    [Message] public readonly record struct PointerExited;

    [GraphNode("It is chosen for the keys", "Interface", Icon = "keyboard", Words = "focus selected")]
    [Message] public readonly record struct FocusEntered;

    [GraphNode("It is no longer chosen for the keys", "Interface", Icon = "keyboard", Words = "focus lost")]
    [Message] public readonly record struct FocusExited;
}

[Component(Name = "CanvasLayer", SnakeCaseFields = true)]
public struct CanvasLayer
{
    public short Layer;
    public bool Visible = true;

    public CanvasLayer() { }
}

[Component(Name = "Viewport", SnakeCaseFields = true)]
public struct Viewport
{
    public ViewportSpace Space = ViewportSpace.World;
    public float Width = 320, Height = 180, OffsetX, OffsetY;
    public short Layer;
    public bool Visible = true;

    public Viewport() { }
}

[Component(Name = "BoxContainer", SnakeCaseFields = true)]
public struct BoxContainer
{
    public BoxDirection Direction = BoxDirection.Vertical;
    public ushort Separation, WrapSeparation;
    public bool Wrap;
    public HorizontalAlignment AlignmentX;
    public VerticalAlignment AlignmentY;

    public BoxContainer() { }
}

[Component(Name = "MarginContainer", SnakeCaseFields = true)]
public struct MarginContainer { public Insets Margin; }

[Component(Name = "CenterContainer", SnakeCaseFields = true)]
public struct CenterContainer
{
    public bool Horizontal = true, Vertical = true;
    public CenterContainer() { }
}

[Component(Name = "ScrollContainer", SnakeCaseFields = true)]
public struct ScrollContainer
{
    public bool Horizontal, Vertical = true, Drag = true, Scrollbar = true;
    public ScrollContainer() { }
}

[Component(Name = "PanelContainer", SnakeCaseFields = true)]
public struct PanelContainer
{
    public bool Background = true;
    public PanelContainer() { }
}

[Component(Name = "ColorRect", SnakeCaseFields = true)]
[GraphNode("Coloured rectangle", "Interface", Icon = "marquee", Words = "box fade")]
public struct ColorRect
{
    public Color Color = Color.White;
    public ColorRect() { }
}

[Component(Name = "Label", SnakeCaseFields = true)]
[GraphNode("Label", "Interface", Icon = "documentWords", Words = "text score")]
public struct Label
{
    public Color OutlineColor = Color.Black;
    public ushort OutlineWidth;
    public ControlWrap Wrap;
    public HorizontalAlignment HorizontalAlignment;
    public VerticalAlignment VerticalAlignment;

    public Label() { }
}

[Component(Name = "ThemeOverride", SnakeCaseFields = true)]
public struct ThemeOverride
{
    public bool OverrideFontColor, OverrideFontSize, OverrideFont, OverrideBackground, OverrideBorder, OverrideCorners, OverridePadding;
    [UsedWhen(nameof(OverrideFontColor), "true")] public Color FontColor = Color.White;
    [UsedWhen(nameof(OverrideFontSize), "true")] public ushort FontSize = 16;
    [UsedWhen(nameof(OverrideBackground), "true")] public Color Background = Color.Black;
    [UsedWhen(nameof(OverrideBorder), "true")] public Color BorderColor = Color.White;
    [UsedWhen(nameof(OverrideBorder), "true")] public ushort BorderWidth = 1;
    [UsedWhen(nameof(OverrideCorners), "true")] public float CornerRadius = 4;
    [UsedWhen(nameof(OverridePadding), "true")] public Insets Padding;

    public ThemeOverride() { }
}

[Component(Name = "Button", SnakeCaseFields = true)]
[GraphNode("Button", "Interface", Icon = "buttonAdd", Words = "click")]
public struct Button
{
    public bool Disabled;
    public bool ToggleMode;
    [SavedAs("button_pressed")] public bool Checked;
    public HorizontalAlignment Alignment = HorizontalAlignment.Center;

    public Button() { }

    [GraphNode("The button is pressed", "Interface", Icon = "buttonAdd", Words = "click menu start", IsCommon = true)]
    [Message] public readonly record struct Pressed;

    [GraphNode("The button goes down", "Interface", Icon = "buttonAdd", Words = "click press hold")]
    [Message] public readonly record struct Down;

    [GraphNode("The button comes up", "Interface", Icon = "buttonAdd", Words = "click release")]
    [Message] public readonly record struct Up;

    [GraphNode("It is ticked or not", "Interface", Icon = "checkboxChecked", Words = "toggled checked switch", IsCommon = true)]
    [Message] public readonly record struct Toggled(bool Checked);
}

[Component(Name = "CheckBox", SnakeCaseFields = true)]
[Sends(typeof(Button.Toggled))]
[GraphNode("Check box", "Interface", Icon = "checkboxChecked", Words = "tick yes no")]
public struct CheckBox { public bool Checked, Disabled; }

[Component(Name = "LineEdit", SnakeCaseFields = true)]
[GraphNode("Text field", "Interface", Icon = "documentWords", Words = "type input edit")]
public struct LineEdit
{
    public bool Multiline, Password, Disabled;
    public uint MaxLength;

    [GraphNode("What is typed changes", "Interface", Icon = "documentWords", Words = "text field input")]
    [Message] public readonly record struct TextChanged;

    [GraphNode("What is typed is done", "Interface", Icon = "documentWords", Words = "submitted enter text field", IsCommon = true)]
    [Message] public readonly record struct Submitted;
}

[Component(Name = "Slider", SnakeCaseFields = true)]
[GraphNode("Slider", "Interface", Icon = "sliders", Words = "value volume")]
public struct Slider
{
    public float Min, Max = 100, Value, Step = 1;
    public bool Vertical, Disabled;

    public Slider() { }

    [GraphNode("The slider is moved", "Interface", Icon = "sliders", Words = "value changed volume", IsCommon = true)]
    [Message] public readonly record struct ValueChanged(float Value);
}

[Component(Name = "ProgressBar", SnakeCaseFields = true)]
[GraphNode("Progress bar", "Interface", Icon = "gauge", Words = "health life loading")]
public struct ProgressBar
{
    public float Min, Max = 100, Value;
    public bool ShowPercentage = true;

    public ProgressBar() { }
}

[Component(Name = "Focus", SnakeCaseFields = true)]
public struct Focus
{
    public FocusMode Mode = FocusMode.All;
    public EntityId Up, Down, Left, Right, Next, Previous;
    public Focus() { }
}

[Component(Name = "Popup", SnakeCaseFields = true)]
[GraphNode("Popup", "Interface", Icon = "window", Words = "dialog menu open")]
public struct Popup
{
    public bool Open, Modal = true, CloseOnClickOutside = true, Centered = true;
    public Color Veil = new(0, 0, 0, 0.5f);

    public Popup() { }

    [GraphNode("The popup closes", "Interface", Icon = "window", Words = "closed menu dialog")]
    [Message] public readonly record struct Closed;
}

[Component(Name = "TabContainer", SnakeCaseFields = true)]
public struct TabContainer
{
    public ushort Current, Separation = 4;

    public TabContainer() { }

    [GraphNode("Another tab is opened", "Interface", Icon = "window", Words = "tab changed page")]
    [Message] public readonly record struct TabChanged(int Index);
}

[Component(Name = "RichText", SnakeCaseFields = true)]
public struct RichText
{
    public int VisibleCharacters = -1;
    public float RevealSpeed = 30;

    public RichText() { }
}

[Component(Name = "MouseCursor", SnakeCaseFields = true)]
public struct MouseCursor { public CursorShape Shape; }


[Component(Name = "TextureRect", SnakeCaseFields = true)]
[GraphNode("Picture on the screen", "Interface", Icon = "picture", Words = "texture image")]
public struct TextureRect
{
    public Core.Graphics.Color Tint = Core.Graphics.Color.White;
    public Renderer2D.Region Region = Renderer2D.Region.Full;
    public TextureStretch Stretch;

    public TextureRect() { }
}

[Component(Name = "NinePatchRect", SnakeCaseFields = true)]
public struct NinePatchRect
{
    public Core.Graphics.Color Tint = Core.Graphics.Color.White;
    public Renderer2D.Region Region = Renderer2D.Region.Full;
    public float SourceLeft = 0.25f, SourceTop = 0.25f, SourceRight = 0.25f, SourceBottom = 0.25f;
    public Insets PatchMargin = Insets.All(8);

    public NinePatchRect() { }
}

[Component(Name = "Appearance", SnakeCaseFields = true)]
public struct UiAppearance
{
    [SavedAs("modulate")] public Core.Graphics.Color Tint = Core.Graphics.Color.White;
    public bool Visible = true;

    public UiAppearance() { }
}
