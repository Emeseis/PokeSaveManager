using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.LegalityReport;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Editor;

public sealed class PkmLegalityFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _tvSummary;
    private TextView? _tvEncounter;
    private TextView? _btnAutoLegalize;
    private TextView? _btnFixMoves;
    private TextView? _btnFixBall;
    private TextView? _btnFixMet;
    private TextView? _btnFixRibbons;
    private LinearLayout? _llChecks;

    private readonly LegalizationService _legalizationService = new();
    private CancellationTokenSource? _legalizeCts;
    private bool _needsBind;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_editor_legality, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _tvSummary = view.FindViewById<TextView>(Resource.Id.tvPkmLegalSummary);
        _tvEncounter = view.FindViewById<TextView>(Resource.Id.tvPkmEncounterSummary);
        _btnAutoLegalize = view.FindViewById<TextView>(Resource.Id.btnAutoLegalize);
        _btnFixMoves = view.FindViewById<TextView>(Resource.Id.btnFixMoves);
        _btnFixBall = view.FindViewById<TextView>(Resource.Id.btnFixBall);
        _btnFixMet = view.FindViewById<TextView>(Resource.Id.btnFixMet);
        _btnFixRibbons = view.FindViewById<TextView>(Resource.Id.btnFixRibbons);
        _llChecks = view.FindViewById<LinearLayout>(Resource.Id.llPkmLegalChecks);

        if (_btnAutoLegalize is not null) _btnAutoLegalize.Click += (_, _) => _ = TriggerAutoLegalizeOrCancel();
        if (_btnFixMoves is not null) _btnFixMoves.Click += (_, _) => RunFix(ed => ed.ApplySuggestMoves());
        if (_btnFixBall is not null) _btnFixBall.Click += (_, _) => RunFix(ed => ed.ApplySuggestBall());
        if (_btnFixMet is not null) _btnFixMet.Click += (_, _) => RunFix(ed => ed.ApplySuggestMetLocation());
        if (_btnFixRibbons is not null) _btnFixRibbons.Click += (_, _) => RunFix(ed => ed.ApplyRemoveInvalidRibbons());

        var supportsRepairs = AppSessionHolder.ActiveEditor?.SupportsLegalityRepairs == true;
        if (!supportsRepairs)
        {
            if (_btnFixMoves?.Parent is View row) row.Visibility = ViewStates.Gone;
            if (_btnAutoLegalize is not null) _btnAutoLegalize.Visibility = ViewStates.Gone;
        }

        AppSessionHolder.EditorPokemonChanged += OnEditorPokemonChanged;
        AppSessionHolder.EditorLegalityChanged += OnEditorPokemonChanged;
        Bind();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden && _needsBind)
        {
            _needsBind = false;
            Bind();
        }
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.EditorPokemonChanged -= OnEditorPokemonChanged;
        AppSessionHolder.EditorLegalityChanged -= OnEditorPokemonChanged;
        CancelActiveLegalize();
        base.OnDestroyView();
    }

    private void OnEditorPokemonChanged()
    {
        if (!IsAdded)
        {
            return;
        }

        if (IsHidden)
        {
            _needsBind = true;
            return;
        }

        _needsBind = false;
        Bind();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsCancel(keyCode) && _legalizeCts is not null)
        {
            CancelActiveLegalize();
            return true;
        }

        return false;
    }

    private void RunFix(Func<PokemonEditorModel, FixOutcome> action)
    {
        if (_legalizeCts is not null || AppSessionHolder.ActiveEditor is not { SupportsLegalityRepairs: true } ed)
        {
            return;
        }

        var outcome = action(ed);
        AppSessionHolder.NotifyEditorPokemonChanged();
        if (Context is not null)
        {
            Toast.MakeText(Context, outcome.Message, ToastLength.Short)?.Show();
        }
    }

    private async Task TriggerAutoLegalizeOrCancel()
    {
        if (AppSessionHolder.ActiveEditor?.SupportsLegalityRepairs != true) return;
        if (_legalizeCts is not null)
        {
            CancelActiveLegalize();
            return;
        }

        if (AppSessionHolder.ActiveEditor is not { } ed)
        {
            return;
        }

        var beforeSnapshot = ed.Pokemon.Clone();
        using var cts = new CancellationTokenSource();
        _legalizeCts = cts;
        UpdateAutoLegalizeButtonState(isRunning: true);

        var progress = new Progress<string>(msg =>
        {
            Activity?.RunOnUiThread(() =>
            {
                if (!IsAdded || _legalizeCts != cts || _tvEncounter is null) return;
                _tvEncounter.Text = msg;
            });
        });

        try
        {
            var outcome = await _legalizationService.LegalizeAsync(ed.Pokemon, ed.SaveFile, progress, cts.Token);
            if (ReferenceEquals(_legalizeCts, cts))
            {
                _legalizeCts = null;
            }
            if (!IsAdded) return;

            switch (outcome)
            {
                case LegalizationSuccess success:
                    ed.ReplacePokemon(success.Pokemon);
                    AppSessionHolder.NotifyEditorPokemonChanged();

                    if (Context is not null)
                    {
                        var modeLabel = success.UsedPreserveMode ? "Preserve-details" : "Rebuild";
                        LegalizationDiffDialog.ShowForPokemon(
                            Context,
                            $"Auto-Legalize ({modeLabel})",
                            success.Changes,
                            onUndo: () =>
                            {
                                ed.ReplacePokemon(beforeSnapshot);
                                AppSessionHolder.NotifyEditorPokemonChanged();
                            });
                    }
                    break;

                case LegalizationTimeout timeout:
                    if (Context is not null)
                    {
                        Toast.MakeText(Context, timeout.Reason, ToastLength.Long)?.Show();
                    }
                    Bind();
                    break;

                case LegalizationFailure failure:
                    if (Context is not null)
                    {
                        Toast.MakeText(Context, failure.Reason, ToastLength.Long)?.Show();
                    }
                    Bind();
                    break;
            }
        }
        catch (System.OperationCanceledException)
        {
            if (ReferenceEquals(_legalizeCts, cts))
            {
                _legalizeCts = null;
            }
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Auto-Legalize cancelled.", ToastLength.Short)?.Show();
                Bind();
            }
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_legalizeCts, cts))
            {
                _legalizeCts = null;
            }
            Log.Error(LogTag, $"Auto-Legalize error ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Auto-Legalize.", ToastLength.Long)?.Show();
                Bind();
            }
        }
        finally
        {
            if (ReferenceEquals(_legalizeCts, cts))
            {
                _legalizeCts = null;
            }
            if (IsAdded)
            {
                UpdateAutoLegalizeButtonState(isRunning: false);
            }
        }
    }

    private void UpdateAutoLegalizeButtonState(bool isRunning)
    {
        if (_btnAutoLegalize is not null)
        {
            _btnAutoLegalize.Text = isRunning ? "Cancel" : "Auto-Legalize";
        }

        var enabled = !isRunning;
        if (_btnFixMoves is not null) _btnFixMoves.Enabled = enabled;
        if (_btnFixBall is not null) _btnFixBall.Enabled = enabled;
        if (_btnFixMet is not null) _btnFixMet.Enabled = enabled;
        if (_btnFixRibbons is not null) _btnFixRibbons.Enabled = enabled;
    }

    private void CancelActiveLegalize()
    {
        try
        {
            _legalizeCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignora CTS já descartado.
        }
    }

    private void Bind()
    {
        if (!IsAdded || Context is null || AppSessionHolder.ActiveEditor is not { } ed)
        {
            return;
        }

        if (AppSessionHolder.GetEditorLegality() is not { } la)
        {
            if (_tvSummary is not null) _tvSummary.Text = "Checking legality…";
            _llChecks?.RemoveAllViews();
            return;
        }
        var status = LegalityUiHelper.GetStatus(la);

        if (_tvSummary is not null)
        {
            var (text, colorRes) = status switch
            {
                LegalityStatus.Legal => ("● Legal — No issues detected", Resource.Color.status_legal),
                LegalityStatus.Fishy => ($"▲ Fishy — {LegalityUiHelper.GetFirstIssue(la)}", Resource.Color.status_fishy),
                _ => ($"✖ Illegal — {LegalityUiHelper.GetFirstIssue(la)}", Resource.Color.status_illegal),
            };
            _tvSummary.Text = text;
            _tvSummary.SetTextColor(new Color(ContextCompat.GetColor(Context, colorRes)));
        }

        if (_tvEncounter is not null && _legalizeCts is null)
        {
            _tvEncounter.Text = LegalityUiHelper.GetEncounterSummary(la);
        }

        UpdateAutoLegalizeButtonState(_legalizeCts is not null);

        if (_llChecks is null)
        {
            return;
        }

        _llChecks.RemoveAllViews();
        var density = Resources.DisplayMetrics?.Density ?? 1f;
        var padBottom = (int)(4 * density);

        foreach (var line in LegalityUiHelper.GetAllCheckLines(la, ed.Pokemon))
        {
            var colorRes = line.Severity switch
            {
                Severity.Invalid => Resource.Color.status_illegal,
                Severity.Fishy => Resource.Color.status_fishy,
                _ => Resource.Color.status_legal,
            };
            var icon = line.Severity switch
            {
                Severity.Invalid => "✖",
                Severity.Fishy => "▲",
                _ => "●",
            };

            var tv = new TextView(Context)
            {
                Text = $"{icon} [{line.Category}] {line.Message}",
                TextSize = 11f,
            };
            tv.SetPadding(0, 0, 0, padBottom);
            tv.SetTextColor(UiHelpers.GetThemeColor(Context, colorRes));
            _llChecks.AddView(tv);
        }
    }
}
