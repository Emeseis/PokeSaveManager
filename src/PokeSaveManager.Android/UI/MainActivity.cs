using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.Core.Content;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Bag;
using PokeSaveManager.Android.UI.Bank;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Android.UI.LegalityReport;
using PokeSaveManager.Android.UI.PartyBox;
using PokeSaveManager.Android.UI.Saves;
using PokeSaveManager.Android.UI.Tools;
using PokeSaveManager.Android.UI.Trade;
using PokeSaveManager.Android.UI.Trainer;
using PokeSaveManager.Core.Batch;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trade;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;
using OperationCanceledException = System.OperationCanceledException;
using OnBackPressedCallback = AndroidX.Activity.OnBackPressedCallback;

namespace PokeSaveManager.Android.UI;

[Activity(
    Name = "com.rgds.pokesavemanager.MainActivity",
    Label = "@string/app_name",
    MainLauncher = true,
    Exported = true,
    ScreenOrientation = ScreenOrientation.Landscape,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.KeyboardHidden
        | ConfigChanges.Keyboard
        | ConfigChanges.Navigation)]
public sealed class MainActivity : AppCompatActivity
{
    private const string LogTag = "PokeSaveManager";
    private const int RequestOpenSafDocument = 1001;
    private const int RequestOpenSafDocumentSecondary = 1002;
    private const int RequestImportMysteryGift = 1003;
    private const int RequestExportSave = 1004;
    private const int MaxMysteryGiftImportBytes = 64 * 1024;
    private const int MaxSaveImportBytes = 2 * 1024 * 1024;
    private const int TabCount = 8;
    private const string KeyActiveTabIndex = "active_tab_index";

    private TextView? _tvGenBadge;
    private TextView? _tvDirtyIndicator;
    private TextView? _btnTabSaves;
    private TextView? _btnTabPartyBox;
    private TextView? _btnTabTrainer;
    private TextView? _btnTabBag;
    private TextView? _btnTabBank;
    private TextView? _btnTabTrade;
    private TextView? _btnTabLegality;
    private TextView? _btnTabTools;
    private TextView? _btnSave;

    private int _activeTabIndex;
    private bool _isSaving;
    private Fragment? _activeFragment;
    private AlertDialog? _exitDialog;
    private FrameLayout? _flLoadingOverlay;
    private TextView? _tvLoadingMessage;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly GamepadTrigger _leftTrigger = new();
    private readonly GamepadTrigger _rightTrigger = new();
    private CancellationTokenSource? _documentRead;
    private TaskCompletionSource<global::Android.Net.Uri?>? _exportResult;
    private bool _ready;

