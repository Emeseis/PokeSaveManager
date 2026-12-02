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
            _tvSavesHeader.Text = "Escaneando saves...";
        }

        try
        {
            var discovered = await Task.Run(() => AppSessionHolder.DiscoveryService.Discover(cts.Token), cts.Token);
            if (!IsAdded)
            {
                return;
            }

            AppSessionHolder.LastDiscoveredSaves = discovered;
            _adapter?.SubmitList(discovered);

            if (_tvSavesHeader is not null)
            {
                _tvSavesHeader.Text = $"Saves encontrados ({discovered.Count})";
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

            for (var i = 0; i < discovered.Count; i++)
            {
                var item = discovered[i];
                Log.Info(
                    LogTag,
                    $"SavesTab [{i}]: [{item.Platform}/G{item.Generation}] {item.GameDisplayName} | OT={item.TrainerName} | {item.FilePath}");
            }
        }
        catch (System.OperationCanceledException)
        {
            // Discovery cancelled on view destruction or refresh.
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Erro ao escanear saves: {ex}");
            if (IsAdded && _tvSavesHeader is not null)
            {
                _tvSavesHeader.Text = "Falha ao escanear saves";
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
        _ = OpenSaveFromDiskAsync(item);
    }

    private async Task OpenSaveFromDiskAsync(DiscoveredSave item)
    {
        if (_isOpeningSave || AppSessionHolder.IsBusyMutatingSession)
        {
            return;
        }

        _isOpeningSave = true;
        var mainActivity = Activity as MainActivity;
        mainActivity?.SetLoadingOverlay(true, $"Carregando {item.GameDisplayName}...");

        try
        {
            var session = await Task.Run(() =>
            {
                var opened = SaveSession.OpenFromFile(item.FilePath);
                opened.ApplyParseSettings();
                var firstPkm = opened.GetPartySlot(0);
                if (firstPkm.Species > 0)
                {
                    _ = new LegalityAnalysis(firstPkm);
                }

                return opened;
            });
            if (!IsAdded)
            {
                return;
            }

            AppSessionHolder.SetSession(session);
            Log.Info(LogTag, $"Save aberto: {item.FilePath} ({session.GetShortSaveBadge()})");
            mainActivity?.ShowTab(1);
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Erro ao abrir save {item.FilePath}: {ex}");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, $"Erro ao abrir save: {ex.Message}", ToastLength.Long)?.Show();
            }
        }
        finally
        {
            _isOpeningSave = false;
            mainActivity?.SetLoadingOverlay(false);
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
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, $"Erro ao listar backups: {ex.Message}", ToastLength.Long)?.Show();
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
            emptyDlg.SetMessage($"Nenhum backup encontrado em:\n{AppSessionHolder.BackupService.BackupDirectory}");
            emptyDlg.SetPositiveButton("OK", (_, _) => { });
            emptyDlg.Show();
            return;
        }

        var labels = backups
            .Select(b => $"{b.OriginalFileName}\n{b.CreatedUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss} ({b.FileSizeBytes / 1024} KB)")
            .ToArray();

        var listDlg = new AlertDialog.Builder(Context);
        listDlg.SetTitle($"Backups ({backups.Count}) — Toque para restaurar");
        listDlg.SetItems(labels, (_, args) =>
        {
            if ((uint)args.Which < (uint)backups.Count)
            {
                ConfirmRestoreBackup(backups[args.Which]);
            }
        });
        listDlg.SetNegativeButton("Fechar", (_, _) => { });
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

        var targetPath = ResolveRestoreTargetPath(backup);
        if (targetPath is null)
        {
            var notFoundDlg = new AlertDialog.Builder(Context);
            notFoundDlg.SetTitle("Destino não localizado");
            notFoundDlg.SetMessage($"Não foi encontrado o caminho original para '{backup.OriginalFileName}'. Abra o save desejado antes de restaurar.");
            notFoundDlg.SetPositiveButton("OK", (_, _) => { });
            if (notFoundDlg.Show() is { } notFoundDialog)
            {
                UiHelpers.AttachGamepadDialogHandlers(notFoundDialog);
            }
            return;
        }

        UiHelpers.ShowConfirmationDialog(
            Context,
            "Restaurar backup?",
            $"Restaurar:\n{backup.BackupFileName}\n\nPara:\n{targetPath}\n\n(Será criado um backup de segurança do arquivo atual.)",
            "Restaurar",
            "Cancelar",
            () => _ = RestoreBackupAsync(backup, targetPath));
    }

    private static string? ResolveRestoreTargetPath(SaveBackupEntry backup)
    {
        var current = AppSessionHolder.CurrentSession;
        if (current is not null &&
            current.HasDirectFilePath &&
            string.Equals(current.FileName, backup.OriginalFileName, StringComparison.OrdinalIgnoreCase))
        {
            return current.FilePath;
        }

        var match = AppSessionHolder.LastDiscoveredSaves
            .FirstOrDefault(s => string.Equals(s.FileName, backup.OriginalFileName, StringComparison.OrdinalIgnoreCase));
        return match?.FilePath;
    }

    private async Task RestoreBackupAsync(SaveBackupEntry backup, string targetPath)
    {
        try
        {
            await Task.Run(() =>
                AppSessionHolder.BackupService.RestoreBackup(backup.BackupFilePath, targetPath));

            if (AppSessionHolder.CurrentSession is { HasDirectFilePath: true, FilePath: { } activePath } &&
                string.Equals(Path.GetFullPath(activePath), Path.GetFullPath(targetPath), StringComparison.Ordinal))
            {
                var reloaded = await Task.Run(() => SaveSession.OpenFromFile(targetPath));
                if (IsAdded)
                {
                    AppSessionHolder.SetSession(reloaded);
                }
            }

            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Backup restaurado com sucesso!", ToastLength.Short)?.Show();
                _ = LoadSavesAsync();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Erro ao restaurar backup: {ex}");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, $"Erro ao restaurar: {ex.Message}", ToastLength.Long)?.Show();
            }
        }
    }
}
