using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using AndroidX.Core.Content;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Sprites;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;
using OnBackPressedCallback = AndroidX.Activity.OnBackPressedCallback;

namespace PokeSaveManager.Android.UI.Editor;

[Activity(
    Name = "com.rgds.pokesavemanager.PokemonEditorActivity",
    Label = "Pokémon Editor",
    Exported = false,
    ScreenOrientation = ScreenOrientation.Landscape,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.KeyboardHidden
        | ConfigChanges.Keyboard
        | ConfigChanges.Navigation)]
public sealed class PokemonEditorActivity : AppCompatActivity
{
    public const string ExtraInitialTab = "extra_initial_tab";
    private const int SubTabCount = 6;
    private const string KeyActiveSubTab = "active_sub_tab";

    private ImageView? _ivSprite;
    private TextView? _tvTitle;
    private TextView? _tvSubtitle;
    private TextView? _tvLegalityBadge;
    private TextView? _btnApply;
    private TextView? _btnCancel;

    private readonly TextView?[] _tabViews = new TextView?[SubTabCount];
    private int _activeSubTab;
    private Fragment? _activeFragment;
    private AlertDialog? _closeDialog;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        if (AppSessionHolder.CurrentSession is null && FilesDir?.AbsolutePath is { } directory)
        {
            try { SessionDraftStore.Restore(directory); }
            catch (Exception ex)
            {
                Log.Warn("PokeSaveManager", $"Editor draft source could not be verified ({ex.GetType().Name}).");
                Toast.MakeText(this, "Could not reopen the editor draft. Its recovery file was kept.", ToastLength.Long)?.Show();
            }
        }

        if (AppSessionHolder.ActiveEditor is null || AppSessionHolder.CurrentSession is null)
        {
            Finish();
            return;
        }

        SetContentView(Resource.Layout.activity_pokemon_editor);
        OnBackPressedDispatcher.AddCallback(this, new CloseBackPressedCallback(RequestClose));

        _ivSprite = FindViewById<ImageView>(Resource.Id.ivEditorSprite);
        _tvTitle = FindViewById<TextView>(Resource.Id.tvEditorTitle);
        _tvSubtitle = FindViewById<TextView>(Resource.Id.tvEditorSubtitle);
        _tvLegalityBadge = FindViewById<TextView>(Resource.Id.tvEditorLegalityBadge);
        _btnApply = FindViewById<TextView>(Resource.Id.btnEditorApply);
        _btnCancel = FindViewById<TextView>(Resource.Id.btnEditorCancel);

        _tabViews[0] = FindViewById<TextView>(Resource.Id.tabEditorMain);
        _tabViews[1] = FindViewById<TextView>(Resource.Id.tabEditorStats);
        _tabViews[2] = FindViewById<TextView>(Resource.Id.tabEditorPidIv);
        _tabViews[3] = FindViewById<TextView>(Resource.Id.tabEditorMoves);
        _tabViews[4] = FindViewById<TextView>(Resource.Id.tabEditorMetOt);
        _tabViews[5] = FindViewById<TextView>(Resource.Id.tabEditorLegal);

        for (var i = 0; i < SubTabCount; i++)
        {
            var idx = i;
            if (_tabViews[i] is { } tab)
            {
                if (!IsAvailable(idx)) tab.Visibility = ViewStates.Gone;
                tab.Click += (_, _) => ShowSubTab(idx);
            }
        }

        if (_tvLegalityBadge is not null && IsAvailable(5)) _tvLegalityBadge.Click += (_, _) => ShowSubTab(5);
        if (_btnApply is not null) _btnApply.Click += (_, _) => ApplyAndClose();
        if (_btnCancel is not null) _btnCancel.Click += (_, _) => RequestClose();

        AppSessionHolder.EditorPokemonChanged += RefreshHeader;
        AppSessionHolder.EditorLegalityChanged += RefreshHeader;
        RefreshHeader();

