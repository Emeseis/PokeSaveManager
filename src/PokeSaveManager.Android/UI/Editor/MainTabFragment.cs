using Android.OS;
using Android.Views;
using Android.Widget;
using PokeSaveManager.Android.Infrastructure;
using PKHeX.Core;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Editor;

public sealed class MainTabFragment : Fragment
{
    private TextView? _btnSpecies;
    private TextView? _btnNickname;
    private CheckBox? _cbNicknamed;
    private TextView? _btnLevelMinus;
    private TextView? _btnLevelValue;
    private TextView? _btnLevelPlus;
    private TextView? _btnLevel100;
    private TextView? _btnExp;
    private LinearLayout? _llNatureRow;
    private TextView? _btnNature;
    private LinearLayout? _llAbilityRow;
    private TextView? _btnAbility;

    private LinearLayout? _llHeldItemRow;
    private TextView? _btnHeldItem;
    private LinearLayout? _llGenderCol;
    private TextView? _btnGender;
    private LinearLayout? _llBallCol;
    private TextView? _btnBall;
    private LinearLayout? _llFormRow;
    private TextView? _btnForm;
    private LinearLayout? _llFriendshipPokerusRow;
    private TextView? _btnFriendship;
    private TextView? _btnPokerus;
    private LinearLayout? _llFlagsRow;
    private CheckBox? _cbShiny;
    private CheckBox? _cbEgg;
    private TextView? _btnOpenPidIv;

    private bool _suppressCheckEvents;
    private bool _needsBind;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_editor_main, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnSpecies = view.FindViewById<TextView>(Resource.Id.btnMainSpecies);
        _btnNickname = view.FindViewById<TextView>(Resource.Id.btnMainNickname);
        _cbNicknamed = view.FindViewById<CheckBox>(Resource.Id.cbMainNicknamed);
        _btnLevelMinus = view.FindViewById<TextView>(Resource.Id.btnMainLevelMinus);
        _btnLevelValue = view.FindViewById<TextView>(Resource.Id.btnMainLevelValue);
        _btnLevelPlus = view.FindViewById<TextView>(Resource.Id.btnMainLevelPlus);
        _btnLevel100 = view.FindViewById<TextView>(Resource.Id.btnMainLevel100);
        _btnExp = view.FindViewById<TextView>(Resource.Id.btnMainExp);
        _llNatureRow = view.FindViewById<LinearLayout>(Resource.Id.llMainNatureRow);
        _btnNature = view.FindViewById<TextView>(Resource.Id.btnMainNature);
        _llAbilityRow = view.FindViewById<LinearLayout>(Resource.Id.llMainAbilityRow);
        _btnAbility = view.FindViewById<TextView>(Resource.Id.btnMainAbility);

