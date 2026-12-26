using PKHeX.Core;

namespace PokeSaveManager.Core.Sprites;

public static class SpritePaths
{
    public const string PokemonFallbackFile = "a/a_unknown.png";
    public const string PokemonEggFile = "a/a_egg.png";
    public const string ItemFallbackFile = "bi/bitem_unk.png";

    private static readonly int[] Gen2MailIds = [0x9E, 0xB5, 0xB6, 0xB7, 0xB8, 0xB9, 0xBA, 0xBB, 0xBC, 0xBD];
    private static readonly int[] Gen3MailIds = [121, 122, 123, 124, 125, 126, 127, 128, 129, 130, 131, 132];
    private static readonly int[] Gen45MailIds = [137, 138, 139, 140, 141, 142, 143, 144, 145, 146, 147, 148];

    public static string GetPokemonSprite(PKM? pokemon)
    {
        if (pokemon is null || pokemon.Species == 0)
        {
            return PokemonFallbackFile;
        }

        if (pokemon.IsEgg)
        {
            return PokemonEggFile;
        }

        return GetPokemonSprite(pokemon.Species, pokemon.Context, isEgg: false, pokemon.Form, pokemon.Gender);
    }

    public static string GetPokemonSprite(
        ushort species,
        EntityContext context,
        bool isEgg,
        byte form,
        byte gender)
    {
        if (isEgg)
        {
            return PokemonEggFile;
        }

        if (species is 0 or >= (ushort)Species.MAX_COUNT)
        {
            return PokemonFallbackFile;
        }

        var id = (Species)species;
        // Cosmetic data and Totem size do not always have separate artwork.
        form = id switch
        {
            Species.Raticate or Species.Marowak when form == 2 => 1,
            Species.Mothim or Species.Scatterbug or Species.Spewpa or Species.Rockruff or
            Species.Mimikyu or Species.Gumshoos or Species.Vikavolt or Species.Ribombee or
            Species.Araquanid or Species.Lurantis or Species.Salazzle or Species.Togedemaru or
            Species.Kommoo => 0,
            _ => form,
        };

        if (form != 0)
        {
            // ORAS Cosplay and Alola cap Pikachu reuse the same form numbers.
            var suffix = id == Species.Pikachu && context == EntityContext.Gen6 ? "c" : "";
            return $"a/a_{species}-{form}{suffix}.png";
        }

        var female = gender == (byte)Gender.Female && id is Species.Pikachu or Species.Hippopotas or
            Species.Hippowdon or Species.Unfezant or Species.Frillish or Species.Jellicent or Species.Pyroar;
        return female ? $"a/a_{species}f.png" : $"a/a_{species}.png";
    }

    public static string GetItemSprite(int item, EntityContext context) => context switch
    {
        EntityContext.Gen1 or EntityContext.Gen2 => ItemFallbackFile,
        _ => $"bi/bitem_{GetItemIdString(item, context)}.png",
    };

    public static string GetBallSprite(byte ball) =>
        ball > 0 ? $"b/_ball{ball}.png" : "b/_ball4.png";

    public static string GetBadgeSprite(int spriteIndex) =>
        $"badges/{spriteIndex}.png";

    private static bool IsItemMail(int item, EntityContext context) => context switch
    {
        EntityContext.Gen2 when Gen2MailIds.Contains(item) => true,
        EntityContext.Gen3 when Gen3MailIds.Contains(item) => true,
        EntityContext.Gen4 or EntityContext.Gen5 when Gen45MailIds.Contains(item) => true,
        _ => false,
    };

    private static string GetItemIdString(int item, EntityContext context)
    {
        if (item <= 0 || IsItemMail(item, context))
        {
            return "unk";
        }

        if (context != EntityContext.Gen3)
        {
            return HeldItemLumpUtil.GetIsLump(item, context) switch
            {
                HeldItemLumpImage.TechnicalMachine => "tm",
                HeldItemLumpImage.TechnicalRecord => "tr",
                _ => item.ToString(),
            };
        }

        if ((uint)item > ushort.MaxValue)
        {
            return "unk";
        }

        var displayItem = ItemConverter.GetItemDisplay(item, context);
        if (!ItemConverter.IsItemTransferable34((ushort)displayItem))
        {
            return "unk";
        }

        return HeldItemLumpUtil.GetIsLump(displayItem, context) switch
        {
            HeldItemLumpImage.TechnicalMachine => "tm",
            HeldItemLumpImage.TechnicalRecord => "tr",
            _ => displayItem.ToString(),
        };
    }
}
