// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Buffers.Text;
using Fluxion.Core.Resources;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.Renderer2D;
using Fluxion.RendererCore.UI;
using UiColor = Fluxion.RendererCore.UI.Color;
using GameColor = Fluxion.Core.Graphics.Color;
using UiImage = Fluxion.RendererCore.UI.Image;
using UiScale = Fluxion.RendererCore.UI.Scale;
using UiFocus = Fluxion.RendererCore.UI.Focus;

namespace Fluxion.Plugins.UI;

/// <summary>Declares the active scene's control trees in Fluxion UI and routes input to the entities that own them.</summary>
internal sealed partial class ControlTree
{
    /// <summary>How often what gone controls kept is let go, in frames.</summary>
    private const int SweepEvery = 120;
    internal const int IdLength = 21;
    private const int MaxTreeDepth = Limits.MaxDepth - 8;
    private readonly List<Entity> _roots = [];
    private List<Entity> _last = [], _drawn = [];
    private readonly Dictionary<EntityId, Interaction> _input = [];
    private readonly List<EntityId> _removed = [];
    private readonly ControlTexts _text;
    private readonly GameWorld _world;
    /// <summary>The kinds that plugins and the game added; the service's own list, which grows while the tree stands.</summary>
    internal List<ControlKind> Kinds = [];
    private Entity _tooltip;
    private float _rested;
    private int _frames;
    private InterfaceAssets? _assets;
    private SceneThemes? _themes;
    private float _scale;
    /// <summary>The project's, whose tooltips are drawn.</summary>
    internal UISettings Settings = new();
    /// <summary>The smallest any letters are drawn.</summary>
    internal ushort LeastFontSize;
    private Entity _worldRoot;
    internal Func<Entity, InterfaceAssets.Picture?>? ViewPicture;
    /// <summary>Whether a control's own shader can be drawn; none where nothing is drawn.</summary>
    internal Func<CanvasShader, bool>? CanDraw;
    private readonly List<ShadedControl> _shaded = [];
    private readonly ControlShaderValues _shaderValues;

    private record struct Interaction(bool Hovered, bool Held, bool Focused, bool PopupWasOpen);

    public ControlTree(GameWorld world)
    {
        _world = world;
        _text = world.ModuleOrAdd<ControlTexts>();
        _shaderValues = world.ModuleOrAdd<ControlShaderValues>();
    }