        _llHeldItemRow = view.FindViewById<LinearLayout>(Resource.Id.llMainHeldItemRow);
        _btnHeldItem = view.FindViewById<TextView>(Resource.Id.btnMainHeldItem);
        _llGenderCol = view.FindViewById<LinearLayout>(Resource.Id.llMainGenderCol);
        _btnGender = view.FindViewById<TextView>(Resource.Id.btnMainGender);
        _llBallCol = view.FindViewById<LinearLayout>(Resource.Id.llMainBallCol);
        _btnBall = view.FindViewById<TextView>(Resource.Id.btnMainBall);
        _llFormRow = view.FindViewById<LinearLayout>(Resource.Id.llMainFormRow);
        _btnForm = view.FindViewById<TextView>(Resource.Id.btnMainForm);
        _llFriendshipPokerusRow = view.FindViewById<LinearLayout>(Resource.Id.llMainFriendshipPokerusRow);
        _btnFriendship = view.FindViewById<TextView>(Resource.Id.btnMainFriendship);
        _btnPokerus = view.FindViewById<TextView>(Resource.Id.btnMainPokerus);
        _llFlagsRow = view.FindViewById<LinearLayout>(Resource.Id.llMainFlagsRow);
        _cbShiny = view.FindViewById<CheckBox>(Resource.Id.cbMainShiny);
        _cbEgg = view.FindViewById<CheckBox>(Resource.Id.cbMainEgg);
        _btnOpenPidIv = view.FindViewById<TextView>(Resource.Id.btnMainOpenPidIv);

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
        if (_btnSpecies is not null)
        {
            _btnSpecies.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(Context, "Species", ed.GetSpeciesOptions(), ed.Pokemon.Species, opt =>
                {
                    ed.SetSpecies((ushort)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnNickname is not null)
        {
            _btnNickname.Click += (_, _) => ShowNicknameDialog();
        }

        if (_cbNicknamed is not null)
        {
            _cbNicknamed.CheckedChange += (_, args) =>
            {
                if (_suppressCheckEvents || AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetNickname(ed.Pokemon.Nickname, args.IsChecked);
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnLevelMinus is not null)
        {
            _btnLevelMinus.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetLevel((byte)Math.Max(1, ed.Pokemon.CurrentLevel - 1));
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnLevelPlus is not null)
        {
            _btnLevelPlus.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetLevel((byte)Math.Min(100, ed.Pokemon.CurrentLevel + 1));
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnLevelValue is not null)
        {
            _btnLevelValue.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.ShowNumericInput(Context, "Level", ed.Pokemon.CurrentLevel, 1, 100, val =>
                {
                    ed.SetLevel((byte)val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnLevel100 is not null)
        {
            _btnLevel100.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetLevel(100);
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnExp is not null)
        {
            _btnExp.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                var maxExp = (int)Math.Min(int.MaxValue, Experience.GetEXP(100, ed.Pokemon.PersonalInfo.EXPGrowth));
                SearchablePickerDialog.ShowNumericInput(Context, "Experience (EXP)", (int)ed.Pokemon.EXP, 0, maxExp, val =>
                {
                    ed.SetExp((uint)val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnNature is not null)
        {
            _btnNature.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.ShowSimpleList(Context, "Nature", ed.GetNatureOptions(), (int)ed.Pokemon.Nature, opt =>
                {
                    ed.SetNature((Nature)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnAbility is not null)
        {
            _btnAbility.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                var options = ed.GetAbilityOptions();
                var currentIdx = ed.Pokemon.AbilityNumber switch
                {
                    4 => 2,
                    2 => 1,
                    _ => 0,
                };
                SearchablePickerDialog.ShowSimpleList(Context, "Ability", options, currentIdx, opt =>
                {
                    ed.SetAbilityIndex(opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnHeldItem is not null)
        {
            _btnHeldItem.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(Context, "Held Item", ed.GetItemOptions(), ed.Pokemon.HeldItem, opt =>
                {
                    ed.SetHeldItem(opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnGender is not null)
        {
            _btnGender.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed || !ed.Pokemon.PersonalInfo.IsDualGender) return;
                ed.SetGender((byte)(ed.Pokemon.Gender == 0 ? 1 : 0));
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnBall is not null)
        {
            _btnBall.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.ShowSimpleList(Context, "Poké Ball", ed.GetBallOptions(), ed.Pokemon.Ball, opt =>
                {
                    ed.SetBall((byte)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnForm is not null)
        {
            _btnForm.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(Context, "Form", ed.GetFormOptions(), ed.Pokemon.Form, opt =>
                {
                    ed.SetForm((byte)opt.Id);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnFriendship is not null)
        {
            _btnFriendship.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.ShowNumericInput(Context, "Friendship", ed.Pokemon.CurrentFriendship, 0, 255, val =>
                {
                    ed.SetFriendship((byte)val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };
        }

        if (_btnPokerus is not null)
        {
            _btnPokerus.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                if (!ed.Pokemon.IsPokerusInfected)
                {
                    ed.SetPokerus(1, 4);
                }
                else if (!ed.Pokemon.IsPokerusCured)
                {
                    ed.SetPokerus(1, 0);
                }
                else
                {
                    ed.SetPokerus(0, 0);
                }
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_cbShiny is not null)
        {
            _cbShiny.CheckedChange += (_, args) =>
            {
                if (_suppressCheckEvents || AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetShiny(args.IsChecked);
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_cbEgg is not null)
        {
            _cbEgg.CheckedChange += (_, args) =>
            {
                if (_suppressCheckEvents || AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetIsEgg(args.IsChecked);
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnOpenPidIv is not null)
        {
            _btnOpenPidIv.Click += (_, _) => (Activity as PokemonEditorActivity)?.ShowSubTab(2);
        }
    }

    private void ShowNicknameDialog()
    {
        if (Context is null || AppSessionHolder.ActiveEditor is not { } ed)
        {
            return;
        }

        SearchablePickerDialog.ShowTextInput(
            Context,
            "Nickname",
            ed.Pokemon.Nickname,
            raw =>
            {
                var text = raw.Trim();
                ed.SetNickname(text, !string.IsNullOrEmpty(text));
                AppSessionHolder.NotifyEditorPokemonChanged();
            });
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
            if (_cbShiny is not null) _cbShiny.Enabled = ed.Format < 6;
            if (_cbEgg is not null) _cbEgg.Enabled = ed.Format < 6;
            if (_btnSpecies is not null) _btnSpecies.Text = $"#{pkm.Species:000} {ed.GetSpeciesDisplayName()}";
            if (_btnNickname is not null) _btnNickname.Text = pkm.Nickname;
            if (_cbNicknamed is not null) _cbNicknamed.Checked = pkm.IsNicknamed;
            if (_btnLevelValue is not null) _btnLevelValue.Text = $"Lv.{pkm.CurrentLevel}";
            if (_btnExp is not null) _btnExp.Text = $"EXP: {pkm.EXP}";

            if (_llNatureRow is not null) _llNatureRow.Visibility = ed.SupportsNature ? ViewStates.Visible : ViewStates.Gone;
            if (_btnNature is not null && ed.SupportsNature)
            {
                _btnNature.Text = ed.GetNatureDisplayName();
            }

            if (_llAbilityRow is not null) _llAbilityRow.Visibility = ed.SupportsAbility ? ViewStates.Visible : ViewStates.Gone;
            if (_btnAbility is not null && ed.SupportsAbility)
            {
                var abName = pkm.Ability < GameInfo.Strings.abilitylist.Length
                    ? GameInfo.Strings.abilitylist[pkm.Ability]
                    : $"#{pkm.Ability}";
                var abSlot = pkm.AbilityNumber switch
                {
                    4 => "H",
                    2 => "2",
                    _ => "1",
                };
                _btnAbility.Text = $"[{abSlot}] {abName}";
            }

            if (_llHeldItemRow is not null) _llHeldItemRow.Visibility = ed.SupportsHeldItem ? ViewStates.Visible : ViewStates.Gone;
            if (_btnHeldItem is not null && ed.SupportsHeldItem)
            {
                _btnHeldItem.Text = pkm.HeldItem > 0 && pkm.HeldItem < GameInfo.Strings.itemlist.Length
                    ? GameInfo.Strings.itemlist[pkm.HeldItem]
                    : "(None)";
            }

            if (_llGenderCol is not null) _llGenderCol.Visibility = ed.SupportsGender ? ViewStates.Visible : ViewStates.Gone;
            if (_btnGender is not null && ed.SupportsGender)
            {
                var (genderLabel, genderColorRes) = pkm.Gender switch
                {
                    0 => ("♂ Male", Resource.Color.gender_male),
                    1 => ("♀ Female", Resource.Color.gender_female),
                    _ => ("— Genderless", Resource.Color.text_muted),
                };
                _btnGender.Text = genderLabel;
                if (Context is not null)
                {
                    _btnGender.SetTextColor(UiHelpers.GetThemeColor(Context, genderColorRes));
                }
                _btnGender.Alpha = pkm.PersonalInfo.IsDualGender ? 1.0f : 0.6f;
            }

            if (_llBallCol is not null) _llBallCol.Visibility = ed.SupportsBall ? ViewStates.Visible : ViewStates.Gone;
            if (_btnBall is not null && ed.SupportsBall)
            {
                _btnBall.Text = pkm.Ball < GameInfo.Strings.balllist.Length
                    ? GameInfo.Strings.balllist[pkm.Ball]
                    : $"Ball #{pkm.Ball}";
            }

            var forms = ed.GetFormOptions();
            if (_llFormRow is not null) _llFormRow.Visibility = forms.Count > 1 ? ViewStates.Visible : ViewStates.Gone;
            if (_btnForm is not null && forms.Count > 1)
            {
                _btnForm.Text = pkm.Form < forms.Count ? forms[pkm.Form].Name : $"Form {pkm.Form}";
            }

            if (_llFriendshipPokerusRow is not null)
            {
                _llFriendshipPokerusRow.Visibility = ed.SupportsFriendship ? ViewStates.Visible : ViewStates.Gone;
            }
            if (_btnFriendship is not null) _btnFriendship.Text = pkm.CurrentFriendship.ToString();
            if (_btnPokerus is not null)
            {
                _btnPokerus.Text = pkm.IsPokerusCured
                    ? "Cured"
                    : pkm.IsPokerusInfected
                        ? $"Infected ({pkm.PokerusDays}d)"
                        : "None";
            }

            if (_llFlagsRow is not null) _llFlagsRow.Visibility = ed.SupportsShiny ? ViewStates.Visible : ViewStates.Gone;
            if (_cbShiny is not null) _cbShiny.Checked = pkm.IsShiny;
            if (_cbEgg is not null) _cbEgg.Checked = pkm.IsEgg;
        }
        finally
        {
            _suppressCheckEvents = false;
        }
    }
}
