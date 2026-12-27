using System.Diagnostics.CodeAnalysis;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Bag;

public enum BagSortMode
{
    Name = 0,
    Count = 1,
    Index = 2,
}

public sealed record BagPouchSummary(
    int PouchIndex,
    InventoryType Type,
    string DisplayName,
    int OccupiedCount,
    int Capacity,
    int MaxCount,
    bool IsKeyItems)
{
    public bool IsSingleUnit => IsKeyItems || MaxCount <= 1;
}

public sealed record BagItemEntry(
    int SlotIndex,
    int ItemId,
    string Name,
    int Count,
    int MaxCount,
    string SpritePath);

public static class BagService
{
    public static IReadOnlyList<BagPouchSummary> GetPouches(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var bag = save.Inventory;
        var pouches = bag.Pouches;
        var result = new List<BagPouchSummary>(pouches.Count);

        for (var i = 0; i < pouches.Count; i++)
        {
            var pouch = pouches[i];
            var occupied = 0;
            foreach (var item in pouch.Items)
            {
                if (item.Index > 0 && item.Count > 0)
                {
                    occupied++;
                }
            }

            result.Add(new BagPouchSummary(
                PouchIndex: i,
                Type: pouch.Type,
                DisplayName: GetPouchDisplayName(pouch.Type),
                OccupiedCount: occupied,
                Capacity: pouch.Items.Length,
                MaxCount: pouch.MaxCount,
                IsKeyItems: pouch.Type == InventoryType.KeyItems));
        }

        return result;
    }

    public static IReadOnlyList<BagItemEntry> GetItems(
        SaveFile save,
        int pouchIndex,
        string? searchQuery = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        var bag = save.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            return [];
        }

        var pouch = bag.Pouches[pouchIndex];
        var itemNames = GetItemNames(save);
        var query = searchQuery?.Trim();
        var hasQuery = !string.IsNullOrEmpty(query);
        var result = new List<BagItemEntry>(pouch.Items.Length);

        for (var i = 0; i < pouch.Items.Length; i++)
        {
            var item = pouch.Items[i];
            if (item.Index <= 0 || item.Count <= 0)
            {
                continue;
            }

            var name = GetItemName(itemNames, item.Index);
            if (hasQuery && !name.Contains(query!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var max = Math.Max(1, bag.GetMaxCount(pouch.Type, (ushort)item.Index));
            result.Add(new BagItemEntry(
                SlotIndex: i,
                ItemId: item.Index,
                Name: name,
                Count: item.Count,
                MaxCount: max,
                SpritePath: SpritePaths.GetItemSprite(item.Index, save.Context)));
        }

        return result;
    }

    public static IReadOnlyList<PickerOption> GetValidItemOptions(SaveFile save, int pouchIndex)
    {
        ArgumentNullException.ThrowIfNull(save);
        var bag = save.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            return [];
        }

        var pouch = bag.Pouches[pouchIndex];
        var itemNames = GetItemNames(save);
        var seen = new HashSet<int>();
        var options = new List<PickerOption>();

        foreach (var itemId in pouch.GetAllItems())
        {
            if (itemId == 0 || !seen.Add(itemId))
            {
                continue;
            }

            var name = GetItemName(itemNames, itemId);
            if (name.StartsWith("(Item #", StringComparison.Ordinal))
            {
                continue;
            }

            options.Add(new PickerOption(itemId, name));
        }

        options.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return options;
    }

    public static bool TryAddItem(
        SaveSession session,
        int pouchIndex,
        int itemId,
        int count,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(session);
        error = null;
        if (itemId <= 0 || count <= 0)
        {
            error = "Select a valid item and quantity.";
            return false;
        }

        var save = session.SaveFile;
        var bag = save.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            error = "Invalid bag pouch.";
            return false;
        }

        var pouch = bag.Pouches[pouchIndex];
        var ushortId = (ushort)itemId;
        var max = bag.GetMaxCount(pouch.Type, ushortId);
        if (max <= 0)
        {
            error = "This item cannot be stored in this pouch.";
            return false;
        }

        var clampedAdd = pouch.Type == InventoryType.KeyItems || max == 1 ? 1 : Math.Clamp(count, 1, max);

        // Stack onto existing slot if present.
        foreach (var existing in pouch.Items)
        {
            if (existing.Index == itemId)
            {
                if (pouch.Type == InventoryType.KeyItems)
                {
                    error = "This Key Item is already in the pouch.";
                    return false;
                }

                if (max == 1)
                {
                    error = "This item is already in the pouch.";
                    return false;
                }

                existing.Count = Math.Min(max, existing.Count + clampedAdd);
                PersistBag(session, bag, pouch);
                return true;
            }
        }

