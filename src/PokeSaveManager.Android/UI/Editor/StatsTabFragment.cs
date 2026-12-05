using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Editing;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Editor;

public sealed class StatsTabFragment : Fragment
{
    private TextView? _tvIvHeader;
    private TextView? _tvEvHeader;
    private LinearLayout? _llStatsRows;
    private TextView? _tvTotals;
    private TextView? _btnMaxIvs;
    private TextView? _btnClearEvs;

    private readonly StatRowViews[] _rowViews = new StatRowViews[6];
    private bool _needsBind;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_editor_stats, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _tvIvHeader = view.FindViewById<TextView>(Resource.Id.tvStatsIvHeader);
        _tvEvHeader = view.FindViewById<TextView>(Resource.Id.tvStatsEvHeader);
        _llStatsRows = view.FindViewById<LinearLayout>(Resource.Id.llStatsRows);
        _tvTotals = view.FindViewById<TextView>(Resource.Id.tvStatsTotals);
        _btnMaxIvs = view.FindViewById<TextView>(Resource.Id.btnStatsMaxIvs);
        _btnClearEvs = view.FindViewById<TextView>(Resource.Id.btnStatsClearEvs);

        BuildStatRows();

        if (_btnMaxIvs is not null)
        {
            _btnMaxIvs.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.SetAllIvsMax();
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

        if (_btnClearEvs is not null)
        {
            _btnClearEvs.Click += (_, _) =>
            {
                if (AppSessionHolder.ActiveEditor is not { } ed) return;
                ed.ClearAllEvs();
                AppSessionHolder.NotifyEditorPokemonChanged();
            };
        }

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

    private void BuildStatRows()
    {
        if (_llStatsRows is null || Context is null)
        {
            return;
        }

        _llStatsRows.RemoveAllViews();
        var density = Resources.DisplayMetrics?.Density ?? 1f;
        int Dp(float d) => (int)(d * density);

        for (var i = 0; i < 6; i++)
        {
            var idx = i;
            var row = new LinearLayout(Context)
            {
                Orientation = Orientation.Horizontal,
            };
            row.SetGravity(GravityFlags.CenterVertical);
            row.SetBackgroundResource(Resource.Drawable.bg_card);
            row.SetPadding(Dp(6), Dp(2), Dp(6), Dp(2));

            var rowLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f);
            rowLp.SetMargins(0, Dp(2), 0, Dp(2));
            row.LayoutParameters = rowLp;

            var tvName = CreateTextCell(Dp(54), GravityFlags.CenterVertical | GravityFlags.Start, 12f, bold: true);
            var tvBase = CreateTextCell(Dp(42), GravityFlags.Center, 11f, bold: false);

            var ivMinus = CreateMiniButton("-", Dp(28), Dp(28));
            var ivVal = CreateValueButton("31", Dp(42), Dp(28));
            var ivPlus = CreateMiniButton("+", Dp(28), Dp(28));

            var ivContainer = new LinearLayout(Context) { Orientation = Orientation.Horizontal };
            ivContainer.SetGravity(GravityFlags.Center);
            ivContainer.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f);
            ivContainer.AddView(ivMinus);
            ivContainer.AddView(ivVal);
            ivContainer.AddView(ivPlus);

            var evMinus = CreateMiniButton("-", Dp(28), Dp(28));
            var evVal = CreateValueButton("252", Dp(58), Dp(28));
            var evPlus = CreateMiniButton("+", Dp(28), Dp(28));

            var evContainer = new LinearLayout(Context) { Orientation = Orientation.Horizontal };
            evContainer.SetGravity(GravityFlags.Center);
            evContainer.LayoutParameters = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1.25f);
            evContainer.AddView(evMinus);
            evContainer.AddView(evVal);
            evContainer.AddView(evPlus);

            var tvCalc = CreateTextCell(Dp(58), GravityFlags.CenterVertical | GravityFlags.End, 13f, bold: true);

            row.AddView(tvName);
            row.AddView(tvBase);
            row.AddView(ivContainer);
            row.AddView(evContainer);
            row.AddView(tvCalc);
            _llStatsRows.AddView(row);

            ivMinus.Click += (_, _) => AdjustIv(idx, -1);
            ivPlus.Click += (_, _) => AdjustIv(idx, 1);
            ivVal.Click += (_, _) => PromptIv(idx);

            evMinus.Click += (_, _) => AdjustEv(idx, negative: true);
            evPlus.Click += (_, _) => AdjustEv(idx, negative: false);
            evVal.Click += (_, _) => PromptEv(idx);

