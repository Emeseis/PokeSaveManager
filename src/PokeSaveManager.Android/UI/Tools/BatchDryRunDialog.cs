using System.Text;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.LegalityReport;
using PokeSaveManager.Core.Batch;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Tools;

public static class BatchDryRunDialog
{
    private enum PreviewFilterTab { Modified, All, Issues }

    public static void Show(
        Context context,
        BatchDryRunResult dryRun,
        Action onConfirmApply)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(dryRun);
        ArgumentNullException.ThrowIfNull(onConfirmApply);

        var view = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_batch_dry_run, null, false)!;

        var tvSummary = view.FindViewById<TextView>(Resource.Id.tvDryRunSummary)!;
        var tvBreakdown = view.FindViewById<TextView>(Resource.Id.tvDryRunBreakdown)!;
        var btnTabMod = view.FindViewById<TextView>(Resource.Id.btnDryTabModified)!;
        var btnTabAll = view.FindViewById<TextView>(Resource.Id.btnDryTabAll)!;
        var btnTabIssues = view.FindViewById<TextView>(Resource.Id.btnDryTabIssues)!;
        var rv = view.FindViewById<RecyclerView>(Resource.Id.rvDryRunPreviews)!;
        var tvEmpty = view.FindViewById<TextView>(Resource.Id.tvDryRunEmpty)!;

        var issuesCount = dryRun.SkippedCount + dryRun.FailedCount;
        tvSummary.Text =
            $"Scanned: {dryRun.TotalScanned} • Matched: {dryRun.MatchedCount} • Will Modify: {dryRun.ModifiedCount}";
        tvBreakdown.Text =
            $"Unchanged: {dryRun.UnchangedCount} • Skipped: {dryRun.SkippedCount} • Failed: {dryRun.FailedCount} • Field Changes: {dryRun.TotalFieldChanges}";

        btnTabMod.Text = $"Modified ({dryRun.ModifiedCount})";
        btnTabAll.Text = $"All ({dryRun.Previews.Count})";
        btnTabIssues.Text = $"Issues ({issuesCount})";

        var adapter = new BatchPreviewAdapter(preview => ShowSlotDetail(context, preview));
        rv.SetLayoutManager(new LinearLayoutManager(context));
        rv.SetItemAnimator(null);
        rv.SetAdapter(adapter);

        var activeTab = dryRun.ModifiedCount > 0 ? PreviewFilterTab.Modified : PreviewFilterTab.All;

        void RefreshList()
        {
            StyleTab(btnTabMod, activeTab == PreviewFilterTab.Modified);
            StyleTab(btnTabAll, activeTab == PreviewFilterTab.All);
            StyleTab(btnTabIssues, activeTab == PreviewFilterTab.Issues);

            IReadOnlyList<BatchSlotPreview> filtered = activeTab switch
            {
                PreviewFilterTab.Modified => dryRun.Previews.Where(static p => p.Outcome == BatchSlotOutcome.Modified).ToList(),
                PreviewFilterTab.Issues => dryRun.Previews.Where(static p => p.Outcome is BatchSlotOutcome.Skipped or BatchSlotOutcome.Failed).ToList(),
                _ => dryRun.Previews,
            };

            adapter.SubmitList(filtered);
            tvEmpty.Visibility = filtered.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }

        void StyleTab(TextView tab, bool selected)
        {
            tab.SetBackgroundResource(selected ? Resource.Drawable.bg_pill_selected : Resource.Drawable.bg_button_secondary);
            tab.SetTextColor(UiHelpers.GetThemeColor(context, selected ? Resource.Color.accent_focus : Resource.Color.text_secondary));
        }

        btnTabMod.Click += (_, _) => { activeTab = PreviewFilterTab.Modified; RefreshList(); };
        btnTabAll.Click += (_, _) => { activeTab = PreviewFilterTab.All; RefreshList(); };
        btnTabIssues.Click += (_, _) => { activeTab = PreviewFilterTab.Issues; RefreshList(); };

        RefreshList();

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle("Dry-Run Preview (No Changes Applied Yet)");
        builder.SetView(view);
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (dryRun.ModifiedCount > 0)
        {
            builder.SetPositiveButton($"Apply to {dryRun.ModifiedCount} Pokémon", (_, _) => onConfirmApply());
        }

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();

        if (dialog.GetButton((int)DialogButtonType.Negative) is { } cancelBtn)
        {
            cancelBtn.RequestFocus();
            cancelBtn.Post(() =>
            {
                if (dialog.IsShowing)
                {
                    cancelBtn.RequestFocus();
                }
            });
        }
    }

    private static void ShowSlotDetail(Context context, BatchSlotPreview preview)
    {
        var title = $"{preview.SpeciesName} ({preview.LocationLabel})";
        if (preview.Outcome == BatchSlotOutcome.Modified && !preview.Changes.IsEmpty)
        {
            LegalizationDiffDialog.ShowForPokemon(context, title, preview.Changes);
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Outcome: {preview.Outcome}");
        if (!string.IsNullOrWhiteSpace(preview.ErrorMessage))
        {
            sb.AppendLine($"Error: {preview.ErrorMessage}");
        }
        if (preview.Notes.Count > 0)
        {
            sb.AppendLine();
            foreach (var note in preview.Notes)
            {
                sb.AppendLine($"• {note}");
            }
        }
        if (sb.Length == 0)
        {
            sb.Append("No field changes for this Pokémon.");
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetMessage(sb.ToString().TrimEnd());
        builder.SetPositiveButton("Close", (_, _) => { });
        var dlg = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dlg);
        dlg.Show();
    }
}