        var initialTab = Intent?.GetIntExtra(ExtraInitialTab, 0) ?? 0;
        if (savedInstanceState is null)
        {
            ShowSubTab(initialTab);
        }
        else
        {
            _activeSubTab = Math.Clamp(savedInstanceState.GetInt(KeyActiveSubTab, initialTab), 0, SubTabCount - 1);
            _activeFragment = SupportFragmentManager.FindFragmentByTag($"editor_tab_{_activeSubTab}")
                ?? SupportFragmentManager.FindFragmentById(Resource.Id.editorFragmentContainer);
            UpdateSubTabStyles();
        }
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        outState.PutInt(KeyActiveSubTab, _activeSubTab);
        base.OnSaveInstanceState(outState);
    }

    protected override void OnStop()
    {
        base.OnStop();
        if (!IsFinishing) CheckpointDraft();
    }

    private void CheckpointDraft()
    {
        if (FilesDir?.AbsolutePath is not { } directory) return;
        try { SessionDraftStore.Capture(directory); }
        catch (Exception ex)
        {
            Log.Warn("PokeSaveManager", $"Editor draft checkpoint failed ({ex.GetType().Name}).");
        }
    }

    protected override void OnDestroy()
    {
        _closeDialog?.Dismiss();
        _closeDialog = null;
        AppSessionHolder.EditorPokemonChanged -= RefreshHeader;
        AppSessionHolder.EditorLegalityChanged -= RefreshHeader;
        if (IsFinishing)
        {
            AppSessionHolder.EndEdit();
            CheckpointDraft();
        }
        base.OnDestroy();
    }

    private static bool IsAvailable(int index)
    {
        if (index == 4)
        {
            return AppSessionHolder.ActiveEditor?.SupportsMetOtTab == true;
        }

        return AppSessionHolder.CurrentSession?.IsThreeDs != true || index is 0 or 1 or 2 or 3 or 5;
    }

    private void StepTab(int delta)
    {
        var next = _activeSubTab;
        do next = (next + delta + SubTabCount) % SubTabCount;
        while (!IsAvailable(next));
        ShowSubTab(next);
    }

    public void ShowSubTab(int index)
    {
        if (IsDestroyed || IsFinishing || SupportFragmentManager.IsStateSaved) return;
        _activeSubTab = IsAvailable(index) ? Math.Clamp(index, 0, SubTabCount - 1) : 0;
        UpdateSubTabStyles();

        var tag = $"editor_tab_{_activeSubTab}";
        var tx = SupportFragmentManager.BeginTransaction();

        if (_activeFragment is not null)
        {
            tx.Hide(_activeFragment);
            tx.SetMaxLifecycle(_activeFragment, AndroidX.Lifecycle.Lifecycle.State.Started!);
        }

        var target = SupportFragmentManager.FindFragmentByTag(tag);
        if (target is null)
        {
            target = _activeSubTab switch
            {
                0 => new MainTabFragment(),
                1 => new StatsTabFragment(),
                2 => new PidIvLiveFragment(),
                3 => new MovesTabFragment(),
                4 => new MetOtTabFragment(),
                _ => new PkmLegalityFragment(),
            };
            tx.Add(Resource.Id.editorFragmentContainer, target, tag);
        }
        else
        {
            tx.Show(target);
        }

        tx.SetMaxLifecycle(target, AndroidX.Lifecycle.Lifecycle.State.Resumed!);
        _activeFragment = target;
        tx.CommitNow();
    }

    public override bool OnKeyDown(Keycode keyCode, KeyEvent? e)
    {
        if (e?.RepeatCount > 0 && GamepadInputHelper.IsDiscreteAction(keyCode)) return true;
        if (_activeFragment is IGamepadKeyHandler gamepadHandler && gamepadHandler.HandleGamepadKey(keyCode))
        {
            return true;
        }

        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            StepTab(-1);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            StepTab(1);
            return true;
        }

        if (keyCode == Keycode.ButtonStart)
        {
            ApplyAndClose();
            return true;
        }

        if (GamepadInputHelper.IsCancel(keyCode))
        {
            RequestClose();
            return true;
        }

        if (keyCode == Keycode.ButtonA && CurrentFocus is { Clickable: true } focusedView)
        {
            focusedView.PerformClick();
            return true;
        }

        return base.OnKeyDown(keyCode, e);
    }

    private void RefreshHeader()
    {
        var editor = AppSessionHolder.ActiveEditor;
        if (editor is null)
        {
            return;
        }

        var pkm = editor.Pokemon;
        SpriteCache.Bind(_ivSprite, SpritePaths.GetPokemonSprite(pkm));

        var speciesName = editor.GetSpeciesDisplayName();
        var shinyPrefix = pkm.IsShiny ? "★ " : string.Empty;
        var levelText = pkm.IsEgg ? "Egg" : $"Lv.{pkm.CurrentLevel}";

        if (_tvTitle is not null)
        {
            _tvTitle.Text = $"{shinyPrefix}{speciesName} • {levelText}";
        }

        if (_tvSubtitle is not null)
        {
            var slotLabel = AppSessionHolder.ActiveEditorSlot?.DisplayLabel ?? string.Empty;
            var dirtySuffix = editor.HasUnsavedChanges ? " • Modified" : string.Empty;
            _tvSubtitle.Text = $"{slotLabel}{dirtySuffix}";
        }

        if (_tvLegalityBadge is not null)
        {
            if (AppSessionHolder.GetEditorLegality() is not { } analysis)
            {
                _tvLegalityBadge.Text = "Checking…";
                _tvLegalityBadge.SetTextColor(UiHelpers.GetThemeColor(this, Resource.Color.text_muted));
                return;
            }

            var status = LegalityUiHelper.GetStatus(analysis);
            var (label, colorRes) = UiHelpers.GetLegalityDisplay(status);
            _tvLegalityBadge.Text = label;
            _tvLegalityBadge.SetTextColor(UiHelpers.GetThemeColor(this, colorRes));
        }
    }

    private void UpdateSubTabStyles()
    {
        for (var i = 0; i < SubTabCount; i++)
        {
            if (_tabViews[i] is not { } tab)
            {
                continue;
            }

            var isActive = i == _activeSubTab;
            tab.SetBackgroundResource(isActive
                ? Resource.Drawable.bg_tab_active
                : Resource.Drawable.bg_tab_inactive);
            var colorId = isActive ? Resource.Color.text_on_accent : Resource.Color.text_secondary;
            tab.SetTextColor(new Color(ContextCompat.GetColor(this, colorId)));
        }
    }

    public void ApplyAndClose()
    {
        var session = AppSessionHolder.CurrentSession;
        var editor = AppSessionHolder.ActiveEditor;
        var slot = AppSessionHolder.ActiveEditorSlot;

        if (session is not null && editor is not null && slot is not null)
        {
            session.SetSlot(slot.Value, editor.Pokemon, PKHeX.Core.EntityImportSettings.None);
            AppSessionHolder.SelectedSlot = slot.Value;
            AppSessionHolder.NotifySessionStateChanged();
            Toast.MakeText(this, $"Changes applied to {slot.Value.DisplayLabel}.", ToastLength.Short)?.Show();
        }

        Finish();
    }

    private void RequestClose()
    {
        var editor = AppSessionHolder.ActiveEditor;
        if (editor is { HasUnsavedChanges: true })
        {
            if (_closeDialog is { IsShowing: true } || IsFinishing || IsDestroyed)
            {
                return;
            }

            _closeDialog = UiHelpers.ShowConfirmationDialog(
                this,
                "Discard changes?",
                "There are unapplied changes to this Pokémon. Exit without applying?",
                "Discard",
                "Keep editing",
                Finish);
            return;
        }

        Finish();
    }

    private sealed class CloseBackPressedCallback(Action onBack) : OnBackPressedCallback(true)
    {
        public override void HandleOnBackPressed() => onBack();
    }
}
