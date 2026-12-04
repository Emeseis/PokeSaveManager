using System.Text;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Legality;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.LegalityReport;

public static class LegalizationDiffDialog
{
    public static void ShowForPokemon(
        Context context,
        string title,
        LegalizationChanges changes,
        Action? onUndo = null)
    {
        var sb = new StringBuilder();
        if (changes.IsEmpty)
        {
            sb.Append("No fields changed.");
        }
        else
        {
            foreach (var group in changes.ByCategory())
            {
                sb.AppendLine($"[{FormatCategory(group.Key)}]");
                foreach (var c in group)
                {
                    if (c.OldValue is null)
                    {
                        sb.AppendLine($"  • {c.FieldLabel}: {c.NewValue}");
                    }
                    else
                    {
                        sb.AppendLine($"  • {c.FieldLabel}: {c.OldValue} → {c.NewValue}");
                    }
                }
                sb.AppendLine();
            }
        }

        ShowScrollableDialog(context, title, sb.ToString().TrimEnd(), onUndo);
    }

    public static void ShowForBatch(Context context, BatchLegalizationResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine(
            result.WasCancelled
                ? $"Execution cancelled ({result.ProcessedCount}/{result.TargetCount} processed)."
                : $"Processed: {result.TargetCount} Pokémon.");
        sb.AppendLine($"● Now Legal: {result.LegalizedCount}");
        if (result.StillFishyCount > 0)
        {
            sb.AppendLine($"▲ Fishy (valid with warning): {result.StillFishyCount}");
        }
        if (result.FailedCount > 0)
        {
            sb.AppendLine($"✖ Could not auto-fix: {result.FailedCount}");
        }

        if (result.ChangesBySlot.Count > 0)
        {
            sb.AppendLine();
            foreach (var entry in result.UpdatedEntries)
            {
                if (!result.ChangesBySlot.TryGetValue(entry.Slot, out var diff) || diff.IsEmpty)
                {
                    continue;
                }

                sb.AppendLine($"=== {entry.SpeciesName} ({entry.Location}) ===");
                foreach (var c in diff.Changes)
                {
                    sb.AppendLine(c.OldValue is null
                        ? $"  • {c.FieldLabel}: {c.NewValue}"
                        : $"  • {c.FieldLabel}: {c.OldValue} → {c.NewValue}");
                }
                sb.AppendLine();
            }
        }
        else
        {
            sb.AppendLine();
            sb.Append("No changes recorded in slots.");
        }

        ShowScrollableDialog(context, "Batch Auto-Legalize Summary", sb.ToString().TrimEnd(), onUndo: null);
    }

    private static void ShowScrollableDialog(Context context, string title, string body, Action? onUndo)
    {
        var density = context.Resources?.DisplayMetrics?.Density ?? 1f;
        var padH = (int)(24 * density);
        var padV = (int)(8 * density);

        var scroll = new ScrollView(context);
        var tv = new TextView(context)
        {
            Text = body,
            TextSize = 11f,
        };
        tv.SetPadding(padH, padV, padH, padV);
        tv.SetTextColor(new Color(ContextCompat.GetColor(context, Resource.Color.text_primary)));
        scroll.AddView(tv);

        var dlg = new AlertDialog.Builder(context);
        dlg.SetTitle(title);
        dlg.SetView(scroll);
        dlg.SetPositiveButton("Close", (_, _) => { });
        if (onUndo is not null)
        {
            dlg.SetNegativeButton("Undo", (_, _) => onUndo());
        }
        var dialog = dlg.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        if ((scroll.Parent as View)?.Parent is View customPanel)
        {
            customPanel.SetMinimumHeight(0);
        }
    }

    private static string FormatCategory(LegalizationChangeCategory category) => category switch
    {
        LegalizationChangeCategory.Identity => "Identity",
        LegalizationChangeCategory.Origin => "Origin",
        LegalizationChangeCategory.Battle => "Battle",
        LegalizationChangeCategory.Stats => "Stats",
        LegalizationChangeCategory.Cosmetic => "Cosmetic",
        LegalizationChangeCategory.Internal => "Internal",
        _ => category.ToString(),
    };
}
