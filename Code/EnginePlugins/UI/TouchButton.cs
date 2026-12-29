// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Input;
using Fluxion.Core.Messages;
using Fluxion.Core.Scripting;
using Fluxion.Core.World;
using Fluxion.Ecs;
using Fluxion.RendererCore.UI;

namespace Fluxion.Plugins.UI;

public enum TouchButtonVisibility : byte { Always, TouchscreenOnly }

[Component(Name = "TouchButton", SnakeCaseFields = true)]
[GraphNode("Touch button", "Interface", Icon = "hand", Words = "finger phone")]
public struct TouchButton
{
    public bool PassbyPress;
    public TouchButtonVisibility Visibility;

    [GraphNode("The touch button is pressed", "Interface", Icon = "hand", Words = "finger phone")]
    [Message] public readonly record struct Pressed;

    [GraphNode("The touch button is let go", "Interface", Icon = "hand", Words = "finger phone released")]
    [Message] public readonly record struct Released;
}

internal sealed partial class ControlTree
{
    private readonly Dictionary<EntityId, uint> _fingers = [];
    private readonly HashSet<EntityId> _seenTouch = [];
    private readonly List<EntityId> _endedTouches = [];
    private HashSet<InputAction> _touchActions = [], _nextActions = [];

    public void ProcessTouch(Ui ui)
    {
        var touch = _world.Input.Touch;
        if (touch.Points.IsEmpty && _fingers.Count == 0 && _touchActions.Count == 0) return;
        _seenTouch.Clear();
        _nextActions.Clear();
        Span<byte> id = stackalloc byte[IdLength];
        foreach (var entity in _last)
        {
            if (!entity.TryGet<TouchButton>(out var button) || !Visible(entity) || !AcceptsInput(entity) ||
                button.Value.Visibility == TouchButtonVisibility.TouchscreenOnly && !touch.HasTouchscreen ||
                !ui.BoxOf(Id(entity, id), out var box)) continue;
            var wasDown = _fingers.TryGetValue(entity.Id, out var finger);
            var held = wasDown && touch.TryGet(finger, out var point) && point.IsDown &&
                (!button.Value.PassbyPress || Inside(box, point.Position));
            if (!held)
            {
                foreach (ref readonly var candidate in touch.Points)
                {
                    if (!candidate.IsDown || !candidate.Pressed && !button.Value.PassbyPress || !Inside(box, candidate.Position)) continue;
                    finger = candidate.Finger;
                    held = true;
                    break;
                }
            }
            if (!held) continue;
            _seenTouch.Add(entity.Id);
            _fingers[entity.Id] = finger;
            if (!wasDown) entity.Send(new TouchButton.Pressed());
            var name = _text.Get(entity.Id, ControlTexts.Member.Action);
            if (name.Length != 0 && _world.Input.Actions.Find(name) is { } action) _nextActions.Add(action);
        }

        _endedTouches.Clear();
        foreach (var idDecl in _fingers.Keys)
            if (!_seenTouch.Contains(idDecl)) _endedTouches.Add(idDecl);
        foreach (var idDecl in _endedTouches)
        {
            _fingers.Remove(idDecl);
            if (_world.Entities.IsAlive(idDecl)) _world.EntityOf(idDecl).Send(new TouchButton.Released());
        }

        foreach (var action in _touchActions)
            if (!_nextActions.Contains(action)) action.SetTouchHeld(false);
        foreach (var action in _nextActions) action.SetTouchHeld(true);
        if (_seenTouch.Count != 0) _world.Input.PointerHandled = true;
        (_touchActions, _nextActions) = (_nextActions, _touchActions);
    }

    internal void ReleaseTouchActions()
    {
        foreach (var action in _touchActions) action.SetTouchHeld(false);
        _touchActions.Clear();
        _fingers.Clear();
    }

    private static bool Inside(Box box, Vector2 position) => position.X >= box.X && position.Y >= box.Y &&
        position.X < box.X + box.Width && position.Y < box.Y + box.Height;
}
