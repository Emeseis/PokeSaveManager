using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Batch;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class BatchPreviewAdapter : RecyclerView.Adapter
{
    private readonly List<BatchSlotPreview> _items = [];
    private readonly Action<BatchSlotPreview> _onClick;

    public BatchPreviewAdapter(Action<BatchSlotPreview> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<BatchSlotPreview> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_batch_preview, parent, false)!;
        return new PreviewViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is PreviewViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class PreviewViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvTitle;
        private readonly TextView _tvBadge;
        private readonly TextView _tvDiff;

        public PreviewViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivBatchPreviewSprite)!;
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvBatchPreviewTitle)!;
            _tvBadge = itemView.FindViewById<TextView>(Resource.Id.tvBatchPreviewBadge)!;
            _tvDiff = itemView.FindViewById<TextView>(Resource.Id.tvBatchPreviewDiff)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(BatchSlotPreview item)
        {
            var ctx = ItemView.Context!;
            _ivSprite.SetImageDrawable(SpriteCache.GetPixelArtDrawable(ctx.Assets, ctx.Resources, item.SpritePath));
            _tvTitle.Text = $"{item.LocationLabel} • {item.SpeciesName} Lv.{item.Level}";

            var (badge, colorRes, detail) = item.Outcome switch
            {
                BatchSlotOutcome.Modified => (
                    $"{item.Changes.Count} field{(item.Changes.Count == 1 ? string.Empty : "s")}",
                    Resource.Color.status_legal,
                    BuildShortDiff(item)),
                BatchSlotOutcome.Failed => (
                    "Failed",
                    Resource.Color.status_illegal,
                    item.ErrorMessage ?? "Operation failed."),
                BatchSlotOutcome.Skipped => (
                    "Skipped",
                    Resource.Color.status_fishy,
                    item.Notes.Count > 0 ? item.Notes[0] : "Skipped for this generation."),
                _ => (
                    "Unchanged",
                    Resource.Color.text_muted,
                    "Already matches target values."),
            };

            _tvBadge.Text = badge;
            _tvBadge.SetTextColor(UiHelpers.GetThemeColor(ctx, colorRes));
            _tvDiff.Text = detail;
        }

        private static string BuildShortDiff(BatchSlotPreview item)
        {
            var parts = new List<string>(3);
            foreach (var c in item.Changes.Changes.Take(3))
            {
                parts.Add(c.OldValue is null
                    ? $"{c.FieldLabel}: {c.NewValue}"
                    : $"{c.FieldLabel}: {c.OldValue}→{c.NewValue}");
            }

            if (item.Changes.Count > 3)
            {
                parts.Add($"+{item.Changes.Count - 3} more");
            }

            return string.Join(" • ", parts);
        }
    }
}
