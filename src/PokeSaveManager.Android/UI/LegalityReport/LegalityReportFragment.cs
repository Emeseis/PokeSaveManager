using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.LegalityReport;

public sealed class LegalityReportFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnScan;
    private TextView? _btnFilterAll;
    private TextView? _btnFilterIllegal;
    private TextView? _btnFilterFishy;
    private TextView? _btnFilterLegal;
    private TextView? _btnAutoAll;
    private TextView? _tvStatus;
    private ProgressBar? _pbProgress;
    private TextView? _btnBatchDiff;
    private LinearLayout? _llEmptyState;
    private TextView? _tvEmpty;
    private TextView? _btnGoToSaves;
    private RecyclerView? _rvEntries;

    private LegalityReportAdapter? _adapter;
    private readonly LegalityReportService _reportService = new();
    private readonly LegalizationService _legalizationService = new();

    private SaveSession? _lastScannedSession;
    private int _lastScannedRevision = -1;
    private List<LegalityReportEntry> _allEntries = [];
    private BatchLegalizationResult? _lastBatchResult;
    private Dictionary<PokemonSlotRef, LegalizationChanges> _changesBySlot = [];
    private LegalityStatus? _activeFilter;
    private PokemonSlotRef? _pendingEditedSlot;

    private CancellationTokenSource? _opCts;
    private bool _isScanning;
    private bool _isLegalizing;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_legality_report, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnScan = view.FindViewById<TextView>(Resource.Id.btnLegalityScan);
        _btnFilterAll = view.FindViewById<TextView>(Resource.Id.btnFilterAll);
        _btnFilterIllegal = view.FindViewById<TextView>(Resource.Id.btnFilterIllegal);
        _btnFilterFishy = view.FindViewById<TextView>(Resource.Id.btnFilterFishy);
        _btnFilterLegal = view.FindViewById<TextView>(Resource.Id.btnFilterLegal);
        _btnAutoAll = view.FindViewById<TextView>(Resource.Id.btnLegalityAutoAll);
        _tvStatus = view.FindViewById<TextView>(Resource.Id.tvLegalityStatus);
        _pbProgress = view.FindViewById<ProgressBar>(Resource.Id.pbLegalityProgress);
        _btnBatchDiff = view.FindViewById<TextView>(Resource.Id.btnLegalityBatchDiff);
        _llEmptyState = view.FindViewById<LinearLayout>(Resource.Id.llLegalityEmptyState);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvLegalityEmpty);
        _btnGoToSaves = view.FindViewById<TextView>(Resource.Id.btnLegalityGoToSaves);
        _rvEntries = view.FindViewById<RecyclerView>(Resource.Id.rvLegalityEntries);

        _adapter = new LegalityReportAdapter(OnEntryActivated, OnEntryDiffClicked);
        if (_rvEntries is not null && Context is not null)
        {
            _rvEntries.SetLayoutManager(new LinearLayoutManager(Context));
            _rvEntries.SetItemAnimator(null);
            _rvEntries.SetAdapter(_adapter);
        }

        if (_btnScan is not null) _btnScan.Click += (_, _) => TriggerScanOrCancel();
        if (_btnFilterAll is not null) _btnFilterAll.Click += (_, _) => SetFilter(null);
        if (_btnFilterIllegal is not null) _btnFilterIllegal.Click += (_, _) => SetFilter(LegalityStatus.Illegal);
        if (_btnFilterFishy is not null) _btnFilterFishy.Click += (_, _) => SetFilter(LegalityStatus.Fishy);
        if (_btnFilterLegal is not null) _btnFilterLegal.Click += (_, _) => SetFilter(LegalityStatus.Legal);
        if (_btnAutoAll is not null) _btnAutoAll.Click += (_, _) => _ = TriggerBatchLegalizeOrCancel();
        if (_btnGoToSaves is not null) _btnGoToSaves.Click += (_, _) => (Activity as MainActivity)?.ShowTab(0);
        if (_btnBatchDiff is not null)
        {
            _btnBatchDiff.Click += (_, _) =>
            {
                if (Context is not null && _lastBatchResult is not null)
                {
                    LegalizationDiffDialog.ShowForBatch(Context, _lastBatchResult);
                }
            };
        }

        AppSessionHolder.SessionStateChanged += OnSessionStateChanged;
        RefreshUiState(autoScanIfNeeded: true);
    }

    public override void OnResume()
    {
        base.OnResume();
        if (IsHidden)
        {
            return;
        }

        if (_pendingEditedSlot is { } editedSlot && AppSessionHolder.CurrentSession is { } session)
        {
            _pendingEditedSlot = null;
            RefreshSingleEditedEntry(session, editedSlot);
            return;
        }

        RefreshUiState(autoScanIfNeeded: true);
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            RefreshUiState(autoScanIfNeeded: true);
        }
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= OnSessionStateChanged;
        CancelActiveOperation();
        base.OnDestroyView();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsCancel(keyCode) && (_isScanning || _isLegalizing))
        {
            CancelActiveOperation();
            return true;
        }

        return false;
    }

    private void OnSessionStateChanged()
    {
        if (!IsAdded)
        {
            return;
        }

        var current = AppSessionHolder.CurrentSession;
        if (!ReferenceEquals(current, _lastScannedSession))
        {
            CancelActiveOperation();
            _lastScannedRevision = -1;
            _allEntries = [];
            _changesBySlot = [];
            _lastBatchResult = null;
            _activeFilter = null;
            RefreshUiState(autoScanIfNeeded: !IsHidden);
        }
    }

    private void RefreshSingleEditedEntry(SaveSession session, PokemonSlotRef slot)
    {
        if (!ReferenceEquals(session, _lastScannedSession) || _allEntries.Count == 0)
        {
            RefreshUiState(autoScanIfNeeded: true);
            return;
        }

        var idx = _allEntries.FindIndex(e => e.Slot == slot);
        if (idx >= 0)
        {
            var pkm = session.GetSlot(slot);
            if (pkm.Species > 0)
            {
                _allEntries[idx] = LegalityReportService.BuildEntry(session, slot, pkm);
            }
            else
            {
                _allEntries.RemoveAt(idx);
            }

            _lastScannedRevision = session.Revision;
            BindEntries();
        }
    }

    private void RefreshUiState(bool autoScanIfNeeded)
    {
        if (!IsAdded)
        {
            return;
        }

        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            _lastScannedSession = null;
            _lastScannedRevision = -1;
            _allEntries = [];
            _changesBySlot = [];
            _lastBatchResult = null;
            if (_llEmptyState is not null) _llEmptyState.Visibility = ViewStates.Visible;
            if (_rvEntries is not null) _rvEntries.Visibility = ViewStates.Gone;
            if (_btnGoToSaves is not null) _btnGoToSaves.Visibility = ViewStates.Visible;
            if (_tvEmpty is not null) _tvEmpty.Text = "Open a save in the Saves tab to audit legality.";
            if (_tvStatus is not null) _tvStatus.Text = "No save open.";
            UpdateToolbarButtons();
            return;
        }

        if ((!ReferenceEquals(session, _lastScannedSession) || session.Revision != _lastScannedRevision) && autoScanIfNeeded && !_isScanning && !_isLegalizing)
        {
            _ = StartScanAsync(session);
            return;
        }

        BindEntries();
    }

    private void TriggerScanOrCancel()
    {
        if (_isScanning || _isLegalizing)
        {
            CancelActiveOperation();
            return;
        }

        if (AppSessionHolder.CurrentSession is { } session)
        {
            _ = StartScanAsync(session);
        }
    }

    private async Task StartScanAsync(SaveSession session)
    {
        if (_isScanning || _isLegalizing)
        {
            return;
        }

        CancelActiveOperation();
        using var cts = new CancellationTokenSource();
        _opCts = cts;
        _isScanning = true;
        _lastScannedSession = session;
        var revision = session.Revision;
        var view = View;
        _changesBySlot = [];
        _lastBatchResult = null;
        UpdateToolbarButtons();

        if (_pbProgress is not null)
        {
            _pbProgress.Visibility = ViewStates.Visible;
            _pbProgress.Progress = 0;
        }
        if (_tvStatus is not null)
        {
            _tvStatus.Text = $"Scanning {session.GetShortSaveBadge()}...";
            _tvStatus.SetTextColor(GetThemeColor(Resource.Color.accent_focus));
        }

        var progress = new Progress<LegalityScanProgress>(p =>
        {
            Activity?.RunOnUiThread(() =>
            {
                if (!IsAdded || _opCts != cts) return;
                if (_pbProgress is not null && p.TotalBoxes > 0)
                {
                    _pbProgress.Progress = Math.Clamp(p.CurrentBox * 100 / p.TotalBoxes, 0, 100);
                }
                if (_tvStatus is not null)
                {
                    _tvStatus.Text = $"Scanning Box {p.CurrentBox}/{p.TotalBoxes} • {p.ScannedCount} Pokémon";
                }
            });
        });

        try
        {
            var summary = await _reportService.ScanAsync(session, progress, cts.Token);
            if (view is null || !ReferenceEquals(View, view) || cts.IsCancellationRequested ||
                !ReferenceEquals(session, AppSessionHolder.CurrentSession) || revision != session.Revision) return;

            _allEntries = summary.Entries.ToList();
            _lastScannedRevision = session.Revision;
            if (_tvStatus is not null)
            {
                _tvStatus.Text =
                    $"{summary.Entries.Count} Pokémon audited in {summary.ElapsedMs:F0} ms • " +
                    $"● {summary.LegalCount}  ▲ {summary.FishyCount}  ✖ {summary.IllegalCount}";
                _tvStatus.SetTextColor(GetThemeColor(Resource.Color.text_primary));
            }
            BindEntries();
        }
        catch (System.OperationCanceledException)
        {
            _lastScannedRevision = -1;
            if (IsAdded && _tvStatus is not null)
            {
                _tvStatus.Text = "Scan cancelled.";
                _tvStatus.SetTextColor(GetThemeColor(Resource.Color.text_secondary));
            }
        }
        catch (Exception ex)
        {
            _lastScannedRevision = -1;
            Log.Error(LogTag, $"Failed to scan legality ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && _tvStatus is not null)
            {
                _tvStatus.Text = "Failed to scan legality.";
                _tvStatus.SetTextColor(GetThemeColor(Resource.Color.status_illegal));
            }
        }
        finally
        {
            if (ReferenceEquals(_opCts, cts))
            {
                _opCts = null;
            }
            _isScanning = false;
            if (IsAdded)
            {
                if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Gone;
                UpdateToolbarButtons();
            }
        }
    }

    private async Task TriggerBatchLegalizeOrCancel()
    {
        if (AppSessionHolder.CurrentSession is not { } activeSession || !LegalizationService.SupportsSave(activeSession.SaveFile)) return;
        if (_isLegalizing || _isScanning)
        {
            CancelActiveOperation();
            return;
        }

        if (_allEntries.Count == 0)
        {
            return;
        }
        var session = activeSession;

        if (AppSessionHolder.IsBusyMutatingSession)
        {
            if (Context is not null)
            {
                Toast.MakeText(Context, "Wait for the current operation to finish.", ToastLength.Short)?.Show();
            }
            return;
        }

        if (!ReferenceEquals(session, _lastScannedSession) || session.Revision != _lastScannedRevision)
        {
            _ = StartScanAsync(session);
            return;
        }

        var revision = session.Revision;
        var view = View;
        var pendingCount = _allEntries.Count(e =>
            e.Status is LegalityStatus.Illegal or LegalityStatus.Fishy && !session.IsProtected(e.Slot));
        if (pendingCount == 0)
        {
            if (Context is not null)
            {
                Toast.MakeText(Context, "All Pokémon are already Legal!", ToastLength.Short)?.Show();
            }
            return;
        }

        CancelActiveOperation();
        using var cts = new CancellationTokenSource();
        _opCts = cts;
        _isLegalizing = true;
        AppSessionHolder.IsBusyMutatingSession = true;
        UpdateToolbarButtons();

        if (_pbProgress is not null)
        {
            _pbProgress.Visibility = ViewStates.Visible;
            _pbProgress.Progress = 0;
        }
        if (_tvStatus is not null)
        {
            _tvStatus.Text = $"Auto-Legalize 0/{pendingCount}...";
            _tvStatus.SetTextColor(GetThemeColor(Resource.Color.accent_focus));
        }

        var progress = new Progress<BatchLegalizationProgress>(p =>
        {
            Activity?.RunOnUiThread(() =>
            {
                if (!IsAdded || _opCts != cts) return;
                if (_pbProgress is not null && p.Total > 0)
                {
                    _pbProgress.Progress = Math.Clamp(p.Processed * 100 / p.Total, 0, 100);
                }
                if (_tvStatus is not null)
                {
                    _tvStatus.Text = $"Legalizing {p.Processed}/{p.Total}: {p.CurrentLabel}";
                }
            });
        });

        try
        {
            var edited = session.CreateWorkingCopy();
            var result = await _legalizationService.LegalizeBatchAsync(edited, _allEntries, progress, cts.Token);
            if (cts.IsCancellationRequested || result.WasCancelled || view is null || !ReferenceEquals(View, view) ||
                !ReferenceEquals(session, AppSessionHolder.CurrentSession) || session.Revision != revision)
                return;

            _allEntries = result.UpdatedEntries.ToList();
            _lastScannedRevision = edited.IsDirty ? edited.Revision : session.Revision;
            _lastBatchResult = result;
            _changesBySlot = new Dictionary<PokemonSlotRef, LegalizationChanges>(result.ChangesBySlot);

            if (edited.IsDirty)
            {
                _lastScannedSession = edited;
                AppSessionHolder.PublishEditedSession(edited);
            }

            if (_tvStatus is not null)
            {
                var cancelNote = result.WasCancelled ? " (cancelled)" : string.Empty;
                _tvStatus.Text =
                    $"Auto-Legalize{cancelNote}: ● {result.LegalizedCount} fixed • " +
                    $"▲ {result.StillFishyCount} fishy • ✖ {result.FailedCount} failed";
                _tvStatus.SetTextColor(GetThemeColor(
                    result.FailedCount == 0 ? Resource.Color.status_legal : Resource.Color.status_fishy));
            }

            BindEntries();

            if (!IsHidden && Context is not null && result.ChangesBySlot.Count > 0)
            {
                LegalizationDiffDialog.ShowForBatch(Context, result);
            }
        }
        catch (System.OperationCanceledException)
        {
            if (IsAdded && _tvStatus is not null)
            {
                _tvStatus.Text = "Auto-Legalize cancelled.";
                _tvStatus.SetTextColor(GetThemeColor(Resource.Color.text_secondary));
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Batch Auto-Legalize error ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && _tvStatus is not null)
            {
                _tvStatus.Text = "Auto-Legalize failed.";
                _tvStatus.SetTextColor(GetThemeColor(Resource.Color.status_illegal));
            }
        }
        finally
        {
            if (ReferenceEquals(_opCts, cts))
            {
                _opCts = null;
            }
            _isLegalizing = false;
            AppSessionHolder.IsBusyMutatingSession = false;
            if (IsAdded)
            {
                if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Gone;
                UpdateToolbarButtons();
            }
        }
    }

    private void SetFilter(LegalityStatus? filter)
    {
        _activeFilter = filter;
        BindEntries();
    }

    private void BindEntries()
    {
        if (!IsAdded)
        {
            return;
        }

        var session = AppSessionHolder.CurrentSession;
        var filtered = _activeFilter is { } status
            ? _allEntries.Where(e => e.Status == status).ToList()
            : _allEntries;

        _adapter?.SubmitList(filtered, _changesBySlot);

        var showEmpty = session is null || filtered.Count == 0;
        if (_llEmptyState is not null) _llEmptyState.Visibility = showEmpty ? ViewStates.Visible : ViewStates.Gone;
        if (_rvEntries is not null) _rvEntries.Visibility = showEmpty ? ViewStates.Gone : ViewStates.Visible;
        if (_btnGoToSaves is not null) _btnGoToSaves.Visibility = session is null ? ViewStates.Visible : ViewStates.Gone;

        if (_tvEmpty is not null && session is not null)
        {
            _tvEmpty.Text = _allEntries.Count == 0
                ? "No Pokémon found in this save."
                : "No Pokémon match this filter.";
        }

        UpdateToolbarButtons();
    }

    private void UpdateToolbarButtons()
    {
        var session = AppSessionHolder.CurrentSession;
        var hasSession = session is not null;
        var legalCount = _allEntries.Count(static e => e.Status == LegalityStatus.Legal);
        var fishyCount = _allEntries.Count(static e => e.Status == LegalityStatus.Fishy);
        var illegalCount = _allEntries.Count(static e => e.Status == LegalityStatus.Illegal);
        var hasTargets = session is not null && _allEntries.Any(e =>
            e.Status is LegalityStatus.Illegal or LegalityStatus.Fishy && !session.IsProtected(e.Slot));
        var busy = _isScanning || _isLegalizing;

        if (_btnScan is not null)
        {
            _btnScan.Enabled = hasSession && !_isLegalizing;
            _btnScan.Text = _isScanning ? "Cancel" : "Scan";
            _btnScan.Alpha = _btnScan.Enabled ? 1f : 0.45f;
        }

        if (_btnAutoAll is not null)
        {
            var supported = session is not null && LegalizationService.SupportsSave(session.SaveFile);
            _btnAutoAll.Visibility = supported ? ViewStates.Visible : ViewStates.Gone;
            _btnAutoAll.Enabled = supported && hasSession && !_isScanning && (_isLegalizing || hasTargets);
            _btnAutoAll.Text = _isLegalizing ? "Cancel" : "Auto-Legalize";
            _btnAutoAll.Alpha = _btnAutoAll.Enabled ? 1f : 0.45f;
        }

        if (_btnBatchDiff is not null)
        {
            var hasDiffs = _lastBatchResult is { ChangesBySlot.Count: > 0 };
            _btnBatchDiff.Visibility = hasDiffs ? ViewStates.Visible : ViewStates.Gone;
            if (hasDiffs)
            {
                _btnBatchDiff.Text = $"View Diff ({_lastBatchResult!.ChangesBySlot.Count})";
            }
        }

        if (_btnFilterAll is not null)
        {
            _btnFilterAll.Text = $"All ({_allEntries.Count})";
            SetFilterPill(_btnFilterAll, _activeFilter is null, Resource.Color.accent_focus);
            _btnFilterAll.Enabled = !busy;
        }

        if (_btnFilterIllegal is not null)
        {
            _btnFilterIllegal.Text = $"✖ {illegalCount}";
            SetFilterPill(_btnFilterIllegal, _activeFilter == LegalityStatus.Illegal, Resource.Color.status_illegal);
            _btnFilterIllegal.Enabled = !busy;
        }

        if (_btnFilterFishy is not null)
        {
            _btnFilterFishy.Text = $"▲ {fishyCount}";
            SetFilterPill(_btnFilterFishy, _activeFilter == LegalityStatus.Fishy, Resource.Color.status_fishy);
            _btnFilterFishy.Enabled = !busy;
        }

        if (_btnFilterLegal is not null)
        {
            _btnFilterLegal.Text = $"● {legalCount}";
            SetFilterPill(_btnFilterLegal, _activeFilter == LegalityStatus.Legal, Resource.Color.status_legal);
            _btnFilterLegal.Enabled = !busy;
        }
    }

    private void SetFilterPill(TextView pill, bool selected, int textColorRes)
    {
        if (Context is null) return;
        pill.SetBackgroundResource(selected
            ? Resource.Drawable.bg_pill_selected
            : Resource.Drawable.bg_button_secondary);
        pill.SetTextColor(GetThemeColor(textColorRes));
    }

    private void OnEntryActivated(LegalityReportEntry entry)
    {
        if (_isScanning || _isLegalizing || Context is null || AppSessionHolder.CurrentSession is not { } session)
        {
            return;
        }

        if (!ReferenceEquals(session, _lastScannedSession) || session.Revision != _lastScannedRevision || session.GetSlot(entry.Slot).Species == 0)
        {
            RefreshUiState(autoScanIfNeeded: true);
            return;
        }

        if (session.IsProtected(entry.Slot))
        {
            Toast.MakeText(Context, "This slot is protected.", ToastLength.Short)?.Show();
            return;
        }

        _pendingEditedSlot = entry.Slot;
        AppSessionHolder.SelectedSlot = entry.Slot;
        if (!entry.Slot.IsParty)
        {
            AppSessionHolder.CurrentBoxIndex = entry.Slot.BoxIndex;
        }

        AppSessionHolder.BeginEdit(session, entry.Slot);
        var intent = new Intent(Context, typeof(PokemonEditorActivity));
        intent.PutExtra(PokemonEditorActivity.ExtraInitialTab, entry.Status == LegalityStatus.Legal ? 0 : 5);
        StartActivity(intent);
    }

    private void OnEntryDiffClicked(LegalityReportEntry entry, LegalizationChanges changes)
    {
        if (Context is null) return;
        LegalizationDiffDialog.ShowForPokemon(
            Context,
            $"Changes — {entry.SpeciesName} ({entry.Location})",
            changes);
    }

    private void CancelActiveOperation()
    {
        try
        {
            _opCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignora CTS já descartado.
        }
    }

    private Color GetThemeColor(int colorResId) =>
        UiHelpers.GetThemeColor(Context!, colorResId);
}
