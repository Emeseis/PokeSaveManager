using System.Globalization;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Pokedex;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class PokedexFragment : Fragment, IGamepadKeyHandler
{
    private TextView? _btnBack;
    private TextView? _btnFilterAll;
    private TextView? _btnFilterCaught;
    private TextView? _btnFilterSeen;
    private TextView? _btnFilterUnseen;
    private TextView? _btnSearch;
    private TextView? _btnBatch;

    private RecyclerView? _rvEntries;
    private TextView? _tvEmpty;
    private TextView? _tvFooter;

    private ImageView? _ivDetailSprite;
    private TextView? _tvDetailTitle;
    private TextView? _tvDetailMode;
    private TextView? _btnToggleSeen;
    private TextView? _btnToggleCaught;

    private LinearLayout? _llGen3Unown;
    private TextView? _btnUnownForm;

    private LinearLayout? _llSpinda;
    private TextView? _btnSpindaPid;
    private TextView? _btnSpindaRandom;

    private LinearLayout? _llGenderShiny;
    private TextView? _tvGenderHeader;
    private TextView? _btnMaleNormal;
    private TextView? _btnFemaleNormal;
    private LinearLayout? _llShinyRow;
    private TextView? _btnMaleShiny;
    private TextView? _btnFemaleShiny;

    private LinearLayout? _llForms;
    private TextView? _btnEditForms;

    private LinearLayout? _llLanguages;
    private LinearLayout? _llLangRow1;
    private LinearLayout? _llLangRow2;

    private PokedexListAdapter? _adapter;
    private PokedexOverview? _overview;
    private PokedexEntryDetail? _currentDetail;
    private PokedexFilterStatus _filterStatus = PokedexFilterStatus.All;
    private string _searchQuery = string.Empty;
    private ushort _selectedSpecies = 1;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_pokedex, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnDexBack);
        _btnFilterAll = view.FindViewById<TextView>(Resource.Id.btnDexFilterAll);
        _btnFilterCaught = view.FindViewById<TextView>(Resource.Id.btnDexFilterCaught);
        _btnFilterSeen = view.FindViewById<TextView>(Resource.Id.btnDexFilterSeen);
        _btnFilterUnseen = view.FindViewById<TextView>(Resource.Id.btnDexFilterUnseen);
        _btnSearch = view.FindViewById<TextView>(Resource.Id.btnDexSearch);
        _btnBatch = view.FindViewById<TextView>(Resource.Id.btnDexBatch);

        _rvEntries = view.FindViewById<RecyclerView>(Resource.Id.rvDexEntries);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvDexEmpty);
        _tvFooter = view.FindViewById<TextView>(Resource.Id.tvDexFooter);

        _ivDetailSprite = view.FindViewById<ImageView>(Resource.Id.ivDexDetailSprite);
        _tvDetailTitle = view.FindViewById<TextView>(Resource.Id.tvDexDetailTitle);
        _tvDetailMode = view.FindViewById<TextView>(Resource.Id.tvDexDetailMode);
        _btnToggleSeen = view.FindViewById<TextView>(Resource.Id.btnDexToggleSeen);
        _btnToggleCaught = view.FindViewById<TextView>(Resource.Id.btnDexToggleCaught);

        _llGen3Unown = view.FindViewById<LinearLayout>(Resource.Id.llDexGen3Unown);
        _btnUnownForm = view.FindViewById<TextView>(Resource.Id.btnDexUnownForm);

        _llSpinda = view.FindViewById<LinearLayout>(Resource.Id.llDexSpinda);
        _btnSpindaPid = view.FindViewById<TextView>(Resource.Id.btnDexSpindaPid);
        _btnSpindaRandom = view.FindViewById<TextView>(Resource.Id.btnDexSpindaRandom);

        _llGenderShiny = view.FindViewById<LinearLayout>(Resource.Id.llDexGenderShiny);
        _tvGenderHeader = view.FindViewById<TextView>(Resource.Id.tvDexGenderHeader);
        _btnMaleNormal = view.FindViewById<TextView>(Resource.Id.btnDexMaleNormal);
        _btnFemaleNormal = view.FindViewById<TextView>(Resource.Id.btnDexFemaleNormal);
        _llShinyRow = view.FindViewById<LinearLayout>(Resource.Id.llDexShinyRow);
        _btnMaleShiny = view.FindViewById<TextView>(Resource.Id.btnDexMaleShiny);
        _btnFemaleShiny = view.FindViewById<TextView>(Resource.Id.btnDexFemaleShiny);

        _llForms = view.FindViewById<LinearLayout>(Resource.Id.llDexForms);
        _btnEditForms = view.FindViewById<TextView>(Resource.Id.btnDexEditForms);

        _llLanguages = view.FindViewById<LinearLayout>(Resource.Id.llDexLanguages);
        _llLangRow1 = view.FindViewById<LinearLayout>(Resource.Id.llDexLangRow1);
        _llLangRow2 = view.FindViewById<LinearLayout>(Resource.Id.llDexLangRow2);

        _adapter = new PokedexListAdapter(OnEntryFocused, OnEntryClicked);
        if (_rvEntries is not null && Context is not null)
        {
            _rvEntries.SetLayoutManager(new LinearLayoutManager(Context));
            _rvEntries.SetItemAnimator(null);
            _rvEntries.SetAdapter(_adapter);
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnFilterAll is not null) _btnFilterAll.Click += (_, _) => SetFilter(PokedexFilterStatus.All);
        if (_btnFilterCaught is not null) _btnFilterCaught.Click += (_, _) => SetFilter(PokedexFilterStatus.Caught);
        if (_btnFilterSeen is not null) _btnFilterSeen.Click += (_, _) => SetFilter(PokedexFilterStatus.SeenOnly);
        if (_btnFilterUnseen is not null) _btnFilterUnseen.Click += (_, _) => SetFilter(PokedexFilterStatus.Unseen);
        if (_btnSearch is not null) _btnSearch.Click += (_, _) => OpenSearchDialog();
        if (_btnBatch is not null) _btnBatch.Click += (_, _) => ShowBatchMenuDialog();

        if (_btnToggleSeen is not null) _btnToggleSeen.Click += (_, _) => ToggleCurrentSeen();
        if (_btnToggleCaught is not null) _btnToggleCaught.Click += (_, _) => ToggleCurrentCaught();
        if (_btnUnownForm is not null) _btnUnownForm.Click += (_, _) => ShowGen3UnownPicker();
        if (_btnSpindaPid is not null) _btnSpindaPid.Click += (_, _) => ShowSpindaPidInput();
        if (_btnSpindaRandom is not null) _btnSpindaRandom.Click += (_, _) => RandomizeSpindaPid();
        if (_btnMaleNormal is not null) _btnMaleNormal.Click += (_, _) => ToggleGenderShinyFlag(0);
        if (_btnFemaleNormal is not null) _btnFemaleNormal.Click += (_, _) => ToggleGenderShinyFlag(1);
        if (_btnMaleShiny is not null) _btnMaleShiny.Click += (_, _) => ToggleGenderShinyFlag(2);
        if (_btnFemaleShiny is not null) _btnFemaleShiny.Click += (_, _) => ToggleGenderShinyFlag(3);
        if (_btnEditForms is not null) _btnEditForms.Click += (_, _) => ShowFormsDialog();

        ReloadAll();
        _rvEntries?.Post(() =>
        {
            var vh = _rvEntries.FindViewHolderForAdapterPosition(0);
            vh?.ItemView?.RequestFocus();
        });
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            var prev = ((int)_filterStatus + 3) % 4;
            SetFilter((PokedexFilterStatus)prev);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            var next = ((int)_filterStatus + 1) % 4;
            SetFilter((PokedexFilterStatus)next);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            ToggleCurrentSeen();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            ShowBatchMenuDialog();
            return true;
        }

        return false;
    }

    private void ReloadAll()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
            return;
        }

        _overview = AppSessionHolder.PokedexService.GetOverview(session);
        if (_selectedSpecies == 0 || _selectedSpecies > _overview.MaxSpecies)
        {
            _selectedSpecies = 1;
        }

        ApplyFilterAndBind();
        LoadDetail(_selectedSpecies);
        UpdateFooter();
    }

    private void SetFilter(PokedexFilterStatus status)
    {
        _filterStatus = status;
        ApplyFilterAndBind();
    }

    private void ApplyFilterAndBind()
    {
        if (_overview is null || Context is null)
        {
            return;
        }

        var filtered = AppSessionHolder.PokedexService.FilterEntries(_overview.Entries, _filterStatus, _searchQuery);
        if (filtered.Count > 0 && !filtered.Any(e => e.Species == _selectedSpecies))
        {
            _selectedSpecies = filtered[0].Species;
            LoadDetail(_selectedSpecies);
        }

        _adapter?.SubmitList(filtered, _selectedSpecies);

        if (_tvEmpty is not null)
        {
            _tvEmpty.Visibility = filtered.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }

        if (_btnSearch is not null)
        {
            _btnSearch.Text = string.IsNullOrEmpty(_searchQuery) ? "Find" : "Find*";
        }

        UpdateFilterPills();
    }

    private void UpdateFilterPills()
    {
        if (Context is null) return;
        SetPillStyle(_btnFilterAll, _filterStatus == PokedexFilterStatus.All, Resource.Color.accent_focus);
        SetPillStyle(_btnFilterCaught, _filterStatus == PokedexFilterStatus.Caught, Resource.Color.status_legal);
        SetPillStyle(_btnFilterSeen, _filterStatus == PokedexFilterStatus.SeenOnly, Resource.Color.status_fishy);
        SetPillStyle(_btnFilterUnseen, _filterStatus == PokedexFilterStatus.Unseen, Resource.Color.text_secondary);
    }

    private void SetPillStyle(TextView? pill, bool selected, int colorRes)
    {
        if (pill is null || Context is null) return;
        pill.SetBackgroundResource(selected
            ? Resource.Drawable.bg_pill_selected
            : Resource.Drawable.bg_button_secondary);
        pill.SetTextColor(UiHelpers.GetThemeColor(Context, colorRes));
    }

    private void OnEntryFocused(PokedexEntrySummary entry)
    {
        _selectedSpecies = entry.Species;
        LoadDetail(entry.Species);
    }

    private void OnEntryClicked(PokedexEntrySummary entry)
    {
        _selectedSpecies = entry.Species;
        ToggleCurrentCaught();
    }

    private void LoadDetail(ushort species)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _overview is null || species == 0 || species > _overview.MaxSpecies)
        {
            return;
        }

        _currentDetail = AppSessionHolder.PokedexService.GetEntryDetail(session, species);
        BindDetail(_currentDetail);
    }

    private void BindDetail(PokedexEntryDetail detail)
    {
        if (Context is null || _overview is null) return;

        SpriteCache.Bind(_ivDetailSprite, detail.SpritePath);
        if (_tvDetailTitle is not null) _tvDetailTitle.Text = $"#{detail.Species:000} {detail.SpeciesName}";
        if (_tvDetailMode is not null) _tvDetailMode.Text = _overview.Capabilities.ModeSummary;

        StyleToggleButton(_btnToggleSeen, detail.Seen, "Seen: ON", "Seen: OFF", Resource.Color.status_fishy);
        StyleToggleButton(_btnToggleCaught, detail.Caught, "Caught: ON", "Caught: OFF", Resource.Color.status_legal);

        // Gen 3 Unown
        if (_llGen3Unown is not null)
        {
            _llGen3Unown.Visibility = detail.HasUnownPid ? ViewStates.Visible : ViewStates.Gone;
            if (detail.HasUnownPid && _btnUnownForm is not null)
            {
                var label = detail.UnownForm < PokedexService.UnownFormLabels.Length
                    ? PokedexService.UnownFormLabels[detail.UnownForm]
                    : detail.UnownForm.ToString();
                _btnUnownForm.Text = $"Unown Letter: {label} (0x{detail.UnownPid:X8})";
            }
        }

        // Gen 3-5 Spinda
        if (_llSpinda is not null)
        {
            _llSpinda.Visibility = detail.HasSpindaPid ? ViewStates.Visible : ViewStates.Gone;
            if (detail.HasSpindaPid && _btnSpindaPid is not null)
            {
                _btnSpindaPid.Text = $"0x{detail.SpindaPid:X8}";
            }
        }

        // Gen 4–7 Gender & Shiny
        var showGender = detail.Mode is PokedexGenerationMode.Gen4Zukan
            or PokedexGenerationMode.Gen5Zukan
            or PokedexGenerationMode.Gen6Zukan
            or PokedexGenerationMode.Gen7Zukan;
        if (_llGenderShiny is not null)
        {
            _llGenderShiny.Visibility = showGender ? ViewStates.Visible : ViewStates.Gone;
        }

        if (showGender)
        {
            var hasShiny = detail.Mode is PokedexGenerationMode.Gen5Zukan
                or PokedexGenerationMode.Gen6Zukan
                or PokedexGenerationMode.Gen7Zukan;
            if (_tvGenderHeader is not null)
            {
                _tvGenderHeader.Text = detail.Mode switch
                {
                    PokedexGenerationMode.Gen7Zukan => "Seen Gender & Shiny (Zukan7)",
                    PokedexGenerationMode.Gen6Zukan => "Seen Gender & Shiny (Zukan6)",
                    PokedexGenerationMode.Gen5Zukan => "Seen Gender & Shiny (Zukan5)",
                    _ => "Seen Gender (Zukan4)",
                };
            }

            var allowMale = !detail.OnlyFemale;
            var allowFemale = !detail.OnlyMale && !detail.Genderless;
            var maleLabel = detail.Genderless ? "Genderless" : "♂ Male";

            ConfigureGenderButton(_btnMaleNormal, allowMale, detail.SeenMale, maleLabel, Resource.Color.gender_male);
            ConfigureGenderButton(_btnFemaleNormal, allowFemale, detail.SeenFemale, "♀ Female", Resource.Color.gender_female);

            if (_llShinyRow is not null)
            {
                _llShinyRow.Visibility = hasShiny ? ViewStates.Visible : ViewStates.Gone;
            }
            if (hasShiny)
            {
                var shinyMaleLabel = detail.Genderless ? "★ Shiny" : "★♂ Shiny";
                ConfigureGenderButton(_btnMaleShiny, allowMale, detail.SeenShinyMale, shinyMaleLabel, Resource.Color.status_fishy);
                ConfigureGenderButton(_btnFemaleShiny, allowFemale, detail.SeenShinyFemale, "★♀ Shiny", Resource.Color.status_fishy);
            }
        }

        // Gen 4 / Gen 5 Forms
        if (_llForms is not null)
        {
            var hasForms = detail.Forms.Count > 0;
            _llForms.Visibility = hasForms ? ViewStates.Visible : ViewStates.Gone;
            if (hasForms && _btnEditForms is not null)
            {
                var seenForms = detail.Forms.Count(f => f.SeenNormal || f.SeenShiny);
                _btnEditForms.Text = $"Forms: {seenForms}/{detail.Forms.Count} Seen — Edit...";
            }
        }

        // Gen 4 / Gen 5 Languages
        if (_llLanguages is not null)
        {
            var showLang = detail.SupportsLanguages && detail.Languages.Count > 0;
            _llLanguages.Visibility = showLang ? ViewStates.Visible : ViewStates.Gone;
            if (showLang)
            {
                BuildLanguageChips(detail);
            }
        }
    }

    private void BuildLanguageChips(PokedexEntryDetail detail)
    {
        if (_llLangRow1 is null || _llLangRow2 is null || Context is null) return;
        _llLangRow1.RemoveAllViews();
        _llLangRow2.RemoveAllViews();

        var heightPx = UiHelpers.DpToPx(Resources, 26);
        var marginPx = UiHelpers.DpToPx(Resources, 3);
        var row1Limit = detail.Languages.Count > 8 ? 5 : 4;
        var chipTextSize = detail.Languages.Count > 8 ? 9f : 10f;

        for (var i = 0; i < detail.Languages.Count; i++)
        {
            var lang = detail.Languages[i];
            var targetRow = i < row1Limit ? _llLangRow1 : _llLangRow2;

            var chip = new TextView(Context)
            {
                Text = lang.Code,
                TextSize = chipTextSize,
                Gravity = GravityFlags.Center,
                Clickable = true,
                Focusable = true,
            };
            chip.SetTypeface(null, global::Android.Graphics.TypefaceStyle.Bold);
            chip.SetBackgroundResource(lang.IsSet
                ? Resource.Drawable.bg_pill_selected
                : Resource.Drawable.bg_button_secondary);
            chip.SetTextColor(UiHelpers.GetThemeColor(
                Context,
                lang.IsSet ? Resource.Color.accent_focus : Resource.Color.text_muted));

            var lp = new LinearLayout.LayoutParams(0, heightPx, 1f);
            lp.SetMargins(0, 0, marginPx, 0);
            chip.LayoutParameters = lp;

            chip.Click += (_, _) =>
            {
                var session = AppSessionHolder.CurrentSession;
                if (session is null) return;
                _currentDetail = AppSessionHolder.PokedexService.SetLanguageFlag(
                    session,
                    detail.Species,
                    lang.BitIndex,
                    lang.LanguageId,
                    !lang.IsSet);
                AppSessionHolder.NotifySessionStateChanged();
                BindDetail(_currentDetail);
            };

            targetRow.AddView(chip);
        }
    }

    private void StyleToggleButton(TextView? btn, bool active, string onText, string offText, int onColorRes)
    {
        if (btn is null || Context is null) return;
        btn.Text = active ? onText : offText;
        btn.SetBackgroundResource(active ? Resource.Drawable.bg_pill_selected : Resource.Drawable.bg_button_secondary);
        btn.SetTextColor(UiHelpers.GetThemeColor(Context, active ? onColorRes : Resource.Color.text_secondary));
    }

    private void ConfigureGenderButton(TextView? btn, bool allowed, bool active, string label, int onColorRes)
    {
        if (btn is null || Context is null) return;
        btn.Visibility = allowed ? ViewStates.Visible : ViewStates.Gone;
        if (!allowed) return;
        btn.Text = active ? $"● {label}" : label;
        btn.SetBackgroundResource(active ? Resource.Drawable.bg_pill_selected : Resource.Drawable.bg_button_secondary);
        btn.SetTextColor(UiHelpers.GetThemeColor(Context, active ? onColorRes : Resource.Color.text_secondary));
    }

    private void ToggleCurrentSeen()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _overview is null) return;

        _currentDetail = AppSessionHolder.PokedexService.ToggleSeen(session, _selectedSpecies);
        AfterSingleEntryMutation();
    }

    private void ToggleCurrentCaught()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _overview is null) return;

        _currentDetail = AppSessionHolder.PokedexService.ToggleCaught(session, _selectedSpecies);
        AfterSingleEntryMutation();
    }

    private void ToggleGenderShinyFlag(int flagIndex)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _currentDetail is null) return;

        var m = _currentDetail.SeenMale;
        var f = _currentDetail.SeenFemale;
        var sm = _currentDetail.SeenShinyMale;
        var sf = _currentDetail.SeenShinyFemale;

        switch (flagIndex)
        {
            case 0: m = !m; break;
            case 1: f = !f; break;
            case 2: sm = !sm; break;
            case 3: sf = !sf; break;
        }

        _currentDetail = AppSessionHolder.PokedexService.SetGenderShinyFlags(
            session,
            _currentDetail.Species,
            m, f, sm, sf);
        AfterSingleEntryMutation();
    }

    private void AfterSingleEntryMutation()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _currentDetail is null) return;

        AppSessionHolder.NotifySessionStateChanged();
        _overview = AppSessionHolder.PokedexService.GetOverview(session);
        var updatedSummary = _overview.Entries.FirstOrDefault(e => e.Species == _currentDetail.Species);
        if (updatedSummary is not null)
        {
            _adapter?.UpdateSingle(updatedSummary);
        }

        BindDetail(_currentDetail);
        UpdateFooter();
    }

    private void UpdateFooter()
    {
        if (_tvFooter is null || _overview is null) return;
        var natSuffix = _overview.Capabilities.SupportsNationalDex
            ? $" • NatDex: {(_overview.NationalDexUnlocked ? "ON" : "OFF")}"
            : string.Empty;
        _tvFooter.Text =
            $"Seen: {_overview.SeenCount}/{_overview.MaxSpecies} • " +
            $"Caught: {_overview.CaughtCount}/{_overview.MaxSpecies}{natSuffix} • " +
            "A: Caught • X: Seen • Y: Batch • L1/R1: Filter • B: Hub";
    }

    private void OpenSearchDialog()
    {
        if (Context is null) return;
        SearchablePickerDialog.ShowTextInput(
            Context,
            "Filter Pokédex (empty to clear)",
            _searchQuery,
            q =>
            {
                _searchQuery = q.Trim();
                ApplyFilterAndBind();
            },
            hint: "Species name or #...");
    }

    private void ShowGen3UnownPicker()
    {
        if (Context is null || _currentDetail is null) return;
        var options = PokedexService.UnownFormLabels
            .Select((label, idx) => new PickerOption(idx, $"Unown {label}"))
            .ToList();

        SearchablePickerDialog.ShowSimpleList(
            Context,
            "Gen 3 Unown Pokédex Form",
            options,
            _currentDetail.UnownForm,
            chosen =>
            {
                var session = AppSessionHolder.CurrentSession;
                if (session is null) return;
                _currentDetail = AppSessionHolder.PokedexService.SetGen3UnownForm(session, (byte)chosen.Id);
                AfterSingleEntryMutation();
            });
    }

    private void ShowSpindaPidInput()
    {
        if (Context is null || _currentDetail is null) return;
        SearchablePickerDialog.ShowTextInput(
            Context,
            "Spinda Spot PID (Hex)",
            $"{_currentDetail.SpindaPid:X8}",
            text =>
            {
                var cleaned = text.Trim().Replace("0x", string.Empty, StringComparison.OrdinalIgnoreCase);
                if (!uint.TryParse(cleaned, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var pid))
                {
                    Toast.MakeText(Context, "Invalid hexadecimal PID.", ToastLength.Short)?.Show();
                    return;
                }

                var session = AppSessionHolder.CurrentSession;
                if (session is null) return;
                _currentDetail = AppSessionHolder.PokedexService.SetSpindaPid(session, pid);
                AfterSingleEntryMutation();
            },
            hint: "e.g. F17CC83C");
    }

    private void RandomizeSpindaPid()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        var pid = (uint)Random.Shared.NextInt64(0, (long)uint.MaxValue + 1);
        _currentDetail = AppSessionHolder.PokedexService.SetSpindaPid(session, pid);
        AfterSingleEntryMutation();
    }

    private void ShowFormsDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (Context is null || session is null || _currentDetail is null || _currentDetail.Forms.Count == 0)
        {
            return;
        }

        var detail = _currentDetail;
        var hasShiny = detail.Mode is PokedexGenerationMode.Gen5Zukan
            or PokedexGenerationMode.Gen6Zukan
            or PokedexGenerationMode.Gen7Zukan;
        var labels = detail.Forms.Select(f =>
        {
            if (hasShiny)
            {
                var n = f.SeenNormal ? "●" : "○";
                var s = f.SeenShiny ? "★" : "☆";
                return $"{f.Name}  [{n} Normal  {s} Shiny]";
            }
            return $"{(f.SeenNormal ? "●" : "○")} {f.Name}";
        }).ToArray();

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle($"{detail.SpeciesName} Forms");
        builder.SetItems(labels, (_, args) =>
        {
            if ((uint)args.Which >= (uint)detail.Forms.Count) return;
            var f = detail.Forms[args.Which];
            if (hasShiny)
            {
                // Cycle: None -> Normal -> Normal+Shiny -> None
                var (nextN, nextS) = (f.SeenNormal, f.SeenShiny) switch
                {
                    (false, false) => (true, false),
                    (true, false) => (true, true),
                    _ => (false, false),
                };
                _currentDetail = AppSessionHolder.PokedexService.SetFormSeen(session, detail.Species, f.FormIndex, nextN, nextS);
            }
            else
            {
                _currentDetail = AppSessionHolder.PokedexService.SetFormSeen(session, detail.Species, f.FormIndex, !f.SeenNormal);
            }

            AfterSingleEntryMutation();
            ShowFormsDialog();
        });
        builder.SetPositiveButton("Mark All", (_, _) =>
        {
            _currentDetail = AppSessionHolder.PokedexService.SetAllFormsSeen(session, detail.Species, seen: true, includeShiny: hasShiny);
            AfterSingleEntryMutation();
        });
        builder.SetNeutralButton("Clear Forms", (_, _) =>
        {
            _currentDetail = AppSessionHolder.PokedexService.SetAllFormsSeen(session, detail.Species, seen: false);
            AfterSingleEntryMutation();
        });
        builder.SetNegativeButton("Close", (_, _) => { });

        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }

    private void ShowBatchMenuDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (Context is null || session is null || _overview is null)
        {
            return;
        }

        var items = new List<string>
        {
            "Sync from Owned (Party + Boxes)",
            "Mark Seen All",
            "Mark Caught All",
            "Clear All Pokédex Data",
        };

        if (_overview.Capabilities.SupportsNationalDex)
        {
            items.Add($"National Dex: {(_overview.NationalDexUnlocked ? "Turn OFF" : "Turn ON")}");
        }

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle("Pokédex Batch Actions");
        builder.SetItems(items.ToArray(), (_, args) =>
        {
            switch (args.Which)
            {
                case 0:
                    var synced = AppSessionHolder.PokedexService.SyncFromOwned(session);
                    AppSessionHolder.NotifySessionStateChanged();
                    ReloadAll();
                    Toast.MakeText(
                        Context,
                        $"Synced {synced.AffectedCount} owned species (Caught: {synced.CaughtCount}/{synced.MaxSpecies}).",
                        ToastLength.Short)?.Show();
                    break;

                case 1:
                    UiHelpers.ShowConfirmationDialog(
                        Context,
                        "Mark Seen All?",
                        $"Mark all {_overview.MaxSpecies} species as Seen?",
                        "Mark Seen All",
                        "Cancel",
                        () =>
                        {
                            var res = AppSessionHolder.PokedexService.MarkSeenAll(session);
                            AppSessionHolder.NotifySessionStateChanged();
                            ReloadAll();
                            Toast.MakeText(Context, $"Marked {res.SeenCount}/{res.MaxSpecies} species as Seen.", ToastLength.Short)?.Show();
                        });
                    break;

                case 2:
                    UiHelpers.ShowConfirmationDialog(
                        Context,
                        "Mark Caught All?",
                        $"Mark all {_overview.MaxSpecies} species as Seen and Caught?",
                        "Mark Caught All",
                        "Cancel",
                        () =>
                        {
                            var res = AppSessionHolder.PokedexService.MarkCaughtAll(session);
                            AppSessionHolder.NotifySessionStateChanged();
                            ReloadAll();
                            Toast.MakeText(Context, $"Marked {res.CaughtCount}/{res.MaxSpecies} species as Caught.", ToastLength.Short)?.Show();
                        });
                    break;

                case 3:
                    UiHelpers.ShowConfirmationDialog(
                        Context,
                        "Clear All Pokédex Data?",
                        "Clear all Seen, Caught, and Form flags in the Pokédex?",
                        "Clear All",
                        "Cancel",
                        () =>
                        {
                            AppSessionHolder.PokedexService.ClearAll(session);
                            AppSessionHolder.NotifySessionStateChanged();
                            ReloadAll();
                            Toast.MakeText(Context, "Pokédex cleared.", ToastLength.Short)?.Show();
                        });
                    break;

                case 4:
                    var nextState = !_overview.NationalDexUnlocked;
                    AppSessionHolder.PokedexService.SetNationalDex(session, nextState);
                    AppSessionHolder.NotifySessionStateChanged();
                    ReloadAll();
                    Toast.MakeText(Context, $"National Dex {(nextState ? "enabled" : "disabled")}.", ToastLength.Short)?.Show();
                    break;
            }
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        if (builder.Show() is { } dlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(dlg);
        }
    }
}
