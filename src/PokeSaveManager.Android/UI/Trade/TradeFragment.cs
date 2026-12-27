using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;
using PokeSaveManager.Core.Trade;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Trade;

public sealed class TradeFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _tvSaveALabel;
    private TextView? _btnTradeExecute;
    private TextView? _btnSaveBoth;
    private TextView? _btnLoadSaveB;

    private LinearLayout? _llPaneA;
    private LinearLayout? _llPaneB;
    private TextView? _btnAPrevBox;
    private TextView? _btnAMode;
    private TextView? _btnANextBox;
    private RecyclerView? _rvGridA;
    private TextView? _tvFooterA;

    private TextView? _btnBPrevBox;
    private TextView? _btnBMode;
    private TextView? _btnBNextBox;
    private RecyclerView? _rvGridB;
    private TextView? _tvEmptyB;
    private TextView? _tvFooterB;

    private TradeSlotAdapter? _adapterA;
    private TradeSlotAdapter? _adapterB;
    private GridLayoutManager? _lmA;
    private GridLayoutManager? _lmB;

    private bool _activePaneIsB;
    private bool _paneAPartyMode;
    private bool _paneBPartyMode;
    private bool _isSavingBoth;
    private bool _isPreparing;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_trade, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _tvSaveALabel = view.FindViewById<TextView>(Resource.Id.tvTradeSaveALabel);
        _btnTradeExecute = view.FindViewById<TextView>(Resource.Id.btnTradeExecute);
        _btnSaveBoth = view.FindViewById<TextView>(Resource.Id.btnTradeSaveBoth);
        _btnLoadSaveB = view.FindViewById<TextView>(Resource.Id.btnTradeLoadSaveB);

        _llPaneA = view.FindViewById<LinearLayout>(Resource.Id.llTradePaneA);
        _llPaneB = view.FindViewById<LinearLayout>(Resource.Id.llTradePaneB);
        _btnAPrevBox = view.FindViewById<TextView>(Resource.Id.btnTradeAPrevBox);
        _btnAMode = view.FindViewById<TextView>(Resource.Id.btnTradeAMode);
        _btnANextBox = view.FindViewById<TextView>(Resource.Id.btnTradeANextBox);
        _rvGridA = view.FindViewById<RecyclerView>(Resource.Id.rvTradeGridA);
        _tvFooterA = view.FindViewById<TextView>(Resource.Id.tvTradeFooterA);

        _btnBPrevBox = view.FindViewById<TextView>(Resource.Id.btnTradeBPrevBox);
        _btnBMode = view.FindViewById<TextView>(Resource.Id.btnTradeBMode);
        _btnBNextBox = view.FindViewById<TextView>(Resource.Id.btnTradeBNextBox);
        _rvGridB = view.FindViewById<RecyclerView>(Resource.Id.rvTradeGridB);
        _tvEmptyB = view.FindViewById<TextView>(Resource.Id.tvTradeEmptyB);
        _tvFooterB = view.FindViewById<TextView>(Resource.Id.tvTradeFooterB);

        _adapterA = new TradeSlotAdapter(slot => OnSlotSelected(isB: false, slot));
        _adapterB = new TradeSlotAdapter(slot => OnSlotSelected(isB: true, slot));

        if (Context is not null)
        {
            if (_rvGridA is not null)
            {
                _lmA = new GridLayoutManager(Context, 6);
                _rvGridA.SetLayoutManager(_lmA);
                _rvGridA.SetItemAnimator(null);
                _rvGridA.SetAdapter(_adapterA);
            }

            if (_rvGridB is not null)
            {
                _lmB = new GridLayoutManager(Context, 6);
                _rvGridB.SetLayoutManager(_lmB);
                _rvGridB.SetItemAnimator(null);
                _rvGridB.SetAdapter(_adapterB);
            }
        }

        if (_btnTradeExecute is not null) _btnTradeExecute.Click += (_, _) => _ = ExecuteTradeAsync();
        if (_btnSaveBoth is not null) _btnSaveBoth.Click += (_, _) => _ = SaveBothAsync();
        if (_btnLoadSaveB is not null) _btnLoadSaveB.Click += (_, _) => ShowLoadSaveBDialog();
        if (_btnAPrevBox is not null) _btnAPrevBox.Click += (_, _) => ChangeBox(isB: false, -1);
        if (_btnANextBox is not null) _btnANextBox.Click += (_, _) => ChangeBox(isB: false, 1);
        if (_btnAMode is not null) _btnAMode.Click += (_, _) => TogglePartyBox(isB: false);
        if (_btnBPrevBox is not null) _btnBPrevBox.Click += (_, _) => ChangeBox(isB: true, -1);
        if (_btnBNextBox is not null) _btnBNextBox.Click += (_, _) => ChangeBox(isB: true, 1);
        if (_btnBMode is not null) _btnBMode.Click += (_, _) => TogglePartyBox(isB: true);

        AppSessionHolder.SessionStateChanged += RefreshAll;
        AppSessionHolder.SecondarySessionStateChanged += RefreshAll;
        RefreshAll();
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= RefreshAll;
        AppSessionHolder.SecondarySessionStateChanged -= RefreshAll;
        base.OnDestroyView();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            RefreshAll();
        }
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            ChangeBox(_activePaneIsB, -1);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            ChangeBox(_activePaneIsB, 1);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            TogglePartyBox(_activePaneIsB);
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            _ = ExecuteTradeAsync();
            return true;
        }

        if (keyCode == Keycode.ButtonStart)
        {
            _ = SaveBothAsync();
            return true;
        }

        return false;
    }

    private void OnSlotSelected(bool isB, PokemonSlotRef slot)
    {
        _activePaneIsB = isB;
        if (isB)
        {
            AppSessionHolder.SecondarySelectedSlot = slot;
        }
        else
        {
            AppSessionHolder.SelectedSlot = slot;
        }

        RefreshAll();
    }

    private void TogglePartyBox(bool isB)
    {
        _activePaneIsB = isB;
        if (isB)
        {
            _paneBPartyMode = !_paneBPartyMode;
            if (_paneBPartyMode) AppSessionHolder.SecondarySelectedSlot = PokemonSlotRef.Party(0);
            else AppSessionHolder.SecondarySelectedSlot = PokemonSlotRef.Box(AppSessionHolder.SecondaryBoxIndex, 0);
        }
        else
        {
            _paneAPartyMode = !_paneAPartyMode;
            if (_paneAPartyMode) AppSessionHolder.SelectedSlot = PokemonSlotRef.Party(0);
            else AppSessionHolder.SelectedSlot = PokemonSlotRef.Box(AppSessionHolder.CurrentBoxIndex, 0);
        }

        RefreshAll();
    }

    private void ChangeBox(bool isB, int delta)
    {
        _activePaneIsB = isB;
        var session = isB ? AppSessionHolder.SecondarySession : AppSessionHolder.CurrentSession;
        if (session is null || session.BoxCount <= 0) return;

        if (isB)
        {
            _paneBPartyMode = false;
            AppSessionHolder.SecondaryBoxIndex = (AppSessionHolder.SecondaryBoxIndex + delta + session.BoxCount) % session.BoxCount;
            AppSessionHolder.SecondarySelectedSlot = PokemonSlotRef.Box(AppSessionHolder.SecondaryBoxIndex, 0);
        }
        else
        {
            _paneAPartyMode = false;
            AppSessionHolder.CurrentBoxIndex = (AppSessionHolder.CurrentBoxIndex + delta + session.BoxCount) % session.BoxCount;
            AppSessionHolder.SelectedSlot = PokemonSlotRef.Box(AppSessionHolder.CurrentBoxIndex, 0);
        }

        RefreshAll();
    }

    private void RefreshAll()
    {
        var sessionA = AppSessionHolder.CurrentSession;
        var sessionB = AppSessionHolder.SecondarySession;

        if (_tvSaveALabel is not null)
        {
            _tvSaveALabel.Text = sessionA is null
                ? "A: No save"
                : $"A: {sessionA.GetShortSaveBadge()}{(sessionA.IsDirty ? "*" : string.Empty)}";
        }

        if (_btnLoadSaveB is not null)
        {
            _btnLoadSaveB.Text = sessionB is null
                ? "Load Save B..."
                : $"B: {sessionB.GetShortSaveBadge()}{(sessionB.IsDirty ? "*" : string.Empty)}";
        }

        var localPair = sessionA?.HasDirectFilePath == true && sessionB?.HasDirectFilePath == true;
        var anyDirty = localPair && (sessionA?.IsDirty == true || sessionB?.IsDirty == true) && !_isSavingBoth;
        if (_btnSaveBoth is not null)
        {
            _btnSaveBoth.Enabled = anyDirty;
            _btnSaveBoth.Alpha = anyDirty ? 1f : 0.45f;
        }

        if (_llPaneA is not null)
        {
            _llPaneA.SetBackgroundResource(!_activePaneIsB ? Resource.Drawable.bg_slot_selected : Resource.Drawable.bg_slot_normal);
        }

        if (_llPaneB is not null)
        {
            _llPaneB.SetBackgroundResource(_activePaneIsB ? Resource.Drawable.bg_slot_selected : Resource.Drawable.bg_slot_normal);
        }

        RefreshPane(
            sessionA,
            AppSessionHolder.CurrentBoxIndex,
            AppSessionHolder.SelectedSlot,
            _paneAPartyMode,
            _lmA,
            _adapterA,
            _btnAMode,
            _tvFooterA,
            sessionB);

        if (_tvEmptyB is not null)
        {
            _tvEmptyB.Visibility = sessionB is null ? ViewStates.Visible : ViewStates.Gone;
        }

        RefreshPane(
            sessionB,
            AppSessionHolder.SecondaryBoxIndex,
            AppSessionHolder.SecondarySelectedSlot,
            _paneBPartyMode,
            _lmB,
            _adapterB,
            _btnBMode,
            _tvFooterB,
            sessionA);
    }

    private static void RefreshPane(
        SaveSession? session,
        int boxIndex,
        PokemonSlotRef? selectedSlot,
        bool partyMode,
        GridLayoutManager? lm,
        TradeSlotAdapter? adapter,
        TextView? btnMode,
        TextView? tvFooter,
        SaveSession? otherSession)
    {
        if (session is null)
        {
            if (btnMode is not null) btnMode.Text = "—";
            if (tvFooter is not null) tvFooter.Text = "Not loaded";
            adapter?.Update(null, 0, false, null);
            return;
        }

        if (lm is not null)
        {
            lm.SpanCount = partyMode ? 3 : (session.BoxSlotCount == 20 ? 5 : 6);
        }

        if (btnMode is not null)
        {
            btnMode.Text = partyMode ? "Party (X: Box)" : $"{session.GetBoxDisplayName(boxIndex)} (X: Party)";
        }

        adapter?.Update(session, boxIndex, partyMode, selectedSlot);

        if (tvFooter is not null)
        {
            if (selectedSlot is { } sel)
            {
                var pkm = session.GetSlot(sel);
                if (pkm.Species == 0)
                {
                    tvFooter.Text = $"{sel.DisplayLabel}: Empty";
                }
                else
                {
                    var names = GameInfo.Strings.specieslist;
                    var sp = pkm.Species < names.Length ? names[pkm.Species] : $"#{pkm.Species}";
                    var evoNote = otherSession is not null &&
                                  otherSession.SaveFile.Generation == session.SaveFile.Generation &&
                                  TradeEvolutionService.Evaluate(pkm, null, session.SaveFile) is not null
                        ? " • ★ Evo!"
                        : string.Empty;
                    tvFooter.Text = $"{sel.DisplayLabel}: {sp} Lv.{pkm.CurrentLevel}{evoNote}";
                }
            }
            else
            {
                tvFooter.Text = "Select a slot";
            }
        }
    }

    private async Task ExecuteTradeAsync()
    {
        if (Context is null || _isPreparing || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade) return;
        var sessionA = AppSessionHolder.CurrentSession;
        var sessionB = AppSessionHolder.SecondarySession;
        if (sessionA?.HasDirectFilePath != true || sessionB?.HasDirectFilePath != true)
        {
            Toast.MakeText(Context, "Trade requires two local save files. Export a copy of any SAF save first.", ToastLength.Short)?.Show();
            return;
        }

        var slotA = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Box(AppSessionHolder.CurrentBoxIndex, 0);
        var slotB = AppSessionHolder.SecondarySelectedSlot ?? PokemonSlotRef.Box(AppSessionHolder.SecondaryBoxIndex, 0);

        var revisionA = sessionA.Revision;
        var revisionB = sessionB.Revision;
        var view = View;
        bool IsCurrent() => IsAdded && !IsHidden && view is not null && ReferenceEquals(View, view)
            && ReferenceEquals(AppSessionHolder.CurrentSession, sessionA) && sessionA.Revision == revisionA
            && ReferenceEquals(AppSessionHolder.SecondarySession, sessionB) && sessionB.Revision == revisionB;

        _isPreparing = true;
        try
        {
            var workingA = sessionA.CreateWorkingCopy();
            var workingB = sessionB.CreateWorkingCopy();
            var plan = await Task.Run(() => TradeService.PrepareTrade(workingA, slotA, workingB, slotB));
            if (!IsCurrent() || Context is not { } context) return;
            if (!plan.CanExecute)
            {
                Toast.MakeText(context, plan.ErrorMessage ?? "Trade not possible.", ToastLength.Long)?.Show();
                return;
            }

            TradeConfirmDialog.Show(context, plan, (evolveA, evolveB) =>
            {
                if (!IsCurrent() || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade)
                {
                    Toast.MakeText(context, "The saves changed. Preview the trade again.", ToastLength.Short)?.Show();
                    return;
                }
                try
                {
                    TradeService.CommitTrade(plan, evolveA, evolveB);
                    AppSessionHolder.PublishTrade(plan.SessionA, plan.SessionB);
                    (Activity as MainActivity)?.CheckpointDraft();
                    Toast.MakeText(context, "Trade staged. Press Save Both to write the two saves.", ToastLength.Long)?.Show();
                }
                catch (Exception ex)
                {
                    Log.Error(LogTag, $"Trade staging failed ({ex.GetType().Name}).");
                    Toast.MakeText(context, "Trade failed. The open saves were kept.", ToastLength.Long)?.Show();
                }
            });
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Trade preview failed ({ex.GetType().Name}).");
            if (IsCurrent() && Context is { } context)
                Toast.MakeText(context, "Could not preview the trade.", ToastLength.Long)?.Show();
        }
        finally { _isPreparing = false; }
    }

    private void ShowLoadSaveBDialog()
    {
        if (Context is null) return;
        if (AppSessionHolder.HasPendingTrade || AppSessionHolder.IsBusyMutatingSession)
        {
            Toast.MakeText(Context, "Finish the current operation or use Save Both first.", ToastLength.Short)?.Show();
            return;
        }
        if (AppSessionHolder.SecondarySession?.IsDirty == true)
        {
            UiHelpers.ShowConfirmationDialog(
                Context,
                "Unsaved Changes in Save B",
                "Save B has unsaved trade changes. Discard them and load another save?",
                "Discard",
                "Cancel",
                () => _ = OpenSaveBPickerListAsync());
            return;
        }

        _ = OpenSaveBPickerListAsync();
    }

    private async Task OpenSaveBPickerListAsync()
    {
        if (Context is null) return;
        var saves = AppSessionHolder.LastDiscoveredSaves;
        if (saves.Count == 0)
        {
            try
            {
                saves = await Task.Run(() => AppSessionHolder.DiscoveryService.Discover());
                if (!IsAdded || IsHidden || View is null || Context is null) return;
                AppSessionHolder.LastDiscoveredSaves = saves;
            }
            catch (Exception ex)
            {
                Log.Error(LogTag, $"Save B discovery failed ({ex.GetType().Name}).");
                if (Context is { } context)
                    Toast.MakeText(context, "Could not scan for local saves.", ToastLength.Long)?.Show();
                return;
            }
        }

        var saveAPath = AppSessionHolder.CurrentSession?.FilePath;
        var candidates = saves
            .Where(s => !string.Equals(s.FilePath, saveAPath, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var labels = candidates.Select(c => c.IsThreeDs
            ? $"[G{c.Generation}] {c.GameDisplayName} — {c.TrainerName} (3DS • {c.PlayTimeDisplay})"
            : $"[G{c.Generation}] {c.GameDisplayName} — {c.TrainerName} ({c.FileName})").ToList();
        labels.Add("Open file via SAF...");
        if (AppSessionHolder.SecondarySession is not null)
        {
            labels.Add("Unload Save B");
        }

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle("Select Save B");
        builder.SetItems(labels.ToArray(), (_, args) =>
        {
            if (args.Which < candidates.Count)
            {
                _ = LoadSaveBFromPathAsync(candidates[args.Which].FilePath);
            }
            else if (args.Which == candidates.Count)
            {
                (Activity as MainActivity)?.OpenSecondarySafFilePicker();
            }
            else
            {
                AppSessionHolder.ClearSecondarySession();
            }
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }

    private async Task LoadSaveBFromPathAsync(string filePath)
    {
        if (AppSessionHolder.HasPendingTrade || AppSessionHolder.IsBusyMutatingSession) return;
        var view = View;
        var host = Activity as MainActivity;
        AppSessionHolder.IsBusyMutatingSession = true;
        host?.SetLoadingOverlay(true, "Loading Save B...");
        try
        {
            var session = await Task.Run(() => SaveSession.OpenFromFile(filePath));
            if (IsAdded && view is not null && ReferenceEquals(View, view) && host?.IsDestroyed != true)
            {
                AppSessionHolder.SetSecondarySession(session);
                host?.CheckpointDraft();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Save B open failed ({ex.GetType().Name}).");
            if (Context is not null)
            {
                Toast.MakeText(Context, "Could not open Save B.", ToastLength.Long)?.Show();
            }
        }
        finally
        {
            AppSessionHolder.IsBusyMutatingSession = false;
            if (host?.IsDestroyed == false) host.SetLoadingOverlay(false);
        }
    }

    private async Task SaveBothAsync()
    {
        if (_isSavingBoth || Context is null || AppSessionHolder.IsBusyMutatingSession) return;
        var sessionA = AppSessionHolder.CurrentSession;
        var sessionB = AppSessionHolder.SecondarySession;
        var saveA = sessionA?.IsDirty == true;
        var saveB = sessionB?.IsDirty == true;
        if (!saveA && !saveB) return;
        if (sessionA?.HasDirectFilePath != true || sessionB?.HasDirectFilePath != true)
        {
            Toast.MakeText(Context, "Save Both requires two local save files.", ToastLength.Short)?.Show();
            return;
        }
        var host = Activity as MainActivity;
        if (host?.FilesDir?.AbsolutePath is not { } privateDirectory) return;

        if (sessionA.IsThreeDs || sessionB.IsThreeDs)
        {
            UiHelpers.ShowConfirmationDialog(
                Context,
                "Save both files?",
                "Close Azahar before updating a 3DS save. Verified backups will be created for both files.",
                "Save Both",
                "Cancel",
                () => _ = CommitSaveBothAsync(host, privateDirectory, sessionA, sessionB));
            return;
        }

        await CommitSaveBothAsync(host, privateDirectory, sessionA, sessionB);
    }

    private async Task CommitSaveBothAsync(
        MainActivity host,
        string privateDirectory,
        SaveSession sessionA,
        SaveSession sessionB)
    {
        if (_isSavingBoth || Context is null || AppSessionHolder.IsBusyMutatingSession) return;
        _isSavingBoth = true;
        AppSessionHolder.IsBusyMutatingSession = true;
        host.SetLoadingOverlay(true, "Saving both files...");
        try
        {
            await Task.Run(() => TradeSaveTransaction.Save(privateDirectory, sessionA, sessionB, AppSessionHolder.BackupService));
            sessionA.MarkClean();
            sessionB.MarkClean();
            AppSessionHolder.CompleteTradeSave();
            host.CheckpointDraft();
            if (IsAdded && Context is { } context)
                Toast.MakeText(context, "Both saves written with backups.", ToastLength.Long)?.Show();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Save Both failed ({ex.GetType().Name}).");
            if (IsAdded && Context is { } context)
                Toast.MakeText(context, "Save Both could not finish. Keep both saves and the backups, then retry.", ToastLength.Long)?.Show();
        }
        finally
        {
            _isSavingBoth = false;
            AppSessionHolder.IsBusyMutatingSession = false;
            if (!host.IsDestroyed) host.SetLoadingOverlay(false);
            if (View is not null) RefreshAll();
        }
    }

    private sealed class TradeSlotAdapter(Action<PokemonSlotRef> onSelected) : RecyclerView.Adapter
    {
        private SaveSession? _session;
        private int _boxIndex;
        private bool _partyMode;
        private PokemonSlotRef? _selected;

        public override int ItemCount => _session is null ? 0 : (_partyMode ? 6 : _session.BoxSlotCount);

        public void Update(SaveSession? session, int boxIndex, bool partyMode, PokemonSlotRef? selected)
        {
            _session = session;
            _boxIndex = boxIndex;
            _partyMode = partyMode;
            _selected = selected;
            NotifyDataSetChanged();
        }

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!
                .Inflate(Resource.Layout.item_box_slot, parent, false)!;
            return new TradeSlotViewHolder(view, onSelected);
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            if (holder is not TradeSlotViewHolder vh || _session is null) return;
            var slot = _partyMode ? PokemonSlotRef.Party(position) : PokemonSlotRef.Box(_boxIndex, position);
            var pkm = _session.GetSlot(slot);
            vh.Bind(slot, pkm, slot == _selected, _partyMode);
        }

        private sealed class TradeSlotViewHolder : RecyclerView.ViewHolder
        {
            private readonly ImageView _sprite;
            private readonly TextView _shiny;
            private readonly TextView _level;
            private PokemonSlotRef _slot;

            public TradeSlotViewHolder(View itemView, Action<PokemonSlotRef> onSelected) : base(itemView)
            {
                _sprite = itemView.FindViewById<ImageView>(Resource.Id.ivSlotSprite)!;
                _shiny = itemView.FindViewById<TextView>(Resource.Id.tvSlotShiny)!;
                _level = itemView.FindViewById<TextView>(Resource.Id.tvSlotLevel)!;

                itemView.Click += (_, _) => onSelected(_slot);
                itemView.FocusChange += (_, args) =>
                {
                    if (args.HasFocus) onSelected(_slot);
                };
            }

            public void Bind(PokemonSlotRef slot, PKM pkm, bool isSelected, bool partyMode)
            {
                _slot = slot;
                var ctx = ItemView.Context!;
                var heightPx = UiHelpers.DpToPx(ctx.Resources, partyMode ? 76f : 52f);
                var lp = ItemView.LayoutParameters;
                if (lp is not null && lp.Height != heightPx)
                {
                    lp.Height = heightPx;
                    ItemView.LayoutParameters = lp;
                }

                ItemView.SetBackgroundResource(isSelected
                    ? Resource.Drawable.bg_slot_selected
                    : Resource.Drawable.bg_slot_normal);

                if (pkm.Species == 0)
                {
                    SpriteCache.Bind(_sprite, null);
                    _shiny.Visibility = ViewStates.Gone;
                    _level.Text = string.Empty;
                }
                else
                {
                    SpriteCache.Bind(_sprite, SpritePaths.GetPokemonSprite(pkm));
                    _shiny.Visibility = pkm.IsShiny ? ViewStates.Visible : ViewStates.Gone;
                    _level.Text = pkm.IsEgg ? "Egg" : $"L{pkm.CurrentLevel}";
                }
            }
        }
    }
}
