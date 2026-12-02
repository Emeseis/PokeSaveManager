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
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.LegalityReport;
using PokeSaveManager.Android.UI.PartyBox;
using PokeSaveManager.Android.UI.Saves;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;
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
    private const string KeyActiveTabIndex = "active_tab_index";

    private TextView? _tvGenBadge;
    private TextView? _tvDirtyIndicator;
    private TextView? _btnTabSaves;
    private TextView? _btnTabPartyBox;
    private TextView? _btnTabLegality;
    private TextView? _btnSave;

    private int _activeTabIndex;
    private bool _isSaving;
    private Fragment? _activeFragment;
    private AlertDialog? _exitDialog;
    private FrameLayout? _flLoadingOverlay;
    private TextView? _tvLoadingMessage;

    public bool IsLoadingOverlayVisible => _flLoadingOverlay?.Visibility == ViewStates.Visible;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.activity_main);
        OnBackPressedDispatcher.AddCallback(this, new ExitBackPressedCallback(RequestExitConfirmation));

        var snapshot = PkhexRuntimeInfo.EnsureInitialized();
        Log.Info(
            LogTag,
            $"Ready v0.1.0 | PKHeX={snapshot.PkhexVersion} | Arch={snapshot.ProcessArchitecture} | ElapsedMs={snapshot.ElapsedMilliseconds}");

        _tvGenBadge = FindViewById<TextView>(Resource.Id.tvGenBadge);
        _tvDirtyIndicator = FindViewById<TextView>(Resource.Id.tvDirtyIndicator);
        _btnTabSaves = FindViewById<TextView>(Resource.Id.btnTabSaves);
        _btnTabPartyBox = FindViewById<TextView>(Resource.Id.btnTabPartyBox);
        _btnTabLegality = FindViewById<TextView>(Resource.Id.btnTabLegality);
        _btnSave = FindViewById<TextView>(Resource.Id.btnSave);
        _flLoadingOverlay = FindViewById<FrameLayout>(Resource.Id.flLoadingOverlay);
        _tvLoadingMessage = FindViewById<TextView>(Resource.Id.tvLoadingMessage);

        if (_btnTabSaves is not null) _btnTabSaves.Click += (_, _) => ShowTab(0);
        if (_btnTabPartyBox is not null) _btnTabPartyBox.Click += (_, _) => ShowTab(1);
        if (_btnTabLegality is not null) _btnTabLegality.Click += (_, _) => ShowTab(2);
        if (_btnSave is not null) _btnSave.Click += (_, _) => _ = SaveCurrentSessionAsync();

        AppSessionHolder.SessionStateChanged += UpdateTopBar;
        UpdateTopBar();

        if (savedInstanceState is null)
        {
            ShowTab(AppSessionHolder.CurrentSession is null ? 0 : 1);
        }
        else
        {
            _activeTabIndex = Math.Clamp(savedInstanceState.GetInt(KeyActiveTabIndex, 0), 0, 2);
            _activeFragment = SupportFragmentManager.FindFragmentByTag($"tab_{_activeTabIndex}")
                ?? SupportFragmentManager.FindFragmentById(Resource.Id.fragmentContainer);
            UpdateTabAppearance();
        }
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutInt(KeyActiveTabIndex, _activeTabIndex);
        base.OnSaveInstanceState(outState);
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
        _exitDialog?.Dismiss();
        _exitDialog = null;
        AppSessionHolder.SessionStateChanged -= UpdateTopBar;
        base.OnDestroy();
    }

    public void ShowTab(int index)
    {
        _activeTabIndex = Math.Clamp(index, 0, 2);
        UpdateTabAppearance();

        var tag = $"tab_{_activeTabIndex}";
        var tx = SupportFragmentManager.BeginTransaction();

        if (_activeFragment is not null)
        {
            tx.Hide(_activeFragment);
        }

        var target = SupportFragmentManager.FindFragmentByTag(tag);
        if (target is null)
        {
            target = _activeTabIndex switch
            {
                0 => new SavesFragment(),
                1 => new PartyBoxFragment(),
                _ => new LegalityReportFragment(),
            };
            tx.Add(Resource.Id.fragmentContainer, target, tag);
        }
        else
        {
            tx.Show(target);
        }

        _activeFragment = target;
        tx.CommitNowAllowingStateLoss();
    }

    public void OpenSafFilePicker()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
        StartActivityForResult(intent, RequestOpenSafDocument);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == RequestOpenSafDocument && resultCode == Result.Ok && data?.Data is { } uri)
        {
            _ = OpenFromSafUriAsync(uri);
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
        if (hasFocus && _activeFragment is PartyBoxFragment partyBox && !partyBox.IsHidden)
        {
            partyBox.OnHostWindowFocusGained();
        }
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (IsLoadingOverlayVisible)
        {
            return true;
        }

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
            (_activeTabIndex != 1 && GamepadInputHelper.IsBoxPrev(keyCode)))
        {
            ShowTab((_activeTabIndex + 2) % 3);
            return true;
        }

        if (GamepadInputHelper.IsTabNext(keyCode) ||
            (_activeTabIndex != 1 && GamepadInputHelper.IsBoxNext(keyCode)))
        {
            ShowTab((_activeTabIndex + 1) % 3);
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

    private void RequestExitConfirmation()
    {
        if (_exitDialog is { IsShowing: true } || IsFinishing || IsDestroyed)
        {
            return;
        }

        var hasUnsaved = AppSessionHolder.CurrentSession?.IsDirty == true;
        var title = hasUnsaved ? "Sair sem salvar?" : "Fechar PokéSaveManager?";
        var message = hasUnsaved
            ? "Há alterações não salvas no save aberto. Deseja realmente fechar o PokéSaveManager?"
            : "Deseja realmente sair do aplicativo?";

        var builder = UiHelpers.ShowConfirmationDialog(
            this,
            title,
            message,
            "Sair",
            "Cancelar",
            Finish);
        _exitDialog = builder;
    }

    private sealed class ExitBackPressedCallback(Action onBack) : OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed() => onBack();
    }

    private void UpdateTopBar()
    {
        var session = AppSessionHolder.CurrentSession;
        var hasSession = session is not null;
        var isDirty = session?.IsDirty ?? false;

        if (_tvGenBadge is not null)
        {
            _tvGenBadge.Text = session?.GetShortSaveBadge() ?? "Sem save";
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
        SetTabVisual(_btnTabLegality, _activeTabIndex == 2);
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

    private async Task OpenFromSafUriAsync(global::Android.Net.Uri uri)
    {
        SetLoadingOverlay(true, "Carregando save...");
        try
        {
            try
            {
                ContentResolver?.TakePersistableUriPermission(
                    uri,
                    ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
            }
            catch
            {
                // Non-persistable SAF providers are still readable for the current session.
            }

            var fileName = ResolveDisplayName(uri) ?? "save.sav";
            byte[] bytes;
            using (var input = ContentResolver?.OpenInputStream(uri))
            {
                if (input is null)
                {
                    Toast.MakeText(this, "Não foi possível ler o arquivo selecionado.", ToastLength.Long)?.Show();
                    return;
                }

                using var ms = new MemoryStream();
                await input.CopyToAsync(ms);
                bytes = ms.ToArray();
            }

            var session = await Task.Run(() =>
            {
                var opened = SaveSession.OpenFromBytes(bytes, fileName);
                opened.ApplyParseSettings();
                var firstPkm = opened.GetPartySlot(0);
                if (firstPkm.Species > 0)
                {
                    _ = new LegalityAnalysis(firstPkm);
                }

                return opened;
            });
            AppSessionHolder.SetSession(session, uri);
            ShowTab(1);
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Erro ao abrir via SAF: {ex}");
            Toast.MakeText(this, $"Erro ao abrir save: {ex.Message}", ToastLength.Long)?.Show();
        }
        finally
        {
            SetLoadingOverlay(false);
        }
    }

    private async Task SaveCurrentSessionAsync()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || !session.IsDirty || _isSaving)
        {
            return;
        }

        if (AppSessionHolder.IsBusyMutatingSession)
        {
            Toast.MakeText(this, "Aguarde ou cancele a operação em andamento antes de salvar.", ToastLength.Short)?.Show();
            return;
        }

        _isSaving = true;
        AppSessionHolder.IsBusyMutatingSession = true;
        UpdateTopBar();
        SetLoadingOverlay(true, "Salvando save...");

        try
        {
            if (session.HasDirectFilePath)
            {
                var writeResult = await Task.Run(() => session.Save(AppSessionHolder.BackupService));
                AppSessionHolder.NotifySessionStateChanged();
                var bakName = writeResult.BackupFilePath is not null
                    ? System.IO.Path.GetFileName(writeResult.BackupFilePath)
                    : "nenhum";
                Log.Info(LogTag, $"Save gravado: {writeResult.TargetFilePath} | Backup={writeResult.BackupFilePath}");
                Toast.MakeText(this, $"Salvo com sucesso! Backup: {bakName}", ToastLength.Long)?.Show();
            }
            else if (AppSessionHolder.CurrentSafUri is { } safUri)
            {
                var backupName = await TryBackupSafSourceAsync(safUri, session.FileName);
                var bytes = await Task.Run(() => session.SerializeForExport());
                using var output = ContentResolver?.OpenOutputStream(safUri, "wt");
                if (output is null)
                {
                    throw new IOException("Não foi possível abrir o destino SAF para gravação.");
                }

                await output.WriteAsync(bytes);
                await output.FlushAsync();
                session.MarkClean();
                AppSessionHolder.NotifySessionStateChanged();
                var msg = backupName is not null
                    ? $"Salvo no arquivo SAF! Backup: {backupName}"
                    : "Salvo no arquivo SAF com sucesso!";
                Toast.MakeText(this, msg, ToastLength.Long)?.Show();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Erro ao salvar: {ex}");
            Toast.MakeText(this, $"Erro ao salvar: {ex.Message}", ToastLength.Long)?.Show();
        }
        finally
        {
            _isSaving = false;
            AppSessionHolder.IsBusyMutatingSession = false;
            SetLoadingOverlay(false);
            UpdateTopBar();
        }
    }

    private async Task<string?> TryBackupSafSourceAsync(global::Android.Net.Uri safUri, string fileName)
    {
        try
        {
            byte[] existingBytes;
            using (var input = ContentResolver?.OpenInputStream(safUri))
            {
                if (input is null)
                {
                    return null;
                }

                using var ms = new MemoryStream();
                await input.CopyToAsync(ms);
                existingBytes = ms.ToArray();
            }

            if (existingBytes.Length == 0)
            {
                return null;
            }

            var entry = await Task.Run(() => AppSessionHolder.BackupService.CreateBackupFromBytes(fileName, existingBytes));
            return entry.BackupFileName;
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Backup prévio de SAF ignorado: {ex.Message}");
            return null;
        }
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
