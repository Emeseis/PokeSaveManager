using Android.Content;
using Android.OS;
using Android.Provider;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Saves;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Saves;

public sealed class SavesFragment : Fragment
{
    private const string LogTag = "PokeSaveManager";

    private LinearLayout? _llPermissionBanner;
    private TextView? _btnGrantStorage;
    private TextView? _tvSavesHeader;
    private RecyclerView? _rvSaves;
    private TextView? _tvEmptySaves;
    private TextView? _btnRefreshSaves;
    private TextView? _btnOpenSaf;
    private TextView? _btnManageBackups;

    private SavesAdapter? _adapter;
    private bool _isLoading;
    private bool _isOpeningSave;
    private CancellationTokenSource? _discoverCts;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_saves, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _llPermissionBanner = view.FindViewById<LinearLayout>(Resource.Id.llPermissionBanner);
        _btnGrantStorage = view.FindViewById<TextView>(Resource.Id.btnGrantStorage);
        _tvSavesHeader = view.FindViewById<TextView>(Resource.Id.tvSavesHeader);
        _rvSaves = view.FindViewById<RecyclerView>(Resource.Id.rvSaves);
        _tvEmptySaves = view.FindViewById<TextView>(Resource.Id.tvEmptySaves);
        _btnRefreshSaves = view.FindViewById<TextView>(Resource.Id.btnRefreshSaves);
        _btnOpenSaf = view.FindViewById<TextView>(Resource.Id.btnOpenSaf);
        _btnManageBackups = view.FindViewById<TextView>(Resource.Id.btnManageBackups);

        _adapter = new SavesAdapter(OnSaveSelected);
        if (_rvSaves is not null && Context is not null)
        {
            _rvSaves.SetLayoutManager(new LinearLayoutManager(Context));
            _rvSaves.SetAdapter(_adapter);
        }

        if (_btnGrantStorage is not null)
        {
            _btnGrantStorage.Click += (_, _) => OpenStoragePermissionSettings();
        }

        if (_btnRefreshSaves is not null)
        {
            _btnRefreshSaves.Click += (_, _) => _ = LoadSavesAsync();
        }

        if (_btnOpenSaf is not null)
        {
            _btnOpenSaf.Click += (_, _) => (Activity as MainActivity)?.OpenSafFilePicker();
        }

