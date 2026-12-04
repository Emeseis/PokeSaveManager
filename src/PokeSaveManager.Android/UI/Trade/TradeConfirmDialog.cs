using System.Text;
using Android.Content;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Trade;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Trade;

public static class TradeConfirmDialog
{
    public static void Show(
        Context context,
        TradePlan plan,
        Action<bool, bool> onConfirm)
    {
        var view = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_trade_confirm, null, false)!;
        var tvSummary = view.FindViewById<TextView>(Resource.Id.tvTradeConfirmSummary)!;
        var cbEvoA = view.FindViewById<CheckBox>(Resource.Id.cbTradeEvoA)!;
        var cbEvoB = view.FindViewById<CheckBox>(Resource.Id.cbTradeEvoB)!;
        var tvWarnings = view.FindViewById<TextView>(Resource.Id.tvTradeConfirmWarnings)!;

        var speciesNames = GameInfo.Strings.specieslist;
        var sb = new StringBuilder();
        if (plan.ConvertedAToB is not null)
        {
            var nameA = plan.ConvertedAToB.Species < speciesNames.Length
                ? speciesNames[plan.ConvertedAToB.Species]
                : $"#{plan.ConvertedAToB.Species}";
            sb.AppendLine($"• A → B: {nameA} (Lv.{plan.ConvertedAToB.CurrentLevel}) → {plan.SlotB.DisplayLabel}");
        }

        if (plan.ConvertedBToA is not null)
        {
            var nameB = plan.ConvertedBToA.Species < speciesNames.Length
                ? speciesNames[plan.ConvertedBToA.Species]
                : $"#{plan.ConvertedBToA.Species}";
            sb.AppendLine($"• B → A: {nameB} (Lv.{plan.ConvertedBToA.CurrentLevel}) → {plan.SlotA.DisplayLabel}");
        }

        if (!plan.IsSameGeneration)
        {
            sb.AppendLine($"• Cross-generation conversion: Gen {plan.SessionA.SaveFile.Generation} ↔ Gen {plan.SessionB.SaveFile.Generation}");
        }

        tvSummary.Text = sb.ToString().TrimEnd();

        if (plan.EvolutionA is { } evoA)
        {
            cbEvoA.Visibility = ViewStates.Visible;
            var itemNote = evoA.ConsumesHeldItem && !string.IsNullOrEmpty(evoA.RequiredItemName)
                ? $" (consumes {evoA.RequiredItemName})"
                : string.Empty;
            cbEvoA.Text = $"Evolve {evoA.FromName} → {evoA.ToName}{itemNote}";
            cbEvoA.Checked = true;
        }

        if (plan.EvolutionB is { } evoB)
        {
            cbEvoB.Visibility = ViewStates.Visible;
            var itemNote = evoB.ConsumesHeldItem && !string.IsNullOrEmpty(evoB.RequiredItemName)
                ? $" (consumes {evoB.RequiredItemName})"
                : string.Empty;
            cbEvoB.Text = $"Evolve {evoB.FromName} → {evoB.ToName}{itemNote}";
            cbEvoB.Checked = true;
        }

        var warnSb = new StringBuilder();
        foreach (var w in plan.HeldItemWarnings)
        {
            warnSb.AppendLine($"▲ {w}");
        }

        AppendLegality(warnSb, "Save B legality", plan.LegalityInB);
        AppendLegality(warnSb, "Save A legality", plan.LegalityInA);

        if (warnSb.Length > 0)
        {
            tvWarnings.Visibility = ViewStates.Visible;
            tvWarnings.Text = warnSb.ToString().TrimEnd();
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(plan.IsSameGeneration ? "Confirm Trade" : "Confirm Cross-Gen Transfer");
        builder.SetView(view);
        builder.SetPositiveButton("Confirm", (_, _) => onConfirm(cbEvoA.Checked, cbEvoB.Checked));
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }

    private static void AppendLegality(StringBuilder sb, string label, TradeLegalitySummary? summary)
    {
        if (summary is null || summary.Status == LegalityStatus.Legal)
        {
            return;
        }

        sb.AppendLine($"▲ {label}: {summary.Status}");
        foreach (var issue in summary.Issues)
        {
            sb.AppendLine($"  - {issue}");
        }
    }
}
