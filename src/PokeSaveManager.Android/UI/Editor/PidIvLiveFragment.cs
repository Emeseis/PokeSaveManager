using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Editor;

public sealed class PidIvLiveFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";
    private static readonly string[] StatShortNames = ["HP", "Atk", "Def", "SpA", "SpD", "Spe"];

    private LinearLayout? _llMethodButtons;
    private LinearLayout? _llGen12Presets;
    private LinearLayout? _llConstraintsSection;
    private LinearLayout? _llShinySection;
    private LinearLayout? _llIvFiltersSection;
    private LinearLayout? _llStatRows;

    private TextView? _tvMethodTitle;
    private TextView? _tvGen5Info;
    private TextView? _tvMethodHint;
    private TextView? _btnMethod1;
    private TextView? _btnMethod2;
    private TextView? _btnMethod4;

    private TextView? _btnDvNormal;
    private TextView? _btnDvShiny;
    private TextView? _btnDvMax;

    private CheckBox? _cbKeepNature;
    private CheckBox? _cbKeepGender;
    private CheckBox? _cbKeepAbility;
    private CheckBox? _cbKeepIvs;

    private TextView? _btnShinyAvoid;
    private TextView? _btnShinyAny;
    private TextView? _btnShinyForce;

    private TextView? _btnMinIvMinus;
    private TextView? _tvMinIvValue;
    private TextView? _btnMinIvPlus;
    private TextView? _btnMinTotalMinus;
    private TextView? _tvMinTotalValue;
    private TextView? _btnMinTotalPlus;

    private TextView? _tvPidHex;
    private TextView? _tvLegalityBadge;
    private TextView? _tvTraits;
    private TextView? _tvStatusMessage;
    private TextView? _tvIvColHeader;
    private TextView? _tvTotalsHp;

    private TextView? _btnGenerate;
    private TextView? _btnUndo;
    private TextView? _btnApply;

    private readonly StatPreviewRow[] _rowViews = new StatPreviewRow[6];

    private PidIvLiveSession? _session;
    private PIDType _selectedMethod = PIDType.Method_1;
    private Gen12DvPreset _gen12Preset = Gen12DvPreset.Normal;
    private ShinyFilterMode _shinyMode = ShinyFilterMode.Avoid;
    private int _minSingleIv;
    private int _minTotalIv;
    private int[]? _previousStats;
    private string? _lastStatusMessage;
    private bool _lastStatusIsError;
    private CancellationTokenSource? _rollCts;
    private bool _needsBind;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_editor_pid_iv, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _tvMethodTitle = view.FindViewById<TextView>(Resource.Id.tvPidMethodTitle);
        _llMethodButtons = view.FindViewById<LinearLayout>(Resource.Id.llPidMethodButtons);
        _llGen12Presets = view.FindViewById<LinearLayout>(Resource.Id.llPidGen12Presets);
        _tvGen5Info = view.FindViewById<TextView>(Resource.Id.tvPidGen5Info);
        _tvMethodHint = view.FindViewById<TextView>(Resource.Id.tvPidMethodHint);

        _btnMethod1 = view.FindViewById<TextView>(Resource.Id.btnPidMethod1);
        _btnMethod2 = view.FindViewById<TextView>(Resource.Id.btnPidMethod2);
        _btnMethod4 = view.FindViewById<TextView>(Resource.Id.btnPidMethod4);

        _btnDvNormal = view.FindViewById<TextView>(Resource.Id.btnPidDvNormal);
        _btnDvShiny = view.FindViewById<TextView>(Resource.Id.btnPidDvShiny);
        _btnDvMax = view.FindViewById<TextView>(Resource.Id.btnPidDvMax);

        _llConstraintsSection = view.FindViewById<LinearLayout>(Resource.Id.llPidConstraintsSection);
        _cbKeepNature = view.FindViewById<CheckBox>(Resource.Id.cbPidKeepNature);
        _cbKeepGender = view.FindViewById<CheckBox>(Resource.Id.cbPidKeepGender);
        _cbKeepAbility = view.FindViewById<CheckBox>(Resource.Id.cbPidKeepAbility);
        _cbKeepIvs = view.FindViewById<CheckBox>(Resource.Id.cbPidKeepIvs);

        _llShinySection = view.FindViewById<LinearLayout>(Resource.Id.llPidShinySection);
        _btnShinyAvoid = view.FindViewById<TextView>(Resource.Id.btnPidShinyAvoid);
        _btnShinyAny = view.FindViewById<TextView>(Resource.Id.btnPidShinyAny);
        _btnShinyForce = view.FindViewById<TextView>(Resource.Id.btnPidShinyForce);

        _llIvFiltersSection = view.FindViewById<LinearLayout>(Resource.Id.llPidIvFiltersSection);
        _btnMinIvMinus = view.FindViewById<TextView>(Resource.Id.btnPidMinIvMinus);
        _tvMinIvValue = view.FindViewById<TextView>(Resource.Id.tvPidMinIvValue);
        _btnMinIvPlus = view.FindViewById<TextView>(Resource.Id.btnPidMinIvPlus);
        _btnMinTotalMinus = view.FindViewById<TextView>(Resource.Id.btnPidMinTotalMinus);
        _tvMinTotalValue = view.FindViewById<TextView>(Resource.Id.tvPidMinTotalValue);
        _btnMinTotalPlus = view.FindViewById<TextView>(Resource.Id.btnPidMinTotalPlus);

        _tvPidHex = view.FindViewById<TextView>(Resource.Id.tvPidHex);
        _tvLegalityBadge = view.FindViewById<TextView>(Resource.Id.tvPidLegalityBadge);
        _tvTraits = view.FindViewById<TextView>(Resource.Id.tvPidTraits);
        _tvStatusMessage = view.FindViewById<TextView>(Resource.Id.tvPidStatusMessage);
        _tvIvColHeader = view.FindViewById<TextView>(Resource.Id.tvPidIvColHeader);
        _llStatRows = view.FindViewById<LinearLayout>(Resource.Id.llPidStatRows);
        _tvTotalsHp = view.FindViewById<TextView>(Resource.Id.tvPidTotalsHp);

        _btnGenerate = view.FindViewById<TextView>(Resource.Id.btnPidGenerate);
        _btnUndo = view.FindViewById<TextView>(Resource.Id.btnPidUndo);
        _btnApply = view.FindViewById<TextView>(Resource.Id.btnPidApply);

        BuildStatRows();

        if (AppSessionHolder.ActiveEditor is { } editor)
        {
            _session = new PidIvLiveSession(editor);
            var suggested = _session.MethodSuggestion.Method;
            if (suggested is PIDType.Method_1 or PIDType.Method_2 or PIDType.Method_4)
            {
                _selectedMethod = suggested;
            }
            _lastStatusMessage = editor.Format switch
            {
                <= 2 => "Ready to roll DVs.",
                5 => "Ready to generate PID (IVs kept).",
                _ => "Press Generate PID + IVs (or X) to roll live.",
            };
        }

        WireEvents();
        AppSessionHolder.EditorPokemonChanged += OnEditorPokemonChanged;
        Bind();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden && _needsBind)
        {
            _needsBind = false;
            Bind();
        }
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.EditorPokemonChanged -= OnEditorPokemonChanged;
        CancelActiveRoll();
        base.OnDestroyView();
    }

    private void OnEditorPokemonChanged()
    {
        if (!IsAdded)
        {
            return;
        }

        if (IsHidden)
        {
            _needsBind = true;
            return;
        }

        _needsBind = false;
        Bind();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsCancel(keyCode) && _rollCts is not null)
        {
            CancelActiveRoll();
            _lastStatusMessage = "Search cancelled.";
            _lastStatusIsError = false;
            UpdateControlsAppearance();
            UpdateGenerationStateUi(isGenerating: false);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            _ = TriggerRollOrCancel();
            return true;
        }

        return false;
    }

    private void BuildStatRows()
    {
        if (_llStatRows is null || Context is null)
        {
            return;
        }

        _llStatRows.RemoveAllViews();
        var density = Resources.DisplayMetrics?.Density ?? 1f;
        int Dp(float d) => (int)(d * density);

        for (var i = 0; i < 6; i++)
        {
            var row = new LinearLayout(Context)
            {
                Orientation = Orientation.Horizontal,
            };
            row.SetGravity(GravityFlags.CenterVertical);
            var rowLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f);
            row.LayoutParameters = rowLp;

            var tvName = CreateCell(Dp(58), GravityFlags.CenterVertical | GravityFlags.Start, 11f, bold: true);
            var tvIv = CreateWeightedCell(GravityFlags.Center, 12f, bold: true);
            var tvCalc = CreateWeightedCell(GravityFlags.CenterVertical | GravityFlags.End, 12f, bold: true);
            var tvDelta = CreateCell(Dp(52), GravityFlags.CenterVertical | GravityFlags.End, 10f, bold: true);

            row.AddView(tvName);
            row.AddView(tvIv);
            row.AddView(tvCalc);
            row.AddView(tvDelta);
            _llStatRows.AddView(row);

            _rowViews[i] = new StatPreviewRow(tvName, tvIv, tvCalc, tvDelta);
        }
    }

    private TextView CreateCell(int widthPx, GravityFlags gravity, float sizeSp, bool bold)
    {
        var tv = new TextView(Context!)
        {
            Gravity = gravity,
            TextSize = sizeSp,
            LayoutParameters = new LinearLayout.LayoutParams(widthPx, ViewGroup.LayoutParams.WrapContent),
        };
        tv.SetTextColor(GetThemeColor(Resource.Color.text_primary));
        if (bold) tv.SetTypeface(null, TypefaceStyle.Bold);
        return tv;
    }

    private TextView CreateWeightedCell(GravityFlags gravity, float sizeSp, bool bold)
    {
        var tv = new TextView(Context!)
        {
            Gravity = gravity,
            TextSize = sizeSp,
            LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f),
        };
        tv.SetTextColor(GetThemeColor(Resource.Color.text_primary));
        if (bold) tv.SetTypeface(null, TypefaceStyle.Bold);
        return tv;
    }

    private void WireEvents()
    {
        if (_btnMethod1 is not null) _btnMethod1.Click += (_, _) => SetMethod(PIDType.Method_1);
        if (_btnMethod2 is not null) _btnMethod2.Click += (_, _) => SetMethod(PIDType.Method_2);
        if (_btnMethod4 is not null) _btnMethod4.Click += (_, _) => SetMethod(PIDType.Method_4);

        if (_btnDvNormal is not null) _btnDvNormal.Click += (_, _) => SetGen12Preset(Gen12DvPreset.Normal);
        if (_btnDvShiny is not null) _btnDvShiny.Click += (_, _) => SetGen12Preset(Gen12DvPreset.ShinyGen2);
        if (_btnDvMax is not null) _btnDvMax.Click += (_, _) => SetGen12Preset(Gen12DvPreset.MaxDvs);

        if (_cbKeepIvs is not null)
        {
            _cbKeepIvs.CheckedChange += (_, _) => UpdateControlsAppearance();
        }

        if (_btnShinyAvoid is not null) _btnShinyAvoid.Click += (_, _) => SetShinyMode(ShinyFilterMode.Avoid);
        if (_btnShinyAny is not null) _btnShinyAny.Click += (_, _) => SetShinyMode(ShinyFilterMode.Any);
        if (_btnShinyForce is not null) _btnShinyForce.Click += (_, _) => SetShinyMode(ShinyFilterMode.Force);

        if (_btnMinIvMinus is not null) _btnMinIvMinus.Click += (_, _) => AdjustMinSingleIv(-1);
        if (_btnMinIvPlus is not null) _btnMinIvPlus.Click += (_, _) => AdjustMinSingleIv(1);
        if (_tvMinIvValue is not null) _tvMinIvValue.Click += (_, _) => PromptMinSingleIv();

        if (_btnMinTotalMinus is not null) _btnMinTotalMinus.Click += (_, _) => AdjustMinTotalIv(-5);
        if (_btnMinTotalPlus is not null) _btnMinTotalPlus.Click += (_, _) => AdjustMinTotalIv(5);
        if (_tvMinTotalValue is not null) _tvMinTotalValue.Click += (_, _) => PromptMinTotalIv();

        if (_tvLegalityBadge is not null)
        {
            _tvLegalityBadge.Click += (_, _) => (Activity as PokemonEditorActivity)?.ShowSubTab(5);
        }

        if (_btnGenerate is not null) _btnGenerate.Click += (_, _) => _ = TriggerRollOrCancel();
        if (_btnUndo is not null) _btnUndo.Click += (_, _) => PerformUndo();
        if (_btnApply is not null)
        {
            _btnApply.Click += (_, _) =>
            {
                CancelActiveRoll();
                (Activity as PokemonEditorActivity)?.ApplyAndClose();
            };
        }
    }

    private void SetMethod(PIDType method)
    {
        if (_rollCts is not null) return;
        _selectedMethod = method;
        UpdateControlsAppearance();
    }

    private void SetGen12Preset(Gen12DvPreset preset)
    {
        if (_rollCts is not null) return;
        _gen12Preset = preset;
        UpdateControlsAppearance();
    }

    private void SetShinyMode(ShinyFilterMode mode)
    {
        if (_rollCts is not null) return;
        _shinyMode = mode;
        UpdateControlsAppearance();
    }

    private void AdjustMinSingleIv(int delta)
    {
        if (_rollCts is not null || (_cbKeepIvs?.Checked ?? false)) return;
        _minSingleIv = Math.Clamp(_minSingleIv + delta, 0, PokemonEditorModel.MaxIvGen3To5);
        UpdateControlsAppearance();
    }

    private void AdjustMinTotalIv(int delta)
    {
        if (_rollCts is not null || (_cbKeepIvs?.Checked ?? false)) return;
        _minTotalIv = Math.Clamp(_minTotalIv + delta, 0, PokemonEditorModel.MaxIvGen3To5 * 6);
        UpdateControlsAppearance();
    }

    private void PromptMinSingleIv()
    {
        if (Context is null || _rollCts is not null || (_cbKeepIvs?.Checked ?? false)) return;
        SearchablePickerDialog.ShowNumericInput(
            Context,
            "Min IV per stat",
            _minSingleIv,
            0,
            PokemonEditorModel.MaxIvGen3To5,
            val =>
            {
                _minSingleIv = val;
                UpdateControlsAppearance();
            });
    }

    private void PromptMinTotalIv()
    {
        if (Context is null || _rollCts is not null || (_cbKeepIvs?.Checked ?? false)) return;
        SearchablePickerDialog.ShowNumericInput(
            Context,
            "Min IV total",
            _minTotalIv,
            0,
            PokemonEditorModel.MaxIvGen3To5 * 6,
            val =>
            {
                _minTotalIv = val;
                UpdateControlsAppearance();
            });
    }

    private PidIvRollOptions BuildCurrentOptions() => new()
    {
        Method = _selectedMethod,
        KeepNature = _cbKeepNature?.Checked ?? true,
        KeepGender = _cbKeepGender?.Checked ?? true,
        KeepAbility = _cbKeepAbility?.Checked ?? true,
        KeepIVs = _cbKeepIvs?.Checked ?? false,
        ShinyMode = _shinyMode,
        MinSingleIv = _minSingleIv,
        MinTotalIv = _minTotalIv,
        Gen12Preset = _gen12Preset,
    };

    private async Task TriggerRollOrCancel()
    {
        if (_session is null)
        {
            return;
        }

        if (_rollCts is not null)
        {
            CancelActiveRoll();
            _lastStatusMessage = "Search cancelled.";
            _lastStatusIsError = false;
            UpdateControlsAppearance();
            UpdateGenerationStateUi(isGenerating: false);
            return;
        }

        var beforeSnapshot = _session.CaptureCurrentSnapshot();
        var options = BuildCurrentOptions();

        using var cts = new CancellationTokenSource();
        _rollCts = cts;
        UpdateControlsAppearance();
        UpdateGenerationStateUi(isGenerating: true);

        var progress = new Progress<PidIvSearchProgress>(p =>
        {
            Activity?.RunOnUiThread(() =>
            {
                if (!IsAdded || _tvStatusMessage is null || _rollCts != cts) return;
                _tvStatusMessage.Text = $"Searching... {p.Attempts:N0} seeds • {p.EncounterChecks} checks";
                _tvStatusMessage.SetTextColor(GetThemeColor(Resource.Color.accent_focus));
            });
        });

        try
        {
            var result = await _session.RollAsync(options, progress, cts.Token);
            if (ReferenceEquals(_rollCts, cts))
            {
                _rollCts = null;
            }
            if (!IsAdded) return;

            if (result.Succeeded)
            {
                _previousStats = beforeSnapshot.CalculatedStats;
                _lastStatusMessage = result.Message;
                _lastStatusIsError = false;
                AppSessionHolder.NotifyEditorPokemonChanged();
            }
            else
            {
                _lastStatusMessage = result.Message;
                _lastStatusIsError = true;
                Bind();
            }
        }
        catch (System.OperationCanceledException)
        {
            if (ReferenceEquals(_rollCts, cts))
            {
                _rollCts = null;
            }
            _lastStatusMessage = "Search cancelled.";
            _lastStatusIsError = false;
            if (IsAdded)
            {
                Bind();
            }
        }
        catch (Exception ex)
        {
            if (ReferenceEquals(_rollCts, cts))
            {
                _rollCts = null;
            }
            Log.Error(LogTag, $"Failed to generate PID/IV ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            _lastStatusMessage = "Failed to generate PID/IV.";
            _lastStatusIsError = true;
            if (IsAdded)
            {
                Bind();
            }
        }
        finally
        {
            if (ReferenceEquals(_rollCts, cts))
            {
                _rollCts = null;
            }
            if (IsAdded)
            {
                UpdateControlsAppearance();
                UpdateGenerationStateUi(isGenerating: false);
            }
        }
    }

    private void PerformUndo()
    {
        if (_session is null || _rollCts is not null || !_session.CanUndo)
        {
            return;
        }

        var beforeSnapshot = _session.CaptureCurrentSnapshot();
        if (_session.Undo())
        {
            _previousStats = beforeSnapshot.CalculatedStats;
            _lastStatusMessage = _session.LastResult?.Message ?? "Previous roll restored.";
            _lastStatusIsError = false;
            AppSessionHolder.NotifyEditorPokemonChanged();
        }
    }

    private void CancelActiveRoll()
    {
        try
        {
            _rollCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignora CTS já descartado no término da task.
        }
    }

    private void Bind()
    {
        if (!IsAdded || Context is null || _session is null)
        {
            return;
        }

        var editor = _session.Editor;
        var snapshot = _session.CaptureCurrentSnapshot();
        var statRows = editor.GetStatRows();
        var isGen12 = editor.IsGen12;

        ConfigureVisibilityForFormat(editor.Format);
        UpdateControlsAppearance();

        if (_tvMethodHint is not null)
        {
            _tvMethodHint.Text = _session.MethodSuggestion.Label;
        }

        if (_tvPidHex is not null)
        {
            _tvPidHex.Text = isGen12
                ? $"DVs Gen {editor.Format} • Lv.{snapshot.Level}"
                : $"PID: {snapshot.Pid:X8}";
        }

        if (_tvLegalityBadge is not null)
        {
            var (label, colorRes) = UiHelpers.GetLegalityDisplay(snapshot.LegalityStatus, upperCase: true);
            _tvLegalityBadge.Text = label;
            _tvLegalityBadge.SetTextColor(GetThemeColor(colorRes));
        }

        if (_tvTraits is not null)
        {
            var shinyTag = snapshot.IsShiny ? "★ Shiny • " : string.Empty;
            if (isGen12)
            {
                var genderPart = editor.Format == 2 ? $" • {snapshot.GenderSymbol}" : string.Empty;
                _tvTraits.Text = $"{shinyTag}{editor.GetSpeciesDisplayName()}{genderPart}";
            }
            else
            {
                _tvTraits.Text = $"{shinyTag}{snapshot.NatureName} • {snapshot.GenderSymbol} • {snapshot.AbilityName}";
            }

            var traitsColorRes = snapshot.Gender == 1 && editor.Format >= 2
                ? Resource.Color.gender_female
                : Resource.Color.accent_focus;
            _tvTraits.SetTextColor(GetThemeColor(traitsColorRes));
        }

        if (_tvStatusMessage is not null && _rollCts is null)
        {
            var msg = !string.IsNullOrWhiteSpace(_lastStatusMessage)
                ? _lastStatusMessage
                : snapshot.LegalitySummary;
            _tvStatusMessage.Text = msg;
            _tvStatusMessage.SetTextColor(GetThemeColor(
                _lastStatusIsError ? Resource.Color.status_fishy : Resource.Color.text_secondary));
        }

        if (_tvIvColHeader is not null)
        {
            _tvIvColHeader.Text = isGen12 ? "DV (0–15)" : "IV (0–31)";
        }

        for (var i = 0; i < 6; i++)
        {
            var r = _rowViews[i];
            if (r is null) continue;

            var iv = snapshot.IvsOrDvs[i];
            var calc = snapshot.CalculatedStats[i];
            var natMod = statRows[i].NatureModifier;

            var natSuffix = natMod > 0 ? " +" : natMod < 0 ? " -" : string.Empty;
            r.Name.Text = $"{StatShortNames[i]}{natSuffix}";
            r.Name.SetTextColor(GetThemeColor(natMod switch
            {
                > 0 => Resource.Color.status_legal,
                < 0 => Resource.Color.status_illegal,
                _ => Resource.Color.text_primary,
            }));

            r.Iv.Text = iv.ToString();
            r.Iv.SetTextColor(GetIvColor(iv, snapshot.MaxIvOrDv));

            r.Calc.Text = calc.ToString();

            if (_previousStats is { Length: 6 })
            {
                var diff = calc - _previousStats[i];
                if (diff > 0)
                {
                    r.Delta.Text = $"+{diff}";
                    r.Delta.SetTextColor(GetThemeColor(Resource.Color.status_legal));
                }
                else if (diff < 0)
                {
                    r.Delta.Text = diff.ToString();
                    r.Delta.SetTextColor(GetThemeColor(Resource.Color.status_illegal));
                }
                else
                {
                    r.Delta.Text = "—";
                    r.Delta.SetTextColor(GetThemeColor(Resource.Color.text_muted));
                }
            }
            else
            {
                r.Delta.Text = "—";
                r.Delta.SetTextColor(GetThemeColor(Resource.Color.text_muted));
            }
        }

        if (_tvTotalsHp is not null)
        {
            var maxTotal = isGen12 ? 90 : 186;
            var label = isGen12 ? "DVs" : "IVs";
            _tvTotalsHp.Text = $"Total {label}: {snapshot.IvOrDvTotal}/{maxTotal}  •  HP: {snapshot.HiddenPowerDisplay}";
        }

        UpdateGenerationStateUi(_rollCts is not null);
    }

    private void ConfigureVisibilityForFormat(int format)
    {
        var isGen12 = format <= 2;
        var isGen34 = format is 3 or 4;
        var isGen5 = format == 5;

        if (_tvMethodTitle is not null)
        {
            _tvMethodTitle.Text = isGen12
                ? "DV Preset"
                : isGen5
                    ? "Gen 5 Mode"
                    : format >= 6 ? $"Gen {format} • PID + IVs" : "RNG Method (Gen 3/4)";
        }

        if (_llMethodButtons is not null)
            _llMethodButtons.Visibility = isGen34 ? ViewStates.Visible : ViewStates.Gone;
        if (_llGen12Presets is not null)
            _llGen12Presets.Visibility = isGen12 ? ViewStates.Visible : ViewStates.Gone;
        if (_btnDvShiny is not null)
            _btnDvShiny.Visibility = format == 2 ? ViewStates.Visible : ViewStates.Gone;
        if (_tvGen5Info is not null)
            _tvGen5Info.Visibility = isGen5 ? ViewStates.Visible : ViewStates.Gone;

        if (_llConstraintsSection is not null)
            _llConstraintsSection.Visibility = isGen12 ? ViewStates.Gone : ViewStates.Visible;
        if (_cbKeepIvs is not null)
            _cbKeepIvs.Visibility = isGen34 || format >= 6 ? ViewStates.Visible : ViewStates.Gone;

        if (_llShinySection is not null)
            _llShinySection.Visibility = format >= 2 ? ViewStates.Visible : ViewStates.Gone;

        if (_llIvFiltersSection is not null)
            _llIvFiltersSection.Visibility = isGen34 || format >= 6 ? ViewStates.Visible : ViewStates.Gone;
    }

    private void UpdateControlsAppearance()
    {
        SetPillSelected(_btnMethod1, _selectedMethod == PIDType.Method_1);
        SetPillSelected(_btnMethod2, _selectedMethod == PIDType.Method_2);
        SetPillSelected(_btnMethod4, _selectedMethod == PIDType.Method_4);

        SetPillSelected(_btnDvNormal, _gen12Preset == Gen12DvPreset.Normal);
        SetPillSelected(_btnDvShiny, _gen12Preset == Gen12DvPreset.ShinyGen2);
        SetPillSelected(_btnDvMax, _gen12Preset == Gen12DvPreset.MaxDvs);

        SetPillSelected(_btnShinyAvoid, _shinyMode == ShinyFilterMode.Avoid);
        SetPillSelected(_btnShinyAny, _shinyMode == ShinyFilterMode.Any);
        SetPillSelected(_btnShinyForce, _shinyMode == ShinyFilterMode.Force);

        if (_tvMinIvValue is not null) _tvMinIvValue.Text = _minSingleIv.ToString();
        if (_tvMinTotalValue is not null) _tvMinTotalValue.Text = _minTotalIv.ToString();

        var keepIvs = _cbKeepIvs?.Checked ?? false;
        if (_llIvFiltersSection is not null)
        {
            _llIvFiltersSection.Alpha = keepIvs ? 0.45f : 1.0f;
        }
        var filterEnabled = !keepIvs && _rollCts is null;
        if (_btnMinIvMinus is not null) _btnMinIvMinus.Enabled = filterEnabled;
        if (_tvMinIvValue is not null) _tvMinIvValue.Enabled = filterEnabled;
        if (_btnMinIvPlus is not null) _btnMinIvPlus.Enabled = filterEnabled;
        if (_btnMinTotalMinus is not null) _btnMinTotalMinus.Enabled = filterEnabled;
        if (_tvMinTotalValue is not null) _tvMinTotalValue.Enabled = filterEnabled;
        if (_btnMinTotalPlus is not null) _btnMinTotalPlus.Enabled = filterEnabled;
    }

    private void UpdateGenerationStateUi(bool isGenerating)
    {
        var format = _session?.Editor.Format ?? 3;
        if (_btnGenerate is not null)
        {
            _btnGenerate.Text = isGenerating
                ? "Cancel Search"
                : format <= 2
                    ? "Generate DVs (X)"
                    : format == 5
                        ? "Generate PID (X)"
                        : "Generate PID + IVs (X)";
        }

        var undoCount = _session?.UndoCount ?? 0;
        var canUndo = !isGenerating && undoCount > 0;
        if (_btnUndo is not null)
        {
            _btnUndo.Enabled = canUndo;
            _btnUndo.Alpha = canUndo ? 1.0f : 0.45f;
            _btnUndo.Text = undoCount > 0 ? $"← Undo ({undoCount})" : "← Undo";
        }
    }

    private void SetPillSelected(TextView? view, bool selected)
    {
        if (view is null || Context is null) return;
        view.SetBackgroundResource(selected
            ? Resource.Drawable.bg_pill_selected
            : Resource.Drawable.bg_button_secondary);
        view.SetTextColor(GetThemeColor(selected
            ? Resource.Color.accent_focus
            : Resource.Color.text_primary));
    }

    private Color GetIvColor(int iv, int max)
    {
        if (iv >= max) return GetThemeColor(Resource.Color.accent_focus);
        if (iv >= (max >= 31 ? 25 : 12)) return GetThemeColor(Resource.Color.status_legal);
        if (iv == 0) return GetThemeColor(Resource.Color.text_muted);
        return GetThemeColor(Resource.Color.text_primary);
    }

    private Color GetThemeColor(int colorResId) =>
        UiHelpers.GetThemeColor(Context!, colorResId);

    private sealed record StatPreviewRow(
        TextView Name,
        TextView Iv,
        TextView Calc,
        TextView Delta);
}