        if (_btnManageBackups is not null)
        {
            _btnManageBackups.Click += (_, _) => _ = ShowBackupsDialogAsync();
        }
    }

    public override void OnResume()
    {
        base.OnResume();
        if (!IsHidden)
        {
            UpdatePermissionBanner();
            _ = LoadSavesAsync();
        }
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            UpdatePermissionBanner();
            _ = LoadSavesAsync();
        }
    }

    public override void OnDestroyView()
    {
        CancelDiscovery();
        base.OnDestroyView();
    }

    private void CancelDiscovery()
    {
        try
        {
            _discoverCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignore already-disposed CTS.
        }
    }

    private void UpdatePermissionBanner()
    {
        if (_llPermissionBanner is null)
        {
            return;
        }

        var missingStoragePermission = OperatingSystem.IsAndroidVersionAtLeast(30)
            && !global::Android.OS.Environment.IsExternalStorageManager;
        _llPermissionBanner.Visibility = missingStoragePermission ? ViewStates.Visible : ViewStates.Gone;
    }

    private void OpenStoragePermissionSettings()
    {
        if (Context is null || !OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            return;
        }

        try
        {
            var intent = new Intent(Settings.ActionManageAppAllFilesAccessPermission);
            intent.SetData(global::Android.Net.Uri.Parse($"package:{Context.PackageName}"));
            StartActivity(intent);
        }
        catch
        {
            var fallback = new Intent(Settings.ActionManageAllFilesAccessPermission);
            StartActivity(fallback);
        }
    }

    private async Task LoadSavesAsync()
    {
        if (_isLoading)
        {
            return;
        }

        CancelDiscovery();
        using var cts = new CancellationTokenSource();
        _discoverCts = cts;
        _isLoading = true;
        if (_tvSavesHeader is not null)
        {
            _tvSavesHeader.Text = "Scanning saves...";
        }

        try
        {
            var directReadFailed = false;
            var discovered = await Task.Run(() => AppSessionHolder.DiscoveryService.Discover(
                cts.Token, () => directReadFailed = true), cts.Token);
            if (!IsAdded)
            {
                return;
            }

            if (directReadFailed && Context is { } context)
            {
                Log.Warn(LogTag, "A direct Nano save read failed.");
                Toast.MakeText(context, "Could not read a Nano save. Close the emulator and refresh.", ToastLength.Long)?.Show();
            }
            AppSessionHolder.LastDiscoveredSaves = discovered;
            _adapter?.SubmitList(discovered, AppSessionHolder.CurrentSession?.FilePath);

            if (_tvSavesHeader is not null)
            {
                _tvSavesHeader.Text = $"Saves found ({discovered.Count})";
            }

            if (_tvEmptySaves is not null)
            {
                _tvEmptySaves.Visibility = discovered.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
            }

            if (discovered.Count > 0 && !IsHidden && Activity?.HasWindowFocus == true)
            {
                _rvSaves?.Post(() =>
                {
                    if (IsAdded && !IsHidden && Activity?.HasWindowFocus == true)
                    {
                        _rvSaves.GetChildAt(0)?.RequestFocus();
                    }
                });
            }

            var dated = discovered.Count(item => item.LastModifiedUtc.HasValue);
            Log.Info(LogTag, $"Save scan completed ({discovered.Count} found, {dated} with modification times).");
        }
        catch (System.OperationCanceledException)
        {
            // Discovery cancelled on view destruction or refresh.
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Failed to scan saves ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && _tvSavesHeader is not null)
            {
                _tvSavesHeader.Text = "Failed to scan saves";
            }
        }
        finally
        {
            if (ReferenceEquals(_discoverCts, cts))
            {
                _discoverCts = null;
            }
            _isLoading = false;
        }
    }

    private void OnSaveSelected(DiscoveredSave item)
    {
        (Activity as MainActivity)?.ConfirmSessionReplacement(() => _ = OpenSaveFromDiskAsync(item));
    }

    private async Task OpenSaveFromDiskAsync(DiscoveredSave item)
    {
        if (_isOpeningSave || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade)
        {
            return;
        }

        _isOpeningSave = true;
        var mainActivity = Activity as MainActivity;
        var view = View;
        var original = AppSessionHolder.CurrentSession;
        var revision = original?.Revision;
        mainActivity?.SetLoadingOverlay(true, $"Loading {item.GameDisplayName}...");

        try
        {
            var session = await Task.Run(() => SaveSession.OpenFromFile(item.FilePath));
            if (!IsAdded || view is null || !ReferenceEquals(View, view) || mainActivity?.IsDestroyed != false ||
                !ReferenceEquals(original, AppSessionHolder.CurrentSession) || original?.Revision != revision)
            {
                return;
            }

            AppSessionHolder.SetSession(session);
            mainActivity?.CheckpointDraft();
            Log.Info(LogTag, $"Save opened (Gen {session.SaveFile.Generation}).");
            mainActivity?.ShowTab(1);
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Local save open failed ({ex.GetType().Name}).");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Could not open the selected save.", ToastLength.Long)?.Show();
            }
        }
        finally
        {
            _isOpeningSave = false;
            if (mainActivity?.IsDestroyed == false) mainActivity.SetLoadingOverlay(false);
        }
    }

    private async Task ShowBackupsDialogAsync()
    {
        if (Context is null)
        {
            return;
        }

        IReadOnlyList<SaveBackupEntry> backups;
        try
        {
            backups = await Task.Run(() => AppSessionHolder.BackupService.ListBackups());
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Backup listing failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Failed to list backups.", ToastLength.Long)?.Show();
            }
            return;
        }

        if (!IsAdded || Context is null)
        {
            return;
        }

        if (backups.Count == 0)
        {
            var emptyDlg = new AlertDialog.Builder(Context);
            emptyDlg.SetTitle("Backups");
            emptyDlg.SetMessage($"No backups found in:\n{AppSessionHolder.BackupService.BackupDirectory}");
            emptyDlg.SetPositiveButton("OK", (_, _) => { });
            var dialog = emptyDlg.Create()!;
            UiHelpers.AttachGamepadDialogHandlers(dialog);
            dialog.Show();
            return;
        }

        var labels = backups
            .Select(b => $"{b.Game ?? b.OriginalFileName}\n{b.CreatedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} ({b.FileSizeBytes / 1024} KB)")
            .ToArray();

        var listDlg = new AlertDialog.Builder(Context);
        listDlg.SetTitle($"Backups ({backups.Count}) — Tap to restore");
        listDlg.SetItems(labels, (_, args) =>
        {
            if ((uint)args.Which < (uint)backups.Count)
            {
                ConfirmRestoreBackup(backups[args.Which]);
            }
        });
        listDlg.SetNegativeButton("Close", (_, _) => { });
        if (listDlg.Show() is { } shownListDialog)
        {
            UiHelpers.AttachGamepadDialogHandlers(shownListDialog);
        }
    }

    private void ConfirmRestoreBackup(SaveBackupEntry backup)
    {
        if (Context is null)
        {
            return;
        }

        if (AppSessionHolder.CurrentSession?.IsDirty == true)
        {
            Toast.MakeText(Context, "Save or discard your edits before restoring.", ToastLength.Long)?.Show();
            return;
        }
        var targetPath = ResolveRestoreTargetPath(backup);
        if (targetPath is null)
        {
            var notFoundDlg = new AlertDialog.Builder(Context);
            notFoundDlg.SetTitle("Destination not found");
            notFoundDlg.SetMessage(backup.OriginalFileName == "main" ? "Cannot restore main without verified origin metadata." : $"Original path for '{backup.OriginalFileName}' was not found. Open the target save before restoring.");
            notFoundDlg.SetPositiveButton("OK", (_, _) => { });
            if (notFoundDlg.Show() is { } notFoundDialog)
            {
                UiHelpers.AttachGamepadDialogHandlers(notFoundDialog);
            }
            return;
        }

        UiHelpers.ShowConfirmationDialog(
            Context,
            "Restore backup?",
            (backup.Game is null ? "" : $"Close Azahar first. {backup.Game}\n") +
            $"Restore {backup.BackupFileName} to:\n{targetPath}\n\n" +
            (backup.OriginalPath is null
                ? "Backup origin is unknown. Confirm that this is the original save. A safety backup will be created."
                : "A safety backup of the current file will be created."),
            "Restore",
            "Cancel",
            () => _ = RestoreBackupAsync(backup, targetPath));
    }

    private static string? ResolveRestoreTargetPath(SaveBackupEntry backup)
    {
        if (backup.OriginalPath is { } originalPath)
            return originalPath;

        if (backup.Game is not null || backup.OriginalFileName.Equals("main", StringComparison.OrdinalIgnoreCase))
            return null;
        var current = AppSessionHolder.CurrentSession;
        if (current is not null &&
            current.HasDirectFilePath &&
            string.Equals(current.FileName, backup.OriginalFileName, StringComparison.OrdinalIgnoreCase))
        {
            return current.FilePath;
        }

        return null;
    }

    private async Task RestoreBackupAsync(SaveBackupEntry backup, string targetPath)
    {
        if (AppSessionHolder.HasPendingTrade || AppSessionHolder.IsBusyMutatingSession)
        {
            if (Context is { } context) Toast.MakeText(context, "Finish the current save operation first.", ToastLength.Short)?.Show();
            return;
        }
        AppSessionHolder.IsBusyMutatingSession = true;
        try
        {
            await Task.Run(() =>
                AppSessionHolder.BackupService.RestoreBackup(
                    backup.BackupFilePath, targetPath, confirmUnknownOrigin: backup.OriginalPath is null));

            if (AppSessionHolder.CurrentSession is { HasDirectFilePath: true, FilePath: { } activePath } &&
                string.Equals(Path.GetFullPath(activePath), Path.GetFullPath(targetPath), StringComparison.Ordinal))
            {
                var reloaded = await Task.Run(() => SaveSession.OpenFromFile(targetPath));
                if (IsAdded)
                {
                    AppSessionHolder.SetSession(reloaded);
                    (Activity as MainActivity)?.CheckpointDraft();
                }
            }

            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Backup restored successfully!", ToastLength.Short)?.Show();
                _ = LoadSavesAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Failed to restore backup ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Failed to restore.", ToastLength.Long)?.Show();
            }
        }
        finally { AppSessionHolder.IsBusyMutatingSession = false; }
    }
}
