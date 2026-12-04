using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Editor;

public sealed class MovesTabFragment : Fragment
{
    private LinearLayout? _llMovesRows;
    private TextView? _btnSuggest;
    private TextView? _btnHealPp;

    private readonly MoveRowViews[] _rows = new MoveRowViews[4];
    private bool _needsBind;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_editor_moves, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _llMovesRows = view.FindViewById<LinearLayout>(Resource.Id.llMovesRows);
        _btnSuggest = view.FindViewById<TextView>(Resource.Id.btnMovesSuggest);
        _btnHealPp = view.FindViewById<TextView>(Resource.Id.btnMovesHealPp);

        BuildMoveRows();

        if (_btnSuggest is not null)
        {
            _btnSuggest.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                var outcome = ed.ApplySuggestMoves();
                AppSessionHolder.NotifyEditorPokemonChanged();
                if (Context is not null)
                {
                    Toast.MakeText(Context, outcome.Message, ToastLength.Short)?.Show();
                }
            };
        }

        if (_btnHealPp is not null)
        {
            _btnHealPp.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.HealAllPp();
                AppSessionHolder.NotifyEditorPokemonChanged();
                if (Context is not null)
                {
                    Toast.MakeText(Context, "PP restored.", ToastLength.Short)?.Show();
                }
            };
        }

        AppSessionHolder.EditorPokemonChanged += OnEditorPokemonChanged;
        AppSessionHolder.EditorLegalityChanged += OnEditorPokemonChanged;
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
        AppSessionHolder.EditorLegalityChanged -= OnEditorPokemonChanged;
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

    private void BuildMoveRows()
    {
        if (_llMovesRows is null || Context is null)
        {
            return;
        }

        _llMovesRows.RemoveAllViews();
        var density = Resources.DisplayMetrics?.Density ?? 1f;
        int Dp(float d) => (int)(d * density);

        for (var i = 0; i < 4; i++)
        {
            var slot = i;
            var row = new LinearLayout(Context)
            {
                Orientation = Orientation.Horizontal,
            };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetBackgroundResource(Resource.Drawable.bg_card);
            row.SetPadding(Dp(8), Dp(4), Dp(8), Dp(4));

            var rowLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f);
            rowLp.SetMargins(0, Dp(3), 0, Dp(3));
            row.LayoutParameters = rowLp;

            var tvStatus = new TextView(Context)
            {
                Text = "●",
                Gravity = GravityFlags.Center,
                TextSize = 14f,
                LayoutParameters = new LinearLayout.LayoutParams(Dp(24), ViewGroup.LayoutParams.WrapContent),
            };

            var btnMove = new TextView(Context)
            {
                Gravity = GravityFlags.CenterVertical,
                TextSize = 12f,
                Clickable = true,
                Focusable = true,
                LayoutParameters = new LinearLayout.LayoutParams(0, Dp(36), 1f),
            };
            btnMove.SetTypeface(null, TypefaceStyle.Bold);
            btnMove.SetBackgroundResource(Resource.Drawable.bg_button_secondary);
            btnMove.SetPadding(Dp(8), 0, Dp(8), 0);
            btnMove.SetTextColor(new Color(ContextCompat.GetColor(Context, Resource.Color.text_primary)));

            var ppLp = new LinearLayout.LayoutParams(Dp(68), Dp(36));
            ppLp.SetMargins(Dp(6), 0, Dp(6), 0);
            var btnPp = new TextView(Context)
            {
                Gravity = GravityFlags.Center,
                TextSize = 11f,
                Clickable = true,
                Focusable = true,
                LayoutParameters = ppLp,
            };
            btnPp.SetBackgroundResource(Resource.Drawable.bg_button_secondary);
            btnPp.SetTextColor(new Color(ContextCompat.GetColor(Context, Resource.Color.text_primary)));

            var btnPpUp = new TextView(Context)
            {
                Gravity = GravityFlags.Center,
                TextSize = 11f,
                Clickable = true,
                Focusable = true,
                LayoutParameters = new LinearLayout.LayoutParams(Dp(68), Dp(36)),
            };
            btnPpUp.SetBackgroundResource(Resource.Drawable.bg_button_secondary);
            btnPpUp.SetTextColor(new Color(ContextCompat.GetColor(Context, Resource.Color.accent_focus)));

            row.AddView(tvStatus);
            row.AddView(btnMove);
            row.AddView(btnPp);
            row.AddView(btnPpUp);
            _llMovesRows.AddView(row);

            btnMove.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                SearchablePickerDialog.Show(
                    Context,
                    $"Move {slot + 1}",
                    ed.GetMoveOptions(),
                    ed.Pokemon.GetMove(slot),
                    opt =>
                    {
                        ed.SetMove(slot, (ushort)opt.Id);
                        AppSessionHolder.NotifyEditorPokemonChanged();
                    });
            };

            btnPp.Click += (_, _) =>
            {
                if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
                var currentPp = GetMovePp(ed.Pokemon, slot);
                SearchablePickerDialog.ShowNumericInput(Context, $"Move {slot + 1} PP", currentPp, 0, 99, val =>
                {
                    ed.SetMovePp(slot, val);
                    AppSessionHolder.NotifyEditorPokemonChanged();
                });
            };

            btnPpUp.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                var nextUps = (GetMovePpUps(ed.Pokemon, slot) + 1) % 4;
                ed.SetMovePpUps(slot, nextUps);
                AppSessionHolder.NotifyEditorPokemonChanged();
            };

            _rows[i] = new MoveRowViews(tvStatus, btnMove, btnPp, btnPpUp);
        }
    }

    private void Bind()
    {
        if (!IsAdded || Context is null || AppSessionHolder.ActiveEditor is not { } ed)
        {
            return;
        }

        var pkm = ed.Pokemon;
        var la = AppSessionHolder.GetEditorLegality();
        var moveNames = GameInfo.Strings.movelist;

        for (var i = 0; i < 4; i++)
        {
            var r = _rows[i];
            var moveId = pkm.GetMove(i);
            var moveName = moveId > 0 && moveId < moveNames.Length ? moveNames[moveId] : "(Empty)";
            r.BtnMove.Text = $"{i + 1}. {moveName}";
            r.BtnPp.Text = $"PP: {GetMovePp(pkm, i)}";
            r.BtnPpUp.Text = $"Up: {GetMovePpUps(pkm, i)}/3";

            if (moveId == 0 || la is null)
            {
                r.Status.Text = "—";
                r.Status.SetTextColor(new Color(ContextCompat.GetColor(Context, Resource.Color.text_muted)));
            }
            else if (i < la.Info.Moves.Length && la.Info.Moves[i].Valid)
            {
                r.Status.Text = "●";
                r.Status.SetTextColor(new Color(ContextCompat.GetColor(Context, Resource.Color.status_legal)));
            }
            else
            {
                r.Status.Text = "✖";
                r.Status.SetTextColor(new Color(ContextCompat.GetColor(Context, Resource.Color.status_illegal)));
            }
        }
    }

    private static int GetMovePp(PKM pkm, int slot) => slot switch
    {
        0 => pkm.Move1_PP,
        1 => pkm.Move2_PP,
        2 => pkm.Move3_PP,
        _ => pkm.Move4_PP,
    };

    private static int GetMovePpUps(PKM pkm, int slot) => slot switch
    {
        0 => pkm.Move1_PPUps,
        1 => pkm.Move2_PPUps,
        2 => pkm.Move3_PPUps,
        _ => pkm.Move4_PPUps,
    };

    private sealed record MoveRowViews(
        TextView Status,
        TextView BtnMove,
        TextView BtnPp,
        TextView BtnPpUp);
}
