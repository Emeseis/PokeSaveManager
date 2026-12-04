using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using PokeSaveManager.Core.Feebas;

namespace PokeSaveManager.Android.UI.Tools;

[Register("com.rgds.pokesavemanager.FeebasMapView")]
public sealed class FeebasMapView : View
{
    private readonly Paint _waterPaint = new(PaintFlags.AntiAlias);
    private readonly Paint _blockedPaint = new(PaintFlags.AntiAlias);
    private readonly Paint _feebasPaint = new(PaintFlags.AntiAlias);
    private readonly Paint _selectedFillPaint = new(PaintFlags.AntiAlias);
    private readonly Paint _selectedStrokePaint = new(PaintFlags.AntiAlias);
    private readonly Paint _dividerPaint = new(PaintFlags.AntiAlias);
    private readonly Paint _textPaint = new(PaintFlags.AntiAlias);
    private readonly Paint _labelPaint = new(PaintFlags.AntiAlias);

    private readonly List<(RectF Rect, int SpotIndex)> _hitTargets = [];
    private FeebasLocatorResult? _result;
    private int _selectedSpotIndex;
    private int? _pressedSpotIndex;

    public event Action<int>? SpotTapped;

    public FeebasMapView(Context context) : base(context) => Init();
    public FeebasMapView(Context context, IAttributeSet? attrs) : base(context, attrs) => Init();
    public FeebasMapView(Context context, IAttributeSet? attrs, int defStyleAttr) : base(context, attrs, defStyleAttr) => Init();

    private void Init()
    {
        _waterPaint.Color = Color.ParseColor("#1B3A5C");
        _waterPaint.SetStyle(Paint.Style.Fill);

        _blockedPaint.Color = Color.ParseColor("#3A2429");
        _blockedPaint.SetStyle(Paint.Style.Fill);

        _feebasPaint.Color = Color.ParseColor("#4CAF50");
        _feebasPaint.SetStyle(Paint.Style.Fill);

        _selectedFillPaint.Color = Color.ParseColor("#4FC3F7");
        _selectedFillPaint.SetStyle(Paint.Style.Fill);

        _selectedStrokePaint.Color = Color.White;
        _selectedStrokePaint.SetStyle(Paint.Style.Stroke);
        _selectedStrokePaint.StrokeWidth = 2f;

        _dividerPaint.Color = Color.ParseColor("#2A3342");
        _dividerPaint.SetStyle(Paint.Style.Stroke);
        _dividerPaint.StrokeWidth = 1.5f;

        _textPaint.Color = Color.ParseColor("#12151C");
        _textPaint.TextAlign = Paint.Align.Center;
        _textPaint.FakeBoldText = true;

        _labelPaint.Color = Color.ParseColor("#9AA5B8");
        _labelPaint.TextSize = 10f * (Resources?.DisplayMetrics?.Density ?? 1f);
        _labelPaint.FakeBoldText = true;
    }

    public void SetData(FeebasLocatorResult? result, int selectedSpotIndex = 0)
    {
        _result = result;
        _selectedSpotIndex = selectedSpotIndex;
        Invalidate();
    }

    public void SetSelectedSpotIndex(int index)
    {
        if (_selectedSpotIndex == index) return;
        _selectedSpotIndex = index;
        Invalidate();
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e?.Action is MotionEventActions.Down or MotionEventActions.Up)
        {
            var x = e.GetX();
            var y = e.GetY();
            int? hit = null;
            foreach (var (rect, spotIdx) in _hitTargets)
            {
                if (rect.Contains(x, y))
                {
                    hit = spotIdx;
                    break;
                }
            }
            if (e.Action == MotionEventActions.Down)
            {
                _pressedSpotIndex = hit;
                return hit.HasValue;
            }
            var pressed = _pressedSpotIndex;
            _pressedSpotIndex = null;
            if (pressed is { } index && index == hit)
            {
                PerformClick();
                SpotTapped?.Invoke(index);
            }
            return pressed.HasValue;
        }