    /// <summary>The controls the last <see cref="Draw"/> left to their own shaders, which its custom commands name.</summary>
    public ReadOnlySpan<ShadedControl> Shaded => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_shaded);

    /// <summary>The controls the last <see cref="Draw"/> drew, each before those that hang from it.</summary>
    public IReadOnlyList<Entity> Shown => _last;

    /// <summary>Whether a control shown on the screen itself has a shader that reads what is under it.</summary>
    public bool ReadsScreen(ResourceManager resources)
    {
        foreach (var chunk in _world.Entities.Query<Control, ControlShader>())
        {
            var shaders = chunk.Column<ControlShader>(1);
            var entities = chunk.Entities;
            for (var index = 0; index < shaders.Length; index++)
                if (resources.Get(shaders[index].Shader) is { ReadsScreen: true } && _world.EntityOf(entities[index]) is var entity
                    && Visible(entity) && World2DOwnership.Of(entity).IsNone) return true;
        }
        return false;
    }

    public static ReadOnlySpan<byte> Id(Entity entity, Span<byte> storage) => Id(entity.Id, storage);

    private static ReadOnlySpan<byte> Id(EntityId entity, Span<byte> storage)
    {
        if (entity.IsNone) return [];
        storage[0] = (byte)'#';
        Utf8Formatter.TryFormat(entity.Value, storage[1..], out var written);
        return storage[..(written + 1)];
    }

    public void Process(Ui ui, float seconds)
    {
        var tooltip = Entity.None;
        Span<byte> nameBuffer = stackalloc byte[IdLength];
        foreach (var entity in _last)
        {
            var id = Id(entity, nameBuffer);
            var hovered = ui.IsPointerOver(id);
            var focused = ui.IsFocused(id);
            var tracked = _input.TryGetValue(entity.Id, out var old);
            var open = entity.TryGet<Popup>(out var popup);
            if (!hovered && !focused && !tracked && !open && !entity.Has<TabContainer>()) continue;
            if (!entity.TryGet<Control>(out var control) || !Visible(entity))
            {
                _input.Remove(entity.Id);
                if (old.Hovered) entity.Send(new Control.PointerExited());
                if (old.Focused) entity.Send(new Control.FocusExited());
                if (old.PopupWasOpen && open && !popup.Value.Open) entity.Send(new Popup.Closed());
                continue;
            }
            var acceptsInput = AcceptsInput(entity);
            var interactive = acceptsInput && control.Value.MouseFilter != MouseFilter.Ignore;
            var held = interactive && (hovered || focused || old.Held) && ui.IsElementPressed(id);
            var opening = open && popup.Value.Open;
            if (opening && acceptsInput)
            {
                var outside = ui.PointerState().State == PointerState.PressedThisFrame && !ui.IsPointerWithin(id);
                if (ui.EscapePressed() || popup.Value.CloseOnClickOutside && outside)
                {
                    popup.Value.Open = false;
                    opening = false;
                }
            }

            if (hovered || held || focused || opening) _input[entity.Id] = new(hovered, held, focused, opening);
            else if (tracked) _input.Remove(entity.Id);
            if (hovered && !_text.Bytes(entity.Id, ControlTexts.Member.Tooltip).IsEmpty &&
                (tooltip.IsNone || entity.IsDescendantOf(tooltip))) tooltip = entity;
            if (!interactive) continue;

            if (hovered && !old.Hovered) entity.Send(new Control.PointerEntered());
            if (!hovered && old.Hovered) entity.Send(new Control.PointerExited());
            if (focused && !old.Focused) entity.Send(new Control.FocusEntered());
            if (!focused && old.Focused) entity.Send(new Control.FocusExited());
            if (old.PopupWasOpen && !opening) entity.Send(new Popup.Closed());
            if (!entity.IsActive) continue;

            var clicked = (hovered || focused || old.Held) && ui.IsElementReleased(id);
            ApplyInput(ui, entity, id, clicked, held, old.Held, focused);
        }

        _rested = tooltip == _tooltip ? _rested + seconds : 0;
        _tooltip = tooltip;
    }

    /// <summary>The kind of a plugin's own that a control is: the first added of those it is; null for none.</summary>
    private ControlKind? KindOf(Entity entity)
    {
        for (var index = 0; index < Kinds.Count; index++)
            if (Kinds[index].IsOn(entity)) return Kinds[index];
        return null;
    }

    private static bool Visible(Entity entity)
    {
        for (var parent = entity; !parent.IsNone; parent = parent.Parent)
        {
            if (!parent.IsActive || parent.TryGet<Control>(out var control) && !control.Value.Visible ||
                parent.TryGet<UiAppearance>(out var looks) && !looks.Value.Visible ||
                parent.TryGet<Popup>(out var popup) && !popup.Value.Open ||
                parent.TryGet<CanvasLayer>(out var layer) && !layer.Value.Visible ||
                parent.TryGet<Viewport>(out var viewport) && !viewport.Value.Visible) return false;
        }
        return true;
    }

    public void Draw(Ui ui, Vector2 extent, float scale, float seconds, InterfaceAssets? assets, SceneThemes? themes, Entity worldRoot = default)
    {
        (_assets, _themes, _scale) = (assets, themes, scale);
        _worldRoot = worldRoot;
        _roots.Clear();
        _shaded.Clear();
        var hasWorlds = !worldRoot.IsNone;
        if (!hasWorlds)
            foreach (var chunk in _world.Entities.Query<RenderView2D>())
                if (!chunk.Entities.IsEmpty) { hasWorlds = true; break; }
        foreach (var chunk in _world.Entities.Query<Control>())
        {
            var controls = chunk.Column<Control>(0);
            var entities = chunk.Entities;
            for (var index = 0; index < controls.Length; index++)
            {
                if (!controls[index].Visible) continue;
                var entity = _world.EntityOf(entities[index]);
                if (hasWorlds && World2DOwnership.Of(entity) != worldRoot) continue;
                if (!entity.Has<CanvasLayer>() && !entity.Has<Viewport>()) continue;
                if (entity.Parent.Has<Control>() || !Visible(entity)) continue;
                _roots.Add(entity);
            }
        }

        _drawn.Clear();
        foreach (var entity in _roots) DrawRoot(ui, entity, extent, scale, seconds);
        if (!_tooltip.IsNone && _rested >= Settings.TooltipDelay && Visible(_tooltip))
            DrawTooltip(ui);
        (_last, _drawn) = (_drawn, _last);

        if (++_frames % SweepEvery != 0) return;
        _text.Sweep();
        _shaderValues.Sweep();
        _removed.Clear();
        foreach (var id in _input.Keys)
            if (!_world.Entities.IsAlive(id)) _removed.Add(id);
        foreach (var id in _removed) _input.Remove(id);
    }

    /// <summary>The layer an open popup is on, over those of the scene's own.</summary>
    private const short PopupLayer = 900;

    internal static short LayerOfPopup(int sortOrder) => (short)Math.Clamp(PopupLayer + sortOrder, PopupLayer, short.MaxValue);

    private static bool AcceptsInput(Entity entity) => Processing.Runs(entity);

    private unsafe void DrawRoot(Ui ui, Entity entity, Vector2 extent, float scale, float seconds)
    {
        var layer = entity.TryGet<CanvasLayer>(out var canvas) ? canvas.Value.Layer : (short)0;
        var size = extent;
        var offset = Vector2.Zero;
        if (!entity.Has<CanvasLayer>() && entity.TryGet<Viewport>(out var view))
        {
            layer = view.Value.Layer;
            size = new(view.Value.Width > 0 ? view.Value.Width : extent.X,
                view.Value.Height > 0 ? view.Value.Height : extent.Y);
            offset = new(view.Value.OffsetX, view.Value.OffsetY);
            if (view.Value.Space == ViewportSpace.World)
            {
                if (!entity.TryGet<Transform2D>(out var transform)) return;
                var position = transform.Value.Position;
                if (_world.TryGetModule<Transforms2D>(out var transforms) &&
                    transforms.TryResolve(entity.Id, transform.Value, _world.Time.Alpha, out var placed)) position = placed.Position;
                var screen = _world.TryGetModule<Scene2D>(out var scene)
                    ? scene.ViewOn(_worldRoot, extent.X * scale, extent.Y * scale).ToScreen(position) : position;
                offset += screen / scale - size / 2;
            }
        }

        var floating = new Floating { Attach = Attach.Root, Offset = offset, ZIndex = layer };
        DrawNode(ui, entity, 0, seconds, &floating, size);
    }

    private unsafe void DrawNode(Ui ui, Entity entity, int depth, float seconds, Floating* root = null, Vector2 rootSize = default, string inheritedTheme = "")
    {
        if (depth >= MaxTreeDepth || !entity.IsActive || !entity.TryGet<Control>(out var control) || !control.Value.Visible) return;
        if (entity.TryGet<TouchButton>(out var touch) && touch.Value.Visibility == TouchButtonVisibility.TouchscreenOnly &&
            !_world.Input.Touch.HasTouchscreen) return;
        var hasAppearance = entity.TryGet<UiAppearance>(out var appearance);
        if (hasAppearance && !appearance.Value.Visible) return;
        var ownTheme = _text.Get(entity.Id, ControlTexts.Member.Theme);
        var themePath = ownTheme.Length > 0 ? ownTheme : inheritedTheme;
        var isPopup = entity.TryGet<Popup>(out var popup);
        if (isPopup && !popup.Value.Open) return;
        var value = control.Value;
        var id = Id(entity, stackalloc byte[IdLength]);
        var declaration = new Declaration
        {
            Width = ToSizing(value.Width),
            Height = ToSizing(value.Height),
            ZIndex = value.SortOrder,
            Capture = value.MouseFilter == MouseFilter.Stop,
            Passthrough = value.MouseFilter == MouseFilter.Ignore,
            Direction = Direction.TopToBottom,
            Clip = new Clip { Horizontal = value.Clip, Vertical = value.Clip },
        };
        Floating floating = default;
        Fractions fractions = default;
        if (root != null)
        {
            declaration.Floating = root;
            declaration.Width = Sizing.Fixed(rootSize.X);
            declaration.Height = Sizing.Fixed(rootSize.Y);
            declaration.Passthrough = value.MouseFilter != MouseFilter.Stop;
        }
        else if (value.Placement == ControlPosition.Anchored)
        {
            var across = value.AnchorRight > value.AnchorLeft;
            var down = value.AnchorBottom > value.AnchorTop;
            if (across) declaration.Width = Stretch(value.Width, value.AnchorRight - value.AnchorLeft, value.OffsetRight - value.OffsetLeft);
            if (down) declaration.Height = Stretch(value.Height, value.AnchorBottom - value.AnchorTop, value.OffsetBottom - value.OffsetTop);
            fractions = new()
            {
                ElementX = across ? 0 : Pivot(value.GrowHorizontal),
                ElementY = down ? 0 : Pivot(value.GrowVertical),
                TargetX = value.AnchorLeft, TargetY = value.AnchorTop,
            };
            floating = new Floating { Fractions = &fractions, Offset = new(value.OffsetLeft, value.OffsetTop),
                Clip = FloatClip.LikeChildren };
            declaration.Floating = &floating;
        }
        if (isPopup)
        {
            if (popup.Value.Modal)
            {
                var veil = new Floating { Attach = Attach.Root, ZIndex = PopupLayer - 1 };
                ui.Empty(new Declaration { Width = Sizing.Grow(), Height = Sizing.Grow(), Capture = true,
                    Floating = &veil, BackgroundColor = ToColor(popup.Value.Veil) });
            }
            if (popup.Value.Centered)
            {
                fractions = new Fractions { ElementX = 0.5f, ElementY = 0.5f, TargetX = 0.5f, TargetY = 0.5f };
                floating = new Floating { Attach = Attach.Root, Fractions = &fractions };
                declaration.Floating = &floating;
            }
            else if (declaration.Floating == null) declaration.Floating = &floating;
            declaration.Floating->ZIndex = LayerOfPopup(value.SortOrder);
            declaration.Floating->Clip = FloatClip.None;
        }

        Ink tint = default;
        if (root != null)
        {
            var color = GameColor.White;
            for (var at = entity; !at.IsNone; at = at.Parent)
                if (at.TryGet<UiAppearance>(out var own))
                    color = Multiply(color, own.Value.Tint);
            if (color != GameColor.White)
            {
                tint = new Ink { Opacity = 1, Tint = ToColor(color) };
                declaration.Ink = &tint;
            }
        }
        else if (hasAppearance)
        {
            tint = new Ink { Opacity = 1, Tint = ToColor(appearance.Value.Tint) };
            declaration.Ink = &tint;
        }

        var zoom = new UiScale { Factor = value.Scale, Pivot = new Vector2(0.5f) };
        if (float.IsFinite(value.Scale) && value.Scale > 0 && value.Scale != 1) declaration.Scale = &zoom;
        var scrollbar = new Scrollbar();
        LayoutChildren(entity, ref declaration, &scrollbar);

        var isButton = entity.TryGet<Button>(out var button);
        var isCheck = entity.TryGet<CheckBox>(out var check);
        var isSlider = entity.TryGet<Slider>(out var slider);
        var isField = entity.TryGet<LineEdit>(out var field);
        var kind = KindOf(entity);
        var disabled = isButton && button.Value.Disabled || isCheck && check.Value.Disabled ||
            isSlider && slider.Value.Disabled || isField && field.Value.Disabled || kind?.Disabled(entity) == true;
        var acceptsInput = AcceptsInput(entity);
        if (!acceptsInput)
        {
            declaration.Capture = false;
            declaration.Passthrough = true;
        }
        var pressable = acceptsInput && !disabled && value.MouseFilter != MouseFilter.Ignore && (isButton || isCheck || isSlider || isField || kind is { TakesInput: true });
        UiFocus focus = default;
        var hasFocus = entity.TryGet<Focus>(out var requested);
        var focusMode = hasFocus ? requested.Value.Mode : pressable ? FocusMode.All : FocusMode.None;
        byte* links = stackalloc byte[6 * IdLength];
        if (acceptsInput && !disabled && value.MouseFilter != MouseFilter.Ignore && focusMode != FocusMode.None)
        {
            focus.NotATabStop = focusMode == FocusMode.Click;
            var neighbors = hasFocus ? requested.Value : default;
            var directions = isSlider ? slider.Value.Vertical ? ControlDirections.Vertical : ControlDirections.Horizontal : kind?.DirectionsOf(entity) ?? default;
            var keepsSideways = (directions & ControlDirections.Horizontal) != 0;
            var keepsUpAndDown = (directions & ControlDirections.Vertical) != 0;
            focus.Left = FocusLink(keepsSideways ? entity.Id : neighbors.Left, links);
            focus.Right = FocusLink(keepsSideways ? entity.Id : neighbors.Right, links + IdLength);
            focus.Up = FocusLink(keepsUpAndDown ? entity.Id : neighbors.Up, links + 2 * IdLength);
            focus.Down = FocusLink(keepsUpAndDown ? entity.Id : neighbors.Down, links + 3 * IdLength);
            focus.Next = FocusLink(neighbors.Next, links + 4 * IdLength);
            focus.Previous = FocusLink(neighbors.Previous, links + 5 * IdLength);
            declaration.Focus = &focus;
        }
        if (pressable)
        {
            declaration.Capture = true;
            declaration.Cursor = (byte)(isField ? Cursor.Ibeam : Cursor.PointingHand);
        }
        if (value.MouseFilter != MouseFilter.Ignore && entity.TryGet<MouseCursor>(out var cursor))
            declaration.Cursor = (byte)((byte)cursor.Value.Shape + 1);

        var look = kind is not null ? kind.Look : isButton || isCheck ? Look.Button : isField ? Look.Well : isSlider || entity.Has<ProgressBar>()
            ? Look.Groove : isPopup ? Look.Popup : entity.TryGet<PanelContainer>(out var panel) && panel.Value.Background ? Look.Panel : Look.Default;
        var themed = _themes?.ActiveFor(themePath) == true;
        byte state = look != Look.Default || themed ? Ui.StateOf(!disabled, ui.IsPointerOver(id), ui.IsElementPressed(id),
            isButton && button.Value.Checked || isCheck && check.Value.Checked || kind?.Selected(entity) == true, false) : (byte)State.Normal;
        var style = new TextStyle { FontSize = 16, Color = look == Look.Default ? ui.Ink(Inks.Text) : ui.LookText((byte)look, state) };
        if (look != Look.Default) declaration = ui.Dress(declaration, (byte)look, state);
        if (entity.TryGet<ColorRect>(out var rect)) declaration.BackgroundColor = ToColor(rect.Value.Color);
        var styled = default(SceneThemes.Style);
        if (themed)
        {
            var role = kind is not null ? kind.Role : isButton ? "Button" : isCheck ? "CheckBox" : isField ? "LineEdit" : isSlider ? "Slider" :
                entity.Has<ProgressBar>() ? "ProgressBar" : isPopup || entity.Has<PanelContainer>() ? "Panel" : "Label";
            styled = _themes!.Resolve(themePath, role, _text.Get(entity.Id, ControlTexts.Member.Variation), state, ui.IsFocused(id));
            ApplySceneTheme(styled, role != "Label", ref declaration, ref style);
        }
        if (entity.TryGet<ThemeOverride>(out var theme))
        {
            ApplyTheme(theme.Value, ref declaration, ref style);
            if (theme.Value.OverrideFont && _assets is not null) style.Font = _assets.LoadFont(_text.Get(entity.Id, ControlTexts.Member.Font));
        }
        style.FontSize = Math.Max(style.FontSize, LeastFontSize);
        var image = default(UiImage);
        var slice = default(NineSlice);
        var picture = ApplyPicture(entity, ref declaration, &image, &slice);
        if (declaration.Image == null) ApplyThemePicture(styled, ref declaration, &image, &slice);
        ApplyShader(entity, picture, ref declaration);
        if (entity.TryGet<Label>(out var label))
        {
            declaration.AlignX = (byte)label.Value.HorizontalAlignment;
            declaration.AlignY = (byte)label.Value.VerticalAlignment;
            style.Alignment = (byte)label.Value.HorizontalAlignment;
            style.Wrap = (byte)label.Value.Wrap;
            style.Outline = new Outline { Color = ToColor(label.Value.OutlineColor), Width = label.Value.OutlineWidth };
        }
        if (isButton)
        {
            declaration.AlignX = (byte)button.Value.Alignment;
            declaration.AlignY = AlignY.CenterY;
            declaration.Direction = Direction.LeftToRight;
            declaration.Gap = 6;
        }
        if (isCheck && !entity.Has<BoxContainer>())
        {
            declaration.Direction = Direction.LeftToRight;
            declaration.AlignY = AlignY.CenterY;
            declaration.Gap = 8;
        }
        if (isField && (disabled || !acceptsInput || value.MouseFilter == MouseFilter.Ignore))
        {
            var text = _text.Bytes(entity.Id);
            if (text.IsEmpty) text = _text.Bytes(entity.Id, ControlTexts.Member.Placeholder);
            else if (field.Value.Password) text = "••••"u8;
            fixed (byte* bytes = id)
            {
                declaration.Id = new Str(bytes, (nuint)id.Length);
                ui.Open(declaration);
            }
            ui.Text(text, style);
            ui.Close();
            _drawn.Add(entity);
            return;
        }
        _drawn.Add(entity);
        fixed (byte* bytes = id)
        {
            declaration.Id = new Str(bytes, (nuint)id.Length);
            if (isField && acceptsInput && !disabled && value.MouseFilter != MouseFilter.Ignore)
            {
                DrawField(ui, declaration, field.Value, entity, id, style);
                return;
            }
            ui.Open(declaration);
        }
        try
        {
            DrawContent(ui, entity, style, seconds, isButton, isCheck, isCheck && check.Value.Checked, isSlider ? slider.Value : null, themePath, state);
            kind?.DrawOn(new ControlDrawing(this, themePath, ui, entity, style, state, seconds, ui.BoxOf(id, out var box) ? new Vector2(box.Width, box.Height) / _scale : default));
            if (entity.TryGet<TabContainer>(out var tabs)) DrawTabs(ui, entity, tabs.Value, depth, seconds, themePath);
            else foreach (var child in entity.Children) DrawNode(ui, child, depth + 1, seconds, inheritedTheme: themePath);
        }
        finally { ui.Close(); }
    }

    private static unsafe Str FocusLink(EntityId id, byte* bytes) =>
        new(bytes, (nuint)Id(id, new Span<byte>(bytes, IdLength)).Length);

    private static GameColor Multiply(GameColor a, GameColor b) => new(a.R * b.R, a.G * b.G, a.B * b.B, a.A * b.A);

    private void ApplySceneTheme(SceneThemes.Style theme, bool surface, ref Declaration declaration, ref TextStyle style)
    {
        if (theme.Text is { } text) style.Color = text;
        if (theme.Size is { } size) style.FontSize = size;
        if (theme.Font is not null && _assets is not null) style.Font = _assets.LoadFont(theme.Font);
        if (!surface) return;
        if (theme.Background is { } background) declaration.BackgroundColor = background;
        if (theme.BorderColor is { } borderColor) declaration.Border.Color = borderColor;
        if (theme.Border is { } border) declaration.Border.Width = Padding.All(border);
        if (theme.Corners is { } corners) declaration.CornerRadius = corners;
        if (theme.Padding is { } padding) declaration.Padding = padding;
    }

    private unsafe void ApplyThemePicture(SceneThemes.Style style, ref Declaration declaration, UiImage* image, NineSlice* slice)
    {
        if (style.Texture is null || _assets?.LoadPicture(style.Texture) is not { } picture) return;
        *image = MakeImage(picture, Region.Full, GameColor.White);
        if (style.Tint is { } tint) image->Tint = tint;
        if (style.PatchMargin is { } margin)
        {
            var cut = style.Slices ?? new Vector4(0.25f);
            *slice = new NineSlice { SourceLeft = cut.X, SourceRight = cut.Y, SourceTop = cut.Z, SourceBottom = cut.W, Border = margin };
            image->NineSlice = slice;
        }
        declaration.Image = image;
    }

    /// <summary>Leaves the control to its own shader, in place of its colour or its <paramref name="picture"/>.</summary>
    private unsafe void ApplyShader(Entity entity, InterfaceAssets.Picture? picture, ref Declaration declaration)
    {
        if (CanDraw is null || _assets is null || !entity.TryGet<ControlShader>(out var own)
            || _assets.Resources.Get(own.Value.Shader) is not { } shader) return;
        var values = _shaderValues.Of(entity.Id);
        ShadedControl shaded;
        if (picture is { } shown && entity.TryGet<TextureRect>(out var rect))
        {
            var region = rect.Value.Region;
            shaded = new(shader, values, _assets.TextureOf(shown), new(region.U0, region.V0, region.U1, region.V1), ControlShaderValues.NumbersOf(rect.Value.Tint));
        }
        else if (entity.TryGet<ColorRect>(out var plain) && !entity.Has<TextureRect>())
            shaded = new(shader, values, default, new(0, 0, 1, 1), ControlShaderValues.NumbersOf(plain.Value.Color));
        else if (KindOf(entity) is not null) shaded = new(shader, values, default, new(0, 0, 1, 1), ControlShaderValues.NumbersOf(GameColor.White));
        else return;
        if (!CanDraw(shader)) return;
        values?.TakePictures(shader, _assets);
        declaration.Image = null;
        declaration.BackgroundColor = default;
        declaration.Custom = ShadedControl.CommandOf(_shaded.Count);
        _shaded.Add(shaded);
    }

    /// <summary>Gives the declaration the control's picture; returns the one a <see cref="TextureRect"/> shows.</summary>
    private unsafe InterfaceAssets.Picture? ApplyPicture(Entity entity, ref Declaration declaration, UiImage* image, NineSlice* slice)
    {
        if (_assets is null) return null;
        var view = entity.TryGet<ViewTexture>(out var source) ? ViewPicture?.Invoke(_world.EntityOf(source.Value.View)) : null;
        if (entity.TryGet<TextureRect>(out var rect) && (view ?? _assets.LoadPicture(_text.Get(entity.Id, ControlTexts.Member.Texture))) is { } picture)
        {
            *image = MakeImage(picture, rect.Value.Region, rect.Value.Tint);
            declaration.Image = image;
            var ratio = image->Source.Height > 0 ? image->Source.Width * picture.Width / (image->Source.Height * picture.Height) : 1;
            if (rect.Value.Stretch == TextureStretch.Contain) declaration.Contain = ratio;
            if (rect.Value.Stretch == TextureStretch.Cover) declaration.Cover = ratio;
            return picture;
        }
        if (entity.TryGet<NinePatchRect>(out var patch) && _assets.LoadPicture(_text.Get(entity.Id, ControlTexts.Member.Texture)) is { } nine)
        {
            *image = MakeImage(nine, patch.Value.Region, patch.Value.Tint);
            *slice = new NineSlice { SourceLeft = patch.Value.SourceLeft, SourceRight = patch.Value.SourceRight,
                SourceTop = patch.Value.SourceTop, SourceBottom = patch.Value.SourceBottom, Border = ToPadding(patch.Value.PatchMargin) };
            image->NineSlice = slice;
            declaration.Image = image;
        }
        return null;
    }

    private static UiImage MakeImage(InterfaceAssets.Picture picture, Region region, GameColor tint) => new()
    {
        Texture = picture.Slot, Tint = ToColor(tint),
        Source = new Box { X = region.U0, Y = region.V0,
            Width = region.U1 - region.U0, Height = region.V1 - region.V0 },
    };

    private static float Pivot(ControlGrow grow) => grow switch { ControlGrow.Begin => 1, ControlGrow.Both => 0.5f, _ => 0 };

    private static Sizing ToSizing(ControlSize size) => size.Mode switch
    {
        ControlSizeMode.Fixed => Sizing.Fixed(Math.Max(0, size.Value)),
        ControlSizeMode.Grow => new Sizing { Kind = SizingKind.GrowKind, Weight = size.Weight, Min = size.Min, Max = size.Max },
        ControlSizeMode.Percent => Stretch(size, size.Value, 0),
        ControlSizeMode.Ratio => new Sizing { Kind = SizingKind.RatioKind, Fraction = size.Value, Min = size.Min, Max = size.Max },
        _ => Sizing.Fit(size.Min, size.Max),
    };

    private static Sizing Stretch(ControlSize size, float part, float extra) =>
        new() { Kind = SizingKind.PercentKind, Fraction = part, Extra = extra, Min = size.Min, Max = size.Max };

    private static UiColor ToColor(GameColor color) => new(color.R, color.G, color.B, color.A);

    private static Padding ToPadding(Insets padding) =>
        new() { Left = padding.Left, Top = padding.Top, Right = padding.Right, Bottom = padding.Bottom };

    private static unsafe void LayoutChildren(Entity entity, ref Declaration declaration, Scrollbar* bar)
    {
        if (entity.TryGet<BoxContainer>(out var box))
        {
            declaration.Direction = (byte)box.Value.Direction;
            declaration.Gap = box.Value.Separation;
            declaration.Wrap = box.Value.Wrap;
            declaration.WrapGap = box.Value.WrapSeparation;
            declaration.AlignX = (byte)box.Value.AlignmentX;
            declaration.AlignY = (byte)box.Value.AlignmentY;
        }
        if (entity.TryGet<MarginContainer>(out var margin)) declaration.Padding = ToPadding(margin.Value.Margin);
        if (entity.TryGet<CenterContainer>(out var center))
        {
            if (center.Value.Horizontal) declaration.AlignX = AlignX.CenterX;
            if (center.Value.Vertical) declaration.AlignY = AlignY.CenterY;
        }
        if (entity.TryGet<ScrollContainer>(out var scroll))
            declaration.Clip = new Clip { Horizontal = scroll.Value.Horizontal, Vertical = scroll.Value.Vertical,
                ScrollX = scroll.Value.Horizontal, ScrollY = scroll.Value.Vertical, NoDragScroll = !scroll.Value.Drag,
                Scrollbar = scroll.Value.Scrollbar ? bar : null };
    }

    private static void ApplyTheme(ThemeOverride theme, ref Declaration declaration, ref TextStyle style)
    {
        if (theme.OverrideFontColor) style.Color = ToColor(theme.FontColor);
        if (theme.OverrideFontSize) style.FontSize = theme.FontSize;
        if (theme.OverrideBackground) declaration.BackgroundColor = ToColor(theme.Background);
        if (theme.OverrideBorder) declaration.Border = new Border { Color = ToColor(theme.BorderColor), Width = Padding.All(theme.BorderWidth) };
        if (theme.OverrideCorners) declaration.CornerRadius = Corners.All(theme.CornerRadius);
        if (theme.OverridePadding) declaration.Padding = ToPadding(theme.Padding);
    }

    private unsafe void DrawTooltip(Ui ui)
    {
        var floating = new Floating { Attach = Attach.Root, KeepOnScreen = true, ZIndex = short.MaxValue,
            Offset = ui.PointerState().Position / _scale + Settings.TooltipOffset };
        var declaration = ui.Dress(new Declaration { Width = Sizing.Fit(0, Settings.TooltipWidth), Passthrough = true, Floating = &floating }, Look.Tooltip, State.Normal);
        var text = new TextStyle { FontSize = 16, Color = ui.LookText(Look.Tooltip, State.Normal) };
        if (_themes is not null && _themes.ActiveFor(""))
            ApplySceneTheme(_themes.Resolve("", "Tooltip", "", State.Normal, false), true, ref declaration, ref text);
        text.FontSize = Math.Max(text.FontSize, LeastFontSize);
        ui.Open(declaration);
        ui.Text(_text.Bytes(_tooltip.Id, ControlTexts.Member.Tooltip), text);
        ui.Close();
    }
}
