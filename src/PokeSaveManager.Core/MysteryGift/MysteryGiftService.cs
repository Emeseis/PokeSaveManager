using PKHeX.Core;
using PokeSaveManager.Core.Encounters;
using PokeSaveManager.Core.Generation;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.MysteryGifts;

public sealed class MysteryGiftService
{
    public const int DefaultMaxResults = 500;
    public const int Gen4PcdSlotCount = 3;
    public const int Gen4PgtSlotCount = 8;
    public const int Gen5PgfSlotCount = 12;

    private static readonly object CatalogLock = new();
    private static IReadOnlyList<MysteryEventEntry>? _cachedBuiltInEvents;

    public IReadOnlyList<MysteryEventEntry> GetAllBuiltInEvents()
    {
        if (_cachedBuiltInEvents is not null)
        {
            return _cachedBuiltInEvents;
        }

        lock (CatalogLock)
        {
            if (_cachedBuiltInEvents is not null)
            {
                return _cachedBuiltInEvents;
            }

            EncounterService.EnsureMgdbInitialized();
            var list = new List<MysteryEventEntry>(2100);
            var speciesNames = GameInfo.Strings.specieslist;

            // 1. Gen 1–3 built-in Mystery/Gift encounters
            AppendGen1To3Events(list, speciesNames);

            // 2. Gen 4 MGDB (PCD)
            var g4 = EncounterEvent.MGDB_G4;
            for (var i = 0; i < g4.Length; i++)
            {
                var pcd = g4[i];
                if (pcd.IsEmpty)
                {
                    continue;
                }

                list.Add(BuildEventEntryFromCard(pcd, MysteryEventSourceKind.BuiltInGen4Pcd, i, speciesNames));
            }

            // 3. Gen 5 MGDB (PGF)
            var g5 = EncounterEvent.MGDB_G5;
            for (var i = 0; i < g5.Length; i++)
            {
                var pgf = g5[i];
                if (pgf.IsEmpty)
                {
                    continue;
                }

                list.Add(BuildEventEntryFromCard(pgf, MysteryEventSourceKind.BuiltInGen5Pgf, i, speciesNames));
            }

            _cachedBuiltInEvents = list;
            return _cachedBuiltInEvents;
        }
    }

    public IReadOnlyList<MysteryEventEntry> QueryBuiltInEvents(
        MysteryEventQuery? query = null,
        int maxResults = DefaultMaxResults)
    {
        query ??= new MysteryEventQuery();
        var all = GetAllBuiltInEvents();
        var limit = Math.Max(1, maxResults);
        var text = query.TextQuery?.Trim();
        var hasText = !string.IsNullOrEmpty(text);

        var results = new List<MysteryEventEntry>(Math.Min(limit, 128));
        foreach (var item in all)
        {
            if (query.Generation is { } gen and >= 1 and <= 5 && item.Generation != gen)
            {
                continue;
            }

            if (query.EntityOnly && !item.IsEntity)
            {
                continue;
            }

            if (query.Species is { } sp and > 0 && item.Species != sp)
            {
                continue;
            }

            if (query.IsShiny is { } shiny && item.IsShiny != shiny)
            {
                continue;
            }

            if (hasText &&
                !item.Title.Contains(text!, StringComparison.OrdinalIgnoreCase) &&
                !item.Subtitle.Contains(text!, StringComparison.OrdinalIgnoreCase) &&
                !item.VersionLabel.Contains(text!, StringComparison.OrdinalIgnoreCase) &&
                !item.CardId.ToString().Contains(text!, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            results.Add(item);
            if (results.Count >= limit)
            {
                break;
            }
        }

        return results;
    }

    public GeneratedPokemonPreview GeneratePreviewFromEvent(
        MysteryEventEntry entry,
        SaveSession? saveSession,
        int preferredBox = 0)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!entry.IsEntity)
        {
            throw new InvalidOperationException("This Mystery Gift does not contain a Pokémon.");
        }

        if (entry.Card is not null)
        {
            return GeneratePreviewFromGift(entry.Card, saveSession, preferredBox);
        }

        EncounterService.EnsureMgdbInitialized();
        var trainer = PokemonInsertionService.CreateTrainerInfoForEncounter(
            saveSession?.SaveFile,
            entry.Generation,
            entry.Version,
            out _);

        var generated = entry.Encounter.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        PokemonInsertionService.NormalizeGen5EggIfNeeded(generated);
        return PokemonInsertionService.BuildPreview(generated, entry.Title, saveSession, preferredBox);
    }

    public GeneratedPokemonPreview GeneratePreviewFromGift(
        DataMysteryGift gift,
        SaveSession? saveSession,
        int preferredBox = 0)
    {
        ArgumentNullException.ThrowIfNull(gift);
        if (!gift.IsEntity)
        {
            throw new InvalidOperationException("This Wonder Card does not contain a Pokémon.");
        }

        EncounterService.EnsureMgdbInitialized();
        var trainer = PokemonInsertionService.CreateTrainerInfoForEncounter(
            saveSession?.SaveFile,
            gift.Generation,
            gift.Version,
            out _);

        DataMysteryGift template = gift switch
        {
            PCD card => card.Clone(),
            PGT card => card.Clone(),
            PGF card => card.Clone(),
            _ => gift,
        };
        var generated = template.ConvertToPKM(trainer, EncounterCriteria.Unrestricted);
        PokemonInsertionService.NormalizeGen5EggIfNeeded(generated);

        var title = string.IsNullOrWhiteSpace(gift.CardTitle)
            ? $"Card #{gift.CardID} ({gift.Type})"
            : gift.CardTitle.Trim();
        return PokemonInsertionService.BuildPreview(generated, title, saveSession, preferredBox);
    }

