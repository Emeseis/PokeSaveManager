using Android.Content;
using Android.Util;
using Android.Views;
using Android.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Generation;
using PokeSaveManager.Core.Saves;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Tools;

public static class GeneratedPokemonPreviewDialog
{
    public static void Show(
        Context context,
        Func<SaveSession?, int, GeneratedPokemonPreview> generateFunc,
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

        var session = AppSessionHolder.CurrentSession;
        var revision = session?.Revision;
        var box = AppSessionHolder.CurrentBoxIndex;
        GeneratedPokemonPreview? currentPreview = null;
        var closed = false;
        var busy = false;

        void Bind(GeneratedPokemonPreview preview)
        {
            SpriteCache.Bind(ivSprite, preview.SpritePath);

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

        var builder = new AlertDialog.Builder(context);
        builder.SetView(view);
        if (builder.Create() is not { } dialog) return;

        bool IsCurrent() => !closed && dialog.IsShowing && ReferenceEquals(AppSessionHolder.CurrentSession, session) &&
            session?.Revision == revision;

        void SetBusy(bool value)
        {
            busy = value;
            btnReroll.Enabled = !value;
            btnBox.Enabled = !value && currentPreview?.CanInsertToBox == true;
            btnParty.Enabled = !value && currentPreview?.CanInsertToParty == true;
            btnBank.Enabled = !value && currentPreview?.CanInsertToBank == true;
        }

        async Task GenerateAsync()
        {
            if (busy || !IsCurrent()) return;
            SetBusy(true);
            tvNotice.Text = "Generating Pokémon…";
            tvNotice.Visibility = ViewStates.Visible;
            try
            {
                var preview = await Task.Run(() => generateFunc(session, box));
                if (!IsCurrent()) return;
                currentPreview = preview;
                Bind(preview);
            }
            catch (Exception ex)
            {
                Log.Error("PokeSaveManager", $"Preview generation failed ({ex.GetType().Name}).");
                if (!closed) tvNotice.Text = "Could not generate this Pokémon. Try Reroll.";
            }
            finally { if (!closed) SetBusy(false); }
        }

        async Task PerformInsertAsync(PokemonInsertTarget target)
        {
            if (busy || currentPreview is not { } preview) return;
            if (!IsCurrent() || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade)
            {
                Toast.MakeText(context, "Finish the current operation or reopen the preview.", ToastLength.Short)?.Show();
                return;
            }
            SetBusy(true);
            AppSessionHolder.IsBusyMutatingSession = true;
            try
            {
                PokemonInsertResult Insert() => PokemonInsertionService.Insert(preview, target, session,
                    AppSessionHolder.BankService, preferredBox: box, bankTag: bankTag, sourceLabel: preview.Title);
                var result = target == PokemonInsertTarget.Bank ? await Task.Run(Insert) : Insert();
                if (result.Success && target is PokemonInsertTarget.Box or PokemonInsertTarget.Party)
                    AppSessionHolder.NotifySessionStateChanged();
                if (closed) return;
                Toast.MakeText(context, result.Message, ToastLength.Short)?.Show();
                if (result.Success)
                {
                    onInserted?.Invoke(result);
                    dialog.Dismiss();
                }
            }
            catch (Exception ex)
            {
                Log.Error("PokeSaveManager", $"Preview insertion failed ({ex.GetType().Name}).");
                if (!closed) tvNotice.Text = "Could not finish the insertion.";
            }
            finally
            {
                AppSessionHolder.IsBusyMutatingSession = false;
                if (!closed) SetBusy(false);
            }
        }

        btnBox.Click += (_, _) => _ = PerformInsertAsync(PokemonInsertTarget.Box);
        btnParty.Click += (_, _) => _ = PerformInsertAsync(PokemonInsertTarget.Party);
        btnBank.Click += (_, _) => _ = PerformInsertAsync(PokemonInsertTarget.Bank);
        btnReroll.Click += (_, _) => _ = GenerateAsync();
        btnClose.Click += (_, _) => dialog.Dismiss();
        dialog.DismissEvent += (_, _) => closed = true;

        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        btnClose.RequestFocus();
        _ = GenerateAsync();
    }
}
