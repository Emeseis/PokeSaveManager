using Android.Views;

namespace PokeSaveManager.Android.Infrastructure;

public interface IGamepadKeyHandler
{
    bool HandleGamepadKey(Keycode keyCode);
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

    public static bool IsSwapAction(Keycode keyCode) =>
        keyCode is Keycode.ButtonY;

    public static bool IsSecondaryAction(Keycode keyCode) =>
        keyCode is Keycode.ButtonX;
}
