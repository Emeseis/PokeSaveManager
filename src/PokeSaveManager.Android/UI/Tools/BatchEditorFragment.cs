using System.Globalization;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Batch;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Search;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class BatchEditorFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";
    private static bool? _advancedReflectionAvailable;

    private TextView? _btnBack;
    private TextView? _btnScope;
    private TextView? _btnBoxPick;
    private TextView? _btnFilters;
    private TextView? _btnEggs;
    private TextView? _btnScript;
    private TextView? _btnDryRunTop;

    private TextView? _btnPresetSyncOt;
    private TextView? _btnPresetMaxFriend;
    private TextView? _btnPresetClearItems;
    private TextView? _btnPresetHealPp;
    private TextView? _btnPresetMore;
    private TextView? _btnAddRule;
    private TextView? _tvGenNote;

    private TextView? _tvStatus;
    private ProgressBar? _pbProgress;
    private RecyclerView? _rvRules;
    private TextView? _tvEmpty;
    private TextView? _btnClearQueue;
    private TextView? _btnDryRunBottom;

    private BatchRuleAdapter? _adapter;
    private CancellationTokenSource? _dryRunCts;
    private bool _isRunning;

    private BatchEditScope _scope = BatchEditScope.AllSave;
    private int _boxIndex;
    private bool _includeEggs;
    private PokemonSearchCriteria _filter = new(Scope: SearchScope.Save);
    private readonly List<BatchRule> _rules = [];
    private string _advancedScript = string.Empty;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_batch, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnBatchBack);
        _btnScope = view.FindViewById<TextView>(Resource.Id.btnBatchScope);
        _btnBoxPick = view.FindViewById<TextView>(Resource.Id.btnBatchBoxPick);
        _btnFilters = view.FindViewById<TextView>(Resource.Id.btnBatchFilters);
        _btnEggs = view.FindViewById<TextView>(Resource.Id.btnBatchEggs);
        _btnScript = view.FindViewById<TextView>(Resource.Id.btnBatchScript);
        _btnDryRunTop = view.FindViewById<TextView>(Resource.Id.btnBatchDryRunTop);

        _btnPresetSyncOt = view.FindViewById<TextView>(Resource.Id.btnPresetSyncOt);
        _btnPresetMaxFriend = view.FindViewById<TextView>(Resource.Id.btnPresetMaxFriend);
        _btnPresetClearItems = view.FindViewById<TextView>(Resource.Id.btnPresetClearItems);
        _btnPresetHealPp = view.FindViewById<TextView>(Resource.Id.btnPresetHealPp);
        _btnPresetMore = view.FindViewById<TextView>(Resource.Id.btnPresetMore);
        _btnAddRule = view.FindViewById<TextView>(Resource.Id.btnBatchAddRule);
        _tvGenNote = view.FindViewById<TextView>(Resource.Id.tvBatchGenNote);

        _tvStatus = view.FindViewById<TextView>(Resource.Id.tvBatchStatus);
        _pbProgress = view.FindViewById<ProgressBar>(Resource.Id.pbBatchProgress);
        _rvRules = view.FindViewById<RecyclerView>(Resource.Id.rvBatchRules);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvBatchEmpty);
        _btnClearQueue = view.FindViewById<TextView>(Resource.Id.btnBatchClearQueue);
        _btnDryRunBottom = view.FindViewById<TextView>(Resource.Id.btnBatchDryRunBottom);

        _boxIndex = AppSessionHolder.CurrentBoxIndex;

        _adapter = new BatchRuleAdapter(OnRuleRowClicked);
        if (_rvRules is not null && Context is not null)
        {
            _rvRules.SetLayoutManager(new LinearLayoutManager(Context));
            _rvRules.SetItemAnimator(null);
            _rvRules.SetAdapter(_adapter);
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnScope is not null) _btnScope.Click += (_, _) => OpenScopePicker();
        if (_btnBoxPick is not null) _btnBoxPick.Click += (_, _) => OpenBoxPicker();
        if (_btnFilters is not null) _btnFilters.Click += (_, _) => OpenFilterDialog();
        if (_btnEggs is not null) _btnEggs.Click += (_, _) => ToggleEggs();
        if (_btnScript is not null) _btnScript.Click += (_, _) => OpenAdvancedScriptMenu();
        if (_btnDryRunTop is not null) _btnDryRunTop.Click += (_, _) => _ = RunDryRunAsync();
        if (_btnDryRunBottom is not null) _btnDryRunBottom.Click += (_, _) => _ = RunDryRunAsync();
        if (_btnClearQueue is not null) _btnClearQueue.Click += (_, _) => RequestClearQueue();

        if (_btnPresetSyncOt is not null) _btnPresetSyncOt.Click += (_, _) => LoadPreset(BatchPresetId.SyncOtToSave);
        if (_btnPresetMaxFriend is not null) _btnPresetMaxFriend.Click += (_, _) => LoadPreset(BatchPresetId.MaxFriendship);
        if (_btnPresetClearItems is not null) _btnPresetClearItems.Click += (_, _) => LoadPreset(BatchPresetId.ClearHeldItems);
        if (_btnPresetHealPp is not null) _btnPresetHealPp.Click += (_, _) => LoadPreset(BatchPresetId.HealPp);
        if (_btnPresetMore is not null) _btnPresetMore.Click += (_, _) => OpenMorePresetsPicker();
        if (_btnAddRule is not null) _btnAddRule.Click += (_, _) => OpenCategoryPicker();

        RefreshUi();
        _btnPresetSyncOt?.RequestFocus();
    }

    public override void OnDestroyView()
    {
        CancelDryRun();
        base.OnDestroyView();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsCancel(keyCode) && _isRunning)
        {
            CancelDryRun();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            _ = RunDryRunAsync();
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            RequestClearQueue();
            return true;
        }

        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            _btnPresetSyncOt?.RequestFocus();
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            FocusQueue();
            return true;
        }

        return false;
    }

    private void OpenScopePicker()
    {
        if (Context is null || AppSessionHolder.CurrentSession is not { } session) return;
        var boxLabel = $"Box {Math.Clamp(_boxIndex, 0, Math.Max(0, session.BoxCount - 1)) + 1}";
        List<PickerOption> options =
        [
            new((int)BatchEditScope.Party, "Party Only"),
            new((int)BatchEditScope.CurrentBox, $"Current Box ({boxLabel})"),
            new((int)BatchEditScope.AllBoxes, "All Boxes"),
            new((int)BatchEditScope.PartyAndCurrentBox, $"Party + {boxLabel}"),
            new((int)BatchEditScope.AllSave, "All Save (Party + All Boxes)"),
        ];

        SearchablePickerDialog.ShowSimpleList(Context, "Select Batch Scope", options, (int)_scope, chosen =>
        {
            _scope = (BatchEditScope)chosen.Id;
            RefreshUi();
        });
    }

    private void OpenBoxPicker()
    {
        if (Context is null || AppSessionHolder.CurrentSession is not { } session || session.BoxCount <= 0) return;
        var options = new List<PickerOption>(session.BoxCount);
        for (var i = 0; i < session.BoxCount; i++)
        {
            options.Add(new PickerOption(i, session.GetBoxDisplayName(i)));
        }

        SearchablePickerDialog.ShowSimpleList(Context, "Select Target Box", options, _boxIndex, chosen =>
        {
            _boxIndex = chosen.Id;
            RefreshUi();
        });
    }

    private void OpenFilterDialog()
    {
        if (Context is null) return;
        BatchFilterDialog.Show(
            Context,
            AppSessionHolder.CurrentSession?.SaveFile,
            _filter,
            updated =>
            {
                _filter = updated;
                RefreshUi();
            });
    }

    private void ToggleEggs()
    {
        _includeEggs = !_includeEggs;
        RefreshUi();
    }

    private void LoadPreset(BatchPresetId presetId)
    {
        var preset = BatchEditorService.GetPresets().FirstOrDefault(p => p.Id == presetId);
        if (preset is null) return;

        _rules.Clear();
        _rules.AddRange(preset.Rules);
        RefreshUi();

        if (Context is not null)
        {
            Toast.MakeText(Context, $"Loaded preset: {preset.Name}. Press Y for Dry-Run.", ToastLength.Short)?.Show();
        }
    }

    private void OpenMorePresetsPicker()
    {
        if (Context is null) return;
        var extra = BatchEditorService.GetPresets().Where(static p => !p.IsFeatured).ToList();
        var options = extra.Select(p => new PickerOption((int)p.Id, $"{p.Name} — {p.ShortDescription}")).ToList();
        SearchablePickerDialog.ShowSimpleList(Context, "More Quick Presets", options, -1, chosen =>
        {
            LoadPreset((BatchPresetId)chosen.Id);
        });
    }

    private void OpenCategoryPicker()
    {
        if (Context is null || AppSessionHolder.CurrentSession is null) return;
        var categories = Enum.GetValues<BatchRuleCategory>()
            .Select(c => new PickerOption((int)c, BatchEditorService.FormatCategoryName(c)))
            .ToList();

        SearchablePickerDialog.ShowSimpleList(Context, "Add Rule — Category", categories, -1, chosen =>
        {
            OpenOperationPicker((BatchRuleCategory)chosen.Id);
        });
    }

    private void OpenOperationPicker(BatchRuleCategory category)
    {
        if (Context is null || AppSessionHolder.CurrentSession is not { } session) return;
        var ops = BatchEditorService.GetOperationsForSave(session.SaveFile)
            .Where(o => o.Category == category)
            .ToList();

        var options = ops.Select(o =>
        {
            var tag = o.IsSupportedForSave ? string.Empty : $" [Gen {o.MinGeneration}+]";
            return new PickerOption((int)o.Kind, $"{o.Name}{tag}");
        }).ToList();

        SearchablePickerDialog.ShowSimpleList(
            Context,
            $"Add Rule — {BatchEditorService.FormatCategoryName(category)}",
            options,
            -1,
            chosen =>
            {
                var desc = ops.First(o => (int)o.Kind == chosen.Id);
                if (!desc.IsSupportedForSave)
                {
                    Toast.MakeText(Context, desc.UnsupportedReason ?? "Not supported for this generation.", ToastLength.Short)?.Show();
                    return;
                }

                ConfigureRule((BatchOperationKind)chosen.Id, existingRule: null, editIndex: null);
            });
    }

    private void ConfigureRule(BatchOperationKind kind, BatchRule? existingRule, int? editIndex)
    {
        if (Context is null || AppSessionHolder.CurrentSession is not { } session) return;
        var save = session.SaveFile;

        void Commit(BatchRule rule)
        {
            if (editIndex is { } idx && (uint)idx < (uint)_rules.Count)
            {
                _rules[idx] = rule;
            }
            else
            {
                _rules.Add(rule);
            }
            RefreshUi();
        }

        switch (kind)
        {
            case BatchOperationKind.SyncOtToSave:
            case BatchOperationKind.ResetNickname:
            case BatchOperationKind.SuggestLegalMetLocation:
            case BatchOperationKind.MaximizeIvs:
            case BatchOperationKind.ClearEvs:
            case BatchOperationKind.ClearHeldItem:
            case BatchOperationKind.HealPp:
            case BatchOperationKind.MaxPpUps:
            case BatchOperationKind.ReLegalize:
            case BatchOperationKind.RemoveInvalidRibbons:
                Commit(new BatchRule(kind));
                break;

            case BatchOperationKind.SetOtName:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set OT Name",
                    [new(0, $"Use Save OT (\"{save.OT}\")"), new(1, "Enter Custom OT Name...")],
                    0,
                    opt =>
                    {
                        if (opt.Id == 0)
                        {
                            Commit(new BatchRule(kind, StringValue: save.OT));
                        }
                        else
                        {
                            SearchablePickerDialog.ShowTextInput(
                                Context,
                                "OT Name",
                                existingRule?.StringValue ?? save.OT,
                                text => Commit(new BatchRule(kind, StringValue: text.Trim())));
                        }
                    });
                break;

            case BatchOperationKind.SetTid:
                GamepadStepperDialog.Show(
                    Context,
                    "Set TID",
                    existingRule?.IntValue ?? save.TID16,
                    0,
                    ushort.MaxValue,
                    val => Commit(new BatchRule(kind, IntValue: val)),
                    quickPresets: [("Save TID", save.TID16), ("0", 0), ("12345", 12345), ("65535", 65535)],
                    valueFormat: "D5");
                break;

            case BatchOperationKind.SetSid:
                GamepadStepperDialog.Show(
                    Context,
                    "Set SID",
                    existingRule?.IntValue ?? save.SID16,
                    0,
                    ushort.MaxValue,
                    val => Commit(new BatchRule(kind, IntValue: val)),
                    quickPresets: [("Save SID", save.SID16), ("0", 0), ("12345", 12345), ("65535", 65535)],
                    valueFormat: "D5");
                break;

            case BatchOperationKind.SetOtGender:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set OT Gender",
                    [new(0, "♂ Male"), new(1, "♀ Female")],
                    existingRule?.IntValue ?? save.Gender,
                    opt => Commit(new BatchRule(kind, IntValue: opt.Id)));
                break;

            case BatchOperationKind.SetLanguage:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set Language",
                    BatchEditorService.GetLanguageOptions(),
                    existingRule?.IntValue ?? (save.Language > 0 ? save.Language : (int)LanguageID.English),
                    opt => Commit(new BatchRule(kind, IntValue: opt.Id, ValueDisplayLabel: opt.Name)));
                break;

            case BatchOperationKind.SetLevel:
                GamepadStepperDialog.Show(
                    Context,
                    "Set Level",
                    existingRule?.IntValue ?? 50,
                    1,
                    100,
                    val => Commit(new BatchRule(kind, IntValue: val)),
                    quickPresets: [("1", 1), ("50", 50), ("75", 75), ("100", 100)]);
                break;

            case BatchOperationKind.AddLevels:
                GamepadStepperDialog.Show(
                    Context,
                    "Adjust Level Delta",
                    existingRule?.IntValue ?? 10,
                    -99,
                    99,
                    val => Commit(new BatchRule(kind, IntValue: val)),
                    quickPresets: [("-10", -10), ("+5", 5), ("+10", 10), ("+25", 25)]);
                break;

            case BatchOperationKind.SetBall:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set Poké Ball",
                    BatchEditorService.GetBallOptions(save),
                    existingRule?.IntValue ?? (int)Ball.Poke,
                    opt => Commit(new BatchRule(kind, IntValue: opt.Id, ValueDisplayLabel: opt.Name)));
                break;

            case BatchOperationKind.SetMetLevel:
                GamepadStepperDialog.Show(
                    Context,
                    "Set Met Level",
                    existingRule?.IntValue ?? 5,
                    0,
                    100,
                    val => Commit(new BatchRule(kind, IntValue: val)),
                    quickPresets: [("0", 0), ("1", 1), ("5", 5), ("50", 50)]);
                break;

            case BatchOperationKind.SetMetLocation:
                SearchablePickerDialog.Show(
                    Context,
                    "Set Met Location",
                    BatchEditorService.GetMetLocationOptions(save),
                    existingRule?.IntValue ?? 0,
                    opt => Commit(new BatchRule(kind, IntValue: opt.Id, ValueDisplayLabel: opt.Name)));
                break;

            case BatchOperationKind.SetMetDate:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set Met Date",
                    [new(0, $"Today ({DateOnly.FromDateTime(DateTime.Today):yyyy-MM-dd})"), new(1, "Clear Met Date"), new(2, "Enter YYYY-MM-DD...")],
                    0,
                    opt =>
                    {
                        if (opt.Id == 0)
                        {
                            Commit(new BatchRule(kind, DateValue: DateOnly.FromDateTime(DateTime.Today)));
                        }
                        else if (opt.Id == 1)
                        {
                            Commit(new BatchRule(kind, DateValue: null));
                        }
                        else
                        {
                            SearchablePickerDialog.ShowTextInput(
                                Context,
                                "Met Date (YYYY-MM-DD)",
                                existingRule?.DateValue?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
                                text =>
                                {
                                    var raw = text.Trim();
                                    if (string.IsNullOrEmpty(raw))
                                    {
                                        Commit(new BatchRule(kind, DateValue: null));
                                    }
                                    else if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                                    {
                                        Commit(new BatchRule(kind, DateValue: d));
                                    }
                                    else
                                    {
                                        Toast.MakeText(Context, "Invalid date. Use YYYY-MM-DD.", ToastLength.Short)?.Show();
                                    }
                                });
                        }
                    });
                break;

            case BatchOperationKind.SetFriendship:
                GamepadStepperDialog.Show(
                    Context,
                    "Set Friendship",
                    existingRule?.IntValue ?? 255,
                    0,
                    255,
                    val => Commit(new BatchRule(kind, IntValue: val)),
                    quickPresets: [("0", 0), ("70", 70), ("220", 220), ("255", 255)]);
                break;

            case BatchOperationKind.SetPokerus:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set Pokérus",
                    [
                        new((int)BatchPokerusMode.Clear, "Clear (None)"),
                        new((int)BatchPokerusMode.Infected, "Infected (Strain 1, 1d)"),
                        new((int)BatchPokerusMode.Cured, "Cured (Strain 1, 0d)"),
                    ],
                    existingRule?.IntValue ?? (int)BatchPokerusMode.Cured,
                    opt => Commit(new BatchRule(kind, IntValue: opt.Id)));
                break;

            case BatchOperationKind.SetShiny:
                SearchablePickerDialog.ShowSimpleList(
                    Context,
                    "Set Shiny State",
                    [new(1, "★ Make Shiny"), new(0, "Remove Shiny (Non-Shiny)")],
                    existingRule?.BoolValue == false ? 0 : 1,
                    opt => Commit(new BatchRule(kind, BoolValue: opt.Id == 1)));
                break;

            case BatchOperationKind.SetStatIv:
            {
                var maxIv = save.Generation <= 2 ? PokemonEditorModel.MaxDvGen12 : PokemonEditorModel.MaxIvGen3To5;
                var stats = PokemonEditorModel.StatDisplayNames
                    .Select((n, i) => new PickerOption(i, n))
                    .ToList();
                SearchablePickerDialog.ShowSimpleList(Context, "Select Stat", stats, existingRule?.StatIndex ?? 1, statOpt =>
                {
                    GamepadStepperDialog.Show(
                        Context,
                        $"Set {statOpt.Name} {(save.Generation <= 2 ? "DV" : "IV")}",
                        existingRule?.IntValue ?? maxIv,
                        0,
                        maxIv,
                        val => Commit(new BatchRule(kind, IntValue: val, StatIndex: statOpt.Id)),
                        quickPresets: save.Generation <= 2
                            ? [("0", 0), ("8", 8), ("14", 14), ("15", 15)]
                            : [("0", 0), ("15", 15), ("30", 30), ("31", 31)]);
                });
                break;
            }

            case BatchOperationKind.SetStatEv:
            {
                var isGen12 = save.Generation <= 2;
                var maxEv = isGen12 ? PokemonEditorModel.MaxStatExpGen12 : PokemonEditorModel.MaxEvPerStatGen3To5;
                var stats = PokemonEditorModel.StatDisplayNames
                    .Select((n, i) => new PickerOption(i, n))
                    .ToList();
                SearchablePickerDialog.ShowSimpleList(Context, "Select Stat", stats, existingRule?.StatIndex ?? 1, statOpt =>
                {
                    GamepadStepperDialog.Show(
                        Context,
                        $"Set {statOpt.Name} {(isGen12 ? "Stat EXP" : "EV")}",
                        existingRule?.IntValue ?? (isGen12 ? 65535 : 252),
                        0,
                        maxEv,
                        val => Commit(new BatchRule(kind, IntValue: val, StatIndex: statOpt.Id)),
                        quickPresets: isGen12
                            ? [("0", 0), ("16384", 16384), ("32768", 32768), ("65535", 65535)]
                            : [("0", 0), ("4", 4), ("128", 128), ("252", 252)]);
                });
                break;
            }

            case BatchOperationKind.ApplyEvPreset:
            {
                List<PickerOption> presets = save.Generation <= 2
                    ? [new((int)BatchEvSpreadPreset.MaxStatExpGen12, "Max Stat EXP (65535 All)")]
                    : [
                        new((int)BatchEvSpreadPreset.PhysicalSweeper, "Physical Sweeper (252 Atk / 252 Spe / 4 HP)"),
                        new((int)BatchEvSpreadPreset.SpecialSweeper, "Special Sweeper (252 SpA / 252 Spe / 4 HP)"),
                        new((int)BatchEvSpreadPreset.PhysicalTank, "Physical Tank (252 HP / 252 Def / 4 SpD)"),
                        new((int)BatchEvSpreadPreset.SpecialTank, "Special Tank (252 HP / 252 SpD / 4 Def)"),
                    ];
                SearchablePickerDialog.ShowSimpleList(Context, "Select EV / Stat EXP Spread", presets, existingRule?.IntValue ?? presets[0].Id, opt =>
                {
                    Commit(new BatchRule(kind, IntValue: opt.Id, ValueDisplayLabel: opt.Name));
                });
                break;
            }

            case BatchOperationKind.SetHeldItem:
                SearchablePickerDialog.Show(
                    Context,
                    "Set Held Item",
                    BatchEditorService.GetHeldItemOptions(save),
                    existingRule?.IntValue ?? 0,
                    opt => Commit(new BatchRule(kind, IntValue: opt.Id, ValueDisplayLabel: opt.Name)));
                break;
        }
    }

    private void OpenAdvancedScriptMenu()
    {
        if (Context is null) return;

        if (_advancedReflectionAvailable is null)
        {
            try
            {
                var selfTest = BatchEditorService.VerifyAdvancedReflectionSelfTest();
                _advancedReflectionAvailable = selfTest.Passed && CheckInheritedProperties();
                Log.Info(LogTag, $"Advanced batch reflection available: {_advancedReflectionAvailable}.");
            }
            catch (Exception ex)
            {
                _advancedReflectionAvailable = false;
                Log.Error(LogTag, $"Advanced batch reflection failed ({ex.GetType().Name}).");
            }
        }
        if (_advancedReflectionAvailable != true)
        {
            Toast.MakeText(Context, "Advanced scripts are unavailable in this build. Presets and typed rules are still available.", ToastLength.Long)?.Show();
            return;
        }

        var templates = BatchEditorService.GetAdvancedScriptTemplates();
        var options = new List<PickerOption>
        {
            new(-1, string.IsNullOrWhiteSpace(_advancedScript) ? "Enter Custom PKHeX Script..." : "Edit Current Script..."),
        };
        if (!string.IsNullOrWhiteSpace(_advancedScript))
        {
            options.Add(new(-2, "Clear Advanced Script"));
        }

        for (var i = 0; i < templates.Count; i++)
        {
            options.Add(new PickerOption(i, $"Template: {templates[i].Name} ({templates[i].Script.Replace("\n", " ; ")})"));
        }

        SearchablePickerDialog.ShowSimpleList(Context, "Advanced PKHeX Script (Optional)", options, -1, chosen =>
        {
            if (chosen.Id == -2)
            {
                _advancedScript = string.Empty;
                RefreshUi();
            }
            else if (chosen.Id == -1)
            {
                SearchablePickerDialog.ShowTextInput(
                    Context,
                    "PKHeX Batch Script (e.g. .CurrentLevel=50)",
                    _advancedScript,
                    text =>
                    {
                        _advancedScript = text.Trim();
                        RefreshUi();
                    },
                    hint: ".CurrentLevel=50",
                    inputType: global::Android.Text.InputTypes.ClassText | global::Android.Text.InputTypes.TextFlagMultiLine);
            }
            else if ((uint)chosen.Id < (uint)templates.Count)
            {
                _advancedScript = templates[chosen.Id].Script;
                RefreshUi();
                Toast.MakeText(Context, $"Loaded script template: {templates[chosen.Id].Name}", ToastLength.Short)?.Show();
            }
        });
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "PKM types and their intermediate base classes are preserved in PreservePkmTypes.xml.")]
    private static bool CheckInheritedProperties() =>
        EntityBatchEditor.Instance.TryGetHasProperty(new PK2(), "DV16", out _) &&
        EntityBatchEditor.Instance.TryGetHasProperty(new PK2(), "Nickname", out _) &&
        RibbonInfo.GetRibbonInfo(new PK3()).Any(ribbon => ribbon.Name == "RibbonChampionG3") &&
        RibbonInfo.GetRibbonInfo(new PK4()).Any(ribbon => ribbon.Name == "RibbonChampionSinnoh");

    private void OnRuleRowClicked(BatchRuleDisplayItem item)
    {
        if (Context is null) return;
        if (item.IsAdvancedScript)
        {
            OpenAdvancedScriptMenu();
            return;
        }

        var idx = item.Index;
        if ((uint)idx >= (uint)_rules.Count) return;

        var actions = new List<PickerOption>
        {
            new(0, "Edit Rule Value"),
        };
        if (idx > 0) actions.Add(new(1, "Move Up"));
        if (idx < _rules.Count - 1) actions.Add(new(2, "Move Down"));
        actions.Add(new(3, "Remove Rule"));

        SearchablePickerDialog.ShowSimpleList(Context, item.Summary, actions, 0, chosen =>
        {
            switch (chosen.Id)
            {
                case 0:
                    ConfigureRule(_rules[idx].Kind, _rules[idx], idx);
                    break;
                case 1 when idx > 0:
                    (_rules[idx - 1], _rules[idx]) = (_rules[idx], _rules[idx - 1]);
                    RefreshUi();
                    break;
                case 2 when idx < _rules.Count - 1:
                    (_rules[idx + 1], _rules[idx]) = (_rules[idx], _rules[idx + 1]);
                    RefreshUi();
                    break;
                case 3:
                    _rules.RemoveAt(idx);
                    RefreshUi();
                    break;
            }
        });
    }

    private void RequestClearQueue()
    {
        if (_rules.Count == 0 && string.IsNullOrWhiteSpace(_advancedScript))
        {
            return;
        }

        if (Context is null) return;
        UiHelpers.ShowConfirmationDialog(
            Context,
            "Clear Rule Queue?",
            "Remove all queued batch rules and advanced script?",
            "Clear",
            "Cancel",
            () =>
            {
                _rules.Clear();
                _advancedScript = string.Empty;
                RefreshUi();
            });
    }

    private async Task RunDryRunAsync()
    {
        if (View is not { } view) return;
        if (_isRunning)
        {
            CancelDryRun();
            return;
        }

        if (Context is null || AppSessionHolder.CurrentSession is not { } session)
        {
            return;
        }

        if (_rules.Count == 0 && string.IsNullOrWhiteSpace(_advancedScript))
        {
            Toast.MakeText(Context, "Add at least one preset, rule, or script first.", ToastLength.Short)?.Show();
            return;
        }

        if (AppSessionHolder.IsBusyMutatingSession)
        {
            Toast.MakeText(Context, "Wait for the current save operation to finish.", ToastLength.Short)?.Show();
            return;
        }

        CancelDryRun();
        using var cts = new CancellationTokenSource();
        _dryRunCts = cts;
        _isRunning = true;
        AppSessionHolder.IsBusyMutatingSession = true;

        if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Visible;
        if (_btnDryRunTop is not null) _btnDryRunTop.Text = "Cancel";
        if (_btnDryRunBottom is not null) _btnDryRunBottom.Text = "Cancel Dry-Run";
        if (_tvStatus is not null) _tvStatus.Text = "Running dry-run preview...";

        var progress = new Progress<BatchExecutionProgress>(p =>
        {
            if (ReferenceEquals(View, view) && ReferenceEquals(_dryRunCts, cts) && _tvStatus is not null)
            {
                _tvStatus.Text = $"Dry-run {p.Processed}/{p.Total}: {p.CurrentLabel}";
            }
        });

        try
        {
            var request = new BatchEditRequest(
                Target: new BatchTargetSelection(_scope, _boxIndex, _includeEggs),
                Filter: _filter,
                Rules: _rules.ToList(),
                AdvancedScript: string.IsNullOrWhiteSpace(_advancedScript) ? null : _advancedScript);

            var dryRun = await AppSessionHolder.BatchEditorService.DryRunAsync(
                session,
                request,
                progress,
                cts.Token);

            if (!ReferenceEquals(View, view) || ParentFragment?.IsHidden == true || Context is null ||
                cts.IsCancellationRequested || !ReferenceEquals(session, AppSessionHolder.CurrentSession) ||
                session.Revision != dryRun.SourceSessionRevision)
            {
                return;
            }

            if (dryRun.WasCancelled)
            {
                Toast.MakeText(Context, "Dry-run cancelled.", ToastLength.Short)?.Show();
                return;
            }

            if (dryRun.ValidationErrors.Count > 0)
            {
                Toast.MakeText(Context, dryRun.ValidationErrors[0], ToastLength.Long)?.Show();
                return;
            }

            Log.Info(
                LogTag,
                $"Batch dry-run complete: Scanned={dryRun.TotalScanned}, Matched={dryRun.MatchedCount}, Modified={dryRun.ModifiedCount}, Fields={dryRun.TotalFieldChanges}, ElapsedMs={dryRun.ElapsedMs:F0}");

            BatchDryRunDialog.Show(Context, dryRun, () => _ = ApplyConfirmedDryRunAsync(session, dryRun));
        }
        catch (System.OperationCanceledException)
        {
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Dry-run cancelled.", ToastLength.Short)?.Show();
            }
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Batch dry-run failed ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            if (IsAdded && Context is not null)
            {
                Toast.MakeText(Context, "Could not complete the dry-run.", ToastLength.Long)?.Show();
            }
        }
        finally
        {
            if (ReferenceEquals(_dryRunCts, cts))
            {
                _dryRunCts = null;
            }
            _isRunning = false;
            AppSessionHolder.IsBusyMutatingSession = false;
            if (IsAdded)
            {
                if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Gone;
                if (_btnDryRunTop is not null) _btnDryRunTop.Text = "Dry-Run (Y)";
                if (_btnDryRunBottom is not null) _btnDryRunBottom.Text = "Dry-Run Preview (Y)";
                RefreshUi();
            }
        }
    }

    private async Task ApplyConfirmedDryRunAsync(Core.Saves.SaveSession session, BatchDryRunResult dryRun)
    {
        if (View is not { } view || Context is not { } context || AppSessionHolder.IsBusyMutatingSession) return;
        if (!ReferenceEquals(AppSessionHolder.CurrentSession, session) || session.Revision != dryRun.SourceSessionRevision)
        {
            Toast.MakeText(context, "The save changed. Run a new preview.", ToastLength.Short)?.Show();
            return;
        }

        AppSessionHolder.IsBusyMutatingSession = true;
        var host = Activity as MainActivity;
        host?.SetLoadingOverlay(true, "Backing up and applying batch edits...");
        try
        {
            var (edited, result) = await Task.Run(() =>
            {
                var working = Core.Saves.SaveSession.OpenFromBytes(session.SerializeForExport(), session.FileName, session.FilePath);
                var applied = AppSessionHolder.BatchEditorService.Apply(
                    working, dryRun with { SourceSessionRevision = working.Revision },
                    new BatchApplyOptions(BackupService: AppSessionHolder.BackupService, CreatePreApplyBackup: true));
                return (working, applied);
            });
            if (!ReferenceEquals(AppSessionHolder.CurrentSession, session) || session.Revision != dryRun.SourceSessionRevision)
                return;

            if (result.Succeeded) AppSessionHolder.PublishEditedSession(edited);
            if (!ReferenceEquals(View, view)) return;

            var message = result.Succeeded
                ? $"Updated {result.AppliedCount} Pokémon. Use Save to write the changes."
                : "The open save was kept. Check backup storage and run the preview again.";
            var dialog = new AlertDialog.Builder(context)
                .SetTitle(result.Succeeded ? "Batch Edit Applied" : "Batch Apply Failed")
                .SetMessage(message)
                .SetPositiveButton("OK", (_, _) => { })
                .Create()!;
            UiHelpers.AttachGamepadDialogHandlers(dialog);
            dialog.Show();
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Batch apply failed ({ex.GetType().Name}).");
            if (ReferenceEquals(View, view))
                Toast.MakeText(context, "Could not finish the batch edit.", ToastLength.Long)?.Show();
        }
        finally
        {
            AppSessionHolder.IsBusyMutatingSession = false;
            if (host?.IsDestroyed == false) host.SetLoadingOverlay(false);
            if (ReferenceEquals(View, view)) RefreshUi();
        }
    }

    private void RefreshUi()
    {
        if (!IsAdded || Context is null) return;
        var session = AppSessionHolder.CurrentSession;
        var save = session?.SaveFile;

        var target = new BatchTargetSelection(_scope, _boxIndex, _includeEggs);
        if (_btnScope is not null)
        {
            _btnScope.Text = $"Scope: {BatchEditorService.FormatScopeLabel(target, session)}";
        }

        if (_btnBoxPick is not null)
        {
            var showBox = _scope is BatchEditScope.CurrentBox or BatchEditScope.PartyAndCurrentBox
                && session is { BoxCount: > 0 };
            _btnBoxPick.Visibility = showBox ? ViewStates.Visible : ViewStates.Gone;
            if (showBox && session is not null)
            {
                var safeBox = Math.Clamp(_boxIndex, 0, session.BoxCount - 1);
                _btnBoxPick.Text = $"Box {safeBox + 1}";
            }
        }

        if (_btnFilters is not null)
        {
            var count = _filter.ActiveFilterCount;
            _btnFilters.Text = $"Filters ({count})";
            _btnFilters.SetTextColor(UiHelpers.GetThemeColor(
                Context,
                count > 0 ? Resource.Color.accent_focus : Resource.Color.text_primary));
        }

        if (_btnEggs is not null)
        {
            _btnEggs.Text = _includeEggs ? "Eggs: On" : "Eggs: Off";
            _btnEggs.SetTextColor(UiHelpers.GetThemeColor(
                Context,
                _includeEggs ? Resource.Color.accent_focus : Resource.Color.text_secondary));
        }

        if (_btnScript is not null)
        {
            var hasScript = !string.IsNullOrWhiteSpace(_advancedScript);
            _btnScript.Text = hasScript ? "Script*" : "Script";
            _btnScript.SetTextColor(UiHelpers.GetThemeColor(
                Context,
                hasScript ? Resource.Color.accent_focus : Resource.Color.text_secondary));
        }

        if (_tvGenNote is not null && save is not null)
        {
            _tvGenNote.Text = $"Gen {save.Generation} save • Dry-run preview & auto-backup (.bak) are enforced before applying.";
        }

        if (_tvStatus is not null && !_isRunning)
        {
            var eggNote = _includeEggs ? " • Eggs: On" : string.Empty;
            _tvStatus.Text = $"Target: {BatchEditorService.FormatScopeLabel(target, session)} • Filter: {_filter.BuildSummary()}{eggNote}";
        }

        var display = new List<BatchRuleDisplayItem>(_rules.Count + 1);
        for (var i = 0; i < _rules.Count; i++)
        {
            display.Add(new BatchRuleDisplayItem(i, BatchEditorService.FormatRuleSummary(_rules[i], save)));
        }

        if (!string.IsNullOrWhiteSpace(_advancedScript))
        {
            var lineCount = _advancedScript.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            display.Add(new BatchRuleDisplayItem(display.Count, $"Advanced Script ({lineCount} line{(lineCount == 1 ? string.Empty : "s")})", IsAdvancedScript: true));
        }

        _adapter?.SubmitList(display);
        if (_tvEmpty is not null)
        {
            _tvEmpty.Visibility = display.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }
    }

    private void FocusQueue()
    {
        if (_rvRules is null || _adapter is null || _adapter.ItemCount == 0)
        {
            _btnDryRunBottom?.RequestFocus();
            return;
        }

        _rvRules.Post(() =>
        {
            var vh = _rvRules.FindViewHolderForAdapterPosition(0);
            vh?.ItemView?.RequestFocus();
        });
    }

    private void CancelDryRun()
    {
        try
        {
            _dryRunCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignore disposed CTS.
        }
    }
}
