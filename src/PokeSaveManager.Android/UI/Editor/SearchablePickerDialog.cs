using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using AndroidX.Core.Content;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Tools;
using PokeSaveManager.Core.Editing;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Editor;

public static class SearchablePickerDialog
{
    public static void Show(
        Context context,
        string title,
        IReadOnlyList<PickerOption> allOptions,
        int currentId,
        Action<PickerOption> onSelected) =>
        ShowListDialog(context, title, allOptions, currentId, onSelected, showFilter: true);

    public static void ShowSimpleList(
        Context context,
        string title,
        IReadOnlyList<PickerOption> options,
        int currentId,
        Action<PickerOption> onSelected) =>
        ShowListDialog(context, title, options, currentId, onSelected, showFilter: false);

    private static void ShowListDialog(
        Context context,
        string title,
        IReadOnlyList<PickerOption> allOptions,
        int currentId,
        Action<PickerOption> onSelected,
        bool showFilter)
    {
        var view = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_searchable_picker, null, false)!;
        var etFilter = view.FindViewById<EditText>(Resource.Id.etPickerFilter)!;
        var listView = view.FindViewById<ListView>(Resource.Id.lvPickerOptions)!;

        var filtered = new List<PickerOption>(allOptions);
        var adapter = new ArrayAdapter<string>(
            context,
            global::Android.Resource.Layout.SimpleListItem1,
            filtered.Select(o => FormatOption(o, o.Id == currentId)).ToList());
        listView.Adapter = adapter;
        listView.SetSelector(Resource.Drawable.bg_list_selector);

        var selectedIdx = filtered.FindIndex(o => o.Id == currentId);
        if (selectedIdx >= 0)
        {
            listView.SetSelection(selectedIdx);
        }

