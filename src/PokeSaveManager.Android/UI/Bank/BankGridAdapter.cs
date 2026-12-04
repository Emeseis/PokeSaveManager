using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Bank;

namespace PokeSaveManager.Android.UI.Bank;

public sealed class BankGridAdapter(
    Action<BankEntrySummary> onFocused,
    Action<BankEntrySummary> onClicked) : RecyclerView.Adapter
{
    private IReadOnlyList<BankEntrySummary> _entries = [];
    private long _selectedId = -1;

    public override int ItemCount => _entries.Count;

    public void Update(IReadOnlyList<BankEntrySummary> entries, long selectedId)
    {
        _entries = entries;
        _selectedId = selectedId;
        NotifyDataSetChanged();
    }

    public void SetSelectedId(long selectedId)
    {
        if (_selectedId == selectedId) return;
        _selectedId = selectedId;
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_bank_slot, parent, false)!;
        return new BankSlotViewHolder(view, onFocused, onClicked);
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is BankSlotViewHolder vh && (uint)position < (uint)_entries.Count)
        {
            var entry = _entries[position];
            vh.Bind(entry, entry.Id == _selectedId);
        }
    }

    private sealed class BankSlotViewHolder : RecyclerView.ViewHolder
    {
        private readonly FrameLayout _root;
        private readonly ImageView _sprite;
        private readonly TextView _gen;
        private readonly TextView _shiny;
        private readonly TextView _level;
        private BankEntrySummary? _current;

        public BankSlotViewHolder(
            View itemView,
            Action<BankEntrySummary> onFocused,
            Action<BankEntrySummary> onClicked) : base(itemView)
        {
            _root = itemView.FindViewById<FrameLayout>(Resource.Id.flBankSlot)!;
            _sprite = itemView.FindViewById<ImageView>(Resource.Id.ivBankSlotSprite)!;
            _gen = itemView.FindViewById<TextView>(Resource.Id.tvBankSlotGen)!;
            _shiny = itemView.FindViewById<TextView>(Resource.Id.tvBankSlotShiny)!;
            _level = itemView.FindViewById<TextView>(Resource.Id.tvBankSlotLevel)!;

            _root.FocusChange += (_, args) =>
            {
                if (args.HasFocus && _current is not null)
                {
                    onFocused(_current);
                }
            };
            _root.Click += (_, _) =>
            {
                if (_current is not null)
                {
                    onClicked(_current);
                }
            };
        }

        public void Bind(BankEntrySummary entry, bool isSelected)
        {
            _current = entry;
            var ctx = ItemView.Context!;
            _root.SetBackgroundResource(isSelected
                ? Resource.Drawable.bg_slot_selected
                : Resource.Drawable.bg_slot_normal);
            _sprite.SetImageBitmap(SpriteCache.GetBitmap(ctx.Assets, entry.SpritePath));
            _gen.Text = $"G{entry.Generation}";
            _shiny.Visibility = entry.IsShiny ? ViewStates.Visible : ViewStates.Gone;
            _level.Text = entry.IsEgg ? "Egg" : $"Lv.{entry.Level}";
        }
    }
}
