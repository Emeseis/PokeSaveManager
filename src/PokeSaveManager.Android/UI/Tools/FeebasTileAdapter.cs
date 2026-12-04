using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Feebas;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class FeebasTileAdapter : RecyclerView.Adapter
{
    private readonly List<FeebasTileInfo> _items = [];
    private readonly Action<int> _onSelected;

    public FeebasTileAdapter(Action<int> onSelected)
    {
        _onSelected = onSelected;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<FeebasTileInfo> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_feebas_tile, parent, false)!;
        return new TileViewHolder(view, _onSelected);
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is TileViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class TileViewHolder : RecyclerView.ViewHolder
    {
        private readonly TextView _tvSpot;
        private readonly TextView _tvTileIndex;
        private readonly TextView _tvLocation;
        private readonly TextView _tvNote;

        public TileViewHolder(View itemView, Action<int> onSelected)
            : base(itemView)
        {
            _tvSpot = itemView.FindViewById<TextView>(Resource.Id.tvFeebasSpot)!;
            _tvTileIndex = itemView.FindViewById<TextView>(Resource.Id.tvFeebasTileIndex)!;
            _tvLocation = itemView.FindViewById<TextView>(Resource.Id.tvFeebasLocation)!;
            _tvNote = itemView.FindViewById<TextView>(Resource.Id.tvFeebasNote)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition) onSelected(pos);
            };
            itemView.FocusChange += (_, args) =>
            {
                if (args.HasFocus)
                {
                    var pos = BindingAdapterPosition;
                    if (pos != RecyclerView.NoPosition) onSelected(pos);
                }
            };
        }

        public void Bind(FeebasTileInfo tile)
        {
            var ctx = ItemView.Context!;
            _tvSpot.Text = $"#{tile.SpotNumber}";
            _tvTileIndex.Text = $"Tile #{tile.TileIndex:D3}";
            _tvLocation.Text = tile.LocationLabel;

            if (!string.IsNullOrWhiteSpace(tile.Note))
            {
                _tvNote.Text = tile.Note;
                _tvNote.Visibility = ViewStates.Visible;
                _tvNote.SetTextColor(UiHelpers.GetThemeColor(
                    ctx,
                    tile.IsReachable ? Resource.Color.status_fishy : Resource.Color.status_illegal));
            }
            else
            {
                _tvNote.Visibility = ViewStates.Gone;
            }
        }
    }
}
