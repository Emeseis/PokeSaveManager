using Android.Content;
using Android.Views;
using Android.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Generation;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Tools;

public static class GeneratedPokemonPreviewDialog
{
    public static void Show(
        Context context,
        Func<GeneratedPokemonPreview> generateFunc,
        string bankTag,
        Action<PokemonInsertResult>? onInserted = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(generateFunc);

        var view = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_pkm_generate_preview, null, false)!;

        var ivSprite = view.FindViewById<ImageView>(Resource.Id.ivGenPreviewSprite)!;
        var tvTitle = view.FindViewById<TextView>(Resource.Id.tvGenPreviewTitle)!;
        var tvSubtitle = view.FindViewById<TextView>(Resource.Id.tvGenPreviewSubtitle)!;
        var tvLegality = view.FindViewById<TextView>(Resource.Id.tvGenPreviewLegality)!;
        var tvStats = view.FindViewById<TextView>(Resource.Id.tvGenPreviewStatsLine)!;
        var tvIvs = view.FindViewById<TextView>(Resource.Id.tvGenPreviewIvs)!;
        var tvMoves = view.FindViewById<TextView>(Resource.Id.tvGenPreviewMoves)!;
        var tvNotice = view.FindViewById<TextView>(Resource.Id.tvGenPreviewNotice)!;

        var btnBox = view.FindViewById<TextView>(Resource.Id.btnPreviewBox)!;
        var btnParty = view.FindViewById<TextView>(Resource.Id.btnPreviewParty)!;
        var btnBank = view.FindViewById<TextView>(Resource.Id.btnPreviewBank)!;
        var btnReroll = view.FindViewById<TextView>(Resource.Id.btnPreviewReroll)!;
        var btnClose = view.FindViewById<TextView>(Resource.Id.btnPreviewClose)!;

        var currentPreview = generateFunc();

        void Bind(GeneratedPokemonPreview preview)
        {
            var bmp = SpriteCache.GetBitmap(context.Assets, preview.SpritePath);
            if (bmp is not null)
            {
                ivSprite.SetImageBitmap(bmp);
            }
            else
            {
                ivSprite.SetImageDrawable(null);
            }

            var shiny = preview.IsShiny ? " ★" : string.Empty;
            var egg = preview.IsEgg ? " (Egg)" : string.Empty;
            tvTitle.Text = $"{preview.SpeciesName}{shiny}{egg} • Lv.{preview.Level} • [G{preview.Generation}]";
            tvSubtitle.Text = preview.Title;

            var (legLabel, legColorRes) = UiHelpers.GetLegalityDisplay(preview.EffectiveLegalityStatus, upperCase: true);
            tvLegality.Text = legLabel;
            tvLegality.SetTextColor(UiHelpers.GetThemeColor(context, legColorRes));

            tvStats.Text = $"OT: {preview.OtSummary} • {preview.NatureName} • {preview.AbilityName}";
            tvIvs.Text = preview.IvSummary;
            tvMoves.Text = preview.MoveNames.Count > 0
                ? $"Moves: {string.Join(", ", preview.MoveNames)}"
                : "Moves: (None)";

            var notices = new List<string>(3);
            if (preview.WasConvertedForSave)
            {
                notices.Add($"Converted from Gen {preview.Generation} to match open save.");
            }
            if (!string.IsNullOrWhiteSpace(preview.SaveIncompatibilityReason))
            {
                notices.Add(preview.SaveIncompatibilityReason);
            }
            if (preview.EffectiveLegalityIssues.Count > 0)
            {
                notices.Add(preview.EffectiveLegalityIssues[0]);
            }

            if (notices.Count > 0)
            {
                tvNotice.Text = string.Join(" | ", notices);
                tvNotice.Visibility = ViewStates.Visible;
            }
            else
            {
                tvNotice.Visibility = ViewStates.Gone;
            }

            btnBox.Enabled = preview.CanInsertToBox;
            btnBox.Alpha = preview.CanInsertToBox ? 1f : 0.45f;
            btnBox.Text = preview.SuggestedBoxSlot is { } bSlot ? $"Box ({bSlot.BoxIndex + 1})" : "Box";

            btnParty.Enabled = preview.CanInsertToParty;
            btnParty.Alpha = preview.CanInsertToParty ? 1f : 0.45f;
            btnParty.Text = preview.SuggestedPartySlot is { } pSlot ? $"Party ({pSlot.SlotIndex + 1})" : "Party";

            btnBank.Enabled = preview.CanInsertToBank;
            btnBank.Alpha = preview.CanInsertToBank ? 1f : 0.45f;
        }

        Bind(currentPreview);

        var dialog = new AlertDialog.Builder(context)
            .SetView(view)
            .Create()!;

        void PerformInsert(PokemonInsertTarget target)
        {
            var res = PokemonInsertionService.Insert(
                currentPreview,
                target,
                AppSessionHolder.CurrentSession,
                AppSessionHolder.BankService,
                preferredBox: AppSessionHolder.CurrentBoxIndex,
                bankTag: bankTag,
                sourceLabel: currentPreview.Title);

            Toast.MakeText(context, res.Message, ToastLength.Short)?.Show();
            if (res.Success)
            {
                if (target is PokemonInsertTarget.Box or PokemonInsertTarget.Party)
                {
                    AppSessionHolder.NotifySessionStateChanged();
                }

                onInserted?.Invoke(res);
                dialog.Dismiss();
            }
        }

        btnBox.Click += (_, _) => PerformInsert(PokemonInsertTarget.Box);
        btnParty.Click += (_, _) => PerformInsert(PokemonInsertTarget.Party);
        btnBank.Click += (_, _) => PerformInsert(PokemonInsertTarget.Bank);
        btnReroll.Click += (_, _) =>
        {
            currentPreview = generateFunc();
            Bind(currentPreview);
        };
        btnClose.Click += (_, _) => dialog.Dismiss();

        dialog.Show();
        UiHelpers.AttachGamepadDialogHandlers(dialog);

        var initialFocus = currentPreview.CanInsertToBox ? btnBox : btnBank;
        initialFocus.RequestFocus();
    }
}
