using Android.Content;
using Android.Views;
using Android.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Tools;

public static class GamepadStepperDialog
{
    public static void Show(
        Context context,
        string title,
        int currentValue,
        int minValue,
        int maxValue,
        Action<int> onConfirm,
        IReadOnlyList<(string Label, int Value)>? quickPresets = null,
        string? valueFormat = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(onConfirm);

        var view = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_gamepad_stepper, null, false)!;

        var tvRange = view.FindViewById<TextView>(Resource.Id.tvStepperRange)!;
        var tvValue = view.FindViewById<TextView>(Resource.Id.tvStepperValue)!;
        var btnM100 = view.FindViewById<TextView>(Resource.Id.btnStepMinus100)!;
        var btnM10 = view.FindViewById<TextView>(Resource.Id.btnStepMinus10)!;
        var btnM1 = view.FindViewById<TextView>(Resource.Id.btnStepMinus1)!;
        var btnP1 = view.FindViewById<TextView>(Resource.Id.btnStepPlus1)!;
        var btnP10 = view.FindViewById<TextView>(Resource.Id.btnStepPlus10)!;
        var btnP100 = view.FindViewById<TextView>(Resource.Id.btnStepPlus100)!;
        var llQuick = view.FindViewById<LinearLayout>(Resource.Id.llStepperQuickRow)!;

        var value = Math.Clamp(currentValue, minValue, maxValue);
        var span = maxValue - minValue;
        var show100 = span >= 100;
        btnM100.Visibility = show100 ? ViewStates.Visible : ViewStates.Gone;
        btnP100.Visibility = show100 ? ViewStates.Visible : ViewStates.Gone;

        tvRange.Text = $"Range: {minValue} – {maxValue}";

        void Refresh()
        {
            tvValue.Text = string.IsNullOrEmpty(valueFormat)
                ? value.ToString()
                : value.ToString(valueFormat);
        }

        void Adjust(int delta)
        {
            value = Math.Clamp(value + delta, minValue, maxValue);
            Refresh();
        }

        btnM100.Click += (_, _) => Adjust(-100);
        btnM10.Click += (_, _) => Adjust(-10);
        btnM1.Click += (_, _) => Adjust(-1);
        btnP1.Click += (_, _) => Adjust(+1);
        btnP10.Click += (_, _) => Adjust(+10);
        btnP100.Click += (_, _) => Adjust(+100);

        if (quickPresets is { Count: > 0 })
        {
            llQuick.Visibility = ViewStates.Visible;
            var marginEnd = UiHelpers.DpToPx(context.Resources, 4f);
            var heightPx = UiHelpers.DpToPx(context.Resources, 26f);

            for (var i = 0; i < quickPresets.Count; i++)
            {
                var (label, presetVal) = quickPresets[i];
                var chip = new TextView(context)
                {
                    Text = label,
                    TextSize = 10f,
                    Clickable = true,
                    Focusable = true,
                    Gravity = GravityFlags.Center,
                };
                chip.SetTypeface(null, global::Android.Graphics.TypefaceStyle.Bold);
                chip.SetBackgroundResource(Resource.Drawable.bg_button_secondary);
                chip.SetTextColor(UiHelpers.GetThemeColor(context, Resource.Color.accent_focus));

                var lp = new LinearLayout.LayoutParams(0, heightPx, 1f);
                if (i < quickPresets.Count - 1)
                {
                    lp.MarginEnd = marginEnd;
                }

                chip.Click += (_, _) =>
                {
                    value = Math.Clamp(presetVal, minValue, maxValue);
                    Refresh();
                };

                llQuick.AddView(chip, lp);
            }
        }

        Refresh();

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetView(view);
        builder.SetPositiveButton("OK", (_, _) => onConfirm(value));
        builder.SetNeutralButton("Type...", (_, _) =>
        {
            SearchablePickerDialog.ShowNumericInput(
                context,
                title,
                value,
                minValue,
                maxValue,
                onConfirm);
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        btnP1.RequestFocus();
    }
}
