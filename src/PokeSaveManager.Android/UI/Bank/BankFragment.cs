using System.Globalization;
using System.Text;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Bank;

public sealed class BankFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnPrevTag;
    private TextView? _btnTagSelector;
    private TextView? _btnNextTag;
    private TextView? _btnGenFilter;
    private TextView? _btnShinyFilter;
    private TextView? _btnSearch;
    private TextView? _btnImportSave;

    private ImageView? _ivSelSprite;
    private TextView? _tvSelName;
    private TextView? _tvSelMeta;
    private TextView? _tvSelTag;
    private TextView? _tvSelSource;
    private TextView? _btnWithdraw;
    private TextView? _btnEditTag;
    private TextView? _btnDelete;
    private TextView? _btnBackup;

    private RecyclerView? _rvGrid;
    private TextView? _tvEmpty;
    private TextView? _tvFooter;

    private BankGridAdapter? _adapter;
    private IReadOnlyList<BankEntrySummary> _entries = [];
    private List<string> _availableTags = [];
    private string? _selectedTagFilter;
    private int? _selectedGenFilter;
    private bool _shinyOnly;
    private string _searchText = string.Empty;
    private BankEntrySummary? _selectedEntry;
    private int _totalCount;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_bank, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnPrevTag = view.FindViewById<TextView>(Resource.Id.btnBankPrevTag);
        _btnTagSelector = view.FindViewById<TextView>(Resource.Id.btnBankTagSelector);
        _btnNextTag = view.FindViewById<TextView>(Resource.Id.btnBankNextTag);
        _btnGenFilter = view.FindViewById<TextView>(Resource.Id.btnBankGenFilter);
        _btnShinyFilter = view.FindViewById<TextView>(Resource.Id.btnBankShinyFilter);
        _btnSearch = view.FindViewById<TextView>(Resource.Id.btnBankSearch);
        _btnImportSave = view.FindViewById<TextView>(Resource.Id.btnBankImportSave);

        _ivSelSprite = view.FindViewById<ImageView>(Resource.Id.ivBankSelSprite);
        _tvSelName = view.FindViewById<TextView>(Resource.Id.tvBankSelName);
        _tvSelMeta = view.FindViewById<TextView>(Resource.Id.tvBankSelMeta);
        _tvSelTag = view.FindViewById<TextView>(Resource.Id.tvBankSelTag);
        _tvSelSource = view.FindViewById<TextView>(Resource.Id.tvBankSelSource);
        _btnWithdraw = view.FindViewById<TextView>(Resource.Id.btnBankWithdraw);
        _btnEditTag = view.FindViewById<TextView>(Resource.Id.btnBankEditTag);
        _btnDelete = view.FindViewById<TextView>(Resource.Id.btnBankDelete);
        _btnBackup = view.FindViewById<TextView>(Resource.Id.btnBankBackup);

        _rvGrid = view.FindViewById<RecyclerView>(Resource.Id.rvBankGrid);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvBankEmpty);
        _tvFooter = view.FindViewById<TextView>(Resource.Id.tvBankFooter);

        _adapter = new BankGridAdapter(OnEntryFocused, OnEntryClicked);
        if (_rvGrid is not null && Context is not null)
        {
            _rvGrid.SetLayoutManager(new GridLayoutManager(Context, 6));
            _rvGrid.SetItemAnimator(null);
            _rvGrid.SetAdapter(_adapter);
        }

        if (_btnPrevTag is not null) _btnPrevTag.Click += (_, _) => CycleTagFilter(-1);
        if (_btnNextTag is not null) _btnNextTag.Click += (_, _) => CycleTagFilter(1);
        if (_btnTagSelector is not null) _btnTagSelector.Click += (_, _) => ShowTagFilterPicker();
        if (_btnGenFilter is not null) _btnGenFilter.Click += (_, _) => CycleGenFilter();
        if (_btnShinyFilter is not null) _btnShinyFilter.Click += (_, _) => ToggleShinyFilter();
        if (_btnSearch is not null) _btnSearch.Click += (_, _) => OpenSearchDialog();
        if (_btnImportSave is not null) _btnImportSave.Click += (_, _) => ShowImportFromSaveDialog();
        if (_btnWithdraw is not null) _btnWithdraw.Click += (_, _) => _ = StartWithdrawAsync();
        if (_btnEditTag is not null) _btnEditTag.Click += (_, _) => EditSelectedTag();
        if (_btnDelete is not null) _btnDelete.Click += (_, _) => ConfirmDeleteSelected();
        if (_btnBackup is not null) _btnBackup.Click += (_, _) => ShowBackupMenuDialog();

        _ = ReloadBankAsync();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            _ = ReloadBankAsync();
        }
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            CycleTagFilter(-1);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            CycleTagFilter(1);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            EditSelectedTag();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            ConfirmDeleteSelected();
            return true;
        }

        return false;
    }

    private async Task ReloadBankAsync()
    {
        try
        {
            var query = new BankQuery(
                SearchText: _searchText,
                BoxTag: _selectedTagFilter,
                Generation: _selectedGenFilter,
                ShinyOnly: _shinyOnly);

            var (entries, tags, total) = await Task.Run(() =>
            {
                var bank = AppSessionHolder.BankService;
                return (bank.QuerySummaries(query), bank.GetTagCounts(), bank.GetTotalCount());
            });

            if (!IsAdded) return;

            _entries = entries;
            _totalCount = total;
            _availableTags = tags.Select(t => t.Tag).ToList();

            if (_selectedEntry is null || !_entries.Any(e => e.Id == _selectedEntry.Id))
            {
                _selectedEntry = _entries.Count > 0 ? _entries[0] : null;
            }

            UpdateUi();
            FocusPendingEntryIfAny();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Bank reload failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (Context is not null)
            {
                Toast.MakeText(Context, "Bank.", ToastLength.Long)?.Show();
            }
        }
    }

    public void FocusPendingEntryIfAny()
    {
        if (!IsAdded || AppSessionHolder.PendingBankFocusEntryId is not { } targetId)
        {
            return;
        }

        var idx = -1;
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Id == targetId)
            {
                idx = i;
                break;
            }
        }

        if (idx < 0)
        {
            var hadFilters = !string.IsNullOrEmpty(_selectedTagFilter)
                || _selectedGenFilter.HasValue
                || _shinyOnly
                || !string.IsNullOrEmpty(_searchText);
            if (hadFilters)
            {
                _selectedTagFilter = null;
                _selectedGenFilter = null;
                _shinyOnly = false;
                _searchText = string.Empty;
                _ = ReloadBankAsync();
            }
            else
            {
                AppSessionHolder.PendingBankFocusEntryId = null;
            }
            return;
        }

        AppSessionHolder.PendingBankFocusEntryId = null;
        _selectedEntry = _entries[idx];
        UpdateUi();

        if (_rvGrid is not null)
        {
            _rvGrid.ScrollToPosition(idx);
            var targetPos = idx;
            _rvGrid.Post(() =>
            {
                var vh = _rvGrid.FindViewHolderForAdapterPosition(targetPos);
                vh?.ItemView?.RequestFocus();
            });
        }
    }

    private void UpdateUi()
    {
        if (Context is null) return;

        if (_btnTagSelector is not null)
        {
            _btnTagSelector.Text = string.IsNullOrEmpty(_selectedTagFilter)
                ? $"Tag: All ({_totalCount})"
                : $"Tag: {_selectedTagFilter}";
        }

        if (_btnGenFilter is not null)
        {
            _btnGenFilter.Text = _selectedGenFilter is { } g ? $"Gen: G{g}" : "Gen: All";
        }

        if (_btnShinyFilter is not null)
        {
            _btnShinyFilter.SetTextColor(UiHelpers.GetThemeColor(
                Context,
                _shinyOnly ? Resource.Color.status_fishy : Resource.Color.text_secondary));
        }

        if (_btnSearch is not null)
        {
            _btnSearch.Text = string.IsNullOrEmpty(_searchText) ? "Search" : "Search*";
        }

        _adapter?.Update(_entries, _selectedEntry?.Id ?? -1);

        if (_tvEmpty is not null)
        {
            _tvEmpty.Visibility = _entries.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }

        if (_tvFooter is not null)
        {
            _tvFooter.Text = $"Showing {_entries.Count} of {_totalCount} Pokémon • bank.db";
        }

        RefreshSelectedCard();
    }

    private void RefreshSelectedCard()
    {
        if (Context is null) return;
        var sel = _selectedEntry;
        if (sel is null)
        {
            SpriteCache.Bind(_ivSelSprite, null);
            if (_tvSelName is not null) _tvSelName.Text = "No selection";
            if (_tvSelMeta is not null) _tvSelMeta.Text = "—";
            if (_tvSelTag is not null) _tvSelTag.Text = string.Empty;
            if (_tvSelSource is not null) _tvSelSource.Text = "Select a Pokémon from the Bank grid or import from an open save.";
            return;
        }

        SpriteCache.Bind(_ivSelSprite, sel.SpritePath);
        var displayName = string.IsNullOrWhiteSpace(sel.Nickname) || sel.Nickname.Equals(sel.SpeciesName, StringComparison.OrdinalIgnoreCase)
            ? sel.SpeciesName
            : $"{sel.Nickname} ({sel.SpeciesName})";
        if (_tvSelName is not null) _tvSelName.Text = sel.IsShiny ? $"★ {displayName}" : displayName;
        if (_tvSelMeta is not null) _tvSelMeta.Text = $"[G{sel.Generation}] {(sel.IsEgg ? "Egg" : $"Lv.{sel.Level}")} • OT: {sel.OtName}";
        if (_tvSelTag is not null) _tvSelTag.Text = $"Tag: {sel.BoxTag}";
        if (_tvSelSource is not null)
        {
            _tvSelSource.Text = string.IsNullOrWhiteSpace(sel.SourceSave)
                ? $"Stored {sel.AddedUtc.ToLocalTime():yyyy-MM-dd HH:mm}"
                : $"From: {sel.SourceSave}";
        }
    }

    private void OnEntryFocused(BankEntrySummary entry)
    {
        _selectedEntry = entry;
        _adapter?.SetSelectedId(entry.Id);
        RefreshSelectedCard();
    }

    private void OnEntryClicked(BankEntrySummary entry)
    {
        if (_selectedEntry?.Id == entry.Id)
        {
            _ = StartWithdrawAsync();
            return;
        }

        OnEntryFocused(entry);
    }

    private void CycleTagFilter(int delta)
    {
        var choices = new List<string?> { null };
        choices.AddRange(_availableTags);
        var currentIdx = choices.FindIndex(t => string.Equals(t, _selectedTagFilter, StringComparison.OrdinalIgnoreCase));
        if (currentIdx < 0) currentIdx = 0;
        var nextIdx = (currentIdx + delta + choices.Count) % choices.Count;
        _selectedTagFilter = choices[nextIdx];
        _ = ReloadBankAsync();
    }

    private void ShowTagFilterPicker()
    {
        if (Context is null) return;
        var options = new List<PickerOption> { new(0, "All Tags") };
        for (var i = 0; i < _availableTags.Count; i++)
        {
            options.Add(new PickerOption(i + 1, _availableTags[i]));
        }

        var curId = string.IsNullOrEmpty(_selectedTagFilter)
            ? 0
            : _availableTags.FindIndex(t => t.Equals(_selectedTagFilter, StringComparison.OrdinalIgnoreCase)) + 1;

        SearchablePickerDialog.ShowSimpleList(
            Context,
            "Filter by Tag",
            options,
            curId,
            chosen =>
            {
                _selectedTagFilter = chosen.Id == 0 ? null : chosen.Name;
                _ = ReloadBankAsync();
            });
    }

    private void CycleGenFilter()
    {
        _selectedGenFilter = _selectedGenFilter switch
        {
            null => 1,
            >= 1 and < 7 => _selectedGenFilter + 1,
            _ => null,
        };
        _ = ReloadBankAsync();
    }

    private void ToggleShinyFilter()
    {
        _shinyOnly = !_shinyOnly;
        _ = ReloadBankAsync();
    }

    private void OpenSearchDialog()
    {
        if (Context is null) return;
        SearchablePickerDialog.ShowTextInput(
            Context,
            "Search Bank (empty to clear)",
            _searchText,
            q =>
            {
                _searchText = q.Trim();
                _ = ReloadBankAsync();
            },
            hint: "Species, nickname, or OT...");
    }

    private void EditSelectedTag()
    {
        if (_selectedEntry is null || Context is null) return;
        var entry = _selectedEntry;
        SearchablePickerDialog.ShowTextInput(
            Context,
            $"Tag for {entry.SpeciesName}",
            entry.BoxTag,
            newTag =>
            {
                AppSessionHolder.BankService.UpdateTag(entry.Id, newTag);
                _ = ReloadBankAsync();
            },
            hint: "e.g. General, Shinies, Competitive");
    }

    private void ConfirmDeleteSelected()
    {
        if (_selectedEntry is null || Context is null) return;
        var entry = _selectedEntry;
        UiHelpers.ShowConfirmationDialog(
            Context,
            "Delete from Bank?",
            $"Permanently remove {entry.SpeciesName} (Lv.{entry.Level}) from the local Pokémon Bank?",
            "Delete",
            "Cancel",
            () =>
            {
                AppSessionHolder.BankService.Delete(entry.Id);
                _selectedEntry = null;
                _ = ReloadBankAsync();
            });
    }

    private async Task StartWithdrawAsync()
    {
        if (_selectedEntry is null || Context is null || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade) return;
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            Toast.MakeText(Context, "Open a target save first to withdraw Pokémon.", ToastLength.Short)?.Show();
            return;
        }

        var entry = _selectedEntry;
        var revision = session.Revision;
        var view = View;
        BankWithdrawPreview preview;
        try
        {
            preview = await Task.Run(() => AppSessionHolder.BankService.PreviewWithdraw(entry.Id, session));
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Bank withdrawal preview failed ({ex.GetType().Name}).");
            if (ReferenceEquals(View, view) && Context is { } ctx)
                Toast.MakeText(ctx, "Could not preview the withdrawal.", ToastLength.Long)?.Show();
            return;
        }
        if (!IsAdded || IsHidden || view is null || !ReferenceEquals(View, view) ||
            !ReferenceEquals(AppSessionHolder.CurrentSession, session) || session.Revision != revision || Context is null) return;

        if (!preview.CanWithdraw)
        {
            Toast.MakeText(Context, preview.ErrorMessage ?? "Cannot withdraw this Pokémon.", ToastLength.Long)?.Show();
            return;
        }

        var sb = new StringBuilder();
        sb.AppendLine($"Withdraw {entry.SpeciesName} (Lv.{entry.Level}) to {session.GetShortSaveBadge()}?");
        if (preview.WasConverted)
        {
            sb.AppendLine($"• Format conversion: Gen {entry.Generation} → Gen {session.SaveFile.Generation}");
        }
        if (!string.IsNullOrEmpty(preview.StrippedHeldItemName))
        {
            sb.AppendLine($"• Held item removed during conversion: {preview.StrippedHeldItemName}");
        }

        var (legLabel, _) = UiHelpers.GetLegalityDisplay(preview.LegalityStatus, upperCase: true);
        sb.AppendLine($"• Legality in target save: {legLabel}");
        foreach (var issue in preview.LegalityIssues)
        {
            sb.AppendLine($"  - {issue}");
        }

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle("Withdraw from Bank");
        builder.SetMessage(sb.ToString().TrimEnd());
        builder.SetPositiveButton("Copy to Box", (_, _) => _ = CommitWithdrawAsync(preview, session, revision, removeFromBank: false));
        if (session.HasDirectFilePath)
        {
            builder.SetNeutralButton("Move and Save", (_, _) =>
            {
                if (session.IsThreeDs && Context is { } ctx)
                {
                    UiHelpers.ShowConfirmationDialog(
                        ctx,
                        "Replace 3DS save?",
                        "Close Azahar before updating a 3DS save. A verified backup will be created before saving and removing this Bank entry.",
                        "Move and Save",
                        "Cancel",
                        () => _ = CommitWithdrawAsync(preview, session, revision, removeFromBank: true));
                }
                else
                {
                    _ = CommitWithdrawAsync(preview, session, revision, removeFromBank: true);
                }
            });
        }
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }

    private async Task CommitWithdrawAsync(BankWithdrawPreview preview, SaveSession session, int revision, bool removeFromBank)
    {
        if (Context is not { } context || AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade) return;
        if (!ReferenceEquals(AppSessionHolder.CurrentSession, session) || session.Revision != revision)
        {
            Toast.MakeText(context, "The save changed. Preview the withdrawal again.", ToastLength.Short)?.Show();
            return;
        }

        var host = Activity as MainActivity;
        AppSessionHolder.IsBusyMutatingSession = true;
        try
        {
            var box = AppSessionHolder.CurrentBoxIndex;
            string message;
            if (removeFromBank)
            {
                host?.SetLoadingOverlay(true, "Saving withdrawal...");
                var move = await Task.Run(() => AppSessionHolder.BankService.MoveAndSave(
                    preview, session, box, AppSessionHolder.BackupService));
                message = move.EntryRemoved ? $"Moved to {move.Destination.DisplayLabel}."
                    : "The save was written. Bank cleanup is pending.";
                _selectedEntry = null;
                if (View is not null) _ = ReloadBankAsync();
            }
            else
            {
                var destination = AppSessionHolder.BankService.CopyToBox(preview, session, box);
                message = $"Copied to {destination.DisplayLabel}.";
            }

            host?.CheckpointDraft();
            if (host?.IsDestroyed != true)
                Toast.MakeText(context, message, ToastLength.Short)?.Show();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Bank withdrawal failed ({ex.GetType().Name}).");
            if (host?.IsDestroyed != true)
                Toast.MakeText(context, "The withdrawal could not finish. Check the save and Bank before retrying.", ToastLength.Long)?.Show();
        }
        finally
        {
            AppSessionHolder.IsBusyMutatingSession = false;
            AppSessionHolder.NotifySessionStateChanged();
            if (host?.IsDestroyed == false) host.SetLoadingOverlay(false);
        }
    }

    private void ShowImportFromSaveDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null)
        {
            Toast.MakeText(Context, "Open a save first to import Pokémon into the Bank.", ToastLength.Short)?.Show();
            return;
        }

        string[] options =
        [
            $"Import Current Box ({session.GetBoxDisplayName(AppSessionHolder.CurrentBoxIndex)})",
            "Import Entire Save (Party + All Boxes)",
        ];

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle($"Import from {session.GetShortSaveBadge()}");
        builder.SetItems(options, (_, args) =>
        {
            var entireSave = args.Which == 1;
            SearchablePickerDialog.ShowTextInput(
                Context,
                "Destination Bank Tag",
                PokemonBankService.DefaultTag,
                tag => _ = ImportFromSaveAsync(session, entireSave, tag),
                hint: "General");
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }

    private async Task ImportFromSaveAsync(SaveSession session, bool entireSave, string tag)
    {
        (Activity as MainActivity)?.SetLoadingOverlay(true, "Importing to Bank...");
        try
        {
            var result = await Task.Run(() =>
            {
                var list = new List<PKM>();
                if (entireSave)
                {
                    for (var i = 0; i < session.PartyCount; i++)
                    {
                        var p = session.GetPartySlot(i);
                        if (p.Species > 0) list.Add(p);
                    }

                    for (var b = 0; b < session.BoxCount; b++)
                    {
                        for (var s = 0; s < session.BoxSlotCount; s++)
                        {
                            var p = session.GetBoxSlot(b, s);
                            if (p.Species > 0) list.Add(p);
                        }
                    }
                }
                else
                {
                    var box = AppSessionHolder.CurrentBoxIndex;
                    for (var s = 0; s < session.BoxSlotCount; s++)
                    {
                        var p = session.GetBoxSlot(box, s);
                        if (p.Species > 0) list.Add(p);
                    }
                }

                var sourceLabel = $"{session.SaveFile.OT} ({session.GetShortSaveBadge()})";
                return AppSessionHolder.BankService.AddRange(list, tag, sourceLabel, skipDuplicates: true);
            });

            if (Context is not null)
            {
                Toast.MakeText(
                    Context,
                    $"Imported {result.AddedCount} Pokémon ({result.SkippedDuplicateCount} duplicates skipped).",
                    ToastLength.Long)?.Show();
            }

            await ReloadBankAsync();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Bank import failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (Context is not null)
            {
                Toast.MakeText(Context, "Import failed.", ToastLength.Long)?.Show();
            }
        }
        finally
        {
            (Activity as MainActivity)?.SetLoadingOverlay(false);
        }
    }

    private void ShowBackupMenuDialog()
    {
        if (Context is null) return;
        string[] options =
        [
            "Export JSON Backup to backups/",
            "Import JSON Backup from backups/",
        ];

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle("Pokémon Bank Backup");
        builder.SetItems(options, (_, args) =>
        {
            if (args.Which == 0)
            {
                ExportBankJson();
            }
            else
            {
                ShowImportJsonBackupPicker();
            }
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }

    private void ExportBankJson()
    {
        if (Context is null) return;
        try
        {
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            var outPath = Path.Combine(SaveBackupService.DefaultRgdsBackupDirectory, $"bank_backup_{stamp}.json");
            var count = AppSessionHolder.BankService.ExportBackupJson(outPath);
            Toast.MakeText(Context, $"Exported {count} Pokémon to {Path.GetFileName(outPath)}.", ToastLength.Long)?.Show();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Bank export failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            Toast.MakeText(Context, "Export failed.", ToastLength.Long)?.Show();
        }
    }

    private void ShowImportJsonBackupPicker()
    {
        if (Context is null) return;
        var dir = SaveBackupService.DefaultRgdsBackupDirectory;
        if (!Directory.Exists(dir))
        {
            Toast.MakeText(Context, "No backup files found.", ToastLength.Short)?.Show();
            return;
        }

        var files = Directory.EnumerateFiles(dir, "bank_backup_*.json")
            .OrderByDescending(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0)
        {
            Toast.MakeText(Context, "No Bank JSON backups found.", ToastLength.Short)?.Show();
            return;
        }

        var options = files.Select((f, i) => new PickerOption(i, Path.GetFileName(f))).ToList();
        SearchablePickerDialog.ShowSimpleList(
            Context,
            "Import Bank Backup",
            options,
            0,
            chosen =>
            {
                try
                {
                    var res = AppSessionHolder.BankService.ImportBackupJson(files[chosen.Id], skipDuplicates: true);
                    Toast.MakeText(
                        Context,
                        $"Imported {res.AddedCount} ({res.SkippedDuplicateCount} duplicates skipped).",
                        ToastLength.Long)?.Show();
                    _ = ReloadBankAsync();
                }
                catch (Exception ex)
                {
                    Log.Error(LogTag, $"Bank import failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
                    Toast.MakeText(Context, "Import failed.", ToastLength.Long)?.Show();
                }
            });
    }
}