    public SaveWonderCardCapabilities GetCapabilities(SaveFile? save)
    {
        if (save is null)
        {
            return new SaveWonderCardCapabilities(
                SaveWonderCardMode.Unsupported,
                0,
                "No save open — Event DB is available (Bank only).",
                0,
                0,
                false,
                false,
                false,
                false,
                false,
                false);
        }

        if (save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4))
        {
            return new SaveWonderCardCapabilities(
                SaveWonderCardMode.Gen4MysteryBlock,
                4,
                $"Gen 4 ({EncounterService.GetShortVersionLabel(sav4.Version)}) • 3 PCD + 8 PGT",
                Gen4PcdSlotCount,
                Gen4PgtSlotCount,
                sav4.IsMysteryGiftUnlocked,
                mb4.IsDeliveryManActive,
                CanImportPcd: true,
                CanImportPgt: true,
                CanImportPgf: false,
                CanImportWc3: false);
        }

        if (save is SAV5 sav5)
        {
            return new SaveWonderCardCapabilities(
                SaveWonderCardMode.Gen5MysteryBlock,
                5,
                $"Gen 5 ({EncounterService.GetShortVersionLabel(sav5.Version)}) • 12 PGF Cards",
                Gen5PgfSlotCount,
                0,
                true,
                false,
                CanImportPcd: false,
                CanImportPgt: false,
                CanImportPgf: true,
                CanImportWc3: false);
        }

        if (save is SAV3E or SAV3FRLG)
        {
            var lang = ((SAV3)save).Japanese ? "JPN 172B" : "INTL 332B";
            return new SaveWonderCardCapabilities(
                SaveWonderCardMode.Gen3WonderCard,
                3,
                $"Gen 3 ({EncounterService.GetShortVersionLabel(save.Version)}) • WonderCard3 ({lang})",
                1,
                0,
                true,
                false,
                CanImportPcd: false,
                CanImportPgt: false,
                CanImportPgf: false,
                CanImportWc3: true);
        }

        if (save is SAV3RS)
        {
            return new SaveWonderCardCapabilities(
                SaveWonderCardMode.Gen3MysteryEventOnly,
                3,
                $"Gen 3 ({EncounterService.GetShortVersionLabel(save.Version)}) • Mystery Event (Read-only)",
                0,
                0,
                false,
                false,
                CanImportPcd: false,
                CanImportPgt: false,
                CanImportPgf: false,
                CanImportWc3: false);
        }