        if (showFilter)
        {
            etFilter.TextChanged += (_, _) =>
            {
                var query = etFilter.Text?.Trim() ?? string.Empty;
                filtered.Clear();
                foreach (var opt in allOptions)
                {
                    if (string.IsNullOrEmpty(query) ||
                        opt.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        opt.Id.ToString().Contains(query, StringComparison.OrdinalIgnoreCase))
                    {
                        filtered.Add(opt);
                    }
                }

                adapter.Clear();
                foreach (var opt in filtered)
                {
                    adapter.Add(FormatOption(opt, opt.Id == currentId));
                }
                adapter.NotifyDataSetChanged();
            };

            etFilter.EditorAction += (_, args) =>
            {
                if (args.ActionId is ImeAction.Search or ImeAction.Done or ImeAction.Go)
                {
                    (context.GetSystemService(Context.InputMethodService) as InputMethodManager)
                        ?.HideSoftInputFromWindow(etFilter.WindowToken, HideSoftInputFlags.None);
                    etFilter.ClearFocus();
                    listView.RequestFocus();
                    args.Handled = true;
                }
                else
                {
                    args.Handled = false;
                }
            };
        }
        else
        {
            etFilter.Visibility = ViewStates.Gone;
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetView(view);
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Create()!;

        listView.ItemClick += (_, args) =>
        {
            if ((uint)args.Position < (uint)filtered.Count)
            {
                var chosen = filtered[args.Position];
                dialog.Dismiss();
                onSelected(chosen);
            }
        };

        UiHelpers.AttachGamepadDialogHandlers(dialog, listView);
        dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysHidden | SoftInput.AdjustResize);
        if (showFilter)
        {
            dialog.KeyPress += (_, args) =>
            {
                if (args.Event?.Action != KeyEventActions.Down || args.Event.RepeatCount > 0 ||
                    !GamepadInputHelper.IsSecondaryAction(args.KeyCode)) return;
                etFilter.RequestFocus();
                (context.GetSystemService(Context.InputMethodService) as InputMethodManager)
                    ?.ShowSoftInput(etFilter, ShowFlags.Implicit);
                args.Handled = true;
            };
        }
        dialog.Show();
        if (filtered.Count > 0)
        {
            listView.SetSelection(Math.Max(0, selectedIdx));
            listView.RequestFocus();
        }
    }

    public static void ShowNumericInput(
        Context context,
        string title,
        int currentValue,
        int minValue,
        int maxValue,
        Action<int> onConfirm) =>
        GamepadStepperDialog.Show(context, title, currentValue, minValue, maxValue, onConfirm);

    internal static void ShowExactNumericInput(
        Context context,
        string title,
        int currentValue,
        int minValue,
        int maxValue,
        Action<int> onConfirm)
    {
        var input = CreateStyledInput(
            context,
            currentValue.ToString(),
            hint: null,
            global::Android.Text.InputTypes.ClassNumber);
        input.KeyListener = global::Android.Text.Method.DigitsKeyListener.GetInstance("0123456789");
        input.SelectAll();

        void TryConfirm()
        {
            if (int.TryParse(input.Text, out var parsed))
            {
                onConfirm(Math.Clamp(parsed, minValue, maxValue));
            }
        }

        ShowInputDialog(context, $"{title} ({minValue}–{maxValue})", input, TryConfirm);
    }

    public static void ShowTextInput(
        Context context,
        string title,
        string currentValue,
        Action<string> onConfirm,
        string? hint = null,
        global::Android.Text.InputTypes inputType = global::Android.Text.InputTypes.ClassText)
    {
        var input = CreateStyledInput(context, currentValue, hint, inputType);
        ShowInputDialog(context, title, input, () => onConfirm(input.Text ?? string.Empty));
    }

    private static EditText CreateStyledInput(
        Context context,
        string initialText,
        string? hint,
        global::Android.Text.InputTypes inputType)
    {
        var density = context.Resources?.DisplayMetrics?.Density ?? 1f;
        var padH = (int)(10 * density);
        var padV = (int)(8 * density);

        var input = new EditText(context)
        {
            InputType = inputType,
            ImeOptions = ImeAction.Done,
            Text = initialText,
            Hint = hint ?? string.Empty,
            TextSize = 14f,
        };
        var multiline = inputType.HasFlag(global::Android.Text.InputTypes.TextFlagMultiLine);
        input.SetSingleLine(!multiline);
        if (multiline)
        {
            input.Gravity = GravityFlags.Top;
            input.SetMinLines(3);
            input.SetMaxLines(6);
            input.ImeOptions = ImeAction.None;
        }
        input.SetPadding(padH, padV, padH, padV);
        input.SetBackgroundResource(Resource.Drawable.bg_tab_inactive);
        input.SetTextColor(new Color(ContextCompat.GetColor(context, Resource.Color.text_primary)));
        input.SetHintTextColor(new Color(ContextCompat.GetColor(context, Resource.Color.text_muted)));
        input.SetSelection(input.Text?.Length ?? 0);
        return input;
    }

    private static FrameLayout WrapDialogInput(Context context, EditText input)
    {
        var density = context.Resources?.DisplayMetrics?.Density ?? 1f;
        var padH = (int)(20 * density);
        var padV = (int)(10 * density);

        var container = new FrameLayout(context);
        container.SetPadding(padH, padV, padH, padV);
        container.AddView(
            input,
            new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent,
                ViewGroup.LayoutParams.WrapContent));
        return container;
    }

    private static void ShowInputDialog(Context context, string title, EditText input, Action onConfirm)
    {
        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetView(WrapDialogInput(context, input));
        builder.SetPositiveButton("OK", (_, _) => onConfirm());
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Create()!;

        input.EditorAction += (_, args) =>
        {
            if (args.ActionId is ImeAction.Done or ImeAction.Go)
            {
                onConfirm();
                dialog.Dismiss();
                args.Handled = true;
            }
            else
            {
                args.Handled = false;
            }
        };

        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysVisible);
        dialog.Show();
        input.RequestFocus();
    }

    private static string FormatOption(PickerOption opt, bool isCurrent) =>
        isCurrent ? $"● {opt.Name}" : opt.Name;
}
