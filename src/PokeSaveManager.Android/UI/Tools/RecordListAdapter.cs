using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Records;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class RecordListAdapter : RecyclerView.Adapter
{
    private readonly List<SaveRecordEntry> _items = [];
    private readonly Action<SaveRecordEntry, int> _onClick;

    public RecordListAdapter(Action<SaveRecordEntry, int> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<SaveRecordEntry> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_record_row, parent, false)!;
        return new RecordViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos], pos);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is RecordViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class RecordViewHolder : RecyclerView.ViewHolder
    {
        private readonly TextView _tvId;
        private readonly TextView _tvName;
        private readonly TextView _tvKind;
        private readonly TextView _tvValue;
        private readonly TextView _tvMax;

        public RecordViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _tvId = itemView.FindViewById<TextView>(Resource.Id.tvRecordId)!;
            _tvName = itemView.FindViewById<TextView>(Resource.Id.tvRecordName)!;
            _tvKind = itemView.FindViewById<TextView>(Resource.Id.tvRecordKind)!;
            _tvValue = itemView.FindViewById<TextView>(Resource.Id.tvRecordValue)!;
            _tvMax = itemView.FindViewById<TextView>(Resource.Id.tvRecordMax)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(SaveRecordEntry entry)
        {
            var ctx = ItemView.Context!;
            _tvId.Text = $"#{entry.Id:D3}";
            _tvName.Text = entry.Name;
            _tvValue.Text = entry.Value.ToString("N0");
            _tvMax.Text = entry.MaxValue == uint.MaxValue
                ? "Max: u32"
                : $"Max: {entry.MaxValue:N0}";

            if (entry.Kind == RecordStorageKind.Gen3UInt32)
            {
                _tvKind.Visibility = ViewStates.Gone;
            }
            else
            {
                _tvKind.Visibility = ViewStates.Visible;
                _tvKind.Text = entry.Kind == RecordStorageKind.Record32 ? "32b" : "16b";
                _tvKind.SetTextColor(UiHelpers.GetThemeColor(
                    ctx,
                    entry.Kind == RecordStorageKind.Record32
                        ? Resource.Color.accent_focus
                        : Resource.Color.status_fishy));
            }
        }
    }
}