        return new SaveWonderCardCapabilities(
            SaveWonderCardMode.Unsupported,
            save.Generation,
            $"Gen {save.Generation} saves do not store Wonder Cards (Event DB is still available).",
            0,
            0,
            false,
            false,
            false,
            false,
            false,
            false);
    }

    public IReadOnlyList<SaveCardSlotInfo> GetSaveCardSlots(SaveFile? save)
    {
        if (save is null)
        {
            return [];
        }

        EncounterService.EnsureMgdbInitialized();
        var speciesNames = GameInfo.Strings.specieslist;
        var slots = new List<SaveCardSlotInfo>();

        if (save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4))
        {
            for (var i = 0; i < Gen4PcdSlotCount; i++)
            {
                var pcd = mb4.GetMysteryGiftPCD(i);
                slots.Add(BuildSaveSlotInfo(SaveCardSlotKind.Gen4Pcd, i, $"PCD #{i + 1}", pcd, speciesNames));
            }

            for (var i = 0; i < Gen4PgtSlotCount; i++)
            {
                var pgt = mb4.GetMysteryGiftPGT(i);
                slots.Add(BuildSaveSlotInfo(SaveCardSlotKind.Gen4Pgt, i, $"PGT #{i + 1}", pgt, speciesNames));
            }

            return slots;
        }

        if (save is SAV5 sav5)
        {
            var mb5 = sav5.Mystery;
            for (var i = 0; i < Gen5PgfSlotCount; i++)
            {
                var pgf = mb5.GetMysteryGift(i);
                slots.Add(BuildSaveSlotInfo(SaveCardSlotKind.Gen5Pgf, i, $"PGF #{i + 1}", pgf, speciesNames));
            }

            return slots;
        }

        if (save is SAV3E sav3e)
        {
            AddGen3WonderCardSlots(
                slots,
                sav3e.LargeBlock.GetWonderCard(sav3e.Japanese),
                sav3e.LargeBlock.GetWonderNews(sav3e.Japanese),
                sav3e.LargeBlock.MysteryData);
            return slots;
        }

        if (save is SAV3FRLG sav3frlg)
        {
            AddGen3WonderCardSlots(
                slots,
                sav3frlg.LargeBlock.GetWonderCard(sav3frlg.Japanese),
                sav3frlg.LargeBlock.GetWonderNews(sav3frlg.Japanese),
                sav3frlg.LargeBlock.MysteryData);
            return slots;
        }

        if (save is SAV3RS sav3rs)
        {
            AddGen3MysteryEventSlot(slots, sav3rs.LargeBlock.MysteryData);
            return slots;
        }

        return slots;
    }

    public bool InjectCard(
        SaveSession session,
        DataMysteryGift card,
        int targetSlotIndex,
        bool alsoInjectGen4Pgt,
        bool markReceivedFlag,
        out string message,
        bool allowReplace = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(card);
        EncounterService.EnsureMgdbInitialized();

        if (!IsValidCard(card))
        {
            message = "The Wonder Card is empty or malformed.";
            return false;
        }
        var working = session.CreateWorkingCopy();
        var save = working.SaveFile;
        if (!MysteryUtil.IsCardCompatible(card, save, out var compatMessage))
        {
            message = string.IsNullOrWhiteSpace(compatMessage)
                ? $"Card ({card.Type}) is not compatible with this save."
                : compatMessage;
            return false;
        }

        if (save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4))
        {
            if (card is PCD pcd)
            {
                if ((uint)targetSlotIndex >= Gen4PcdSlotCount)
                {
                    message = $"Invalid PCD slot index {targetSlotIndex}. Must be 0–2.";
                    return false;
                }

                if (!allowReplace && !mb4.GetMysteryGiftPCD(targetSlotIndex).IsEmpty)
                {
                    message = "Confirm replacement of the occupied PCD slot first.";
                    return false;
                }
                var clone = pcd.Clone();
                var queueGift = alsoInjectGen4Pgt && clone.CanConvertToPGT;
                var freePgt = queueGift ? FindFirstEmptyGen4PgtSlot(mb4) : -1;
                if (queueGift && freePgt < 0)
                {
                    message = "The delivery queue is full. Free a PGT slot before importing this card.";
                    return false;
                }
                mb4.SetMysteryGift(targetSlotIndex, clone);
                sav4.IsMysteryGiftUnlocked = true;

                if (markReceivedFlag && clone.CardID is > 0 && clone.CardID < mb4.MysteryGiftReceivedFlagMax)
                {
                    mb4.SetMysteryGiftReceivedFlag(clone.CardID, true);
                }

                if (queueGift)
                    mb4.SetMysteryGift(freePgt, clone.Gift);
                var pgtNote = queueGift ? $" + PGT #{freePgt + 1}" : string.Empty;
                RefreshGen4Delivery(sav4, mb4);
                session.PublishWorkingCopy(working);
                message = $"Injected PCD into slot #{targetSlotIndex + 1}{pgtNote}.";
                return true;
            }

            if (card is PGT pgt)
            {
                if ((uint)targetSlotIndex >= Gen4PgtSlotCount)
                {
                    message = $"Invalid PGT slot index {targetSlotIndex}. Must be 0–7.";
                    return false;
                }

                if (!allowReplace && !mb4.GetMysteryGiftPGT(targetSlotIndex).IsEmpty)
                {
                    message = "Confirm replacement of the occupied PGT slot first.";
                    return false;
                }
                mb4.SetMysteryGift(targetSlotIndex, pgt.Clone());
                sav4.IsMysteryGiftUnlocked = true;
                RefreshGen4Delivery(sav4, mb4);
                session.PublishWorkingCopy(working);
                message = $"Injected PGT into Deliveryman slot #{targetSlotIndex + 1}.";
                return true;
            }
        }

        if (save is SAV5 sav5 && card is PGF pgf)
        {
            if ((uint)targetSlotIndex >= Gen5PgfSlotCount)
            {
                message = $"Invalid PGF slot index {targetSlotIndex}. Must be 0–11.";
                return false;
            }

            if (!allowReplace && !sav5.Mystery.GetMysteryGift(targetSlotIndex).IsEmpty)
            {
                message = "Confirm replacement of the occupied PGF slot first.";
                return false;
            }
            var clone = pgf.Clone();
            sav5.Mystery.SetMysteryGift(targetSlotIndex, clone);
            if (markReceivedFlag && clone.CardID is > 0 && clone.CardID < sav5.Mystery.MysteryGiftReceivedFlagMax)
            {
                sav5.Mystery.SetMysteryGiftReceivedFlag(clone.CardID, true);
            }

            session.PublishWorkingCopy(working);
            message = $"Injected PGF into slot #{targetSlotIndex + 1}.";
            return true;
        }

        message = $"Cannot inject {card.Type} into a Gen {save.Generation} save.";
        return false;
    }

    public bool InjectGen3WonderCard(
        SaveSession session,
        WonderCard3 card,
        bool isJapaneseCard,
        out string message,
        bool allowReplace = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(card);

        if (session.SaveFile is not (SAV3E or SAV3FRLG))
        {
            message = "Gen 3 Wonder Cards (.wc3) are only supported on Emerald, FireRed, and LeafGreen saves.";
            return false;
        }

        var sav3 = (SAV3)session.SaveFile;
        if (sav3.Japanese != isJapaneseCard)
        {
            var expected = sav3.Japanese ? "Japanese (172 bytes)" : "International (332 bytes)";
            var actual = isJapaneseCard ? "Japanese (172 bytes)" : "International (332 bytes)";
            message = $"Language size mismatch: save expects {expected}, but file is {actual}.";
            return false;
        }

        if (card.Data.Length != (isJapaneseCard ? WonderCard3.SIZE_JAP : WonderCard3.SIZE) ||
            !IsValidGen3Card(card))
        {
            message = "The Gen 3 Wonder Card is empty or has an invalid checksum.";
            return false;
        }
        var existing = sav3 switch
        {
            SAV3E e => e.LargeBlock.GetWonderCard(e.Japanese),
            SAV3FRLG frlg => frlg.LargeBlock.GetWonderCard(frlg.Japanese),
            _ => throw new InvalidOperationException("The save does not support Gen 3 Wonder Cards."),
        };
        if (!allowReplace && (existing.CardID != 0 || !string.IsNullOrWhiteSpace(existing.Title)))
        {
            message = "Confirm replacement of the stored Gen 3 Wonder Card first.";
            return false;
        }
        var wc = new WonderCard3(card.Data.ToArray());

        if (sav3 is SAV3E sav3e)
        {
            sav3e.LargeBlock.SetWonderCard(sav3e.Japanese, wc.Data);
        }
        else if (sav3 is SAV3FRLG sav3frlg)
        {
            sav3frlg.LargeBlock.SetWonderCard(sav3frlg.Japanese, wc.Data);
        }

        session.MarkDirty();
        message = $"Injected Gen 3 Wonder Card (ID #{wc.CardID}).";
        return true;
    }

    public bool ClearSaveCardSlot(
        SaveSession session,
        SaveCardSlotKind kind,
        int slotIndex,
        out string message)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;

        switch (kind)
        {
            case SaveCardSlotKind.Gen4Pcd when save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4):
                if ((uint)slotIndex >= Gen4PcdSlotCount)
                {
                    message = "Invalid PCD slot index.";
                    return false;
                }
                mb4.SetMysteryGift(slotIndex, new PCD());
                RefreshGen4Delivery(sav4, mb4);
                session.MarkDirty();
                message = $"Cleared PCD #{slotIndex + 1}.";
                return true;

            case SaveCardSlotKind.Gen4Pgt when save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4):
                if ((uint)slotIndex >= Gen4PgtSlotCount)
                {
                    message = "Invalid PGT slot index.";
                    return false;
                }
                mb4.SetMysteryGift(slotIndex, new PGT());
                RefreshGen4Delivery(sav4, mb4);
                session.MarkDirty();
                message = $"Cleared PGT #{slotIndex + 1}.";
                return true;

            case SaveCardSlotKind.Gen5Pgf when save is SAV5 sav5:
                if ((uint)slotIndex >= Gen5PgfSlotCount)
                {
                    message = "Invalid PGF slot index.";
                    return false;
                }
                sav5.Mystery.SetMysteryGift(slotIndex, new PGF());
                session.MarkDirty();
                message = $"Cleared PGF #{slotIndex + 1}.";
                return true;

            case SaveCardSlotKind.Gen3WonderCard when save is SAV3E sav3e:
                sav3e.LargeBlock.SetWonderCard(sav3e.Japanese, new byte[sav3e.Japanese ? WonderCard3.SIZE_JAP : WonderCard3.SIZE]);
                session.MarkDirty();
                message = "Cleared Gen 3 Wonder Card.";
                return true;

            case SaveCardSlotKind.Gen3WonderCard when save is SAV3FRLG sav3frlg:
                sav3frlg.LargeBlock.SetWonderCard(sav3frlg.Japanese, new byte[sav3frlg.Japanese ? WonderCard3.SIZE_JAP : WonderCard3.SIZE]);
                session.MarkDirty();
                message = "Cleared Gen 3 Wonder Card.";
                return true;

            default:
                message = "This slot cannot be cleared on the current save.";
                return false;
        }
    }

    public bool ToggleGiftUsed(
        SaveSession session,
        SaveCardSlotKind kind,
        int slotIndex,
        out string message)
    {
        ArgumentNullException.ThrowIfNull(session);
        var save = session.SaveFile;

        if (kind == SaveCardSlotKind.Gen5Pgf && save is SAV5 sav5 && (uint)slotIndex < Gen5PgfSlotCount)
        {
            var pgf = sav5.Mystery.GetMysteryGift(slotIndex);
            if (pgf.IsEmpty)
            {
                message = "Slot is empty.";
                return false;
            }

            pgf.GiftUsed = !pgf.GiftUsed;
            sav5.Mystery.SetMysteryGift(slotIndex, pgf);
            session.MarkDirty();
            message = pgf.GiftUsed ? $"Marked PGF #{slotIndex + 1} as Used." : $"Marked PGF #{slotIndex + 1} as Unused.";
            return true;
        }

        message = "Toggling Used status is only supported for Gen 5 PGF cards.";
        return false;
    }

    public ImportedGiftFile ParseExternalFile(byte[] data, string fileName, SaveFile? openSave)
    {
        ArgumentNullException.ThrowIfNull(data);
        EncounterService.EnsureMgdbInitialized();

        var safeName = string.IsNullOrWhiteSpace(fileName) ? "gift.bin" : Path.GetFileName(fileName);
        var ext = Path.GetExtension(safeName).ToLowerInvariant();

        if (data.Length == 0)
        {
            return InvalidImport(safeName, ext, "The selected file is empty.");
        }

        // Gen 3 Wonder Card (.wc3)
        var knownDsExtension = ext is ".pcd" or ".pgt" or ".pgf";
        if (ext == ".wc3" || (!knownDsExtension && data.Length is WonderCard3.SIZE or WonderCard3.SIZE_JAP))
        {
            if (data.Length != WonderCard3.SIZE && data.Length != WonderCard3.SIZE_JAP)
            {
                return InvalidImport(
                    safeName,
                    ext,
                    $"Invalid .wc3 size ({data.Length} bytes). Expected {WonderCard3.SIZE} (INTL) or {WonderCard3.SIZE_JAP} (JPN).");
            }

            var isJpn = data.Length == WonderCard3.SIZE_JAP;
            var wc3 = new WonderCard3(data.ToArray());
            if (!IsValidGen3Card(wc3))
                return InvalidImport(safeName, ext, "The Gen 3 Wonder Card is empty or has an invalid checksum.");
            var title = string.IsNullOrWhiteSpace(wc3.Title) ? $"Gen 3 Wonder Card #{wc3.CardID}" : wc3.Title.Trim();
            var subtitle = wc3.Subtitle?.Trim() ?? string.Empty;
            var summary = string.IsNullOrEmpty(subtitle)
                ? $"Card ID #{wc3.CardID} • {(isJpn ? "JPN 172B" : "INTL 332B")}"
                : $"{subtitle} • Card ID #{wc3.CardID} • {(isJpn ? "JPN 172B" : "INTL 332B")}";

            var compat = openSave is SAV3E or SAV3FRLG && ((SAV3)openSave).Japanese == isJpn;
            string? warn = null;
            if (openSave is null)
            {
                warn = "No save open. Open an Emerald or FireRed/LeafGreen save to inject.";
            }
            else if (openSave is not (SAV3E or SAV3FRLG))
            {
                warn = $"Open save (Gen {openSave.Generation} {openSave.Version}) does not support .wc3 Wonder Cards.";
            }
            else if (((SAV3)openSave).Japanese != isJpn)
            {
                warn = "Language mismatch between .wc3 file size and open Gen 3 save.";
            }

            return new ImportedGiftFile(
                safeName,
                ".wc3",
                3,
                true,
                null,
                wc3,
                isJpn,
                title,
                summary,
                compat,
                warn,
                null);
        }

        // Gen 4–5 Mystery Gift (.pcd, .pgt, .pgf)
        if (!FileUtil.TryGetMysteryGift(data.ToArray(), out var mg, ext) || mg is null)
        {
            return InvalidImport(
                safeName,
                ext,
                $"Unsupported or corrupted Mystery Gift file '{safeName}' ({data.Length} bytes). Supported: .pcd, .pgt, .pgf, .wc3.");
        }

        if (mg is not (PCD or PGT or PGF))
        {
            return InvalidImport(
                safeName,
                ext,
                $"Only Gen 3–5 Mystery Gift files (.wc3, .pcd, .pgt, .pgf) are supported (found Gen {mg.Generation} {mg.Type}).");
        }

        var dmg = (DataMysteryGift)mg;
        if (!IsValidCard(dmg) || (knownDsExtension && (ext, dmg) is not
            ((".pcd", PCD) or (".pgt", PGT) or (".pgf", PGF))))
        {
            return InvalidImport(safeName, ext, "The Wonder Card is empty, malformed, or does not match its file extension.");
        }
        var cardTitle = string.IsNullOrWhiteSpace(dmg.CardTitle) ? $"{dmg.Type} #{dmg.CardID}" : dmg.CardTitle.Trim();
        var descLines = MysteryUtil.GetDescription(dmg).Take(2);
        var cardSummary = string.Join(" • ", descLines);
        if (string.IsNullOrWhiteSpace(cardSummary))
        {
            cardSummary = $"Gen {dmg.Generation} {dmg.Type} • Card #{dmg.CardID}";
        }

        var isCompat = false;
        string? warning = null;
        if (openSave is null)
        {
            warning = "No save open. You can still generate the Pokémon into Bank if this card contains one.";
        }
        else if (MysteryUtil.IsCardCompatible(dmg, openSave, out var compatMsg))
        {
            isCompat = true;
            if (dmg is IRestrictVersion rv && !rv.CanBeReceivedByVersion(openSave.Version))
            {
                warning = $"Note: this card was originally restricted to {dmg.Version}, but can still be injected into this Gen {openSave.Generation} save.";
            }
        }
        else
        {
            warning = string.IsNullOrWhiteSpace(compatMsg)
                ? $"Not compatible with open Gen {openSave.Generation} save."
                : compatMsg;
        }

        return new ImportedGiftFile(
            safeName,
            ext,
            dmg.Generation,
            true,
            dmg,
            null,
            false,
            cardTitle,
            cardSummary,
            isCompat,
            warning,
            null);
    }

    public static string GetCardDetailText(DataMysteryGift gift)
    {
        ArgumentNullException.ThrowIfNull(gift);
        EncounterService.EnsureMgdbInitialized();
        var lines = MysteryUtil.GetDescription(gift).ToList();
        if (lines.Count == 0)
        {
            lines.Add($"Type: {gift.Type} (Gen {gift.Generation})");
            lines.Add($"Card ID: #{gift.CardID}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    public int FindFirstEmptyPrimarySlot(SaveFile save)
    {
        if (save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4))
        {
            for (var i = 0; i < Gen4PcdSlotCount; i++)
            {
                if (mb4.GetMysteryGiftPCD(i).IsEmpty)
                {
                    return i;
                }
            }
            return -1;
        }

        if (save is SAV5 sav5)
        {
            for (var i = 0; i < Gen5PgfSlotCount; i++)
            {
                if (sav5.Mystery.GetMysteryGift(i).IsEmpty)
                {
                    return i;
                }
            }
            return -1;
        }

        return -1;
    }

    public int FindFirstEmptyGen4PgtSlot(SaveFile save) =>
        save is SAV4 sav4 && TryGetMysteryBlock4(sav4, out var mb4)
            ? FindFirstEmptyGen4PgtSlot(mb4)
            : -1;

    private static bool IsValidGen3Card(WonderCard3 card) =>
        (card.CardID != 0 || !string.IsNullOrWhiteSpace(card.Title)) && card.IsChecksumValid();

    private static bool IsValidCard(DataMysteryGift card)
    {
        var hasValidTypeAndSize = card switch
        {
            PCD pcd => pcd.Data.Length == PCD.Size && Enum.IsDefined(pcd.GiftType),
            PGT pgt => pgt.Data.Length == PGT.Size && Enum.IsDefined(pgt.GiftType),
            PGF pgf => pgf.Data.Length == PGF.Size && pgf.CardType is >= 1 and <= 3,
            _ => false,
        };
        return hasValidTypeAndSize && !card.IsEmpty &&
            (!card.IsEntity || (card.Species > 0 && card.Species <= (card.Generation == 4 ? 493 : 649))) &&
            (!card.IsItem || card.ItemID > 0);
    }

    private static void RefreshGen4Delivery(SAV4 save, MysteryBlock4 block)
    {
        var gifts = new DataMysteryGift[Gen4PgtSlotCount];
        var cards = new DataMysteryGift[Gen4PcdSlotCount];
        for (var i = 0; i < gifts.Length; i++)
            gifts[i] = block.GetMysteryGiftPGT(i);
        for (var i = 0; i < cards.Length; i++)
            cards[i] = block.GetMysteryGiftPCD(i);

        MysteryBlock4.UpdateSlotPGT(save is SAV4HGSS, gifts, cards);
        for (var i = 0; i < gifts.Length; i++)
            block.SetMysteryGift(i, (PGT)gifts[i]);
        block.IsDeliveryManActive = gifts.Any(static gift => !gift.IsEmpty);
    }

    private static int FindFirstEmptyGen4PgtSlot(MysteryBlock4 mb4)
    {
        for (var i = 0; i < Gen4PgtSlotCount; i++)
        {
            if (mb4.GetMysteryGiftPGT(i).IsEmpty)
            {
                return i;
            }
        }
        return -1;
    }

    private static bool TryGetMysteryBlock4(SAV4 sav4, out MysteryBlock4 block)
    {
        if (((IMysteryGiftStorageProvider)sav4).MysteryGiftStorage is MysteryBlock4 mb4)
        {
            block = mb4;
            return true;
        }

        block = null!;
        return false;
    }

    private static void AppendGen1To3Events(List<MysteryEventEntry> list, string[] speciesNames)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var genSpecs = new (int Gen, ushort MaxSpecies, GameVersion[] Versions, Func<PKM> BlankFactory)[]
        {
            (1, 151, [GameVersion.RD, GameVersion.BU, GameVersion.GN, GameVersion.YW], () => new PK1()),
            (2, 251, [GameVersion.GD, GameVersion.SI, GameVersion.C], () => new PK2()),
            (3, 386, [GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG, GameVersion.CXD], () => new PK3()),
        };

        var idx = 0;
        foreach (var (gen, maxSpecies, versions, blankFactory) in genSpecs)
        {
            var blank = blankFactory();
            var ctx = gen switch
            {
                1 => EntityContext.Gen1,
                2 => EntityContext.Gen2,
                _ => EntityContext.Gen3,
            };

            foreach (var ver in versions)
            {
                var generator = EncounterGenerator.GetGenerator(ver, (byte)gen);
                var verLabel = EncounterService.GetShortVersionLabel(ver);

                for (ushort sp = 1; sp <= maxSpecies; sp++)
                {
                    blank.Species = sp;
                    var chain = new[]
                    {
                        new EvoCriteria
                        {
                            Species = sp,
                            Form = 0,
                            LevelMax = 100,
                            LevelMin = 1,
                        },
                    };

                    foreach (var enc in generator.GetPossible(blank, chain, ver, EncounterTypeGroup.Mystery))
                    {
                        if (enc.Species != sp)
                        {
                            continue;
                        }

                        var dedup = $"{gen}|{ver}|{enc.Species}|{enc.Form}|{enc.LevelMin}|{enc.LongName}";
                        if (!seen.Add(dedup))
                        {
                            continue;
                        }

                        var spName = sp < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[sp])
                            ? speciesNames[sp]
                            : $"#{sp}";
                        var title = $"{spName} — {enc.LongName}";
                        var subtitle = $"Gen {gen} {verLabel} • Lv.{enc.LevelMin}";
                        var sprite = SpritePaths.GetPokemonSprite(enc.Species, ctx, enc.IsEgg, enc.Form, 0);

                        list.Add(new MysteryEventEntry(
                            Key: $"g{gen}_{idx++}",
                            SourceKind: MysteryEventSourceKind.BuiltInGen1To3Gift,
                            Encounter: enc,
                            Card: null,
                            Generation: gen,
                            Version: ver,
                            VersionLabel: verLabel,
                            CardId: 0,
                            Title: title,
                            Subtitle: subtitle,
                            IsEntity: true,
                            IsItem: false,
                            Species: enc.Species,
                            Form: enc.Form,
                            Level: enc.LevelMin,
                            IsShiny: enc.IsShiny,
                            IsEgg: enc.IsEgg,
                            ItemId: 0,
                            SpritePath: sprite));
                    }
                }
            }
        }
    }

    private static MysteryEventEntry BuildEventEntryFromCard(
        DataMysteryGift card,
        MysteryEventSourceKind kind,
        int index,
        string[] speciesNames)
    {
        var spName = card.Species > 0 && card.Species < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[card.Species])
            ? speciesNames[card.Species]
            : (card.Species > 0 ? $"#{card.Species}" : string.Empty);

        var title = !string.IsNullOrWhiteSpace(card.CardTitle)
            ? card.CardTitle.Trim()
            : (!string.IsNullOrEmpty(spName) ? $"{spName} ({card.Type})" : $"Card #{card.CardID} ({card.Type})");

        string subtitle;
        string sprite;
        if (card.IsEntity && card.Species > 0)
        {
            var eggTag = card.IsEgg ? " • Egg" : string.Empty;
            var shinyTag = card.IsShiny ? " • ★" : string.Empty;
            subtitle = $"{spName} • Lv.{card.Level}{eggTag}{shinyTag} • ID #{card.CardID}";
            sprite = SpritePaths.GetPokemonSprite(card.Species, card.Context, card.IsEgg, card.Form, card.Gender);
        }
        else if (card.IsItem)
        {
            var items = GameInfo.Strings.GetItemStrings(card.Context, card.Version);
            var itemName = (uint)card.ItemID < (uint)items.Length && !string.IsNullOrWhiteSpace(items[card.ItemID])
                ? items[card.ItemID]
                : $"Item #{card.ItemID}";
            subtitle = $"Item: {itemName} • ID #{card.CardID}";
            sprite = SpritePaths.GetItemSprite(card.ItemID, card.Context);
        }
        else
        {
            subtitle = $"{card.Type} • ID #{card.CardID}";
            sprite = SpritePaths.ItemFallbackFile;
        }

        return new MysteryEventEntry(
            Key: $"g{card.Generation}_{index}",
            SourceKind: kind,
            Encounter: card,
            Card: card,
            Generation: card.Generation,
            Version: card.Version,
            VersionLabel: card.Type,
            CardId: card.CardID,
            Title: title,
            Subtitle: subtitle,
            IsEntity: card.IsEntity && card.Species > 0,
            IsItem: card.IsItem,
            Species: card.Species,
            Form: card.Form,
            Level: card.Level,
            IsShiny: card.IsShiny,
            IsEgg: card.IsEgg,
            ItemId: card.ItemID,
            SpritePath: sprite);
    }

    private static SaveCardSlotInfo BuildSaveSlotInfo(
        SaveCardSlotKind kind,
        int slotIndex,
        string slotLabel,
        DataMysteryGift gift,
        string[] speciesNames)
    {
        if (gift.IsEmpty)
        {
            return new SaveCardSlotInfo(
                kind,
                slotIndex,
                slotLabel,
                IsEmpty: true,
                IsChecksumValid: true,
                CardId: 0,
                Title: "(Empty Slot)",
                Subtitle: "Press A to import or inject a Wonder Card",
                DetailSummary: "Empty slot.",
                IsEntity: false,
                IsItem: false,
                GiftUsed: false,
                Species: 0,
                Level: 0,
                SpritePath: SpritePaths.PokemonFallbackFile,
                Gift: null);
        }

        var spName = gift.Species > 0 && gift.Species < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[gift.Species])
            ? speciesNames[gift.Species]
            : (gift.Species > 0 ? $"#{gift.Species}" : string.Empty);

        var title = !string.IsNullOrWhiteSpace(gift.CardTitle)
            ? gift.CardTitle.Trim()
            : (!string.IsNullOrEmpty(spName) ? $"{spName} ({gift.Type})" : $"{gift.Type} #{gift.CardID}");

        var usedTag = gift.GiftUsed ? "Used" : "Active";
        string subtitle;
        string sprite;
        if (gift.IsEntity && gift.Species > 0)
        {
            subtitle = $"{spName} • Lv.{gift.Level} • ID #{gift.CardID} • {usedTag}";
            sprite = SpritePaths.GetPokemonSprite(gift.Species, gift.Context, gift.IsEgg, gift.Form, gift.Gender);
        }
        else if (gift.IsItem)
        {
            var items = GameInfo.Strings.GetItemStrings(gift.Context, gift.Version);
            var itemName = (uint)gift.ItemID < (uint)items.Length && !string.IsNullOrWhiteSpace(items[gift.ItemID])
                ? items[gift.ItemID]
                : $"Item #{gift.ItemID}";
            subtitle = $"Item: {itemName} • ID #{gift.CardID} • {usedTag}";
            sprite = SpritePaths.GetItemSprite(gift.ItemID, gift.Context);
        }
        else
        {
            subtitle = $"{gift.Type} • ID #{gift.CardID} • {usedTag}";
            sprite = SpritePaths.ItemFallbackFile;
        }

        return new SaveCardSlotInfo(
            kind,
            slotIndex,
            slotLabel,
            IsEmpty: false,
            IsChecksumValid: true,
            CardId: gift.CardID,
            Title: title,
            Subtitle: subtitle,
            DetailSummary: GetCardDetailText(gift),
            IsEntity: gift.IsEntity && gift.Species > 0,
            IsItem: gift.IsItem,
            GiftUsed: gift.GiftUsed,
            Species: gift.Species,
            Level: gift.Level,
            SpritePath: sprite,
            Gift: gift);
    }

    private static void AddGen3WonderCardSlots(
        List<SaveCardSlotInfo> slots,
        WonderCard3 wc,
        WonderNews3 wn,
        Gen3MysteryData mysteryEvent)
    {
        var wcEmpty = wc.CardID == 0 && string.IsNullOrWhiteSpace(wc.Title);
        var wcTitle = wcEmpty ? "(Empty Wonder Card)" : wc.Title.Trim();
        var wcSub = wcEmpty
            ? "Press A or X to import a .wc3 file"
            : $"{wc.Subtitle?.Trim()} • ID #{wc.CardID} • Checksum {(wc.IsChecksumValid() ? "OK" : "Invalid")}";

        slots.Add(new SaveCardSlotInfo(
            SaveCardSlotKind.Gen3WonderCard,
            0,
            "WC3",
            wcEmpty,
            wc.IsChecksumValid(),
            wc.CardID,
            wcTitle,
            wcSub.TrimStart(' ', '•'),
            wcEmpty ? "No Gen 3 Wonder Card stored." : $"Title: {wcTitle}\nSubtitle: {wc.Subtitle?.Trim()}\nCard ID: {wc.CardID}\nIcon: {wc.Icon}\nChecksum Valid: {wc.IsChecksumValid()}",
            false,
            false,
            false,
            0,
            0,
            SpritePaths.ItemFallbackFile,
            null));

        var wnEmpty = wn.NewsID == 0 && string.IsNullOrWhiteSpace(wn.Title);
        slots.Add(new SaveCardSlotInfo(
            SaveCardSlotKind.Gen3WonderNews,
            0,
            "News",
            wnEmpty,
            wn.IsChecksumValid(),
            wn.NewsID,
            wnEmpty ? "(Empty Wonder News)" : wn.Title.Trim(),
            wnEmpty ? "No Wonder News stored" : $"News ID #{wn.NewsID} • Checksum {(wn.IsChecksumValid() ? "OK" : "Invalid")}",
            wnEmpty ? "No Wonder News stored." : $"Wonder News #{wn.NewsID}: {wn.Title.Trim()}",
            false,
            false,
            false,
            0,
            0,
            SpritePaths.ItemFallbackFile,
            null));

        AddGen3MysteryEventSlot(slots, mysteryEvent);
    }

    private static void AddGen3MysteryEventSlot(List<SaveCardSlotInfo> slots, Gen3MysteryData mysteryEvent)
    {
        var valid = mysteryEvent.IsChecksumValid();
        var detail = mysteryEvent is MysteryEvent3 me3
            ? $"Mystery Event 3 • Map {me3.MapGroup}:{me3.MapNumber} • Obj {me3.ObjectID} • Checksum {(valid ? "OK" : "Empty/Invalid")}"
            : $"Mystery Data • Checksum {(valid ? "OK" : "Empty/Invalid")}";

        slots.Add(new SaveCardSlotInfo(
            SaveCardSlotKind.Gen3MysteryEvent,
            0,
            "Event",
            !valid,
            valid,
            0,
            valid ? "Active Mystery Event" : "(No Active Mystery Event)",
            detail,
            detail,
            false,
            false,
            false,
            0,
            0,
            SpritePaths.ItemFallbackFile,
            null));
    }

    private static ImportedGiftFile InvalidImport(string fileName, string ext, string error) =>
        new(
            fileName,
            ext,
            0,
            false,
            null,
            null,
            false,
            fileName,
            string.Empty,
            false,
            null,
            error);
}
