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
        var span = (long)maxValue - minValue;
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
            value = (int)Math.Clamp((long)value + delta, minValue, maxValue);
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
            SearchablePickerDialog.ShowExactNumericInput(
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

    public static void ShowUInt32(
        Context context,
        string title,
        uint currentValue,
        uint minValue,
        uint maxValue,
        Action<uint> onConfirm,
        IReadOnlyList<(string Label, uint Value)>? quickPresets = null)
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

        long minL = minValue;
        long maxL = Math.Max(minValue, maxValue);
        long value = Math.Clamp((long)currentValue, minL, maxL);
        var show100 = (maxL - minL) >= 100;
        btnM100.Visibility = show100 ? ViewStates.Visible : ViewStates.Gone;
        btnP100.Visibility = show100 ? ViewStates.Visible : ViewStates.Gone;

        tvRange.Text = $"Range: {minValue:N0} – {maxValue:N0}";

        void Refresh() => tvValue.Text = value.ToString("N0");

        void Adjust(long delta)
        {
            value = Math.Clamp(value + delta, minL, maxL);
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
                    value = Math.Clamp((long)presetVal, minL, maxL);
                    Refresh();
                };

                llQuick.AddView(chip, lp);
            }
        }

        Refresh();

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetView(view);
        builder.SetPositiveButton("OK", (_, _) => onConfirm((uint)value));
        builder.SetNeutralButton("Type...", (_, _) =>
        {
            ShowUInt32TextInput(context, title, (uint)value, minValue, maxValue, onConfirm);
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        btnP1.RequestFocus();
    }

    private static void ShowUInt32TextInput(
        Context context,
        string title,
        uint currentValue,
        uint minValue,
        uint maxValue,
        Action<uint> onConfirm)
    {
        var input = new EditText(context)
        {
            Text = currentValue.ToString(),
            InputType = global::Android.Text.InputTypes.ClassNumber,
        };
        input.SetTextColor(UiHelpers.GetThemeColor(context, Resource.Color.text_primary));
        input.SetHintTextColor(UiHelpers.GetThemeColor(context, Resource.Color.text_muted));
        input.Hint = $"{minValue} – {maxValue}";
        input.SelectAll();

        var container = new FrameLayout(context);
        var pad = UiHelpers.DpToPx(context.Resources, 16f);
        container.SetPadding(pad, UiHelpers.DpToPx(context.Resources, 8f), pad, 0);
        container.AddView(input);

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetView(container);
        builder.SetPositiveButton("OK", (_, _) =>
        {
            var raw = input.Text?.Trim() ?? string.Empty;
            if (uint.TryParse(raw, out var parsed))
            {
                onConfirm((uint)Math.Clamp((long)parsed, minValue, maxValue));
            }
            else
            {
                Toast.MakeText(context, $"Enter a number between {minValue} and {maxValue}.", ToastLength.Short)?.Show();
            }
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        input.RequestFocus();
    }
}
