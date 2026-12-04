using Android.Views;

namespace PokeSaveManager.Android.Infrastructure;

public interface IGamepadKeyHandler
{
    bool HandleGamepadKey(Keycode keyCode);
}

internal sealed class GamepadTrigger
{
    private bool _keyDown;
    private bool _axisDown;

    public bool Pressed => _keyDown || _axisDown;

    public bool UpdateKey(bool down)
    {
        var wasPressed = Pressed;
        _keyDown = down;
        return !wasPressed && Pressed;
    }

    public bool UpdateAxis(float value)
    {
        var wasPressed = Pressed;
        _axisDown = value >= (_axisDown ? 0.4f : 0.65f);
        return !wasPressed && Pressed;
    }

    public void Reset() => _keyDown = _axisDown = false;
}

public static class GamepadInputHelper
{
    public static bool IsConfirm(Keycode keyCode) =>
        keyCode is Keycode.ButtonA or Keycode.DpadCenter or Keycode.Enter or Keycode.NumpadEnter;

    public static bool IsCancel(Keycode keyCode) =>
        keyCode is Keycode.ButtonB or Keycode.Back or Keycode.Escape;

    public static bool IsTabPrev(Keycode keyCode) =>
        keyCode is Keycode.ButtonL2;

    public static bool IsTabNext(Keycode keyCode) =>
        keyCode is Keycode.ButtonR2 or Keycode.ButtonSelect;

    public static bool IsBoxPrev(Keycode keyCode) =>
        keyCode is Keycode.ButtonL1;

    public static bool IsBoxNext(Keycode keyCode) =>
        keyCode is Keycode.ButtonR1;

    // The Xbox keycodes are reversed relative to the labels printed on the RGDS.
    public static bool IsSwapAction(Keycode keyCode) =>
        keyCode is Keycode.ButtonX;

    public static bool IsSecondaryAction(Keycode keyCode) =>
        keyCode is Keycode.ButtonY;

    public static bool IsDiscreteAction(Keycode keyCode) =>
        IsConfirm(keyCode) || IsCancel(keyCode) || IsSwapAction(keyCode) || IsSecondaryAction(keyCode) ||
        IsBoxPrev(keyCode) || IsBoxNext(keyCode) || IsTabPrev(keyCode) || IsTabNext(keyCode) ||
        keyCode == Keycode.ButtonStart;
}
