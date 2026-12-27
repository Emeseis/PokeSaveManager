using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Trainer;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Trainer;

public sealed class TrainerFragment : Fragment, IGamepadKeyHandler
{
    private LinearLayout? _llNoSave;
    private LinearLayout? _llContent;
    private TextView? _btnGoToSaves;

    private TextView? _btnOt;
    private TextView? _btnGender;
    private TextView? _btnTid;
    private TextView? _tvSidLabel;
    private TextView? _btnSid;
    private TextView? _tvTsv;
    private LinearLayout? _llRivalRow;
    private TextView? _btnRival;
    private CheckBox? _cbSyncOwned;

    private TextView? _btnMoney;
    private TextView? _btnMoneyMax;
    private LinearLayout? _llCoinsRow;
    private TextView? _btnCoins;
    private TextView? _btnCoinsMax;
    private LinearLayout? _llExtraRow;
    private TextView? _tvExtraLabel;
    private TextView? _btnExtra;
    private TextView? _btnExtraMax;
    private TextView? _btnHours;
    private TextView? _btnMinutes;
    private TextView? _btnSeconds;
    private TextView? _btnResetTime;

    private TextView? _tvBadgesHeader;
    private TextView? _btnBadgesAll;
    private TextView? _btnBadgesNone;
    private RecyclerView? _rvBadges;
    private BadgeGridAdapter? _badgeAdapter;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_trainer, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _llNoSave = view.FindViewById<LinearLayout>(Resource.Id.llTrainerNoSave);
        _llContent = view.FindViewById<LinearLayout>(Resource.Id.llTrainerContent);
        _btnGoToSaves = view.FindViewById<TextView>(Resource.Id.btnTrainerGoToSaves);

        _btnOt = view.FindViewById<TextView>(Resource.Id.btnTrainerOt);
        _btnGender = view.FindViewById<TextView>(Resource.Id.btnTrainerGender);
        _btnTid = view.FindViewById<TextView>(Resource.Id.btnTrainerTid);
        _tvSidLabel = view.FindViewById<TextView>(Resource.Id.tvTrainerSidLabel);
        _btnSid = view.FindViewById<TextView>(Resource.Id.btnTrainerSid);
        _tvTsv = view.FindViewById<TextView>(Resource.Id.tvTrainerTsv);
        _llRivalRow = view.FindViewById<LinearLayout>(Resource.Id.llTrainerRivalRow);
        _btnRival = view.FindViewById<TextView>(Resource.Id.btnTrainerRival);
        _cbSyncOwned = view.FindViewById<CheckBox>(Resource.Id.cbSyncOwnedPokemon);

        _btnMoney = view.FindViewById<TextView>(Resource.Id.btnTrainerMoney);
        _btnMoneyMax = view.FindViewById<TextView>(Resource.Id.btnTrainerMoneyMax);
        _llCoinsRow = view.FindViewById<LinearLayout>(Resource.Id.llTrainerCoinsRow);
        _btnCoins = view.FindViewById<TextView>(Resource.Id.btnTrainerCoins);
        _btnCoinsMax = view.FindViewById<TextView>(Resource.Id.btnTrainerCoinsMax);
        _llExtraRow = view.FindViewById<LinearLayout>(Resource.Id.llTrainerExtraRow);
        _tvExtraLabel = view.FindViewById<TextView>(Resource.Id.tvTrainerExtraLabel);
        _btnExtra = view.FindViewById<TextView>(Resource.Id.btnTrainerExtra);
        _btnExtraMax = view.FindViewById<TextView>(Resource.Id.btnTrainerExtraMax);
        _btnHours = view.FindViewById<TextView>(Resource.Id.btnTrainerHours);
        _btnMinutes = view.FindViewById<TextView>(Resource.Id.btnTrainerMinutes);
        _btnSeconds = view.FindViewById<TextView>(Resource.Id.btnTrainerSeconds);
        _btnResetTime = view.FindViewById<TextView>(Resource.Id.btnTrainerResetTime);