        if (e?.Action == MotionEventActions.Cancel)
        {
            var wasPressed = _pressedSpotIndex.HasValue;
            _pressedSpotIndex = null;
            return wasPressed;
        }
        if (_pressedSpotIndex.HasValue) return true;
        return base.OnTouchEvent(e);
    }

    public override bool PerformClick() => base.PerformClick();

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        _hitTargets.Clear();

        if (_result is null || !_result.Capabilities.IsSupported)
        {
            return;
        }

        var pad = 6f * (Resources?.DisplayMetrics?.Density ?? 1f);
        var availW = Math.Max(1f, Width - pad * 2f);
        var availH = Math.Max(1f, Height - pad * 2f);

        if (_result.Capabilities.Mode == FeebasSupportMode.Gen3Rse)
        {
            DrawGen3Matrix(canvas, pad, availW, availH, _result);
        }
        else if (_result.Capabilities.Mode == FeebasSupportMode.Gen4DpPt)
        {
            DrawGen4Quadrants(canvas, pad, availW, availH, _result);
        }
    }

    private void DrawGen3Matrix(Canvas canvas, float pad, float availW, float availH, FeebasLocatorResult result)
    {
        const int cols = 24;
        const int rows = 19; // 24 * 19 = 456 >= 447
        var gap = 1.5f;
        var cellW = (availW - gap * (cols - 1)) / cols;
        var cellH = (availH - gap * (rows - 1)) / rows;
        var cell = Math.Max(2f, Math.Min(cellW, cellH));
        var gridW = cell * cols + gap * (cols - 1);
        var gridH = cell * rows + gap * (rows - 1);
        var startX = pad + (availW - gridW) * 0.5f;
        var startY = pad + (availH - gridH) * 0.5f;

        var tileToSpot = new Dictionary<int, int>();
        for (var i = 0; i < result.Tiles.Count; i++)
        {
            tileToSpot.TryAdd(result.Tiles[i].TileIndex, i);
        }

        _textPaint.TextSize = Math.Max(8f, cell * 0.72f);

        for (var idx = 1; idx <= FeebasService.Gen3TotalWaterTiles; idx++)
        {
            var r = (idx - 1) / cols;
            var c = (idx - 1) % cols;
            var left = startX + c * (cell + gap);
            var top = startY + r * (cell + gap);
            var rect = new RectF(left, top, left + cell, top + cell);

            if (tileToSpot.TryGetValue(idx, out var spotIdx))
            {
                var isSelected = spotIdx == _selectedSpotIndex;
                canvas.DrawRoundRect(rect, 2f, 2f, isSelected ? _selectedFillPaint : _feebasPaint);
                if (isSelected)
                {
                    canvas.DrawRoundRect(rect, 2f, 2f, _selectedStrokePaint);
                }

                var textY = rect.CenterY() - (_textPaint.Descent() + _textPaint.Ascent()) * 0.5f;
                canvas.DrawText((spotIdx + 1).ToString(), rect.CenterX(), textY, _textPaint);
                _hitTargets.Add((new RectF(rect.Left - 4, rect.Top - 4, rect.Right + 4, rect.Bottom + 4), spotIdx));
            }
            else
            {
                var blocked = idx <= 3 || idx is 132 or 133 or 134;
                canvas.DrawRect(rect, blocked ? _blockedPaint : _waterPaint);
            }
        }
    }

    private void DrawGen4Quadrants(Canvas canvas, float pad, float availW, float availH, FeebasLocatorResult result)
    {
        const int cols = 22;
        const int rowsPerQuad = 6; // 22 * 6 = 132
        const int quads = 4;
        var labelW = 22f * (Resources?.DisplayMetrics?.Density ?? 1f);
        var quadGap = 6f;
        var gap = 1.5f;

        var usableW = Math.Max(1f, availW - labelW);
        var totalRows = rowsPerQuad * quads;
        var cellW = (usableW - gap * (cols - 1)) / cols;
        var cellH = (availH - gap * (totalRows - quads) - quadGap * (quads - 1)) / totalRows;
        var cell = Math.Max(2f, Math.Min(cellW, cellH));

        var gridW = cell * cols + gap * (cols - 1);
        var quadH = cell * rowsPerQuad + gap * (rowsPerQuad - 1);
        var totalH = quadH * quads + quadGap * (quads - 1);
        var startX = pad + labelW + (usableW - gridW) * 0.5f;
        var startY = pad + (availH - totalH) * 0.5f;

        var tileToSpot = new Dictionary<int, int>();
        for (var i = 0; i < result.Tiles.Count; i++)
        {
            tileToSpot.TryAdd(result.Tiles[i].TileIndex, i);
        }

        _textPaint.TextSize = Math.Max(8f, cell * 0.72f);

        for (var q = 0; q < quads; q++)
        {
            var qTop = startY + q * (quadH + quadGap);
            canvas.DrawText($"Q{q + 1}", pad, qTop + quadH * 0.5f + 4f, _labelPaint);

            if (q > 0)
            {
                var lineY = qTop - quadGap * 0.5f;
                canvas.DrawLine(pad, lineY, startX + gridW, lineY, _dividerPaint);
            }

            for (var local = 0; local < FeebasService.Gen4QuadrantSize; local++)
            {
                var tileOneBased = q * FeebasService.Gen4QuadrantSize + local + 1;
                var r = local / cols;
                var c = local % cols;
                var left = startX + c * (cell + gap);
                var top = qTop + r * (cell + gap);
                var rect = new RectF(left, top, left + cell, top + cell);

                if (tileToSpot.TryGetValue(tileOneBased, out var spotIdx))
                {
                    var isSelected = spotIdx == _selectedSpotIndex;
                    canvas.DrawRoundRect(rect, 2f, 2f, isSelected ? _selectedFillPaint : _feebasPaint);
                    if (isSelected)
                    {
                        canvas.DrawRoundRect(rect, 2f, 2f, _selectedStrokePaint);
                    }

                    var textY = rect.CenterY() - (_textPaint.Descent() + _textPaint.Ascent()) * 0.5f;
                    canvas.DrawText((spotIdx + 1).ToString(), rect.CenterX(), textY, _textPaint);
                    _hitTargets.Add((new RectF(rect.Left - 4, rect.Top - 4, rect.Right + 4, rect.Bottom + 4), spotIdx));
                }
                else
                {
                    canvas.DrawRect(rect, _waterPaint);
                }
            }
        }
    }
}