            _rowViews[i] = new StatRowViews(tvName, tvBase, ivVal, evVal, tvCalc);
        }
    }

    private TextView CreateTextCell(int widthPx, GravityFlags gravity, float textSizeSp, bool bold)
    {
        var tv = new TextView(Context!)
        {
            Gravity = gravity,
            TextSize = textSizeSp,
            LayoutParameters = new LinearLayout.LayoutParams(widthPx, ViewGroup.LayoutParams.WrapContent),
        };
        tv.SetTextColor(new Color(ContextCompat.GetColor(Context!, Resource.Color.text_primary)));
        if (bold) tv.SetTypeface(null, TypefaceStyle.Bold);
        return tv;
    }

    private TextView CreateMiniButton(string label, int widthPx, int heightPx)
    {
        var btn = new TextView(Context!)
        {
            Text = label,
            Gravity = GravityFlags.Center,
            TextSize = 13f,
            Clickable = true,
            Focusable = true,
            LayoutParameters = new LinearLayout.LayoutParams(widthPx, heightPx),
        };
        btn.SetTypeface(null, TypefaceStyle.Bold);
        btn.SetBackgroundResource(Resource.Drawable.bg_button_secondary);
        btn.SetTextColor(new Color(ContextCompat.GetColor(Context!, Resource.Color.text_primary)));
        return btn;
    }

    private TextView CreateValueButton(string label, int widthPx, int heightPx)
    {
        var density = Resources.DisplayMetrics?.Density ?? 1f;
        var lp = new LinearLayout.LayoutParams(widthPx, heightPx);
        lp.SetMargins((int)(3 * density), 0, (int)(3 * density), 0);

        var btn = new TextView(Context!)
        {
            Text = label,
            Gravity = GravityFlags.Center,
            TextSize = 11f,
            Clickable = true,
            Focusable = true,
            LayoutParameters = lp,
        };
        btn.SetTypeface(null, TypefaceStyle.Bold);
        btn.SetBackgroundResource(Resource.Drawable.bg_button_secondary);
        btn.SetTextColor(new Color(ContextCompat.GetColor(Context!, Resource.Color.accent_focus)));
        return btn;
    }

    private static void AdjustIv(int displayIndex, int delta)
    {
        if (AppSessionHolder.ActiveEditor is not { } ed) return;
        if (ed.IsGen12 && displayIndex is 0 or 4) return;
        ed.SetIvOrDv(displayIndex, ed.GetIvOrDv(displayIndex) + delta);
        AppSessionHolder.NotifyEditorPokemonChanged();
    }

    private void PromptIv(int displayIndex)
    {
        if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
        if (ed.IsGen12 && displayIndex is 0 or 4) return;
        var max = ed.IsGen12 ? PokemonEditorModel.MaxDvGen12 : PokemonEditorModel.MaxIvGen3To5;
        var label = ed.IsGen12 ? "DV" : "IV";
        SearchablePickerDialog.ShowNumericInput(Context, label, ed.GetIvOrDv(displayIndex), 0, max, val =>
        {
            ed.SetIvOrDv(displayIndex, val);
            AppSessionHolder.NotifyEditorPokemonChanged();
        });
    }

    private static void AdjustEv(int displayIndex, bool negative)
    {
        if (AppSessionHolder.ActiveEditor is not { } ed) return;
        if (ed.IsGen12 && displayIndex == 4) return;
        var step = ed.IsGen12 ? 2000 : 4;
        var delta = negative ? -step : step;
        ed.SetEvOrStatExp(displayIndex, ed.GetEvOrStatExp(displayIndex) + delta);
        AppSessionHolder.NotifyEditorPokemonChanged();
    }

    private void PromptEv(int displayIndex)
    {
        if (Context is null || AppSessionHolder.ActiveEditor is not { } ed) return;
        if (ed.IsGen12 && displayIndex == 4) return;
        var max = ed.IsGen12 ? PokemonEditorModel.MaxStatExpGen12 : PokemonEditorModel.MaxEvPerStatGen3To5;
        var label = ed.IsGen12 ? "Stat EXP" : "EV";
        SearchablePickerDialog.ShowNumericInput(Context, label, ed.GetEvOrStatExp(displayIndex), 0, max, val =>
        {
            ed.SetEvOrStatExp(displayIndex, val);
            AppSessionHolder.NotifyEditorPokemonChanged();
        });
    }

    private void Bind()
    {
        if (!IsAdded || Context is null || AppSessionHolder.ActiveEditor is not { } ed)
        {
            return;
        }

        if (_tvIvHeader is not null) _tvIvHeader.Text = ed.IsGen12 ? "DV (0–15)" : "IV (0–31)";
        if (_tvEvHeader is not null) _tvEvHeader.Text = ed.IsGen12 ? "Stat EXP" : "EV (0–252)";
        if (_btnMaxIvs is not null) _btnMaxIvs.Text = ed.IsGen12 ? "DVs 15" : "IVs 31";
        if (_btnClearEvs is not null) _btnClearEvs.Text = ed.IsGen12 ? "EXP 0" : "EVs 0";

        var rows = ed.GetStatRows();
        for (var i = 0; i < 6; i++)
        {
            var r = rows[i];
            var v = _rowViews[i];

            var suffix = r.NatureModifier > 0 ? " +" : r.NatureModifier < 0 ? " -" : string.Empty;
            v.Name.Text = $"{r.Name}{suffix}";
            var nameColorRes = r.NatureModifier > 0
                ? Resource.Color.status_legal
                : r.NatureModifier < 0
                    ? Resource.Color.status_illegal
                    : Resource.Color.text_primary;
            v.Name.SetTextColor(new Color(ContextCompat.GetColor(Context, nameColorRes)));

            v.Base.Text = r.BaseStat.ToString();
            v.IvVal.Text = ed.IsGen12 && i == 4 ? "—" : r.IvOrDv.ToString();
            v.EvVal.Text = ed.IsGen12 && i == 4 ? "—" : r.EvOrStatExp.ToString();
            v.Calc.Text = r.CalculatedStat.ToString();
        }

        if (_tvTotals is not null)
        {
            var hpText = ed.GetHiddenPowerDisplay();
            _tvTotals.Text = ed.IsGen12
                ? $"DVs: {ed.GetIvTotal()}/60 • HP DV: {ed.GetIvOrDv(0)} • Hidden Power: {hpText}"
                : $"IVs: {ed.GetIvTotal()}/186 • EVs: {ed.GetEvTotal()}/510 • HP: {hpText}";
        }
    }

    private sealed record StatRowViews(
        TextView Name,
        TextView Base,
        TextView IvVal,
        TextView EvVal,
        TextView Calc);
}
