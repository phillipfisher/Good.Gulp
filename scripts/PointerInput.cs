using System;
using Godot;

namespace GoodGulp;

/// <summary>Turns one mouse button or one finger into relative screen drags. Every other pointer is ignored.</summary>
public partial class PointerInput : Node
{
    private const int None = -1;
    private const int Mouse = -2;

    private int _active = None; // touch index, Mouse or None
    private Vector2 _last;

    public event Action<Vector2, Vector2>? Dragged;
    public event Action? Released;

    /// <summary>True for positions where a press belongs to the HUD.</summary>
    public Func<Vector2, bool> IsBlocked { get; set; } = _ => false;

    /// <summary>For the self-test, whose window may lose focus to anything else on the desktop.</summary>
    public bool IgnoresFocus { get; set; }

    public bool IsActive => _active != None;

    public override void _Input(InputEvent e)
    {
        if (e.Device == InputEvent.DeviceIdEmulation)
            return; // mouse events synthesized from touch exist only so that buttons work

        switch (e)
        {
            case InputEventScreenTouch touch:
                OnButton(touch.Index, touch.Pressed && !touch.Canceled, touch.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } button:
                OnButton(Mouse, button.Pressed, button.Position);
                break;
            case InputEventScreenDrag drag:
                OnMove(drag.Index, drag.Position);
                break;
            case InputEventMouseMotion motion:
                if (_active == Mouse && (motion.ButtonMask & MouseButtonMask.Left) == 0)
                    Cancel(); // the release happened somewhere we could not see it
                OnMove(Mouse, motion.Position);
                break;
        }
    }

    public override void _Notification(int what)
    {
        if (IgnoresFocus)
            return;
        if (what == NotificationApplicationFocusOut || what == NotificationWMWindowFocusOut ||
            what == NotificationApplicationPaused)
            Cancel();
    }

    public void Cancel()
    {
        if (_active == None)
            return;
        _active = None;
        Released?.Invoke();
    }

    private void OnButton(int pointer, bool pressed, Vector2 position)
    {
        if (!pressed)
        {
            if (pointer == _active)
                Cancel();
        }
        else if (_active == None && !IsBlocked(position))
        {
            _active = pointer;
            _last = position;
        }
    }

    private void OnMove(int pointer, Vector2 position)
    {
        if (pointer != _active)
            return;
        Dragged?.Invoke(_last, position);
        _last = position;
    }
}