    public bool IsLoadingOverlayVisible => _flLoadingOverlay?.Visibility == ViewStates.Visible;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);
        OnBackPressedDispatcher.AddCallback(this, new ExitBackPressedCallback(HandleSystemBackPressed));

        _tvGenBadge = FindViewById<TextView>(Resource.Id.tvGenBadge);
        if (_tvGenBadge is { } badge)
        {
            badge.Click += (_, _) =>
            {
                if (AppSessionHolder.CurrentSession is not { } session) return;
                var builder = new AlertDialog.Builder(this);
                builder.SetTitle("Open Save");
                builder.SetMessage($"{session.GetShortSaveBadge()}\nOT: {session.SaveFile.OT} • {session.SaveFile.PlayTimeString}\n{session.FileName}\n{(session.IsDirty ? "Unsaved changes" : "No unsaved changes")}");
                builder.SetPositiveButton("Close", (_, _) => { });
                var dialog = builder.Create()!;
                UiHelpers.AttachGamepadDialogHandlers(dialog);
                dialog.Show();
            };
        }
        _tvDirtyIndicator = FindViewById<TextView>(Resource.Id.tvDirtyIndicator);
        _btnTabSaves = FindViewById<TextView>(Resource.Id.btnTabSaves);
        _btnTabPartyBox = FindViewById<TextView>(Resource.Id.btnTabPartyBox);
        _btnTabTrainer = FindViewById<TextView>(Resource.Id.btnTabTrainer);
        _btnTabBag = FindViewById<TextView>(Resource.Id.btnTabBag);
        _btnTabBank = FindViewById<TextView>(Resource.Id.btnTabBank);
        _btnTabTrade = FindViewById<TextView>(Resource.Id.btnTabTrade);
        _btnTabLegality = FindViewById<TextView>(Resource.Id.btnTabLegality);
        _btnTabTools = FindViewById<TextView>(Resource.Id.btnTabTools);
        _btnSave = FindViewById<TextView>(Resource.Id.btnSave);
        _flLoadingOverlay = FindViewById<FrameLayout>(Resource.Id.flLoadingOverlay);
        _tvLoadingMessage = FindViewById<TextView>(Resource.Id.tvLoadingMessage);

        if (_btnTabSaves is not null) _btnTabSaves.Click += (_, _) => ShowTab(0);
        if (_btnTabPartyBox is not null) _btnTabPartyBox.Click += (_, _) => ShowTab(1);
        if (_btnTabTrainer is not null) _btnTabTrainer.Click += (_, _) => ShowTab(2);
        if (_btnTabBag is not null) _btnTabBag.Click += (_, _) => ShowTab(3);
        if (_btnTabBank is not null) _btnTabBank.Click += (_, _) => ShowTab(4);
        if (_btnTabTrade is not null) _btnTabTrade.Click += (_, _) => ShowTab(5);
        if (_btnTabLegality is not null) _btnTabLegality.Click += (_, _) => ShowTab(6);
        if (_btnTabTools is not null) _btnTabTools.Click += (_, _) => ShowTab(7);
        if (_btnSave is not null) _btnSave.Click += (_, _) => _ = SaveCurrentSessionAsync();

        AppSessionHolder.SessionStateChanged += UpdateTopBar;
        UpdateTopBar();

        _ = InitializeAsync(savedInstanceState);
    }

    private static void VerifyTrimmedRelease()
    {
        var reflection = BatchEditorService.VerifyAdvancedReflectionSelfTest();
        var records = AppSessionHolder.RecordsService.GetAllRecords(new PKHeX.Core.SAV3E());
        var recordsReady = records.Count > 40 && records.Any(record => record.RawIndex == 5 && record.Name.Contains("Step", StringComparison.OrdinalIgnoreCase));
        if (reflection.Passed && recordsReady)
            Log.Info(LogTag, $"Trimmed release check passed | {reflection.Summary} | Emerald records={records.Count}");
        else
            Log.Error(LogTag, $"Trimmed release check failed | {reflection.Summary} | Emerald records={records.Count}, named steps={recordsReady}");
    }

    private async Task InitializeAsync(Bundle? savedInstanceState)
    {
        var restoredTab = savedInstanceState?.GetInt(KeyActiveTabIndex, 0);
        var privateDirectory = FilesDir?.AbsolutePath;
        SetLoadingOverlay(true, "Starting PokéSaveManager…");
        try
        {
            if (privateDirectory is null)
                throw new IOException("App storage is unavailable.");

            if (!AppSessionHolder.IsBusyMutatingSession)
            {
                await Task.Run(() => TradeSaveTransaction.Recover(privateDirectory));
            }
            var snapshot = await Task.Run(PkhexRuntimeInfo.EnsureInitialized, _lifetime.Token);
            if (!CanUpdateUi) return;
            try
            {
                var pending = await Task.Run(AppSessionHolder.BankService.RecoverPendingWithdrawals);
                if (pending > 0) Log.Warn(LogTag, $"Bank withdrawals awaiting recovery: {pending}");
                Log.Info(LogTag, $"Bank SQLite={PokeSaveManager.Core.Bank.PokemonBankService.GetNativeSqliteVersion()}");
            }
            catch (Exception ex)
            {
                Log.Error(LogTag, $"Bank startup check failed: {ex}");
            }
            if (!CanUpdateUi) return;
            if (Intent?.GetBooleanExtra("verify_trimmed_release", false) == true)
                await Task.Run(VerifyTrimmedRelease, _lifetime.Token);
            Log.Info(LogTag, $"Ready | PKHeX={snapshot.PkhexVersion} | Arch={snapshot.ProcessArchitecture} | ElapsedMs={snapshot.ElapsedMilliseconds}");
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Startup recovery failed ({ex.GetType().Name}).");
            if (CanUpdateUi)
                UiHelpers.ShowConfirmationDialog(this, "Startup could not finish",
                    "Check storage access and keep the original saves and backups. Reopen the app to retry.",
                    "Close App", "Cancel", Finish);
            return;
        }
        finally
        {
            if (CanUpdateUi) SetLoadingOverlay(false);
        }

        _ready = true;
        var recovered = false;
        try
        {
            if (privateDirectory is not null) recovered = SessionDraftStore.Restore(privateDirectory);
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Draft source could not be verified ({ex.GetType().Name}).");
            if (privateDirectory is not null)
            {
                try { SessionDraftStore.ArchiveFailedDraft(privateDirectory); }
                catch (Exception archiveError) { Log.Warn(LogTag, $"Could not archive the draft ({archiveError.GetType().Name})."); }
            }
            Toast.MakeText(this, "The previous draft could not be reopened. Its recovery file was kept.", ToastLength.Long)?.Show();
        }
        if (restoredTab is null)
        {
            ShowTab(AppSessionHolder.CurrentSession is null ? 0 : 1);
        }
        else
        {
            _activeTabIndex = Math.Clamp(restoredTab.Value, 0, TabCount - 1);
            _activeFragment = SupportFragmentManager.FindFragmentByTag($"tab_{_activeTabIndex}")
                ?? SupportFragmentManager.FindFragmentById(Resource.Id.fragmentContainer);
            UpdateTabAppearance();
            if (!IsTabAvailable(_activeTabIndex)) ShowTab(1);
            else if (_activeFragment is null) ShowTab(_activeTabIndex);
        }
        if (recovered && AppSessionHolder.ActiveEditor is not null)
            StartActivity(new Intent(this, typeof(PokemonEditorActivity)));
        else if (recovered)
            Toast.MakeText(this, "Unsaved changes were recovered.", ToastLength.Short)?.Show();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutInt(KeyActiveTabIndex, _activeTabIndex);
        base.OnSaveInstanceState(outState);
    }

    protected override void OnStop()
    {
        base.OnStop();
        _leftTrigger.Reset();
        _rightTrigger.Reset();
        if (_ready && !IsFinishing && !AppSessionHolder.IsBusyMutatingSession) CheckpointDraft();
    }

    internal void CheckpointDraft()
    {
        if (FilesDir?.AbsolutePath is not { } directory) return;
        try { SessionDraftStore.Capture(directory); }
        catch (Exception ex) { Log.Warn(LogTag, $"Draft checkpoint failed ({ex.GetType().Name})."); }
    }

    public override void OnTrimMemory(TrimMemory level)
    {
        base.OnTrimMemory(level);
        if (level is TrimMemory.RunningCritical or TrimMemory.Complete)
        {
            SpriteCache.Clear();
        }
    }

    protected override void OnDestroy()
    {
        _lifetime.Cancel();
        _exportResult?.TrySetResult(null);
        _exitDialog?.Dismiss();
        _exitDialog = null;
        AppSessionHolder.SessionStateChanged -= UpdateTopBar;
        base.OnDestroy();
    }

    private bool CanUpdateUi => !_lifetime.IsCancellationRequested && !IsFinishing && !IsDestroyed;

    private static bool IsTabAvailable(int index) => (uint)index < TabCount &&
        (AppSessionHolder.CurrentSession?.IsThreeDs != true || index is 0 or 1 or 6);

    private void StepTab(int delta)
    {
        var next = _activeTabIndex;
        do next = (next + delta + TabCount) % TabCount;
        while (!IsTabAvailable(next));
        ShowTab(next);
    }

    public void ShowTab(int index)
    {
        if (!_ready || !CanUpdateUi || SupportFragmentManager.IsStateSaved) return;
        if (!IsTabAvailable(index)) return;
        _activeTabIndex = index;
        UpdateTabAppearance();

        var tag = $"tab_{_activeTabIndex}";
        var tx = SupportFragmentManager.BeginTransaction();

        if (_activeFragment is not null)
        {
            tx.Hide(_activeFragment);
            tx.SetMaxLifecycle(_activeFragment, AndroidX.Lifecycle.Lifecycle.State.Started!);
        }

        var target = SupportFragmentManager.FindFragmentByTag(tag);
        if (target is null)
        {
            target = _activeTabIndex switch
            {
                0 => new SavesFragment(),
                1 => new PartyBoxFragment(),
                2 => new TrainerFragment(),
                3 => new BagFragment(),
                4 => new BankFragment(),
                5 => new TradeFragment(),
                6 => new LegalityReportFragment(),
                _ => new ToolsFragment(),
            };
            tx.Add(Resource.Id.fragmentContainer, target, tag);
        }
        else
        {
            tx.Show(target);
        }

        tx.SetMaxLifecycle(target, AndroidX.Lifecycle.Lifecycle.State.Resumed!);
        _activeFragment = target;
        tx.CommitNow();
        var view = target.View;
        if (target is not PartyBoxFragment)
            view?.Post(() =>
            {
                if (ReferenceEquals(_activeFragment, target) && CanUpdateUi && CurrentFocus?.IsShown != true)
                    view?.RequestFocus();
            });
    }

    public void NavigateToBankEntry(long entryId)
    {
        AppSessionHolder.PendingBankFocusEntryId = entryId;
        ShowTab(4);
        if (_activeFragment is BankFragment bankFragment)
        {
            bankFragment.FocusPendingEntryIfAny();
        }
    }

    public void NavigateToSlot(PokemonSlotRef slot)
    {
        AppSessionHolder.SelectedSlot = slot;
        if (slot.IsBox)
        {
            AppSessionHolder.CurrentBoxIndex = slot.BoxIndex;
        }
        ShowTab(1);
    }

    public void OpenSafFilePicker()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivityForResult(intent, RequestOpenSafDocument);
    }

    public void OpenSecondarySafFilePicker()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivityForResult(intent, RequestOpenSafDocumentSecondary);
    }

    public void OpenMysteryGiftFilePicker()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivityForResult(intent, RequestImportMysteryGift);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == RequestExportSave)
        {
            _exportResult?.TrySetResult(resultCode == Result.Ok ? data?.Data : null);
            return;
        }

        if (resultCode == Result.Ok && data?.Data is { } uri)
        {
            if (requestCode == RequestOpenSafDocument)
            {
                _ = OpenFromSafUriAsync(uri, isSecondary: false);
            }
            else if (requestCode == RequestOpenSafDocumentSecondary)
            {
                _ = OpenFromSafUriAsync(uri, isSecondary: true);
            }
            else if (requestCode == RequestImportMysteryGift)
            {
                _ = ReadMysteryGiftFromSafUriAsync(uri);
            }
        }
    }

    private async Task ReadMysteryGiftFromSafUriAsync(global::Android.Net.Uri uri)
    {
        try
        {
            var (bytes, fileName) = await ReadDocumentAsync(uri, MaxMysteryGiftImportBytes, "gift.bin", _lifetime.Token);
            if (CanUpdateUi && SupportFragmentManager.FindFragmentByTag("tab_7") is ToolsFragment tools)
                tools.DeliverMysteryGift(bytes, fileName);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Mystery Gift import failed ({ex.GetType().Name}).");
            if (CanUpdateUi) Toast.MakeText(this, "Could not read the selected Gen 3–5 Mystery Gift file.", ToastLength.Long)?.Show();
        }
    }

    public void SetLoadingOverlay(bool visible, string? message = null)
    {
        if (_tvLoadingMessage is not null && !string.IsNullOrWhiteSpace(message))
        {
            _tvLoadingMessage.Text = message;
        }

        if (_flLoadingOverlay is not null)
        {
            _flLoadingOverlay.Visibility = visible ? ViewStates.Visible : ViewStates.Gone;
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        // Nano and dialogs can take input without stopping this Activity.
        if (!hasFocus)
        {
            _leftTrigger.Reset();
            _rightTrigger.Reset();
            return;
        }
        if (_activeFragment is PartyBoxFragment partyBox && !partyBox.IsHidden)
        {
            partyBox.OnHostWindowFocusGained();
        }
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode is Keycode.ButtonL2 or Keycode.ButtonR2)
        {
            if (e?.RepeatCount > 0) return true;
            var left = keyCode == Keycode.ButtonL2;
            if ((left ? _leftTrigger : _rightTrigger).UpdateKey(true) && !IsLoadingOverlayVisible)
                StepTab(left ? -1 : 1);
            return true;
        }

        if (IsLoadingOverlayVisible)
        {
            if (GamepadInputHelper.IsCancel(keyCode)) _documentRead?.Cancel();
            return true;
        }

        if (e?.RepeatCount > 0 && GamepadInputHelper.IsDiscreteAction(keyCode)) return true;

        if (_activeFragment is IGamepadKeyHandler handler && handler.HandleGamepadKey(keyCode))
        {
            return true;
        }

        if (GamepadInputHelper.IsCancel(keyCode))
        {
            RequestExitConfirmation();
            return true;
        }

        if (GamepadInputHelper.IsTabPrev(keyCode) ||
            (_activeTabIndex is 0 or 2 or 6 or 7 && GamepadInputHelper.IsBoxPrev(keyCode)))
        {
            StepTab(-1);
            return true;
        }

        if (GamepadInputHelper.IsTabNext(keyCode) ||
            (_activeTabIndex is 0 or 2 or 6 or 7 && GamepadInputHelper.IsBoxNext(keyCode)))
        {
            StepTab(1);
            return true;
        }

        if (keyCode == Keycode.ButtonStart && AppSessionHolder.CurrentSession?.IsDirty == true)
        {
            _ = SaveCurrentSessionAsync();
            return true;
        }

        if (keyCode == Keycode.ButtonA && CurrentFocus is { Clickable: true } focusedView)
        {
            focusedView.PerformClick();
            return true;
        }

        return base.OnKeyDown(keyCode, e);
    }

    public override bool OnKeyUp(Keycode keyCode, KeyEvent? e)
    {
        if (keyCode is not (Keycode.ButtonL2 or Keycode.ButtonR2)) return base.OnKeyUp(keyCode, e);
        (keyCode == Keycode.ButtonL2 ? _leftTrigger : _rightTrigger).UpdateKey(false);
        return true;
    }

    public override bool OnGenericMotionEvent(MotionEvent? e)
    {
        if (e?.Action != MotionEventActions.Move || (e.Source & InputSourceType.Joystick) != InputSourceType.Joystick)
            return base.OnGenericMotionEvent(e);

        // Leave HAT navigation to Android's focused window (including dialogs).
        var left = _leftTrigger.UpdateAxis(Math.Max(e.GetAxisValue(Axis.Brake), e.GetAxisValue(Axis.Ltrigger)));
        var right = _rightTrigger.UpdateAxis(Math.Max(e.GetAxisValue(Axis.Gas), e.GetAxisValue(Axis.Rtrigger)));
        if (left == right || IsLoadingOverlayVisible) return base.OnGenericMotionEvent(e);
        StepTab(left ? -1 : 1);
        return true;
    }

    private void HandleSystemBackPressed()
    {
        if (IsLoadingOverlayVisible)
        {
            _documentRead?.Cancel();
            return;
        }

        if (_activeFragment is IGamepadKeyHandler handler && handler.HandleGamepadKey(Keycode.Back))
        {
            return;
        }

        RequestExitConfirmation();
    }

    private void RequestExitConfirmation()
    {
        if (_exitDialog is { IsShowing: true } || IsFinishing || IsDestroyed)
        {
            return;
        }
        if (AppSessionHolder.IsBusyMutatingSession)
        {
            Toast.MakeText(this, "Wait for the current operation to finish.", ToastLength.Short)?.Show();
            return;
        }

        var hasUnsaved = AppSessionHolder.CurrentSession?.IsDirty == true
            || AppSessionHolder.SecondarySession?.IsDirty == true;
        var title = hasUnsaved ? "Exit without saving?" : "Close PokéSaveManager?";
        var message = hasUnsaved
            ? "There are unsaved changes in the open save. Do you really want to close PokéSaveManager?"
            : "Do you really want to exit the app?";

        var builder = UiHelpers.ShowConfirmationDialog(
            this,
            title,
            message,
            "Exit",
            "Cancel",
            () =>
            {
                if (AppSessionHolder.IsBusyMutatingSession) return;
                AppSessionHolder.DiscardOpenSessions();
                if (FilesDir?.AbsolutePath is { } directory)
                {
                    try { SessionDraftStore.Discard(directory); }
                    catch (Exception ex) { Log.Warn(LogTag, $"Could not clear the draft ({ex.GetType().Name})."); }
                }
                Finish();
            });
        _exitDialog = builder;
    }

    private sealed class ExitBackPressedCallback(Action onBack) : OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed() => onBack();
    }

    private void UpdateTopBar()
    {
        var session = AppSessionHolder.CurrentSession;
        foreach (var tab in new[] { _btnTabTrainer, _btnTabBag, _btnTabBank, _btnTabTrade, _btnTabTools })
        {
            if (tab is null) continue;
            tab.Enabled = session?.IsThreeDs != true;
            tab.Alpha = tab.Enabled ? 1f : 0.4f;
        }
        var hasSession = session is not null;
        var isDirty = session?.IsDirty ?? false;

        if (_tvGenBadge is not null)
        {
            _tvGenBadge.Text = session?.GetShortSaveBadge() ?? "No save";
            _tvGenBadge.Clickable = hasSession;
            _tvGenBadge.Focusable = hasSession;
        }

        if (_tvDirtyIndicator is not null)
        {
            _tvDirtyIndicator.Visibility = isDirty ? ViewStates.Visible : ViewStates.Gone;
        }

        if (_btnSave is not null)
        {
            var canSave = hasSession && isDirty && !_isSaving;
            _btnSave.Enabled = canSave;
            _btnSave.Alpha = canSave ? 1f : 0.45f;
            var colorId = canSave ? Resource.Color.accent_focus : Resource.Color.text_muted;
            _btnSave.SetTextColor(new Color(ContextCompat.GetColor(this, colorId)));
        }
    }

    private void UpdateTabAppearance()
    {
        SetTabVisual(_btnTabSaves, _activeTabIndex == 0);
        SetTabVisual(_btnTabPartyBox, _activeTabIndex == 1);
        SetTabVisual(_btnTabTrainer, _activeTabIndex == 2);
        SetTabVisual(_btnTabBag, _activeTabIndex == 3);
        SetTabVisual(_btnTabBank, _activeTabIndex == 4);
        SetTabVisual(_btnTabTrade, _activeTabIndex == 5);
        SetTabVisual(_btnTabLegality, _activeTabIndex == 6);
        SetTabVisual(_btnTabTools, _activeTabIndex == 7);
    }

    private void SetTabVisual(TextView? tab, bool isActive)
    {
        if (tab is null)
        {
            return;
        }

        tab.SetBackgroundResource(isActive
            ? Resource.Drawable.bg_tab_active
            : Resource.Drawable.bg_tab_inactive);
        var colorId = isActive ? Resource.Color.accent_focus : Resource.Color.text_secondary;
        tab.SetTextColor(new Color(ContextCompat.GetColor(this, colorId)));
    }

    private async Task OpenFromSafUriAsync(global::Android.Net.Uri uri, bool isSecondary)
    {
        if (!CanUpdateUi || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade || _documentRead is not null) return;
        using var read = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _documentRead = read;
        var original = isSecondary ? AppSessionHolder.SecondarySession : AppSessionHolder.CurrentSession;
        var revision = original?.Revision;
        SetLoadingOverlay(true, isSecondary ? "Loading Save B..." : "Loading save...");
        try
        {
            var (bytes, fileName) = await ReadDocumentAsync(uri, MaxSaveImportBytes, "save.sav", read.Token);
            var session = await Task.Run(() => SaveSession.OpenFromBytes(bytes, fileName), read.Token);
            if (isSecondary && session.IsThreeDs)
                throw new InvalidDataException("3DS trades are not supported.");
            if (!CanUpdateUi || read.IsCancellationRequested || original?.Revision != revision ||
                !ReferenceEquals(original, isSecondary ? AppSessionHolder.SecondarySession : AppSessionHolder.CurrentSession))
                return;

            void ApplySession()
            {
                try
                {
                    ContentResolver?.TakePersistableUriPermission(
                        uri,
                        ActivityFlags.GrantReadUriPermission);
                }
                catch
                {
                    // Non-persistable SAF providers are still readable for the current session.
                }

                if (isSecondary)
                    AppSessionHolder.SetSecondarySession(session, uri);
                else
                {
                    AppSessionHolder.SetSession(session, uri);
                    ShowTab(1);
                }
                CheckpointDraft();
            }

            if (isSecondary) ApplySession();
            else ConfirmSessionReplacement(ApplySession);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"SAF save open failed ({ex.GetType().Name}).");
            if (CanUpdateUi) Toast.MakeText(this, isSecondary ? "Trade requires a Gen 1–5 save." : "Unsupported or damaged save.", ToastLength.Long)?.Show();
        }
        finally
        {
            _documentRead = null;
            if (CanUpdateUi) SetLoadingOverlay(false);
        }
    }

    public void ConfirmSessionReplacement(Action open)
    {
        if (AppSessionHolder.HasPendingTrade || AppSessionHolder.IsBusyMutatingSession)
        {
            Toast.MakeText(this, "Finish the current save operation or use Save Both in Trade.", ToastLength.Short)?.Show();
            return;
        }
        var session = AppSessionHolder.CurrentSession;
        if (session is not { IsDirty: true })
        {
            open();
            return;
        }

        var revision = session.Revision;
        var builder = new AlertDialog.Builder(this);
        builder.SetTitle("Unsaved Changes");
        builder.SetMessage("Save your changes before opening a different save?");
        builder.SetPositiveButton("Save", (_, _) => _ = SaveBeforeOpenAsync(session, revision, open));
        builder.SetNeutralButton("Discard", (_, _) =>
        {
            if (CanUpdateUi && ReferenceEquals(session, AppSessionHolder.CurrentSession) && session.Revision == revision)
                open();
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (builder.Create() is not { } dialog) return;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        dialog.GetButton((int)DialogButtonType.Negative)?.RequestFocus();
    }

    private async Task SaveBeforeOpenAsync(SaveSession session, int revision, Action open)
    {
        if (ReferenceEquals(session, AppSessionHolder.CurrentSession) && session.Revision == revision &&
            await SaveCurrentSessionAsync() && CanUpdateUi &&
            ReferenceEquals(session, AppSessionHolder.CurrentSession) && !session.IsDirty)
            open();
    }

    private async Task<bool> SaveCurrentSessionAsync()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || !session.IsDirty || _isSaving)
        {
            return false;
        }

        if (AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade)
        {
            Toast.MakeText(this, "Finish the current operation or use Save Both in Trade.", ToastLength.Short)?.Show();
            return false;
        }

        if (session.IsThreeDs && session.HasDirectFilePath)
        {
            var decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var dialog = UiHelpers.ShowConfirmationDialog(this, "Save 3DS changes?",
                $"Close Azahar first. Replace {session.GetShortSaveBadge()} ({session.FileName}) after creating a backup?",
                "Save", "Cancel", () => decision.TrySetResult(true));
            if (dialog is null) return false;
            dialog.DismissEvent += (_, _) => decision.TrySetResult(false);
            if (!await decision.Task || !CanUpdateUi || !ReferenceEquals(session, AppSessionHolder.CurrentSession) ||
                _isSaving || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade) return false;
        }

        _isSaving = true;
        AppSessionHolder.IsBusyMutatingSession = true;
        UpdateTopBar();
        SetLoadingOverlay(true, "Saving save...");

        try
        {
            if (session.HasDirectFilePath)
            {
                var writeResult = await Task.Run(() => session.Save(AppSessionHolder.BackupService));
                CheckpointDraft();
                AppSessionHolder.NotifySessionStateChanged();
                var bakName = writeResult.BackupFilePath is not null
                    ? System.IO.Path.GetFileName(writeResult.BackupFilePath)
                    : "none";
                Log.Info(LogTag, "Save written and verified.");
                if (CanUpdateUi) Toast.MakeText(this, $"Saved. Backup: {bakName}", ToastLength.Long)?.Show();
                return true;
            }
            else if (AppSessionHolder.CurrentSafUri is { } safUri)
            {
                return await ExportSafCopyAsync(session, safUri);
            }
            return false;
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Save failed ({ex.GetType().Name}).");
            if (CanUpdateUi) Toast.MakeText(this, "Save failed. Your changes are still open.", ToastLength.Long)?.Show();
            return false;
        }
        finally
        {
            _isSaving = false;
            AppSessionHolder.IsBusyMutatingSession = false;
            if (CanUpdateUi)
            {
                SetLoadingOverlay(false);
                UpdateTopBar();
            }
        }
    }

    private async Task<bool> ExportSafCopyAsync(SaveSession session, global::Android.Net.Uri source)
    {
        if (FilesDir?.AbsolutePath is { } directory)
            SessionDraftStore.Capture(directory);
        var intent = new Intent(Intent.ActionCreateDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/octet-stream");
        intent.PutExtra(Intent.ExtraTitle, $"{System.IO.Path.GetFileNameWithoutExtension(session.FileName)}-edited{System.IO.Path.GetExtension(session.FileName)}");
        var result = new TaskCompletionSource<global::Android.Net.Uri?>(TaskCreationOptions.RunContinuationsAsynchronously);
        _exportResult = result;
        global::Android.Net.Uri? destination;
        try
        {
            StartActivityForResult(intent, RequestExportSave);
            destination = await result.Task;
        }
        finally
        {
            _exportResult = null;
        }
        if (destination is null || !CanUpdateUi) return false;
        if (source.Equals(destination)) throw new IOException("Choose a new document.");

        var token = _lifetime.Token;
        var resolver = ContentResolver ?? throw new IOException("Storage provider is unavailable.");
        var revision = session.Revision;
        await Task.Run(async () =>
        {
            using (var existing = resolver.OpenInputStream(destination) ?? throw new IOException("Could not verify the destination."))
            {
                if (existing.ReadByte() != -1) throw new IOException("Choose an empty document.");
            }
            var bytes = session.SerializeForExport();
            using (var output = resolver.OpenOutputStream(destination, "wt") ?? throw new IOException("Could not open the new document."))
            {
                await output.WriteAsync(bytes, token);
                await output.FlushAsync(token);
            }
            using var verify = resolver.OpenInputStream(destination) ?? throw new IOException("Could not verify the exported save.");
            var exported = await ReadBoundedAsync(verify, MaxSaveImportBytes, token);
            if (!bytes.AsSpan().SequenceEqual(exported)) throw new IOException("The exported save could not be verified.");
        }, token);

        if (revision != session.Revision) return false;
        session.MarkClean();
        CheckpointDraft();
        AppSessionHolder.NotifySessionStateChanged();
        if (CanUpdateUi) Toast.MakeText(this, "Saved to a new copy.", ToastLength.Long)?.Show();
        return true;
    }

    private Task<(byte[] Bytes, string Name)> ReadDocumentAsync(global::Android.Net.Uri uri, int limit, string fallback, CancellationToken token) =>
        Task.Run(async () =>
        {
            var name = ResolveDisplayName(uri) ?? fallback;
            using var input = ContentResolver?.OpenInputStream(uri) ?? throw new IOException("Could not open the selected file.");
            return (await ReadBoundedAsync(input, limit, token), name);
        }, token);

    private static async Task<byte[]> ReadBoundedAsync(Stream input, int limit, CancellationToken token)
    {
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await input.ReadAsync(buffer.AsMemory(), token)) > 0)
        {
            if (output.Length + read > limit) throw new InvalidDataException("The selected file is too large.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }

    private string? ResolveDisplayName(global::Android.Net.Uri uri)
    {
        try
        {
            using var cursor = ContentResolver?.Query(uri, [IOpenableColumns.DisplayName], null, null, null);
            if (cursor is not null && cursor.MoveToFirst())
            {
                var index = cursor.GetColumnIndex(IOpenableColumns.DisplayName);
                if (index >= 0)
                {
                    return cursor.GetString(index);
                }
            }
        }
        catch
        {
            // Ignore metadata query failures.
        }

        return uri.LastPathSegment;
    }
}
