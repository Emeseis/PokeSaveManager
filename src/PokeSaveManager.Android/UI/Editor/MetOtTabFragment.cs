using System.Globalization;
using Android.OS;
using Android.Views;
using Android.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Editing;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Editor;

public sealed class MetOtTabFragment : Fragment
{
    private TextView? _btnOriginGame;
    private LinearLayout? _llMetLocationSection;
    private TextView? _btnMetLocation;
    private TextView? _btnMetLevel;
    private LinearLayout? _llMetDateCol;
    private TextView? _btnMetDate;
    private LinearLayout? _llMetEggSection;
    private TextView? _btnEggLocation;
    private TextView? _btnEggDate;
    private CheckBox? _cbFateful;
    private TextView? _btnMetSuggest;

    private TextView? _btnOtName;
    private LinearLayout? _llOtGenderRow;
    private TextView? _btnOtGender;
    private TextView? _tvOtTidLabel;
    private TextView? _btnOtTid;
    private LinearLayout? _llOtSidCol;
    private TextView? _tvOtSidLabel;
    private TextView? _btnOtSid;
    private LinearLayout? _llOtLanguageRow;
    private TextView? _btnOtLanguage;
    private LinearLayout? _llOtHtSection;
    private TextView? _btnOtHandler;
    private TextView? _btnOtHtName;
    private TextView? _btnOtHtGender;

    private bool _suppressCheckEvents;
    private bool _needsBind;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_editor_met_ot, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnOriginGame = view.FindViewById<TextView>(Resource.Id.btnMetOriginGame);
        _llMetLocationSection = view.FindViewById<LinearLayout>(Resource.Id.llMetLocationSection);
        _btnMetLocation = view.FindViewById<TextView>(Resource.Id.btnMetLocation);
        _btnMetLevel = view.FindViewById<TextView>(Resource.Id.btnMetLevel);
        _llMetDateCol = view.FindViewById<LinearLayout>(Resource.Id.llMetDateCol);
        _btnMetDate = view.FindViewById<TextView>(Resource.Id.btnMetDate);
        _llMetEggSection = view.FindViewById<LinearLayout>(Resource.Id.llMetEggSection);
        _btnEggLocation = view.FindViewById<TextView>(Resource.Id.btnMetEggLocation);
        _btnEggDate = view.FindViewById<TextView>(Resource.Id.btnMetEggDate);
        _cbFateful = view.FindViewById<CheckBox>(Resource.Id.cbMetFateful);
        _btnMetSuggest = view.FindViewById<TextView>(Resource.Id.btnMetSuggest);

        _btnOtName = view.FindViewById<TextView>(Resource.Id.btnOtName);
        _llOtGenderRow = view.FindViewById<LinearLayout>(Resource.Id.llOtGenderRow);
        _btnOtGender = view.FindViewById<TextView>(Resource.Id.btnOtGender);
        _tvOtTidLabel = view.FindViewById<TextView>(Resource.Id.tvOtTidLabel);
        _btnOtTid = view.FindViewById<TextView>(Resource.Id.btnOtTid);
        _llOtSidCol = view.FindViewById<LinearLayout>(Resource.Id.llOtSidCol);
        _tvOtSidLabel = view.FindViewById<TextView>(Resource.Id.tvOtSidLabel);
        _btnOtSid = view.FindViewById<TextView>(Resource.Id.btnOtSid);
        _llOtLanguageRow = view.FindViewById<LinearLayout>(Resource.Id.llOtLanguageRow);
        _btnOtLanguage = view.FindViewById<TextView>(Resource.Id.btnOtLanguage);
        _llOtHtSection = view.FindViewById<LinearLayout>(Resource.Id.llOtHtSection);
        _btnOtHandler = view.FindViewById<TextView>(Resource.Id.btnOtHandler);
        _btnOtHtName = view.FindViewById<TextView>(Resource.Id.btnOtHtName);
        _btnOtHtGender = view.FindViewById<TextView>(Resource.Id.btnOtHtGender);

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

