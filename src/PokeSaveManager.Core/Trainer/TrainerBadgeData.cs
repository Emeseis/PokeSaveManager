using PKHeX.Core;

namespace PokeSaveManager.Core.Trainer;

public sealed record BadgeDefinition(
    int BitIndex,
    string Name,
    int SpriteIndex,
    string Region);

public static class TrainerBadgeData
{
    public static readonly IReadOnlyList<BadgeDefinition> KantoBadges =
    [
        new(0, "Boulder", 1, "Kanto"),
        new(1, "Cascade", 2, "Kanto"),
        new(2, "Thunder", 3, "Kanto"),
        new(3, "Rainbow", 4, "Kanto"),
        new(4, "Soul", 5, "Kanto"),
        new(5, "Marsh", 6, "Kanto"),
        new(6, "Volcano", 7, "Kanto"),
        new(7, "Earth", 8, "Kanto"),
    ];

    public static readonly IReadOnlyList<BadgeDefinition> JohtoKantoBadges =
    [
        // Johto (bits 0-7)
        new(0, "Zephyr", 9, "Johto"),
        new(1, "Hive", 10, "Johto"),
        new(2, "Plain", 11, "Johto"),
        new(3, "Fog", 12, "Johto"),
        new(4, "Storm", 13, "Johto"),
        new(5, "Mineral", 14, "Johto"),
        new(6, "Glacier", 15, "Johto"),
        new(7, "Rising", 16, "Johto"),
        // Kanto (bits 8-15)
        new(8, "Boulder", 1, "Kanto"),
        new(9, "Cascade", 2, "Kanto"),
        new(10, "Thunder", 3, "Kanto"),
        new(11, "Rainbow", 4, "Kanto"),
        new(12, "Soul", 5, "Kanto"),
        new(13, "Marsh", 6, "Kanto"),
        new(14, "Volcano", 7, "Kanto"),
        new(15, "Earth", 8, "Kanto"),
    ];

    public static readonly IReadOnlyList<BadgeDefinition> HoennBadges =
    [
        new(0, "Stone", 17, "Hoenn"),
        new(1, "Knuckle", 18, "Hoenn"),
        new(2, "Dynamo", 19, "Hoenn"),
        new(3, "Heat", 20, "Hoenn"),
        new(4, "Balance", 21, "Hoenn"),
        new(5, "Feather", 22, "Hoenn"),
        new(6, "Mind", 23, "Hoenn"),
        new(7, "Rain", 24, "Hoenn"),
    ];

    public static readonly IReadOnlyList<BadgeDefinition> SinnohBadges =
    [
        new(0, "Coal", 25, "Sinnoh"),
        new(1, "Forest", 26, "Sinnoh"),
        new(2, "Cobble", 27, "Sinnoh"),
        new(3, "Fen", 28, "Sinnoh"),
        new(4, "Relic", 29, "Sinnoh"),
        new(5, "Mine", 30, "Sinnoh"),
        new(6, "Icicle", 31, "Sinnoh"),
        new(7, "Beacon", 32, "Sinnoh"),
    ];

    public static readonly IReadOnlyList<BadgeDefinition> UnovaBwBadges =
    [
        new(0, "Trio", 33, "Unova"),
        new(1, "Basic", 34, "Unova"),
        new(2, "Insect", 36, "Unova"),
        new(3, "Bolt", 37, "Unova"),
        new(4, "Quake", 38, "Unova"),
        new(5, "Jet", 39, "Unova"),
        new(6, "Freeze", 40, "Unova"),
        new(7, "Legend", 41, "Unova"),
    ];

    public static readonly IReadOnlyList<BadgeDefinition> UnovaB2W2Badges =
    [
        new(0, "Basic", 34, "Unova"),
        new(1, "Toxic", 35, "Unova"),
        new(2, "Insect", 36, "Unova"),
        new(3, "Bolt", 37, "Unova"),
        new(4, "Quake", 38, "Unova"),
        new(5, "Jet", 39, "Unova"),
        new(6, "Legend", 41, "Unova"),
        new(7, "Wave", 42, "Unova"),
    ];

    public static IReadOnlyList<BadgeDefinition> GetBadgesForSave(SaveFile save) => save switch
    {
        SAV1 or SAV3FRLG => KantoBadges,
        SAV2 or SAV4HGSS => JohtoKantoBadges,
        SAV3RS or SAV3E => HoennBadges,
        SAV4DP or SAV4Pt => SinnohBadges,
        SAV5BW => UnovaBwBadges,
        SAV5B2W2 => UnovaB2W2Badges,
        _ => [],
    };
}