        // Otherwise place in first empty slot.
        foreach (var slot in pouch.Items)
        {
            if (slot.Index == 0 || slot.Count == 0)
            {
                slot.Index = itemId;
                slot.Count = clampedAdd;
                PersistBag(session, bag, pouch);
                return true;
            }
        }

        error = "This pouch is full.";
        return false;
    }

    public static void SetItemCount(SaveSession session, int pouchIndex, int slotIndex, int count)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var bag = save.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            return;
        }

        var pouch = bag.Pouches[pouchIndex];
        if ((uint)slotIndex >= (uint)pouch.Items.Length)
        {
            return;
        }

        var item = pouch.Items[slotIndex];
        if (item.Index <= 0)
        {
            return;
        }

        if (count <= 0)
        {
            item.Clear();
        }
        else
        {
            var max = pouch.Type == InventoryType.KeyItems
                ? 1
                : Math.Max(1, bag.GetMaxCount(pouch.Type, (ushort)item.Index));
            item.Count = Math.Clamp(count, 1, max);
        }

        PersistBag(session, bag, pouch);
    }

    public static void AdjustItemCount(SaveSession session, int pouchIndex, int slotIndex, int delta)
    {
        ArgumentNullException.ThrowIfNull(session);
        var bag = session.SaveFile.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            return;
        }

        var pouch = bag.Pouches[pouchIndex];
        if ((uint)slotIndex >= (uint)pouch.Items.Length)
        {
            return;
        }

        var current = pouch.Items[slotIndex].Count;
        SetItemCount(session, pouchIndex, slotIndex, current + delta);
    }

    public static void RemoveSlot(SaveSession session, int pouchIndex, int slotIndex) =>
        SetItemCount(session, pouchIndex, slotIndex, 0);

    public static void SortPouch(SaveSession session, int pouchIndex, BagSortMode mode, bool descending = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;
        var bag = save.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            return;
        }

        var pouch = bag.Pouches[pouchIndex];
        switch (mode)
        {
            case BagSortMode.Name:
                pouch.SortByName(GetItemNames(save), descending);
                break;
            case BagSortMode.Count:
                pouch.SortByCount(descending);
                break;
            case BagSortMode.Index:
                pouch.SortByIndex(descending);
                break;
        }

        PersistBag(session, bag, pouch);
    }

    public static bool TrySetAllExistingCounts(
        SaveSession session,
        int pouchIndex,
        int targetCount,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(session);
        error = null;
        var bag = session.SaveFile.Inventory;
        if ((uint)pouchIndex >= (uint)bag.Pouches.Count)
        {
            error = "Invalid bag pouch.";
            return false;
        }

        var pouch = bag.Pouches[pouchIndex];
        if (pouch.Type == InventoryType.KeyItems)
        {
            error = "Bulk quantity edits are disabled for Key Items to protect story flags.";
            return false;
        }

        if (pouch.MaxCount <= 1)
        {
            error = "Bulk quantity edits are not needed for single-count pouches.";
            return false;
        }

        var changed = false;
        foreach (var item in pouch.Items)
        {
            if (item.Index <= 0 || item.Count <= 0)
            {
                continue;
            }

            var max = Math.Max(1, bag.GetMaxCount(pouch.Type, (ushort)item.Index));
            item.Count = Math.Clamp(targetCount, 1, max);
            changed = true;
        }

        if (changed)
        {
            PersistBag(session, bag, pouch);
        }

        return true;
    }

    public static string GetPouchDisplayName(InventoryType type) => type switch
    {
        InventoryType.TMHMs => "TMs/HMs",
        InventoryType.KeyItems => "Key Items",
        InventoryType.BattleItems => "Battle",
        InventoryType.MailItems => "Mail",
        InventoryType.PCItems => "PC Items",
        InventoryType.FreeSpace => "Free Space",
        InventoryType.ZCrystals => "Z-Crystals",
        _ => type.ToString(),
    };

    private static void PersistBag(SaveSession session, PlayerBag bag, InventoryPouch pouch)
    {
        pouch.ClearCount0();
        bag.CopyTo(session.SaveFile);
        session.MarkDirty();
    }

    private static string[] GetItemNames(SaveFile save)
    {
        var raw = GameInfo.Strings.GetItemStrings(save.Context, save.Version);
        var list = new string[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            list[i] = string.IsNullOrEmpty(raw[i]) ? $"(Item #{i:000})" : raw[i];
        }

        return list;
    }

    private static string GetItemName(string[] itemNames, int id) =>
        (uint)id < (uint)itemNames.Length ? itemNames[id] : $"(Item #{id:000})";
}