    private void WireEvents()
    {
        if (_btnOriginGame is not null)
        {
            _btnOriginGame.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(Context, "Origin Game", ed.GetOriginVersionOptions(), (int)ed.Pokemon.Version, opt =>
                {
                    ed.SetOriginVersion((GameVersion)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnMetLocation is not null)
        {
            _btnMetLocation.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(Context, "Met Location", ed.GetMetLocationOptions(false), ed.Pokemon.MetLocation, opt =>
                {
                    ed.SetMetLocation((ushort)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnMetLevel is not null)
        {
            _btnMetLevel.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.ShowNumericInput(Context, "Met Level", ed.Pokemon.MetLevel, 0, 100, val =>
                {
                    ed.SetMetLevel((byte)val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnMetDate is not null)
        {
            _btnMetDate.Click += (_, _) => ShowDateDialog("Met Date (YYYY-MM-DD)", AppSessionHolder.ActiveEditor?.Pokemon.MetDate, d =>
            {
                AppSessionHolder.ActiveEditor?.SetMetDate(d);
                AppSessionHolder.NotifyEditorPokemonChanged();
            });
        }

        if (_btnEggLocation is not null)
        {
            _btnEggLocation.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(Context, "Egg Location", ed.GetMetLocationOptions(true), ed.Pokemon.EggLocation, opt =>
                {
                    ed.SetEggLocation((ushort)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnEggDate is not null)
        {
            _btnEggDate.Click += (_, _) => ShowDateDialog("Egg Date (YYYY-MM-DD)", AppSessionHolder.ActiveEditor?.Pokemon.EggMetDate, d =>
            {
                AppSessionHolder.ActiveEditor?.SetEggMetDate(d);
                AppSessionHolder.NotifyEditorPokemonChanged();
            });
        }

        if (_cbFateful is not null)
        {
            _cbFateful.CheckedChange += (_, args) =>
            {
                if (_suppressCheckEvents || AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetFatefulEncounter(args.IsChecked);
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnMetSuggest is not null)
        {
            _btnMetSuggest.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { SupportsSuggestMetLocation: true } ed) return;
                var outcome = ed.ApplySuggestMetLocation();
                AppSessionHolder.NotifyEditorPokemonChanged();
                if (Context is not null)
                {
                    Toast.MakeText(Context, outcome.Message, ToastLength.Short)?.Show();
                }
            };
        }

        if (_btnOtName is not null)
        {
            _btnOtName.Click += (_, _) => ShowOtNameDialog();
        }

        if (_btnOtGender is not null)
        {
            _btnOtGender.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetOtGender((byte)(ed.Pokemon.OriginalTrainerGender == 0 ? 1 : 0));
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnOtTid is not null)
        {
            _btnOtTid.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                var title = ed.UsesSevenDigitId ? "TID (6-digit)" : "TID";
                SearchablePickerDialog.ShowNumericInput(Context, title, (int)ed.DisplayTid, 0, (int)ed.MaxDisplayTid, val =>
                {
                    ed.SetDisplayTid((uint)val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnOtSid is not null)
        {
            _btnOtSid.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                var title = ed.UsesSevenDigitId ? "SID (4-digit)" : "SID";
                SearchablePickerDialog.ShowNumericInput(Context, title, (int)ed.DisplaySid, 0, (int)ed.MaxDisplaySid, val =>
                {
                    ed.SetDisplaySid((uint)val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnOtLanguage is not null)
        {
            _btnOtLanguage.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.ShowSimpleList(Context, "Language", ed.GetLanguageOptions(), ed.Pokemon.Language, opt =>
                {
                    ed.SetLanguage(opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnOtHandler is not null)
        {
            _btnOtHandler.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { SupportsHandlingTrainer: true } ed) return;
                if (ed.Pokemon.CurrentHandler == 0 &&
                    string.IsNullOrWhiteSpace(ed.Pokemon.HandlingTrainerName) &&
                    string.IsNullOrWhiteSpace(ed.SaveFile.OT))
                {
                    ShowHtNameDialog();
                    return;
                }

                ed.SetCurrentHandler((byte)(ed.Pokemon.CurrentHandler == 0 ? 1 : 0));
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnOtHtName is not null)
        {
            _btnOtHtName.Click += (_, _) => ShowHtNameDialog();
        }

        if (_btnOtHtGender is not null)
        {
            _btnOtHtGender.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { SupportsHandlingTrainer: true } ed) return;
                ed.SetHandlingTrainerGender((byte)(ed.Pokemon.HandlingTrainerGender == 0 ? 1 : 0));
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }
    }

    private void ShowOtNameDialog()
    {
        if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;

        SearchablePickerDialog.ShowTextInput(
            Context,
            $"OT Name (max {ed.MaxOtLength})",
            ed.Pokemon.OriginalTrainerName,
            text =>
            {
                ed.SetOtName(text);
                AppSessionHolder.NotifyEditorPokemonChanged();
            });
    }

    private void ShowHtNameDialog()
    {
        if (Context is null || AppSessionHolder.ActiveEditor is not { SupportsHandlingTrainer: true } ed) return;

        SearchablePickerDialog.ShowTextInput(
            Context,
            $"HT Name (max {ed.MaxOtLength})",
            ed.Pokemon.HandlingTrainerName,
            text =>
            {
                ed.SetHandlingTrainerName(text);
                AppSessionHolder.NotifyEditorPokemonChanged();
            },
            hint: "Empty clears HT");
    }

    private void ShowDateDialog(string title, DateOnly? current, Action<DateOnly?> onApply)
    {
        if (Context is null) return;

        SearchablePickerDialog.ShowTextInput(
            Context,
            title,
            current?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
            text =>
            {
                var raw = text.Trim();
                if (string.IsNullOrEmpty(raw))
                {
                    onApply(null);
                }
                else if (DateOnly.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    if (!PokemonEditorModel.IsValidMetDate(date))
                    {
                        Toast.MakeText(Context, "Date must be between 2000-01-01 and 2099-12-31.", ToastLength.Short)?.Show();
                        return;
                    }

                    onApply(date);
                }
                else
                {
                    Toast.MakeText(Context, "Invalid date. Use YYYY-MM-DD.", ToastLength.Short)?.Show();
                }
            },
            hint: "YYYY-MM-DD (empty clears)",
            inputType: global::Android.Text.InputTypes.ClassDatetime);
    }

    private void Bind()
    {
        if (!IsAdded || AppSessionHolder.ActiveEditor is not { } ed)
        {
            return;
        }

        var pkm = ed.Pokemon;
        _suppressCheckEvents = true;
        try
        {
            if (_btnOriginGame is not null)
            {
                _btnOriginGame.Text = ed.GetOriginVersionDisplayName();
            }

            if (_llMetLocationSection is not null)
            {
                _llMetLocationSection.Visibility = ed.SupportsMetLocation ? ViewStates.Visible : ViewStates.Gone;
            }
            if (_btnMetLocation is not null && ed.SupportsMetLocation)
            {
                _btnMetLocation.Text = ed.GetMetLocationDisplayName(isEgg: false);
            }
            if (_btnMetLevel is not null) _btnMetLevel.Text = pkm.MetLevel.ToString();

            if (_llMetDateCol is not null) _llMetDateCol.Visibility = ed.SupportsMetDate ? ViewStates.Visible : ViewStates.Gone;
            if (_btnMetDate is not null)
            {
                _btnMetDate.Text = pkm.MetDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
            }

            if (_llMetEggSection is not null) _llMetEggSection.Visibility = ed.SupportsEggMetInfo ? ViewStates.Visible : ViewStates.Gone;
            if (_btnEggLocation is not null && ed.SupportsEggMetInfo)
            {
                _btnEggLocation.Text = ed.GetMetLocationDisplayName(isEgg: true);
            }
            if (_btnEggDate is not null)
            {
                _btnEggDate.Text = pkm.EggMetDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "—";
            }

            if (_cbFateful is not null)
            {
                _cbFateful.Visibility = ed.SupportsFatefulEncounter ? ViewStates.Visible : ViewStates.Gone;
                _cbFateful.Checked = pkm.FatefulEncounter;
            }

            if (_btnMetSuggest is not null)
            {
                _btnMetSuggest.Visibility = ed.SupportsSuggestMetLocation ? ViewStates.Visible : ViewStates.Gone;
            }

            if (_btnOtName is not null) _btnOtName.Text = string.IsNullOrEmpty(pkm.OriginalTrainerName) ? "(None)" : pkm.OriginalTrainerName;
            if (_llOtGenderRow is not null) _llOtGenderRow.Visibility = ed.SupportsOtGender ? ViewStates.Visible : ViewStates.Gone;
            if (_btnOtGender is not null)
            {
                _btnOtGender.Text = pkm.OriginalTrainerGender == 1 ? "♀ Female" : "♂ Male";
            }
            if (_tvOtTidLabel is not null)
            {
                _tvOtTidLabel.Text = ed.UsesSevenDigitId ? "TID (6-digit)" : "TID (0–65535)";
            }
            if (_btnOtTid is not null)
            {
                _btnOtTid.Text = ed.DisplayTid.ToString(ed.UsesSevenDigitId ? "D6" : "D5");
            }

            if (_llOtSidCol is not null) _llOtSidCol.Visibility = ed.SupportsSid ? ViewStates.Visible : ViewStates.Gone;
            if (_tvOtSidLabel is not null)
            {
                _tvOtSidLabel.Text = ed.UsesSevenDigitId ? "SID (4-digit)" : "SID (0–65535)";
            }
            if (_btnOtSid is not null)
            {
                _btnOtSid.Text = ed.DisplaySid.ToString(ed.UsesSevenDigitId ? "D4" : "D5");
            }

            if (_llOtLanguageRow is not null) _llOtLanguageRow.Visibility = ed.SupportsLanguage ? ViewStates.Visible : ViewStates.Gone;
            if (_btnOtLanguage is not null && ed.SupportsLanguage)
            {
                _btnOtLanguage.Text = ed.GetLanguageDisplayName();
            }

            if (_llOtHtSection is not null)
            {
                _llOtHtSection.Visibility = ed.SupportsHandlingTrainer ? ViewStates.Visible : ViewStates.Gone;
            }
            if (ed.SupportsHandlingTrainer)
            {
                if (_btnOtHandler is not null) _btnOtHandler.Text = pkm.CurrentHandler == 1 ? "HT" : "OT";
                if (_btnOtHtName is not null) _btnOtHtName.Text = string.IsNullOrWhiteSpace(pkm.HandlingTrainerName) ? "(None)" : pkm.HandlingTrainerName;
                if (_btnOtHtGender is not null) _btnOtHtGender.Text = pkm.HandlingTrainerGender == 1 ? "♀" : "♂";
            }
        }
        finally
        {
            _suppressCheckEvents = false;
        }
    }
}