        _tvBadgesHeader = view.FindViewById<TextView>(Resource.Id.tvBadgesHeader);
        _btnBadgesAll = view.FindViewById<TextView>(Resource.Id.btnBadgesAll);
        _btnBadgesNone = view.FindViewById<TextView>(Resource.Id.btnBadgesNone);
        _rvBadges = view.FindViewById<RecyclerView>(Resource.Id.rvBadges);

        _badgeAdapter = new BadgeGridAdapter(OnBadgeClicked);
        if (_rvBadges is not null && Context is not null)
        {
            _rvBadges.SetLayoutManager(new GridLayoutManager(Context, 4));
            _rvBadges.HasFixedSize = true;
            _rvBadges.SetItemAnimator(null);
            _rvBadges.SetAdapter(_badgeAdapter);
        }

        if (_btnGoToSaves is not null) _btnGoToSaves.Click += (_, _) => (Activity as MainActivity)?.ShowTab(0);
        if (_btnOt is not null) _btnOt.Click += (_, _) => EditOtName();
        if (_btnGender is not null) _btnGender.Click += (_, _) => ToggleGender();
        if (_btnTid is not null) _btnTid.Click += (_, _) => EditTid();
        if (_btnSid is not null) _btnSid.Click += (_, _) => EditSid();
        if (_btnRival is not null) _btnRival.Click += (_, _) => EditRivalName();
        if (_btnMoney is not null) _btnMoney.Click += (_, _) => EditMoney();
        if (_btnMoneyMax is not null) _btnMoneyMax.Click += (_, _) => SetMaxMoney();
        if (_btnCoins is not null) _btnCoins.Click += (_, _) => EditCoins();
        if (_btnCoinsMax is not null) _btnCoinsMax.Click += (_, _) => SetMaxCoins();
        if (_btnExtra is not null) _btnExtra.Click += (_, _) => EditExtraCurrency();
        if (_btnExtraMax is not null) _btnExtraMax.Click += (_, _) => SetMaxExtraCurrency();
        if (_btnHours is not null) _btnHours.Click += (_, _) => EditPlaytimePart(0);
        if (_btnMinutes is not null) _btnMinutes.Click += (_, _) => EditPlaytimePart(1);
        if (_btnSeconds is not null) _btnSeconds.Click += (_, _) => EditPlaytimePart(2);
        if (_btnResetTime is not null) _btnResetTime.Click += (_, _) => ConfirmResetPlaytime();
        if (_btnBadgesAll is not null) _btnBadgesAll.Click += (_, _) => ConfirmSetAllBadges(true);
        if (_btnBadgesNone is not null) _btnBadgesNone.Click += (_, _) => ConfirmSetAllBadges(false);

