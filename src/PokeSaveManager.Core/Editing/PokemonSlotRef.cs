namespace PokeSaveManager.Core.Editing;

public enum SlotContainer
{
    Party = 0,
    Box = 1,
}

public readonly record struct PokemonSlotRef(
    SlotContainer Container,
    int BoxIndex,
    int SlotIndex)
{
    public bool IsParty => Container == SlotContainer.Party;
    public bool IsBox => Container == SlotContainer.Box;

    public string DisplayLabel => IsParty
        ? $"Party {SlotIndex + 1}"
        : $"Box {BoxIndex + 1} • S{SlotIndex + 1}";

    public static PokemonSlotRef Party(int slotIndex) => new(SlotContainer.Party, -1, slotIndex);

    public static PokemonSlotRef Box(int boxIndex, int slotIndex) => new(SlotContainer.Box, boxIndex, slotIndex);
}
