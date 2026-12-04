using Android.Content;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Search;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace PokeSaveManager.Android.UI.Tools;

public static class BatchFilterDialog
{
    public static void Show(
        Context context,
        SaveFile? activeSave,
        PokemonSearchCriteria current,
        Action<PokemonSearchCriteria> onApply)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(onApply);

        var view = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_batch_filter, null, false)!;

        var btnSpecies = view.FindViewById<TextView>(Resource.Id.btnBfSpecies)!;
        var btnShiny = view.FindViewById<TextView>(Resource.Id.btnBfShiny)!;
        var btnMinLv = view.FindViewById<TextView>(Resource.Id.btnBfMinLevel)!;
        var btnMaxLv = view.FindViewById<TextView>(Resource.Id.btnBfMaxLevel)!;
        var btnLegality = view.FindViewById<TextView>(Resource.Id.btnBfLegality)!;
        var btnIvs = view.FindViewById<TextView>(Resource.Id.btnBfIvs)!;
        var btnNature = view.FindViewById<TextView>(Resource.Id.btnBfNature)!;
        var btnAbility = view.FindViewById<TextView>(Resource.Id.btnBfAbility)!;
        var btnMove = view.FindViewById<TextView>(Resource.Id.btnBfMove)!;
        var btnItem = view.FindViewById<TextView>(Resource.Id.btnBfHeldItem)!;
        var btnText = view.FindViewById<TextView>(Resource.Id.btnBfText)!;

        var state = current;

        void Refresh()
        {
            var speciesNames = GameInfo.Strings.specieslist;
            var spText = state.Species is { } sp and > 0
                ? $"Species: {(sp < speciesNames.Length ? speciesNames[sp] : $"#{sp}")}"
                : "Species: Any";
            Style(btnSpecies, spText, state.Species is > 0);

            var shinyText = state.IsShiny switch
            {
                true => "Shiny: ★ Shiny",
                false => "Shiny: Non-Shiny",
                _ => "Shiny: Any",
            };
            Style(btnShiny, shinyText, state.IsShiny.HasValue);

            Style(btnMinLv, state.MinLevel is { } minL ? $"Min Lv: {minL}" : "Min Lv: Any", state.MinLevel.HasValue);
            Style(btnMaxLv, state.MaxLevel is { } maxL ? $"Max Lv: {maxL}" : "Max Lv: Any", state.MaxLevel.HasValue);
            Style(btnLegality, state.Legality is { } leg ? $"Legality: {leg}" : "Legality: Any", state.Legality.HasValue);

            var ivText = state.MinPerfectIvCount is { } perf
                ? $"IVs/DVs: {perf}+ Max"
                : state.HasAnyIvFilter ? "IVs/DVs: Custom*" : "IVs / DVs: Any";
            Style(btnIvs, ivText, state.HasAnyIvFilter);

            var natures = GameInfo.Strings.natures;
            var natText = state.Nature is { } nat
                ? $"Nature: {((uint)nat < (uint)natures.Length ? natures[(int)nat] : nat.ToString())}"
                : "Nature: Any";
            Style(btnNature, natText, state.Nature.HasValue);

            var abilities = GameInfo.Strings.abilitylist;
            var abText = state.AbilityId is { } ab and > 0
                ? $"Ability: {((uint)ab < (uint)abilities.Length ? abilities[ab] : $"#{ab}")}"
                : "Ability: Any";
            Style(btnAbility, abText, state.AbilityId is > 0);

            var moves = GameInfo.Strings.movelist;
            var mvText = state.MoveIds is { Count: > 0 } mList && mList[0] > 0
                ? $"Move: {(mList[0] < moves.Length ? moves[mList[0]] : $"#{mList[0]}")}"
                : "Move: Any";
            Style(btnMove, mvText, state.MoveIds is { Count: > 0 });

            var itemText = !string.IsNullOrWhiteSpace(state.HeldItemName)
                ? $"Item: {state.HeldItemName}"
                : state.HasHeldItem == true
                    ? "Item: Holding Any"
                    : state.HasHeldItem == false
                        ? "Item: None"
                        : "Held Item: Any";
            Style(btnItem, itemText, state.HasHeldItem.HasValue || !string.IsNullOrWhiteSpace(state.HeldItemName));

            Style(
                btnText,
                string.IsNullOrWhiteSpace(state.TextQuery) ? "Text (Nickname / OT): Any" : $"Text: {state.TextQuery}",
                !string.IsNullOrWhiteSpace(state.TextQuery));
        }

        void Style(TextView btn, string text, bool active)
        {
            btn.Text = text;
            btn.SetTextColor(UiHelpers.GetThemeColor(context, active ? Resource.Color.accent_focus : Resource.Color.text_primary));
        }

        btnSpecies.Click += (_, _) =>
        {
            SearchablePickerDialog.Show(
                context,
                "Filter by Species",
                SearchService.GetSpeciesOptions(),
                state.Species ?? 0,
                chosen =>
                {
                    state = state with { Species = chosen.Id == 0 ? null : (ushort)chosen.Id };
                    Refresh();
                });
        };

        btnShiny.Click += (_, _) =>
        {
            state = state with
            {
                IsShiny = state.IsShiny switch { null => true, true => false, false => null },
            };
            Refresh();
        };

        btnMinLv.Click += (_, _) =>
        {
            GamepadStepperDialog.Show(
                context,
                "Min Level (0 = Any)",
                state.MinLevel ?? 0,
                0,
                100,
                val =>
                {
                    state = state with { MinLevel = val == 0 ? null : val };
                    Refresh();
                },
                quickPresets: [("Any", 0), ("1", 1), ("50", 50), ("100", 100)]);
        };

        btnMaxLv.Click += (_, _) =>
        {
            GamepadStepperDialog.Show(
                context,
                "Max Level (0 = Any)",
                state.MaxLevel ?? 0,
                0,
                100,
                val =>
                {
                    state = state with { MaxLevel = val == 0 ? null : val };
                    Refresh();
                },
                quickPresets: [("Any", 0), ("30", 30), ("50", 50), ("100", 100)]);
        };

        btnLegality.Click += (_, _) =>
        {
            state = state with
            {
                Legality = state.Legality switch
                {
                    null => LegalityStatus.Legal,
                    LegalityStatus.Legal => LegalityStatus.Fishy,
                    LegalityStatus.Fishy => LegalityStatus.Illegal,
                    _ => null,
                },
            };
            Refresh();
        };

        btnIvs.Click += (_, _) => OpenIvSubDialog(context, state, updated =>
        {
            state = updated;
            Refresh();
        });

        btnNature.Click += (_, _) =>
        {
            SearchablePickerDialog.ShowSimpleList(
                context,
                "Filter by Nature",
                SearchService.GetNatureOptions(),
                state.Nature is { } n ? (int)n : -1,
                chosen =>
                {
                    state = state with { Nature = chosen.Id < 0 ? null : (Nature)chosen.Id };
                    Refresh();
                });
        };

        btnAbility.Click += (_, _) =>
        {
            SearchablePickerDialog.Show(
                context,
                "Filter by Ability",
                SearchService.GetAbilityOptions(),
                state.AbilityId ?? 0,
                chosen =>
                {
                    state = state with { AbilityId = chosen.Id == 0 ? null : chosen.Id };
                    Refresh();
                });
        };

        btnMove.Click += (_, _) =>
        {
            SearchablePickerDialog.Show(
                context,
                "Filter by Move",
                SearchService.GetMoveOptions(),
                state.MoveIds is { Count: > 0 } ml ? ml[0] : 0,
                chosen =>
                {
                    state = state with { MoveIds = chosen.Id == 0 ? null : [(ushort)chosen.Id] };
                    Refresh();
                });
        };

        btnItem.Click += (_, _) =>
        {
            SearchablePickerDialog.Show(
                context,
                "Filter by Held Item",
                SearchService.GetHeldItemOptions(activeSave),
                -1,
                chosen =>
                {
                    state = chosen.Id switch
                    {
                        -1 => state with { HasHeldItem = null, HeldItemName = null },
                        -2 => state with { HasHeldItem = true, HeldItemName = null },
                        0 => state with { HasHeldItem = false, HeldItemName = null },
                        _ => state with { HasHeldItem = true, HeldItemName = chosen.Name },
                    };
                    Refresh();
                });
        };

        btnText.Click += (_, _) =>
        {
            SearchablePickerDialog.ShowTextInput(
                context,
                "Text Filter (empty clears)",
                state.TextQuery ?? string.Empty,
                q =>
                {
                    var trimmed = q.Trim();
                    state = state with { TextQuery = string.IsNullOrEmpty(trimmed) ? null : trimmed };
                    Refresh();
                },
                hint: "Species, nickname, or OT...");
        };

        Refresh();

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle("Batch Target Filters");
        builder.SetView(view);
        builder.SetPositiveButton("Apply", (_, _) => onApply(state));
        builder.SetNeutralButton("Clear All", (_, _) => onApply(new PokemonSearchCriteria(Scope: SearchScope.Save)));
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        btnSpecies.RequestFocus();
    }

    private static void OpenIvSubDialog(
        Context context,
        PokemonSearchCriteria current,
        Action<PokemonSearchCriteria> onUpdated)
    {
        var dialogView = LayoutInflater.From(context)!
            .Inflate(Resource.Layout.dialog_iv_filter, null, false)!;

        var btnPerfect = dialogView.FindViewById<TextView>(Resource.Id.btnIvFilterPerfect)!;
        var btnTotal = dialogView.FindViewById<TextView>(Resource.Id.btnIvFilterTotal)!;
        var btnHp = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinHp)!;
        var btnAtk = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinAtk)!;
        var btnDef = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinDef)!;
        var btnSpa = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinSpa)!;
        var btnSpd = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinSpd)!;
        var btnSpe = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinSpe)!;

        var perfect = current.MinPerfectIvCount;
        var total = current.MinIvTotal;
        var hp = current.MinIvHp;
        var atk = current.MinIvAtk;
        var def = current.MinIvDef;
        var spa = current.MinIvSpa;
        var spd = current.MinIvSpd;
        var spe = current.MinIvSpe;

        void RefreshLabels()
        {
            btnPerfect.Text = perfect is { } p ? $"Perfect IV/DV: {p}+" : "Perfect IV/DV: Any";
            btnTotal.Text = total is { } t ? $"Min Total: {t}" : "Min Total: Any";
            btnHp.Text = hp is { } v0 ? $"HP ≥ {v0}" : "HP: —";
            btnAtk.Text = atk is { } v1 ? $"Atk ≥ {v1}" : "Atk: —";
            btnDef.Text = def is { } v2 ? $"Def ≥ {v2}" : "Def: —";
            btnSpa.Text = spa is { } v3 ? $"SpA ≥ {v3}" : "SpA: —";
            btnSpd.Text = spd is { } v4 ? $"SpD ≥ {v4}" : "SpD: —";
            btnSpe.Text = spe is { } v5 ? $"Spe ≥ {v5}" : "Spe: —";
        }

        btnPerfect.Click += (_, _) =>
        {
            perfect = perfect switch { null => 1, >= 1 and < 6 => perfect + 1, _ => null };
            RefreshLabels();
        };

        btnTotal.Click += (_, _) =>
        {
            GamepadStepperDialog.Show(
                context,
                "Min IV/DV Total (0 = Any)",
                total ?? 0,
                0,
                186,
                val =>
                {
                    total = val == 0 ? null : val;
                    RefreshLabels();
                },
                quickPresets: [("Any", 0), ("90", 90), ("150", 150), ("186", 186)]);
        };

        void WireStat(TextView btn, string label, Func<int?> getter, Action<int?> setter)
        {
            btn.Click += (_, _) =>
            {
                GamepadStepperDialog.Show(
                    context,
                    $"Min {label} IV/DV (0 = Any)",
                    getter() ?? 0,
                    0,
                    31,
                    val =>
                    {
                        setter(val == 0 ? null : val);
                        RefreshLabels();
                    },
                    quickPresets: [("Any", 0), ("15", 15), ("30", 30), ("31", 31)]);
            };
        }

        WireStat(btnHp, "HP", () => hp, v => hp = v);
        WireStat(btnAtk, "Atk", () => atk, v => atk = v);
        WireStat(btnDef, "Def", () => def, v => def = v);
        WireStat(btnSpa, "SpA", () => spa, v => spa = v);
        WireStat(btnSpd, "SpD", () => spd, v => spd = v);
        WireStat(btnSpe, "Spe", () => spe, v => spe = v);

        RefreshLabels();

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle("IV / DV Filter");
        builder.SetView(dialogView);
        builder.SetPositiveButton("Apply", (_, _) => onUpdated(current with
        {
            MinPerfectIvCount = perfect,
            MinIvTotal = total,
            MinIvHp = hp,
            MinIvAtk = atk,
            MinIvDef = def,
            MinIvSpa = spa,
            MinIvSpd = spd,
            MinIvSpe = spe,
        }));
        builder.SetNeutralButton("Clear IVs", (_, _) => onUpdated(current with
        {
            MinPerfectIvCount = null,
            MinIvTotal = null,
            MinIvHp = null,
            MinIvAtk = null,
            MinIvDef = null,
            MinIvSpa = null,
            MinIvSpd = null,
            MinIvSpe = null,
        }));
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dlg = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dlg);
        dlg.Show();
        btnPerfect.RequestFocus();
    }
}
