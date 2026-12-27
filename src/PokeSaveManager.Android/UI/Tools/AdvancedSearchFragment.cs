using Android.Content;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class AdvancedSearchFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnBack;
    private TextView? _btnScopeParty;
    private TextView? _btnScopeBoxes;
    private TextView? _btnScopeBank;
    private TextView? _btnClear;
    private TextView? _btnRun;

    private TextView? _btnFilterText;
    private TextView? _btnFilterSpecies;
    private TextView? _btnFilterShiny;
    private TextView? _btnFilterGen;
    private TextView? _btnFilterLegality;
    private TextView? _btnFilterIvs;
    private TextView? _btnFilterMove;
    private TextView? _btnFilterAbility;
    private TextView? _btnFilterNature;
    private TextView? _btnFilterItem;

    private TextView? _tvStatus;
    private ProgressBar? _pbProgress;
    private RecyclerView? _rvResults;
    private TextView? _tvEmpty;

    private SearchResultAdapter? _adapter;
    private CancellationTokenSource? _searchCts;
    private bool _isSearching;
    private int _lastEditedRevision = -1;
    private PokemonSlotRef? _lastEditedSlot;
    private SaveSession? _searchedSession;
    private int? _searchedRevision;
    private bool _hasSearchedOnce;

    // Criteria state
    private bool _scopeParty = true;
    private bool _scopeBoxes = true;
    private bool _scopeBank = true;
    private string _textQuery = string.Empty;
    private ushort? _species;
    private string? _speciesLabel;
    private bool? _isShiny;
    private int? _generation;
    private LegalityStatus? _legality;
    private ushort? _moveId;
    private string? _moveLabel;
    private int? _abilityId;
    private string? _abilityLabel;
    private Nature? _nature;
    private string? _natureLabel;
    private bool? _hasHeldItem;
    private string? _heldItemName;
    private int? _minPerfectIv;
    private int? _minIvTotal;
    private int? _minIvHp;
    private int? _minIvAtk;
    private int? _minIvDef;
    private int? _minIvSpa;
    private int? _minIvSpd;
    private int? _minIvSpe;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_search, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnSearchBack);
        _btnScopeParty = view.FindViewById<TextView>(Resource.Id.btnScopeParty);
        _btnScopeBoxes = view.FindViewById<TextView>(Resource.Id.btnScopeBoxes);
        _btnScopeBank = view.FindViewById<TextView>(Resource.Id.btnScopeBank);
        _btnClear = view.FindViewById<TextView>(Resource.Id.btnSearchClear);
        _btnRun = view.FindViewById<TextView>(Resource.Id.btnSearchRun);

        _btnFilterText = view.FindViewById<TextView>(Resource.Id.btnFilterText);
        _btnFilterSpecies = view.FindViewById<TextView>(Resource.Id.btnFilterSpecies);
        _btnFilterShiny = view.FindViewById<TextView>(Resource.Id.btnFilterShiny);
        _btnFilterGen = view.FindViewById<TextView>(Resource.Id.btnFilterGen);
        _btnFilterLegality = view.FindViewById<TextView>(Resource.Id.btnFilterLegality);
        _btnFilterIvs = view.FindViewById<TextView>(Resource.Id.btnFilterIvs);
        _btnFilterMove = view.FindViewById<TextView>(Resource.Id.btnFilterMove);
        _btnFilterAbility = view.FindViewById<TextView>(Resource.Id.btnFilterAbility);
        _btnFilterNature = view.FindViewById<TextView>(Resource.Id.btnFilterNature);
        _btnFilterItem = view.FindViewById<TextView>(Resource.Id.btnFilterItem);

        _tvStatus = view.FindViewById<TextView>(Resource.Id.tvSearchStatus);
        _pbProgress = view.FindViewById<ProgressBar>(Resource.Id.pbSearchProgress);
        _rvResults = view.FindViewById<RecyclerView>(Resource.Id.rvSearchResults);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvSearchEmpty);

        var hasSave = AppSessionHolder.CurrentSession is not null;
        _scopeParty = hasSave;
        _scopeBoxes = hasSave;
        _scopeBank = true;

        _adapter = new SearchResultAdapter(OnResultClicked);
        if (_rvResults is not null && Context is not null)
        {
            _rvResults.SetLayoutManager(new LinearLayoutManager(Context));
            _rvResults.SetItemAnimator(null);
            _rvResults.SetAdapter(_adapter);
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnScopeParty is not null) _btnScopeParty.Click += (_, _) => ToggleScope(ref _scopeParty, requiresSave: true);
        if (_btnScopeBoxes is not null) _btnScopeBoxes.Click += (_, _) => ToggleScope(ref _scopeBoxes, requiresSave: true);
        if (_btnScopeBank is not null) _btnScopeBank.Click += (_, _) => ToggleScope(ref _scopeBank, requiresSave: false);
        if (_btnClear is not null) _btnClear.Click += (_, _) => ClearAllFilters();
        if (_btnRun is not null) _btnRun.Click += (_, _) => _ = RunSearchAsync();

        if (_btnFilterText is not null) _btnFilterText.Click += (_, _) => OpenTextFilter();
        if (_btnFilterSpecies is not null) _btnFilterSpecies.Click += (_, _) => OpenSpeciesPicker();
        if (_btnFilterShiny is not null) _btnFilterShiny.Click += (_, _) => CycleShinyFilter();
        if (_btnFilterGen is not null) _btnFilterGen.Click += (_, _) => CycleGenFilter();
        if (_btnFilterLegality is not null) _btnFilterLegality.Click += (_, _) => CycleLegalityFilter();
        if (_btnFilterIvs is not null) _btnFilterIvs.Click += (_, _) => OpenIvFilterDialog();
        if (_btnFilterMove is not null) _btnFilterMove.Click += (_, _) => OpenMovePicker();
        if (_btnFilterAbility is not null) _btnFilterAbility.Click += (_, _) => OpenAbilityPicker();
        if (_btnFilterNature is not null) _btnFilterNature.Click += (_, _) => OpenNaturePicker();
        if (_btnFilterItem is not null) _btnFilterItem.Click += (_, _) => OpenItemPicker();

        UpdateFilterUi();
        AppSessionHolder.SessionStateChanged += InvalidateResults;
        _btnFilterSpecies?.RequestFocus();
    }

    public override void OnResume()
    {
        base.OnResume();
        var session = AppSessionHolder.CurrentSession;
        if (_hasSearchedOnce && session is not null && _lastEditedRevision >= 0 && session.Revision != _lastEditedRevision)
        {
            _lastEditedRevision = session.Revision;
            _ = RunSearchAsync();
        }
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= InvalidateResults;
        CancelSearch();
        _searchCts = null;
        _isSearching = false;
        _rvResults?.SetAdapter(null);
        _rvResults = null;
        _adapter = null;
        base.OnDestroyView();
    }

    private void InvalidateResults()
    {
        if (ReferenceEquals(_searchedSession, AppSessionHolder.CurrentSession) && _searchedRevision == _searchedSession?.Revision) return;
        CancelSearch();
        _adapter?.SubmitList([]);
        if (_tvStatus is not null && _hasSearchedOnce) _tvStatus.Text = "The save changed. Search again.";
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

    private void ToggleScope(ref bool flag, bool requiresSave)
    {
        if (requiresSave && AppSessionHolder.CurrentSession is null)
        {
            if (Context is not null)
            {
                Toast.MakeText(Context, "Open a save first to search Party or Boxes.", ToastLength.Short)?.Show();
            }
            return;
        }

        flag = !flag;
        UpdateFilterUi();
    }

    private void ClearAllFilters()
    {
        _textQuery = string.Empty;
        _species = null;
        _speciesLabel = null;
        _isShiny = null;
        _generation = null;
        _legality = null;
        _moveId = null;
        _moveLabel = null;
        _abilityId = null;
        _abilityLabel = null;
        _nature = null;
        _natureLabel = null;
        _hasHeldItem = null;
        _heldItemName = null;
        _minPerfectIv = null;
        _minIvTotal = null;
        _minIvHp = null;
        _minIvAtk = null;
        _minIvDef = null;
        _minIvSpa = null;
        _minIvSpd = null;
        _minIvSpe = null;
        UpdateFilterUi();
    }

    private PokemonSearchCriteria BuildCriteria()
    {
        var scope = SearchScope.None;
        if (_scopeParty && AppSessionHolder.CurrentSession is not null) scope |= SearchScope.Party;
        if (_scopeBoxes && AppSessionHolder.CurrentSession is not null) scope |= SearchScope.Boxes;
        if (_scopeBank) scope |= SearchScope.Bank;

        return new PokemonSearchCriteria(
            Scope: scope,
            TextQuery: string.IsNullOrWhiteSpace(_textQuery) ? null : _textQuery,
            Species: _species,
            IsShiny: _isShiny,
            Generation: _generation,
            Nature: _nature,
            AbilityId: _abilityId,
            MoveIds: _moveId is { } m and > 0 ? [m] : null,
            MatchAllMoves: true,
            HasHeldItem: _hasHeldItem,
            HeldItemName: _heldItemName,
            MinIvHp: _minIvHp,
            MinIvAtk: _minIvAtk,
            MinIvDef: _minIvDef,
            MinIvSpa: _minIvSpa,
            MinIvSpd: _minIvSpd,
            MinIvSpe: _minIvSpe,
            MinPerfectIvCount: _minPerfectIv,
            MinIvTotal: _minIvTotal,
            Legality: _legality);
    }

    private async Task RunSearchAsync()
    {
        if (View is not { } view) return;
        if (_isSearching)
        {
            CancelSearch();
            return;
        }

        var criteria = BuildCriteria();
        if (criteria.Scope == SearchScope.None)
        {
            if (Context is not null)
            {
                Toast.MakeText(Context, "Enable at least one scope (Party, Boxes, or Bank).", ToastLength.Short)?.Show();
            }
            return;
        }

        CancelSearch();
        using var cts = new CancellationTokenSource();
        _searchCts = cts;
        _isSearching = true;
        _hasSearchedOnce = true;
        var session = AppSessionHolder.CurrentSession;
        var revision = session?.Revision;
        _searchedSession = session;
        _searchedRevision = revision;

        if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Visible;
        if (_btnRun is not null) _btnRun.Text = "Cancel";
        if (_tvStatus is not null) _tvStatus.Text = "Searching...";

        try
        {
            var bank = AppSessionHolder.BankService;
            var result = await AppSessionHolder.SearchService.SearchAsync(
                criteria,
                session,
                bank,
                SearchService.DefaultMaxResults,
                cts.Token);

            if (!ReferenceEquals(View, view) || cts.IsCancellationRequested ||
                !ReferenceEquals(session, AppSessionHolder.CurrentSession) || session?.Revision != revision)
                return;

            _adapter?.SubmitList(result.Results);
            if (_tvEmpty is not null)
            {
                _tvEmpty.Visibility = result.Results.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
                _tvEmpty.Text = "No Pokémon matched your criteria.";
            }

            if (_tvStatus is not null)
            {
                var trunc = result.WasTruncated ? "+" : string.Empty;
                _tvStatus.Text =
                    $"{result.Results.Count}{trunc} matches ({result.TotalScanned} scanned in {result.ElapsedMs:F0} ms)";
            }

            if (result.Results.Count > 0)
            {
                var preferred = _lastEditedSlot;
                _lastEditedSlot = null;
                var position = preferred.HasValue
                    ? result.Results.ToList().FindIndex(entry => entry.Slot == preferred)
                    : 0;
                if (Activity?.CurrentFocus?.IsShown != true || preferred.HasValue || !IsHidden)
                    FocusFirstResult(Math.Max(0, position));
            }
        }
        catch (System.OperationCanceledException)
        {
            if (ReferenceEquals(View, view) && _tvStatus is not null)
            {
                _tvStatus.Text = "Search cancelled.";
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Advanced Search failed ({ex.GetType().Name}).");
            if (ReferenceEquals(View, view) && _tvStatus is not null)
            {
                _tvStatus.Text = "Search failed.";
            }
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                _searchCts = null;
            }
            if (ReferenceEquals(View, view))
            {
                _isSearching = false;
                if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Gone;
                if (_btnRun is not null) _btnRun.Text = "Search (Y)";
            }
        }
    }

    private void OnResultClicked(PokemonSearchResult result)
    {
        if (Context is null) return;

        if (result.Source == SearchResultSource.Bank && result.BankEntryId is { } bankId)
        {
            (Activity as MainActivity)?.NavigateToBankEntry(bankId);
            return;
        }

        if (result.Slot is { } slot && AppSessionHolder.CurrentSession is { } session)
        {
            if (!ReferenceEquals(session, _searchedSession) || session.Revision != _searchedRevision)
            {
                InvalidateResults();
                Toast.MakeText(Context, "The save changed. Search again.", ToastLength.Short)?.Show();
                return;
            }
            if (session.GetSlot(slot).Species == 0)
            {
                Toast.MakeText(Context, "That slot is now empty.", ToastLength.Short)?.Show();
                _ = RunSearchAsync();
                return;
            }
            if (session.IsProtected(slot))
            {
                Toast.MakeText(Context, "This Box slot is protected.", ToastLength.Short)?.Show();
                return;
            }

            _lastEditedRevision = session.Revision;
            _lastEditedSlot = slot;
            AppSessionHolder.SelectedSlot = slot;
            if (slot.IsBox)
            {
                AppSessionHolder.CurrentBoxIndex = slot.BoxIndex;
            }

            AppSessionHolder.BeginEdit(session, slot);
            var intent = new Intent(Context, typeof(PokemonEditorActivity));
            intent.PutExtra(PokemonEditorActivity.ExtraInitialTab, 0);
            StartActivity(intent);
        }
    }

    private void OpenTextFilter()
    {
        if (Context is null) return;
        SearchablePickerDialog.ShowTextInput(
            Context,
            "Text Filter (empty to clear)",
            _textQuery,
            q =>
            {
                _textQuery = q.Trim();
                UpdateFilterUi();
            },
            hint: "Species, nickname, or OT...");
    }

    private void OpenSpeciesPicker()
    {
        if (Context is null) return;
        SearchablePickerDialog.Show(
            Context,
            "Filter by Species",
            SearchService.GetSpeciesOptions(),
            _species ?? 0,
            chosen =>
            {
                _species = chosen.Id == 0 ? null : (ushort)chosen.Id;
                _speciesLabel = chosen.Id == 0 ? null : chosen.Name;
                UpdateFilterUi();
            });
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

    private void CycleLegalityFilter()
    {
        _legality = _legality switch
        {
            null => LegalityStatus.Legal,
            LegalityStatus.Legal => LegalityStatus.Fishy,
            LegalityStatus.Fishy => LegalityStatus.Illegal,
            _ => null,
        };
        UpdateFilterUi();
    }

    private void OpenMovePicker()
    {
        if (Context is null) return;
        SearchablePickerDialog.Show(
            Context,
            "Filter by Move",
            SearchService.GetMoveOptions(),
            _moveId ?? 0,
            chosen =>
            {
                _moveId = chosen.Id == 0 ? null : (ushort)chosen.Id;
                _moveLabel = chosen.Id == 0 ? null : chosen.Name;
                UpdateFilterUi();
            });
    }

    private void OpenAbilityPicker()
    {
        if (Context is null) return;
        SearchablePickerDialog.Show(
            Context,
            "Filter by Ability",
            SearchService.GetAbilityOptions(),
            _abilityId ?? 0,
            chosen =>
            {
                _abilityId = chosen.Id == 0 ? null : chosen.Id;
                _abilityLabel = chosen.Id == 0 ? null : chosen.Name;
                UpdateFilterUi();
            });
    }

    private void OpenNaturePicker()
    {
        if (Context is null) return;
        SearchablePickerDialog.ShowSimpleList(
            Context,
            "Filter by Nature",
            SearchService.GetNatureOptions(),
            _nature is { } n ? (int)n : -1,
            chosen =>
            {
                _nature = chosen.Id < 0 ? null : (Nature)chosen.Id;
                _natureLabel = chosen.Id < 0 ? null : chosen.Name;
                UpdateFilterUi();
            });
    }

    private void OpenItemPicker()
    {
        if (Context is null) return;
        var options = SearchService.GetHeldItemOptions(AppSessionHolder.CurrentSession?.SaveFile);
        SearchablePickerDialog.Show(
            Context,
            "Filter by Held Item",
            options,
            -1,
            chosen =>
            {
                if (chosen.Id == -1)
                {
                    _hasHeldItem = null;
                    _heldItemName = null;
                }
                else if (chosen.Id == -2)
                {
                    _hasHeldItem = true;
                    _heldItemName = null;
                }
                else if (chosen.Id == 0)
                {
                    _hasHeldItem = false;
                    _heldItemName = null;
                }
                else
                {
                    _hasHeldItem = true;
                    _heldItemName = chosen.Name;
                }
                UpdateFilterUi();
            });
    }

    private void OpenIvFilterDialog()
    {
        if (Context is null) return;
        var dialogView = LayoutInflater.From(Context)!
            .Inflate(Resource.Layout.dialog_iv_filter, null, false)!;

        var btnPerfect = dialogView.FindViewById<TextView>(Resource.Id.btnIvFilterPerfect)!;
        var btnTotal = dialogView.FindViewById<TextView>(Resource.Id.btnIvFilterTotal)!;
        var btnHp = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinHp)!;
        var btnAtk = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinAtk)!;
        var btnDef = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinDef)!;
        var btnSpa = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinSpa)!;
        var btnSpd = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinSpd)!;
        var btnSpe = dialogView.FindViewById<TextView>(Resource.Id.btnIvMinSpe)!;

        var perfect = _minPerfectIv;
        var total = _minIvTotal;
        var hp = _minIvHp;
        var atk = _minIvAtk;
        var def = _minIvDef;
        var spa = _minIvSpa;
        var spd = _minIvSpd;
        var spe = _minIvSpe;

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
            SearchablePickerDialog.ShowNumericInput(
                Context,
                "Minimum IV/DV Total (0 = Any)",
                total ?? 0,
                0,
                186,
                val =>
                {
                    total = val == 0 ? null : val;
                    RefreshLabels();
                });
        };

        void WireStat(TextView btn, string label, Func<int?> getter, Action<int?> setter)
        {
            btn.Click += (_, _) =>
            {
                SearchablePickerDialog.ShowNumericInput(
                    Context,
                    $"Min {label} IV/DV (0 = Any)",
                    getter() ?? 0,
                    0,
                    31,
                    val =>
                    {
                        setter(val == 0 ? null : val);
                        RefreshLabels();
                    });
            };
        }

        WireStat(btnHp, "HP", () => hp, v => hp = v);
        WireStat(btnAtk, "Atk", () => atk, v => atk = v);
        WireStat(btnDef, "Def", () => def, v => def = v);
        WireStat(btnSpa, "SpA", () => spa, v => spa = v);
        WireStat(btnSpd, "SpD", () => spd, v => spd = v);
        WireStat(btnSpe, "Spe", () => spe, v => spe = v);

        RefreshLabels();

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle("IV / DV Filter");
        builder.SetView(dialogView);
        builder.SetPositiveButton("Apply", (_, _) =>
        {
            _minPerfectIv = perfect;
            _minIvTotal = total;
            _minIvHp = hp;
            _minIvAtk = atk;
            _minIvDef = def;
            _minIvSpa = spa;
            _minIvSpd = spd;
            _minIvSpe = spe;
            UpdateFilterUi();
        });
        builder.SetNeutralButton("Clear IVs", (_, _) =>
        {
            _minPerfectIv = null;
            _minIvTotal = null;
            _minIvHp = null;
            _minIvAtk = null;
            _minIvDef = null;
            _minIvSpa = null;
            _minIvSpd = null;
            _minIvSpe = null;
            UpdateFilterUi();
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
            btnPerfect.RequestFocus();
        }
    }

    private void UpdateFilterUi()
    {
        if (Context is null) return;
        var hasSave = AppSessionHolder.CurrentSession is not null;

        StyleScopeChip(_btnScopeParty, hasSave && _scopeParty, enabled: hasSave);
        StyleScopeChip(_btnScopeBoxes, hasSave && _scopeBoxes, enabled: hasSave);
        StyleScopeChip(_btnScopeBank, _scopeBank, enabled: true);

        SetFilterRowText(_btnFilterText, string.IsNullOrEmpty(_textQuery) ? "Text: Any" : $"Text: {_textQuery}", !string.IsNullOrEmpty(_textQuery));
        SetFilterRowText(_btnFilterSpecies, _speciesLabel is not null ? $"Species: {_speciesLabel}" : "Species: Any", _species.HasValue);

        var shinyText = _isShiny switch
        {
            true => "Shiny: ★ Shiny Only",
            false => "Shiny: Non-Shiny",
            _ => "Shiny: Any",
        };
        SetFilterRowText(_btnFilterShiny, shinyText, _isShiny.HasValue);

        SetFilterRowText(_btnFilterGen, _generation is { } g ? $"Gen: Gen {g}" : "Gen: Any", _generation.HasValue);
        SetFilterRowText(_btnFilterLegality, _legality is { } l ? $"Legality: {l}" : "Legality: Any", _legality.HasValue);

        var criteria = BuildCriteria();
        var ivText = _minPerfectIv is { } perf
            ? $"IVs/DVs: {perf}+ Max"
            : criteria.HasAnyIvFilter ? "IVs/DVs: Custom*" : "IVs / DVs: Any";
        SetFilterRowText(_btnFilterIvs, ivText, criteria.HasAnyIvFilter);

        SetFilterRowText(_btnFilterMove, _moveLabel is not null ? $"Move: {_moveLabel}" : "Move: Any", _moveId.HasValue);
        SetFilterRowText(_btnFilterAbility, _abilityLabel is not null ? $"Ability: {_abilityLabel}" : "Ability: Any", _abilityId.HasValue);
        SetFilterRowText(_btnFilterNature, _natureLabel is not null ? $"Nature: {_natureLabel}" : "Nature: Any", _nature.HasValue);

        var itemText = _heldItemName is not null
            ? $"Item: {_heldItemName}"
            : _hasHeldItem == true
                ? "Item: Holding Any"
                : _hasHeldItem == false
                    ? "Item: None"
                    : "Held Item: Any";
        SetFilterRowText(_btnFilterItem, itemText, _hasHeldItem.HasValue || _heldItemName is not null);
    }

    private void StyleScopeChip(TextView? chip, bool active, bool enabled)
    {
        if (chip is null || Context is null) return;
        chip.Alpha = enabled ? 1f : 0.45f;
        chip.SetBackgroundResource(active ? Resource.Drawable.bg_pill_selected : Resource.Drawable.bg_button_secondary);
        chip.SetTextColor(UiHelpers.GetThemeColor(Context, active ? Resource.Color.accent_focus : Resource.Color.text_secondary));
    }

    private void SetFilterRowText(TextView? row, string text, bool active)
    {
        if (row is null || Context is null) return;
        row.Text = text;
        row.SetTextColor(UiHelpers.GetThemeColor(
            Context,
            active ? Resource.Color.accent_focus : Resource.Color.text_primary));
    }

    private void FocusFirstResult(int position = 0)
    {
        if (_rvResults is null || _adapter is null || _adapter.ItemCount == 0)
        {
            return;
        }

        var grid = _rvResults;
        grid.ScrollToPosition(position);
        grid.Post(() =>
        {
            if (!ReferenceEquals(grid, _rvResults) || IsHidden || ParentFragment?.IsHidden == true) return;
            var vh = grid.FindViewHolderForAdapterPosition(position);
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
            // Ignore disposed CTS.
        }
    }
}
