using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;

namespace PokeSaveManager.Android.UI.Tools;

public sealed record BatchRuleDisplayItem(
    int Index,
    string Summary,
    bool IsAdvancedScript = false);

public sealed class BatchRuleAdapter : RecyclerView.Adapter
{
    private readonly List<BatchRuleDisplayItem> _items = [];
    private readonly Action<BatchRuleDisplayItem> _onClick;

    public BatchRuleAdapter(Action<BatchRuleDisplayItem> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<BatchRuleDisplayItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_batch_rule, parent, false)!;
        return new RuleViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is RuleViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class RuleViewHolder : RecyclerView.ViewHolder
    {
        private readonly TextView _tvIndex;
        private readonly TextView _tvText;
        private readonly TextView _tvHint;

        public RuleViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _tvIndex = itemView.FindViewById<TextView>(Resource.Id.tvBatchRuleIndex)!;
            _tvText = itemView.FindViewById<TextView>(Resource.Id.tvBatchRuleText)!;
            _tvHint = itemView.FindViewById<TextView>(Resource.Id.tvBatchRuleHint)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(BatchRuleDisplayItem item)
        {
            _tvIndex.Text = item.IsAdvancedScript ? "★" : $"{item.Index + 1}.";
            _tvText.Text = item.Summary;
            _tvHint.Text = item.IsAdvancedScript ? "A: Script" : "A: Edit";
        }
    }
}
