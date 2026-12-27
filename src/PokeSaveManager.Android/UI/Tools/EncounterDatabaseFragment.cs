using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Encounters;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Search;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class EncounterDatabaseFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";
    private const EncounterTypeGroup AllGroups =
        EncounterTypeGroup.Slot
        | EncounterTypeGroup.Static
        | EncounterTypeGroup.Mystery
        | EncounterTypeGroup.Trade
        | EncounterTypeGroup.Egg;

    private TextView? _btnBack;
    private TextView? _btnScopeSave;
    private TextView? _btnScopeGen;
    private TextView? _btnScopeAll;
    private TextView? _btnClear;
    private TextView? _btnRun;

    private TextView? _btnFilterText;
    private TextView? _btnFilterSpecies;
    private TextView? _btnFilterType;
    private TextView? _btnFilterGen;
    private TextView? _btnFilterShiny;
    private TextView? _btnFilterMove;
    private TextView? _btnFilterNature;

    private TextView? _tvStatus;
    private ProgressBar? _pbProgress;
    private RecyclerView? _rvResults;
    private TextView? _tvEmpty;

    private EncounterListAdapter? _adapter;
    private CancellationTokenSource? _searchCts;
    private bool _isSearching;

    private EncounterSearchScope _scope = EncounterSearchScope.CurrentSaveVersion;
    private EncounterTypeGroup _selectedGroup = AllGroups;
    private string _textQuery = string.Empty;
    private ushort? _species;
    private string? _speciesLabel;
    private int? _generation;
    private bool? _isShiny;
    private ushort? _moveId;
    private string? _moveLabel;
    private Nature? _nature;
    private string? _natureLabel;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_encounters, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnEncBack);
        _btnScopeSave = view.FindViewById<TextView>(Resource.Id.btnEncScopeSave);
        _btnScopeGen = view.FindViewById<TextView>(Resource.Id.btnEncScopeGen);
        _btnScopeAll = view.FindViewById<TextView>(Resource.Id.btnEncScopeAll);
        _btnClear = view.FindViewById<TextView>(Resource.Id.btnEncClear);
        _btnRun = view.FindViewById<TextView>(Resource.Id.btnEncRun);

        _btnFilterText = view.FindViewById<TextView>(Resource.Id.btnEncFilterText);
        _btnFilterSpecies = view.FindViewById<TextView>(Resource.Id.btnEncFilterSpecies);
        _btnFilterType = view.FindViewById<TextView>(Resource.Id.btnEncFilterType);
        _btnFilterGen = view.FindViewById<TextView>(Resource.Id.btnEncFilterGen);
        _btnFilterShiny = view.FindViewById<TextView>(Resource.Id.btnEncFilterShiny);
        _btnFilterMove = view.FindViewById<TextView>(Resource.Id.btnEncFilterMove);
        _btnFilterNature = view.FindViewById<TextView>(Resource.Id.btnEncFilterNature);

        _tvStatus = view.FindViewById<TextView>(Resource.Id.tvEncStatus);
        _pbProgress = view.FindViewById<ProgressBar>(Resource.Id.pbEncProgress);
        _rvResults = view.FindViewById<RecyclerView>(Resource.Id.rvEncResults);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvEncEmpty);

        _scope = AppSessionHolder.CurrentSession is not null
            ? EncounterSearchScope.CurrentSaveVersion
            : EncounterSearchScope.AllGen1To5;

        _adapter = new EncounterListAdapter(OnEncounterClicked);
        if (_rvResults is not null && Context is not null)
        {
            _rvResults.SetLayoutManager(new LinearLayoutManager(Context));
            _rvResults.SetItemAnimator(null);
            _rvResults.SetAdapter(_adapter);
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnScopeSave is not null) _btnScopeSave.Click += (_, _) => SelectScope(EncounterSearchScope.CurrentSaveVersion);
        if (_btnScopeGen is not null) _btnScopeGen.Click += (_, _) => SelectScope(EncounterSearchScope.CurrentSaveGeneration);
        if (_btnScopeAll is not null) _btnScopeAll.Click += (_, _) => SelectScope(EncounterSearchScope.AllGen1To5);
        if (_btnClear is not null) _btnClear.Click += (_, _) => ClearAllFilters();
        if (_btnRun is not null) _btnRun.Click += (_, _) => _ = RunSearchAsync();

        if (_btnFilterText is not null) _btnFilterText.Click += (_, _) => OpenTextFilter();
        if (_btnFilterSpecies is not null) _btnFilterSpecies.Click += (_, _) => OpenSpeciesPicker();
        if (_btnFilterType is not null) _btnFilterType.Click += (_, _) => CycleTypeFilter();
        if (_btnFilterGen is not null) _btnFilterGen.Click += (_, _) => CycleGenFilter();
        if (_btnFilterShiny is not null) _btnFilterShiny.Click += (_, _) => CycleShinyFilter();
        if (_btnFilterMove is not null) _btnFilterMove.Click += (_, _) => OpenMovePicker();
        if (_btnFilterNature is not null) _btnFilterNature.Click += (_, _) => OpenNaturePicker();

        UpdateFilterUi();
        _btnFilterSpecies?.RequestFocus();
    }

    public override void OnDestroyView()
    {
        CancelSearch();
        base.OnDestroyView();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsCancel(keyCode) && _isSearching)
        {
            CancelSearch();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            _ = RunSearchAsync();
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            ClearAllFilters();
            return true;
        }

        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            _btnFilterSpecies?.RequestFocus();
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            FocusFirstResult();
            return true;
        }

        return false;
    }

    private void SelectScope(EncounterSearchScope scope)
    {
        if (scope != EncounterSearchScope.AllGen1To5 && AppSessionHolder.CurrentSession is null)
        {
            if (Context is not null)
            {
                Toast.MakeText(Context, "Open a save first to filter by Save or Gen.", ToastLength.Short)?.Show();
            }
            return;
        }

        _scope = scope;
        UpdateFilterUi();
    }

    private void ClearAllFilters()
    {
        _textQuery = string.Empty;
        _species = null;
        _speciesLabel = null;
        _selectedGroup = AllGroups;
        _generation = null;
        _isShiny = null;
        _moveId = null;
        _moveLabel = null;
        _nature = null;
        _natureLabel = null;
        UpdateFilterUi();
    }

    private void CycleTypeFilter()
    {
        _selectedGroup = _selectedGroup switch
        {
            AllGroups => EncounterTypeGroup.Slot,
            EncounterTypeGroup.Slot => EncounterTypeGroup.Static,
            EncounterTypeGroup.Static => EncounterTypeGroup.Mystery,
            EncounterTypeGroup.Mystery => EncounterTypeGroup.Trade,
            EncounterTypeGroup.Trade => EncounterTypeGroup.Egg,
            _ => AllGroups,
        };
        UpdateFilterUi();
    }

    private void CycleGenFilter()
    {
        _generation = _generation switch
        {
            null => 1,
            >= 1 and < 7 => _generation + 1,
            _ => null,
        };
        UpdateFilterUi();
    }

    private void CycleShinyFilter()
    {
        _isShiny = _isShiny switch
        {
            null => true,
            true => false,
            false => null,
        };
        UpdateFilterUi();
    }

    private void OpenTextFilter()
    {
        if (Context is not { } context)
        {
            return;
        }

        var input = new EditText(context)
        {
            Text = _textQuery,
            Hint = "Species, location, or version...",
        };
        input.SetSingleLine(true);

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle("Filter by Text");
        builder.SetView(input);
        builder.SetPositiveButton("Apply", (_, _) =>
        {
            _textQuery = input.Text?.Trim() ?? string.Empty;
            UpdateFilterUi();
        });
        builder.SetNeutralButton("Clear", (_, _) =>
        {
            _textQuery = string.Empty;
            UpdateFilterUi();
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Show();

        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private void OpenSpeciesPicker()
    {
        if (Context is null)
        {
            return;
        }

        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.specieslist;
        var options = new List<PickerOption>(PkhexRuntimeInfo.MaxSupportedSpeciesId + 1)
        {
            new(0, "Any Species"),
        };
        for (var i = 1; i <= PkhexRuntimeInfo.MaxSupportedSpeciesId && i < names.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                options.Add(new PickerOption(i, names[i]));
            }
        }

        SearchablePickerDialog.Show(Context, "Select Species", options, _species ?? 0, chosen =>
        {
            if (chosen.Id == 0)
            {
                _species = null;
                _speciesLabel = null;
            }
            else
            {
                _species = (ushort)chosen.Id;
                _speciesLabel = chosen.Name;
            }
            UpdateFilterUi();
        });
    }

    private void OpenMovePicker()
    {
        if (Context is null)
        {
            return;
        }

        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.movelist;
        var options = new List<PickerOption>(SearchService.MaxSupportedMoveId + 1)
        {
            new(0, "Any Move"),
        };
        for (var i = 1; i <= SearchService.MaxSupportedMoveId && i < names.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                options.Add(new PickerOption(i, names[i]));
            }
        }

        SearchablePickerDialog.Show(Context, "Select Move", options, _moveId ?? 0, chosen =>
        {
            if (chosen.Id == 0)
            {
                _moveId = null;
                _moveLabel = null;
            }
            else
            {
                _moveId = (ushort)chosen.Id;
                _moveLabel = chosen.Name;
            }
            UpdateFilterUi();
        });
    }

    private void OpenNaturePicker()
    {
        if (Context is null)
        {
            return;
        }

        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.natures;
        var options = new List<PickerOption>(names.Length + 1)
        {
            new(-1, "Any Nature"),
        };
        for (var i = 0; i < names.Length; i++)
        {
            options.Add(new PickerOption(i, names[i]));
        }

        SearchablePickerDialog.ShowSimpleList(Context, "Nature Hint (Generation)", options, _nature.HasValue ? (int)_nature.Value : -1, chosen =>
        {
            if (chosen.Id < 0)
            {
                _nature = null;
                _natureLabel = null;
            }
            else
            {
                _nature = (Nature)chosen.Id;
                _natureLabel = chosen.Name;
            }
            UpdateFilterUi();
        });
    }

    private PokemonSearchCriteria BuildCriteria() => new(
        TextQuery: string.IsNullOrWhiteSpace(_textQuery) ? null : _textQuery,
        Species: _species,
        IsShiny: _isShiny,
        Generation: _generation,
        Nature: _nature,
        MoveIds: _moveId.HasValue ? [_moveId.Value] : null);

    private void UpdateFilterUi()
    {
        if (Context is null)
        {
            return;
        }

        SetPill(_btnScopeSave, _scope == EncounterSearchScope.CurrentSaveVersion);
        SetPill(_btnScopeGen, _scope == EncounterSearchScope.CurrentSaveGeneration);
        SetPill(_btnScopeAll, _scope == EncounterSearchScope.AllGen1To5);

        if (_btnFilterText is not null)
        {
            _btnFilterText.Text = string.IsNullOrWhiteSpace(_textQuery) ? "Text: Any" : $"Text: \"{_textQuery}\"";
        }
        if (_btnFilterSpecies is not null)
        {
            _btnFilterSpecies.Text = _speciesLabel is null ? "Species: Any" : $"Species: {_speciesLabel}";
        }
        if (_btnFilterType is not null)
        {
            var typeLabel = _selectedGroup == AllGroups ? "All" : EncounterService.GetGroupLabel(_selectedGroup);
            _btnFilterType.Text = $"Type: {typeLabel}";
        }
        if (_btnFilterGen is not null)
        {
            _btnFilterGen.Text = _generation.HasValue ? $"Gen: Gen {_generation.Value}" : "Gen: Any";
        }
        if (_btnFilterShiny is not null)
        {
            _btnFilterShiny.Text = _isShiny switch
            {
                true => "Shiny: Shiny",
                false => "Shiny: Non-Shiny",
                _ => "Shiny: Any",
            };
        }
        if (_btnFilterMove is not null)
        {
            _btnFilterMove.Text = _moveLabel is null ? "Move: Any" : $"Move: {_moveLabel}";
        }
        if (_btnFilterNature is not null)
        {
            _btnFilterNature.Text = _natureLabel is null ? "Nature Hint: Any" : $"Nature: {_natureLabel}";
        }
    }

    private void SetPill(TextView? pill, bool selected)
    {
        if (pill is null || Context is null)
        {
            return;
        }

        pill.SetBackgroundResource(selected ? Resource.Drawable.bg_pill_selected : Resource.Drawable.bg_button_secondary);
        pill.SetTextColor(UiHelpers.GetThemeColor(
            Context,
            selected ? Resource.Color.accent_focus : Resource.Color.text_secondary));
    }

    private async Task RunSearchAsync()
    {
        if (_isSearching)
        {
            return;
        }

        CancelSearch();
        using var cts = new CancellationTokenSource();
        _searchCts = cts;
        _isSearching = true;

        if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Visible;
        if (_tvStatus is not null) _tvStatus.Text = "Searching encounters...";
        if (_tvEmpty is not null) _tvEmpty.Visibility = ViewStates.Gone;

        var query = new EncounterQuery(BuildCriteria(), _scope, _selectedGroup);
        var save = AppSessionHolder.CurrentSession?.SaveFile;

        try
        {
            var result = await AppSessionHolder.EncounterService.SearchAsync(
                query,
                save,
                EncounterService.DefaultMaxResults,
                cts.Token);

            if (!IsAdded || cts.IsCancellationRequested)
            {
                return;
            }

            _adapter?.SubmitList(result.Items);
            var truncNote = result.Truncated ? $" (capped at {EncounterService.DefaultMaxResults})" : string.Empty;
            if (_tvStatus is not null)
            {
                _tvStatus.Text = $"{result.Items.Count} encounter(s){truncNote} • {result.ElapsedMilliseconds:F0} ms";
            }

            if (_tvEmpty is not null)
            {
                _tvEmpty.Visibility = result.Items.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
                if (result.Items.Count == 0)
                {
                    _tvEmpty.Text = "No matching encounters found. Try widening the scope or clearing filters.";
                }
            }

            if (result.Items.Count > 0)
            {
                FocusFirstResult();
            }
        }
        catch (System.OperationCanceledException)
        {
            if (_tvStatus is not null) _tvStatus.Text = "Search cancelled.";
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Encounter search failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (_tvStatus is not null) _tvStatus.Text = "Search failed.";
        }
        finally
        {
            _isSearching = false;
            if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Gone;
        }
    }

    private void OnEncounterClicked(EncounterEntry entry)
    {
        if (Context is null)
        {
            return;
        }

        var criteria = BuildCriteria();
        try
        {
            GeneratedPokemonPreviewDialog.Show(
                Context,
                (session, box) => AppSessionHolder.EncounterService.GeneratePreview(
                    entry,
                    session,
                    criteria,
                    preferredBox: box),
                bankTag: "Encounters");
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Failed to generate encounter preview ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            Toast.MakeText(Context, "Generation failed.", ToastLength.Long)?.Show();
        }
    }

    private void FocusFirstResult()
    {
        if (_rvResults is null || _adapter is null || _adapter.ItemCount == 0)
        {
            return;
        }

        _rvResults.Post(() =>
        {
            var vh = _rvResults.FindViewHolderForAdapterPosition(0);
            vh?.ItemView?.RequestFocus();
        });
    }

    private void CancelSearch()
    {
        try
        {
            _searchCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignore already-disposed CTS.
        }
    }
}
