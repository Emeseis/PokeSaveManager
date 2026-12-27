using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Android.UI.Saves;

public sealed class SavesAdapter : RecyclerView.Adapter
{
    private readonly List<DiscoveredSave> _items = [];
    private readonly Action<DiscoveredSave> _onItemClick;
    private string? _openPath;

    public SavesAdapter(Action<DiscoveredSave> onItemClick)
    {
        _onItemClick = onItemClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<DiscoveredSave> items, string? openPath = null)
    {
        _items.Clear();
        _items.AddRange(items);
        _openPath = openPath;
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_save_row, parent, false)!;
        return new SaveViewHolder(view, position =>
        {
            if ((uint)position < (uint)_items.Count)
            {
                _onItemClick(_items[position]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is SaveViewHolder vh && (uint)position < (uint)_items.Count)
        {
            var item = _items[position];
            vh.Bind(item, string.Equals(item.FilePath, _openPath, StringComparison.Ordinal));
        }
    }

    private sealed class SaveViewHolder : RecyclerView.ViewHolder
    {
        private readonly TextView _tvPlatformBadge;
        private readonly TextView _tvGameName;
        private readonly TextView _tvFileName;
        private readonly TextView _tvTrainerInfo;
        private readonly TextView _tvSavePlayTime;
        private readonly TextView _tvModifiedDate;

        public SaveViewHolder(View itemView, Action<int> onClick) : base(itemView)
        {
            _tvPlatformBadge = itemView.FindViewById<TextView>(Resource.Id.tvPlatformBadge)!;
            _tvGameName = itemView.FindViewById<TextView>(Resource.Id.tvGameName)!;
            _tvFileName = itemView.FindViewById<TextView>(Resource.Id.tvFileName)!;
            _tvTrainerInfo = itemView.FindViewById<TextView>(Resource.Id.tvTrainerInfo)!;
            _tvModifiedDate = itemView.FindViewById<TextView>(Resource.Id.tvModifiedDate)!;
            _tvSavePlayTime = itemView.FindViewById<TextView>(Resource.Id.tvSavePlayTime)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(DiscoveredSave item, bool isOpen)
        {
            var platformText = item.Platform switch
            {
                SavePlatform.Gb => "GB",
                SavePlatform.Gbc => "GBC",
                SavePlatform.Gba => "GBA",
                SavePlatform.ThreeDs => "3DS",
                SavePlatform.Nds => "NDS",
                _ => "SAV",
            };

            _tvPlatformBadge.Text = $"{platformText} G{item.Generation}";
            _tvGameName.Text = isOpen ? $"{item.GameDisplayName} • Open" : item.GameDisplayName;
            _tvFileName.Text = item.IsThreeDs ? "Azahar Nano" : item.FileName;
            _tvTrainerInfo.Text = $"OT: {item.TrainerName}";
            _tvSavePlayTime.Text = $"Play time {item.PlayTimeDisplay}";
            _tvModifiedDate.Text = item.LastModifiedUtc?.ToLocalTime()
                .ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            _tvModifiedDate.Visibility = item.LastModifiedUtc.HasValue ? ViewStates.Visible : ViewStates.Gone;
        }
    }
}
