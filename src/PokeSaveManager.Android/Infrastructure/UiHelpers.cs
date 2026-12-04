using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using PokeSaveManager.Core.Legality;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.Infrastructure;

public static class UiHelpers
{
    public static Color GetThemeColor(Context context, int colorResId) =>
        new(ContextCompat.GetColor(context, colorResId));

    public static int DpToPx(Resources? resources, float dp) =>
        (int)(dp * (resources?.DisplayMetrics?.Density ?? 1f));

    public static (string Label, int ColorResId) GetLegalityDisplay(LegalityStatus status, bool upperCase = false) =>
        status switch
        {
            LegalityStatus.Legal => (upperCase ? "● LEGAL" : "● Legal", Resource.Color.status_legal),
            LegalityStatus.Fishy => (upperCase ? "▲ FISHY" : "▲ Fishy", Resource.Color.status_fishy),
            _ => (upperCase ? "✖ ILLEGAL" : "✖ Illegal", Resource.Color.status_illegal),
        };

    public static void AttachGamepadDialogHandlers(AlertDialog dialog)
    {
        ArgumentNullException.ThrowIfNull(dialog);

        dialog.KeyPress += (_, args) =>
        {
            if (args.Event?.Action != KeyEventActions.Down)
            {
                args.Handled = false;
                return;
            }

            if (GamepadInputHelper.IsCancel(args.KeyCode))
            {
                dialog.Dismiss();
                args.Handled = true;
                return;
            }

            if (args.KeyCode == Keycode.ButtonA &&
                dialog.CurrentFocus is { Clickable: true } focused &&
                focused is not EditText &&
                focused is not AdapterView)
            {
                focused.PerformClick();
                args.Handled = true;
                return;
            }

            args.Handled = false;
        };
    }

    public static AlertDialog? ShowConfirmationDialog(
        Context context,
        string title,
        string message,
        string positiveLabel,
        string negativeLabel,
        Action onConfirm,
        bool focusNegativeByDefault = true)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(onConfirm);

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetMessage(message);
        builder.SetPositiveButton(positiveLabel, (_, _) => onConfirm());
        builder.SetNegativeButton(negativeLabel, (_, _) => { });

        var dialog = builder.Show();
        if (dialog is null)
        {
            return null;
        }

        AttachGamepadDialogHandlers(dialog);

        if (focusNegativeByDefault &&
            dialog.GetButton((int)DialogButtonType.Negative) is { } negativeBtn)
        {
            negativeBtn.RequestFocus();
            negativeBtn.Post(() =>
            {
                if (dialog.IsShowing)
                {
                    negativeBtn.RequestFocus();
                }
            });
        }

        return dialog;
    }
}