        AppSessionHolder.SessionStateChanged += RefreshAll;
        RefreshAll();
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= RefreshAll;
        base.OnDestroyView();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            RefreshAll();
        }
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (AppSessionHolder.CurrentSession is null)
        {
            return false;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode) && _cbSyncOwned is not null)
        {
            _cbSyncOwned.Checked = !_cbSyncOwned.Checked;
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            var snap = TrainerInfoService.GetSnapshot(AppSessionHolder.CurrentSession.SaveFile);
            var allEarned = snap.Badges.Count > 0 && snap.Badges.All(b => b.IsEarned);
            ConfirmSetAllBadges(!allEarned);
            return true;
        }

        return false;
    }

    private bool SyncOwnedEnabled => _cbSyncOwned?.Checked ?? true;

    private void RefreshAll()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            if (_llNoSave is not null) _llNoSave.Visibility = ViewStates.Visible;
            if (_llContent is not null) _llContent.Visibility = ViewStates.Gone;
            return;
        }

        if (_llNoSave is not null) _llNoSave.Visibility = ViewStates.Gone;
        if (_llContent is not null) _llContent.Visibility = ViewStates.Visible;

        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);

        if (_btnOt is not null) _btnOt.Text = string.IsNullOrEmpty(snap.OtName) ? "(empty)" : snap.OtName;
        if (_btnGender is not null)
        {
            _btnGender.Visibility = snap.HasGender ? ViewStates.Visible : ViewStates.Gone;
            if (snap.HasGender && Context is not null)
            {
                var isFemale = snap.Gender == 1;
                _btnGender.Text = isFemale ? "♀ Female" : "♂ Male";
                _btnGender.SetTextColor(UiHelpers.GetThemeColor(
                    Context,
                    isFemale ? Resource.Color.gender_female : Resource.Color.gender_male));
            }
        }

        if (_btnTid is not null) _btnTid.Text = snap.DisplayTid.ToString(snap.UsesSevenDigitId ? "D6" : "D5");
        if (_tvSidLabel is not null) _tvSidLabel.Visibility = snap.HasSid ? ViewStates.Visible : ViewStates.Gone;
        if (_btnSid is not null)
        {
            _btnSid.Visibility = snap.HasSid ? ViewStates.Visible : ViewStates.Gone;
            _btnSid.Text = snap.DisplaySid.ToString(snap.UsesSevenDigitId ? "D4" : "D5");
        }
        if (_tvTsv is not null)
        {
            _tvTsv.Visibility = snap.TrainerShinyValue.HasValue ? ViewStates.Visible : ViewStates.Gone;
            if (snap.TrainerShinyValue is { } tsv)
            {
                _tvTsv.Text = $"TSV {tsv:D4}";
            }
        }

        if (_llRivalRow is not null) _llRivalRow.Visibility = snap.HasRivalName ? ViewStates.Visible : ViewStates.Gone;
        if (_btnRival is not null && snap.HasRivalName)
        {
            _btnRival.Text = string.IsNullOrEmpty(snap.RivalName) ? "(empty)" : snap.RivalName;
        }

        if (_btnMoney is not null) _btnMoney.Text = $"₽ {snap.Money:N0}";
        if (_llCoinsRow is not null) _llCoinsRow.Visibility = snap.HasCoins ? ViewStates.Visible : ViewStates.Gone;
        if (_btnCoins is not null && snap.HasCoins) _btnCoins.Text = $"{snap.Coins:N0}";

        var hasExtra = !string.IsNullOrEmpty(snap.ExtraCurrencyLabel);
        if (_llExtraRow is not null) _llExtraRow.Visibility = hasExtra ? ViewStates.Visible : ViewStates.Gone;
        if (hasExtra)
        {
            if (_tvExtraLabel is not null) _tvExtraLabel.Text = snap.ExtraCurrencyLabel;
            if (_btnExtra is not null) _btnExtra.Text = $"{snap.ExtraCurrencyValue:N0}";
        }

        if (_btnHours is not null) _btnHours.Text = $"{snap.PlayedHours}h";
        if (_btnMinutes is not null) _btnMinutes.Text = $"{snap.PlayedMinutes:D2}m";
        if (_btnSeconds is not null) _btnSeconds.Text = $"{snap.PlayedSeconds:D2}s";

        var earnedCount = snap.Badges.Count(b => b.IsEarned);
        if (_tvBadgesHeader is not null)
        {
            _tvBadgesHeader.Text = $"{snap.ProgressTitle} ({earnedCount}/{snap.Badges.Count})";
        }

        _badgeAdapter?.Update(snap.Badges, snap.Badges.Count > 8);
    }

    private void EditOtName()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        SearchablePickerDialog.ShowTextInput(
            Context,
            $"OT Name (max {snap.MaxOtLength})",
            snap.OtName,
            newName =>
            {
                var synced = TrainerInfoService.SetOtName(session, newName, SyncOwnedEnabled);
                AppSessionHolder.NotifySessionStateChanged();
                if (synced > 0)
                {
                    Toast.MakeText(Context, $"OT updated (synced {synced} Pokémon).", ToastLength.Short)?.Show();
                }
            });
    }

    private void ToggleGender()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var next = session.SaveFile.Gender == 0 ? (byte)1 : (byte)0;
        var synced = TrainerInfoService.SetGender(session, next, SyncOwnedEnabled);
        AppSessionHolder.NotifySessionStateChanged();
        if (synced > 0)
        {
            Toast.MakeText(Context, $"Gender updated (synced {synced} Pokémon).", ToastLength.Short)?.Show();
        }
    }

    private void EditTid()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        SearchablePickerDialog.ShowNumericInput(
            Context,
            snap.UsesSevenDigitId ? "Trainer ID (6-digit)" : "Trainer ID (TID)",
            (int)snap.DisplayTid,
            0,
            (int)snap.MaxDisplayTid,
            val =>
            {
                var synced = TrainerInfoService.SetDisplayTid(session, (uint)val, SyncOwnedEnabled);
                AppSessionHolder.NotifySessionStateChanged();
                if (synced > 0)
                {
                    Toast.MakeText(Context, $"TID updated (synced {synced} Pokémon).", ToastLength.Short)?.Show();
                }
            });
    }

    private void EditSid()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        SearchablePickerDialog.ShowNumericInput(
            Context,
            snap.UsesSevenDigitId ? "Secret ID (4-digit)" : "Secret ID (SID)",
            (int)snap.DisplaySid,
            0,
            (int)snap.MaxDisplaySid,
            val =>
            {
                var synced = TrainerInfoService.SetDisplaySid(session, (uint)val, SyncOwnedEnabled);
                AppSessionHolder.NotifySessionStateChanged();
                if (synced > 0)
                {
                    Toast.MakeText(Context, $"SID updated (synced {synced} Pokémon).", ToastLength.Short)?.Show();
                }
            });
    }

    private void EditRivalName()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        SearchablePickerDialog.ShowTextInput(
            Context,
            $"Rival Name (max {snap.MaxOtLength})",
            snap.RivalName,
            newName =>
            {
                TrainerInfoService.SetRivalName(session, newName);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void EditMoney()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        SearchablePickerDialog.ShowNumericInput(
            Context,
            "Money",
            (int)Math.Min(snap.Money, int.MaxValue),
            0,
            (int)Math.Min(snap.MaxMoney, int.MaxValue),
            val =>
            {
                TrainerInfoService.SetMoney(session, (uint)val);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void SetMaxMoney()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        TrainerInfoService.SetMoney(session, (uint)session.SaveFile.MaxMoney);
        AppSessionHolder.NotifySessionStateChanged();
    }

    private void EditCoins()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        SearchablePickerDialog.ShowNumericInput(
            Context,
            "Coins",
            (int)snap.Coins,
            0,
            (int)snap.MaxCoins,
            val =>
            {
                TrainerInfoService.SetCoins(session, (uint)val);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void SetMaxCoins()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        TrainerInfoService.SetCoins(session, (uint)session.SaveFile.MaxCoins);
        AppSessionHolder.NotifySessionStateChanged();
    }

    private void EditExtraCurrency()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        if (string.IsNullOrEmpty(snap.ExtraCurrencyLabel)) return;
        SearchablePickerDialog.ShowNumericInput(
            Context,
            snap.ExtraCurrencyLabel,
            (int)snap.ExtraCurrencyValue,
            0,
            (int)snap.ExtraCurrencyMax,
            val =>
            {
                TrainerInfoService.SetExtraCurrency(session, (uint)val);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void SetMaxExtraCurrency()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);
        if (string.IsNullOrEmpty(snap.ExtraCurrencyLabel)) return;
        TrainerInfoService.SetExtraCurrency(session, snap.ExtraCurrencyMax);
        AppSessionHolder.NotifySessionStateChanged();
    }

    private void EditPlaytimePart(int part)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);

        var (title, current, max) = part switch
        {
            0 => ("Playtime Hours", snap.PlayedHours, snap.MaxPlayedHours),
            1 => ("Playtime Minutes", snap.PlayedMinutes, 59),
            _ => ("Playtime Seconds", snap.PlayedSeconds, 59),
        };

        SearchablePickerDialog.ShowNumericInput(
            Context,
            title,
            current,
            0,
            max,
            val =>
            {
                var h = part == 0 ? val : snap.PlayedHours;
                var m = part == 1 ? val : snap.PlayedMinutes;
                var s = part == 2 ? val : snap.PlayedSeconds;
                TrainerInfoService.SetPlaytime(session, h, m, s);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void ConfirmResetPlaytime()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        UiHelpers.ShowConfirmationDialog(
            Context,
            "Reset Playtime?",
            "Set playtime back to 0:00:00?",
            "Reset",
            "Cancel",
            () =>
            {
                TrainerInfoService.ResetPlaytime(session);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void OnBadgeClicked(int bitIndex)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        TrainerInfoService.ToggleBadge(session, bitIndex);
        AppSessionHolder.NotifySessionStateChanged();
    }

    private void ConfirmSetAllBadges(bool earned)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var isAlola = TrainerInfoService.GetSnapshot(session.SaveFile).UsesAlolaStamps;
        var noun = isAlola ? "Alola stamps" : "gym badges";
        var titleNoun = isAlola ? "Stamps" : "Badges";
        UiHelpers.ShowConfirmationDialog(
            Context,
            earned ? $"Grant All {titleNoun}?" : $"Clear All {titleNoun}?",
            earned ? $"Mark all {noun} as earned?" : $"Clear all {noun} for this save?",
            earned ? "Grant All" : "Clear All",
            "Cancel",
            () =>
            {
                TrainerInfoService.SetAllBadges(session, earned);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private sealed class BadgeGridAdapter(Action<int> onBadgeClicked) : RecyclerView.Adapter
    {
        private IReadOnlyList<BadgeState> _badges = [];
        private bool _compact;

        public override int ItemCount => _badges.Count;

        public void Update(IReadOnlyList<BadgeState> badges, bool compact)
        {
            _badges = badges;
            _compact = compact;
            NotifyDataSetChanged();
        }

        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
        {
            var view = LayoutInflater.From(parent.Context)!
                .Inflate(Resource.Layout.item_badge_cell, parent, false)!;
            return new BadgeViewHolder(view, onBadgeClicked);
        }

        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
        {
            if (holder is BadgeViewHolder vh && (uint)position < (uint)_badges.Count)
            {
                vh.Bind(_badges[position], _compact);
            }
        }

        private sealed class BadgeViewHolder : RecyclerView.ViewHolder
        {
            private readonly LinearLayout _cell;
            private readonly ImageView _sprite;
            private readonly TextView _name;
            private int _bitIndex;

            public BadgeViewHolder(View itemView, Action<int> onClick) : base(itemView)
            {
                _cell = itemView.FindViewById<LinearLayout>(Resource.Id.llBadgeCell)!;
                _sprite = itemView.FindViewById<ImageView>(Resource.Id.ivBadgeSprite)!;
                _name = itemView.FindViewById<TextView>(Resource.Id.tvBadgeName)!;
                _cell.Click += (_, _) => onClick(_bitIndex);
            }

            public void Bind(BadgeState badge, bool compact)
            {
                _bitIndex = badge.BitIndex;
                var ctx = ItemView.Context!;
                var heightPx = UiHelpers.DpToPx(ctx.Resources, compact ? 58f : 78f);
                var lp = _cell.LayoutParameters;
                if (lp is not null && lp.Height != heightPx)
                {
                    lp.Height = heightPx;
                    _cell.LayoutParameters = lp;
                }

                _cell.SetBackgroundResource(badge.IsEarned
                    ? Resource.Drawable.bg_slot_selected
                    : Resource.Drawable.bg_slot_normal);

                if (!string.IsNullOrEmpty(badge.SpritePath))
                {
                    SpriteCache.Bind(_sprite, badge.SpritePath);
                }
                else
                {
                    SpriteCache.Bind(_sprite, null);
                    _sprite.SetImageResource(badge.Region == "Alola"
                        ? Resource.Drawable.ic_alola_stamp
                        : Resource.Drawable.ic_badge_kalos);
                }
                _sprite.Alpha = badge.IsEarned ? 1.0f : 0.25f;

                _name.Text = badge.Name;
                _name.SetTextColor(UiHelpers.GetThemeColor(
                    ctx,
                    badge.IsEarned ? Resource.Color.text_primary : Resource.Color.text_muted));
            }
        }
    }
}
