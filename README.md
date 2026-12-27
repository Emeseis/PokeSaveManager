<div align="center">

<img src="docs/icon.svg" alt="PokéSaveManager" width="128" height="128">

# PokéSaveManager

**A native `.NET 11` Android Pokémon save manager and editor (Gen 1–7) for the Anbernic RGDS.**

Powered natively by [**`PKHeX.Core`**](https://github.com/kwsch/PKHeX) and inspired by / based on [**`PKMDS-Blazor`**](https://github.com/codemonkey85/PKMDS-Blazor), reimagined with native Android XML Views and `RecyclerView` — **zero WebView, zero WebAssembly**, full **touch + physical gamepad (`gammapad`)** support on **GammaOS Core 1.5.2** (`640×480` @ `160 dpi`), and offline nearest-neighbor pixel-art sprites.

[![platform](https://img.shields.io/badge/platform-Android%20(RGDS%20%7C%20GammaOS%201.5.2)-blue?style=flat)](https://github.com/Emeseis/PokeSaveManager)
[![.NET](https://img.shields.io/badge/.NET-11%20Android-512BD4?style=flat)](https://dotnet.microsoft.com/)
[![gens](https://img.shields.io/badge/gens-Gen%201--7-9E233A?style=flat)](#compatibility-and-roadmap)
[![license](https://img.shields.io/badge/license-GPL--3.0-lightgrey?style=flat)](LICENSE.md)

</div>

## Compatibility and roadmap

The project targets **Generations 1–7**, through **Ultra Sun and Ultra Moon**. Mainline 3DS saves support Party / Box, full Pokémon editing (including `Met/OT`), Trainer, Bag, Bank, Trade, legality reports, and Tools.

| Platform | Games | Status |
|---|---|---|
| GB, GBC, GBA, DS | Mainline Gen 1–5 | Supported |
| 3DS · Gen 6 | X/Y, Omega Ruby/Alpha Sapphire | Party / Box, Trainer, Bag, Bank, Trade, Pokédex, Search, Encounters, Mystery Gift (WC6), Batch Editor, full editor (`Main`, `Stats`, `PID+IV`, `Moves`, `Met/OT`, `Legal`) |
| 3DS · Gen 7 | Sun/Moon, Ultra Sun/Ultra Moon | Party / Box, Trainer, Bag, Bank, Trade, Pokédex, Search, Encounters, Mystery Gift (WC7), Batch Editor, full editor (`Main`, `Stats`, `PID+IV`, `Moves`, `Met/OT`, `Legal`) |

For 3DS, Saves, Party / Box, Trainer, Bag, Bank, Trade, Legal, Tools (Pokédex, Advanced Search, Encounter Database, Mystery Gift and Batch Editor), and all 6 Pokémon Editor tabs (`Main`, `Stats`, `PID+IV`, `Moves`, `Met/OT` with Handling Trainer / Gen 7 6-digit TID & 9 languages, and `Legal`) are active. Automatic legality repairs (Auto-Legalize, Quick Fixes, Suggest Met, Batch Re-Legalize/Suggest Met/Remove Invalid Ribbons) and legacy platform-specific utilities (RTC, Feebas, Records) remain Gen 1–5 only. Offline Pokémon sprites cover species 1–807. Demos, Let's Go and later games are outside this scope.

## Screenshots

| Saves Discovery | Party / Box Split View | Pokémon Editor |
|---|---|---|
| ![Saves Discovery](docs/screenshots/01-saves.png) | ![Party and Box Split View](docs/screenshots/02-party-box.png) | ![Pokémon Editor](docs/screenshots/03-editor-main.png) |

| Live PID + IV Generator | Save-Wide Legality Report | Pokémon Legality & Auto-Legalize |
|---|---|---|
| ![Live PID + IV Generator](docs/screenshots/04-editor-pid-iv.png) | ![Save-Wide Legality Report](docs/screenshots/05-legality-report.png) | ![Pokémon Legality and Auto-Legalize](docs/screenshots/06-editor-legality.png) |

## Features

- **RGDS Save Discovery, SAF & Automatic Backups:**
  - Automatically scans RGDS emulator save directories for valid **Gen 1–5** Pokémon saves (`.srm`, `.sav`, `.dsv`), and checks the Azahar Nano title directories separately for 3DS saves.
  - Supports manual file selection via Android Storage Access Framework (SAF).
  - Direct saves use timestamped `.bak` backups in `/storage/emulated/0/PokeSaveManager/backups/` and same-directory temporary files. Saves opened with SAF export to a new, byte-verified copy. The backup browser lists and restores local backups.
- **Party / Box Split View (`640×480`):**
  - Compact `2×3` Party grid + selected Pokémon overview card (sprite, level, nature, ability, held item, live stats/IVs/EVs, and async legality badge) alongside a `6×5` (Gen 3–5) or `5×4` (Gen 1–2) Box grid.
  - Supports **Swap / Move**, **Clone to empty Box slot**, and **Delete** (protecting the last remaining Party member).
- **Full Gen 1–7 Pokémon Editor:**
  - Edits a safe clone in `Main`, `Stats` (IVs/EVs in Gen 3–7; DVs/Stat EXP in Gen 1–2), `PID+IV`, `Moves`, `Met/OT` (including Handling Trainer / Current Handler for Gen 6–7 and 6-digit TID / 4-digit SID / 9 languages for Gen 7), and `Legal` tabs until **Apply** is pressed.
  - Automatically adapts visible fields to the Pokémon's generation.
- **Live `PID + IV` Generator:**
  - **Gen 3–4:** `Method 1`, `Method 2`, and `Method 4` LCRNG generation (with automatic encounter method suggestion), `Keep Nature / Gender / Ability / Exact IVs`, Shiny mode (`Avoid` / `Any` / `Force`), optional per-stat / total IV filters, live recalculated stats with deltas, Hidden Power, and legality preview.
  - **Gen 5:** independent PID generation preserving Nature/Gender/Ability/Shiny without changing IVs.
  - **Gen 6–7** — For native Pokémon, press X in Party / Box to roll a PID and either keep IVs or set minimums per stat and overall. The generator preserves the encryption constant, checks shiny restrictions and accepts only PKHeX-valid results matching the original encounter. It stops after 128 attempts. Transfers, event gifts and unknown encounters are excluded. Use Undo before Apply to revert a roll.
  - **Gen 1–2:** fast DV presets (`Normal`, `Shiny Gen 2`, `Max DVs`).
  - Includes a **15-roll Undo stack** (`Undo`) so great rolls are never lost.
- **Save-Wide Legality Report & Auto-Legalize:**
  - Scans Party and all Boxes in the background with progress/cancellation and clickable `Legal` / `Fishy` / `Illegal` filters.
  - Gen 1–5 only — provides one-tap Quick Fixes (`Moves`, `Ball`, `Met Location`, `Ribbons`), individual and batch **Auto-Legalize** (`preserve-details` surgical/encounter repair with `rebuild` fallback), and a field-by-field `Diff` summary dialog.
- **Trainer Info, Gym Badges & Alola Stamps (`Trainer` tab):**
  - Edit OT Name, Gender, TID, SID (including 6-digit TID / 4-digit SID in Gen 7 and read-only TSV), Rival Name, Money, Coins, Battle Frontier / Subway / Maison / Tree BP, Pokéathlon Points, and Playtime (`HH:MM:SS` + Reset), with optional automatic sync of OT/TID/SID/Gender to owned Pokémon.
  - Toggle 8-badge (Kanto, Hoenn RSE/ORAS, Sinnoh, Unova BW/B2W2, Kalos), 16-badge (Johto + Kanto in GSC/HGSS), and 15 Alola Passport Stamp (SM/USUM) layouts.
- **Bag / Items Editor (`Bag` tab):**
  - Browse every pouch across Gen 1–7 (including Gen 7 Z-Crystals) with pixel-art item sprites (offline fallback for newer items), fast `-10/-1/+1/+10` & exact numeric quantity edits, searchable Add Item picker, sorting (`Name` / `Count` / `Index`), and safeguards for Key Items and single-count pouches (TMs/HMs, Z-Crystals).
- **Local Pokémon Bank (`Bank` tab — SQLite):**
  - Persistent offline SQLite database (`/storage/emulated/0/PokeSaveManager/bank.db`) with WAL mode, SHA-256 duplicate detection, custom Box tags, generation (Gen 1–7)/shiny/text filtering, direct Deposit/Move from `Party / Box`, cross-generation withdrawal previews (`Gen 1 ↔ 2`, `Gen 3 → 4 → 5 → 6 → 7`), and JSON backup export/import. `Copy to Box` keeps the Bank entry. `Move and Save` removes it only after a local destination is saved.
- **Local Trade Between 2 Saves (`Trade` tab):**
  - Side-by-side dual-save trading (`Save A ↔ Save B`) supporting same-generation swaps/moves with **optional Trade Evolutions** (including held-item evolutions, Gen 5 Karrablast ↔ Shelmet, and Gen 6–7 trade evolutions preserving forms like Pumpkaboo and Alolan Graveler, respecting Everstone), cross-generation conversion (`Gen 1 ↔ 2`, `Gen 3 → 4 → 5 → 6 → 7`) with held-item bag return, title compatibility checks (`ORAS → XY`, `USUM → SM`), and a legality preview.
  - Trade requires two distinct local save files. `Save Both` prepares both backups and temporary files, then records the operation so an interrupted replacement can be recovered. Export a local copy before trading from a SAF document.

- **Tools Hub, Pokédex & Advanced Search:**
  - The eighth tab hosts generation-aware Pokédex editing across **Gen 1–7** (`Zukan4`–`Zukan7` with Seen/Caught, forms, gender/shiny flags, and 6/7/9 languages) and combined search across Party, Boxes, and Bank (**Gen 1–7**, species 1–807, moves 1–728, abilities 1–233). Search results can open the matching Pokémon in the editor (respecting protected 3DS Box slots).
- **Encounter Database & Mystery Gift:**
  - Browse **Gen 1–7** encounters and built-in events (`MGDB_G4`–`MGDB_G7`, plus Gen 1–3 gifts). Generate a Pokémon, inspect legality, then place it in a free Box or Party slot or store it in the Bank.
  - Inspect and edit supported Wonder Card slots (Gen 3 WC3, Gen 4 PCD/PGT, Gen 5 PGF, Gen 6 24× WC6, Gen 7 48× WC7). Import `.wc3`, `.pcd`, `.pgt`, `.pgf`, `.wc6`/`.wc6full`, or `.wc7`/`.wc7full` through SAF. Gen 3 card data alone may require a matching event script to work in the game.
- **Batch Editor:**
  - Use presets, typed rules, and shared search filters across **Gen 1–7** (legality-repair operations remain Gen 1–5 only, and protected 3DS Battle Team Box slots are skipped automatically). Review the dry-run diff before applying. Apply creates a safety backup and stages the edited save in memory until you save it.
  - Advanced PKHeX scripts are available when the runtime reflection check passes (`PK1`–`PK7`).
- **Generation Utilities:**
  - RTC fields and reset options for GSC and RSE, Feebas spot and seed tools for RSE and DPPt, and record editing for Gen 3–5.

## RGDS Controls (Gamepad & Touch)

Use touch or the RGDS physical controls (`gammapad`). Text entry and the Android document picker may use the system keyboard. X and Y below refer to the labels on the RGDS.

| Input | Main Screen | Pokémon Editor | Dialogs |
|---|---|---|---|
| **D-Pad** | Navigate lists, slots, and buttons | Navigate fields and tabs | Move selection |
| **A** | Open save / Edit selected slot (`Party / Box`) / Activate focused view | Activate focused field or button | Confirm / Select item |
| **B / Back** | Cancel the active operation, return from a tool to the hub, or show the exit prompt | Cancel active `PID+IV` search or `Auto-Legalize` / Close prompt | Dismiss dialog |
| **X** | Open `PID+IV` for Gen 1–7 | Roll `PID+IV` / Cancel search (on `PID+IV` tab) | — |
| **Y** | Start / Confirm / Cancel `Move/Swap` | — | — |
| **L1 / R1** | Change boxes, pouches, or tool modes where supported, or switch tabs from Saves, Trainer, Legal, and the Tools hub | Previous / Next Editor sub-tab | — |
| **L2 / R2 / Select** | Previous (`L2`) / Next (`R2`, `Select`) main tab | — | — |
| **Start** | Save changes or export a SAF copy. In Trade, run Save Both | Apply changes and return | — |

## Default Directories on RGDS

| Purpose | Path on RGDS | Notes |
|---|---|---|
| **GBA (RetroArch / gpSP)** | `/storage/emulated/0/ROMs/gba/` | Scans `.srm` / `.sav` (ignores `.state.auto`) |
| **NDS (DraStic Nano)** | `/storage/emulated/0/drastic-nano/saves/` | Confirmed on GammaOS Core 1.5.2 with Pokémon Platinum. Save states in `savestates/` are excluded. |
| **NDS (legacy DraStic)** | `/storage/emulated/0/Drastic/saves/` | Scans `.sav` / `.dsv` (**excludes** `/storage/emulated/0/Drastic/backup/`) |
| **GB / GBC / NDS / RetroArch** | `/storage/emulated/0/ROMs/gb/`, `/storage/emulated/0/ROMs/gbc/`, `/storage/emulated/0/ROMs/nds/`, `/storage/emulated/0/RetroArch/saves/` | Scanned as additional save roots (`RetroArch/saves` recursively) |
| **App Backups** | `/storage/emulated/0/PokeSaveManager/backups/` | Timestamped `.bak` backups and Bank JSON exports |
| **QA saves** | A dedicated test folder | Use copies when testing edits, restore, SAF, or Trade |
| **Pokémon Bank DB** | `/storage/emulated/0/PokeSaveManager/bank.db` | Offline SQLite database storing banked Gen 1–7 Pokémon |

The **Saves** list shows **Play time** and, when available, the local file modification time (`dd/MM/yyyy HH:mm`). This time includes edits and restores made by the manager. The most recently modified files appear first. Files without a reliable time appear last.

### Direct reads on GammaOS

Close the emulator after saving in-game. In **Saves**, use **Refresh** and select the file to reload it. Refreshing the list leaves any open editing session intact.

The arm64 app requests `O_DIRECT` and compares two independent reads for these local paths on internal storage.

- DraStic Nano files in `drastic-nano/saves`.
- RetroArch Nano files directly in `ROMs/gb`, `ROMs/gbc`, `ROMs/gba`, and recursively under `RetroArch/saves`.
- Azahar Nano files named `main` in the verified title layout below.

For these Nano files the app opens a read-only MediaStore descriptor to obtain the modification time. If a recognized save has a missing or pending entry, the app asks Android to index that file once and checks again. The app ignores the cached database date and only displays a stable timestamp if the descriptor points outside the emulated mount and the bytes match the direct read. A missing timestamp never blocks editing.

If direct reads fail or disagree, the app skips the file and blocks replacement. Backup and conflict checks use the same reader. SAF documents still use the Android content resolver and export to a new copy. The app requires no root access.

On GammaOS Core 1.5.2, two consecutive scans displayed modification times for Emerald, Platinum and Omega Ruby.

A separate Release diagnostic on the RG DS exercised the same Core and direct reader with isolated Emerald, Platinum, X and Moon fixtures. All four saves reopened with valid checksums after editing and restoration. All eight backups matched byte for byte. The Core blocked all four conflicting writes and kept the unsaved edits in memory. Testing the save and restore dialogs and loading edited copies in the emulators remain separate checks. See the [device validation report](docs/nano-save-cache.md#gravação-restauração-e-conflitos-no-aparelho).

### Azahar Nano storage and basic editing

The [Azahar Nano guide](https://wiki.gammaos.net/azahar-nano) places game data under `azahar-nano` on internal storage by default. **Settings → Game Settings → Azahar Data Folder** moves the data with the folder. Saves follow the title ID. The following pattern was observed on an RG DS running Core 1.5.2.

```text
/storage/emulated/0/azahar-nano/sdmc/Nintendo 3DS/*/*/title/00040000/*/data/00000001/main
```

Close the emulator after saving in-game. Open **Saves → Refresh** and select a **3DS** row with A or touch. If you moved the data folder, use **Open file...** to select the individual `main` file or an isolated copy. Discovery skips unrecognized formats and invalid checksums.

**Test on an isolated copy first.** Local round-trip tests cover all eight games, with synthetic data and X/Moon fixtures. Loading an edited copy in Azahar Nano on the RG DS still needs verification.

- **A** opens the selected Pokémon. **X** goes directly to Stats. Use **L1/R1** to change boxes or cycle through Main, Stats and Moves. **Y** moves or swaps slots. Protected Box slots cannot be overwritten.
- **Apply** updates the session in memory. **Cancel** discards the editor clone. Start in the editor applies the edit. Start on the main screen saves pending changes.
- **Open file...** uses Android's document picker. Saving exports a new, byte-verified copy. Keep the original and load the copy separately for testing.
- **Direct save** replaces the discovered file after confirmation. Close Azahar first. The app checks the original hash, creates and verifies a backup with path metadata, then reopens the staged file before replacement. Reopen the save if another app changed it.
- **Backups** identifies the game and date. Restoring a 3DS backup requires its recorded original path, format, version and hash. Never match saves by the name `main` alone. Restore with the emulator closed and restart the game from its in-game save. Loading an old save state can undo edits.

## Linux development

Use Bash, Python 3.9+, .NET SDK 11 with the Android workload, JDK 21, Android SDK platform 37.0, Build Tools (tested with 36.0.0) and platform-tools. Set `JAVA_HOME` to the JDK and `ANDROID_HOME` to the SDK (default `~/Android/Sdk`). Put `adb` on PATH. No PowerShell or connected console is required for local builds.

```bash
dotnet workload list
# If android is missing, run dotnet workload install android
./scripts/test.sh
./scripts/build.sh
./scripts/build.sh Debug  # optional
```

The tests cover the Core and simulated ADB checks. The build signs the APK and verifies its signature, package and ARM64 ABI. The Release output is `src/PokeSaveManager.Android/bin/Release/net11.0-android/android-arm64/com.rgds.pokesavemanager-Signed.apk`. The manifest keeps min SDK 29 and target SDK 34 for this cycle. Compiling against API 37 can report XA4211 and XA1006.

## RG DS deployment

Connect one authorized RG DS over USB or append `--serial SERIAL` to select it. Run each operation separately.

| Command | Effect |
|---|---|
| `./scripts/deploy.sh status` | Read-only preflight. Checks RG DS, Core 1.5.2, displays 0 and 2, package, storage mode, Nano and upper-window focus. This is also the default action. |
| `./scripts/deploy.sh install` | Run tests, build Release, verify the APK and prompt before installing. An update stops the app. Save work first. |
| `./scripts/deploy.sh grant` | Separately prompt for all-files access for direct discovery and writes. Skip this for document-picker testing. |

Before a change, the helper saves filtered state in a private `pokesave-rgds-*` directory under your home folder. It checks again before applying and reads back afterward. For an update it saves the installed single APK and checks the signing certificate. Keep the same signing key across hosts. A prior APK is not a data backup and Android may reject downgrades. Removing a fresh install deletes private app data. For a permission rollback, restore the recorded app-op mode after checking current state.

Open the app through **Nano → Game → Applications**. Check **Run on Primary Screen** in its options if needed. Run status again and confirm the app is visible on the upper panel and receives input. The helper never changes Nano properties. Check touch, D-Pad focus in lists and dialogs, X for PID, Y for swap, L2/R2 single-step navigation, and returning from the keyboard or Control Center. Use only test copies.

Windows users can run `powershell -ExecutionPolicy Bypass -File .\scripts\deploy.ps1 -Action status` with Python 3 on PATH as `python` and `ANDROID_HOME` set. Use `-Action install` or `-Action grant` separately. The old automatic handoff has been removed.

### Offline sprites

The APK includes all 807 base species through Zeraora. Party, Box and editor views resolve artwork from species, form, game context and gender. This includes Mega Evolutions, Alolan forms, Primal Reversion, Vivillon patterns and Necrozma forms. Artwork follows the stored form. Holding a Mega Stone does not change the displayed form.

Totem size variants use the matching normal or regional artwork. Scatterbug, Spewpa, Mothim, Rockruff and Mimikyu share their base artwork across forms. Missing species still use the unknown sprite. The tests check every form reported by the four 3DS game families against the packaged asset directory.

Gen 6–7 artwork comes from [PKMDS-Blazor](https://github.com/codemonkey85/PKMDS-Blazor/tree/47e6bd6e6c0f4c2b4d107f339ee0f6a7c2ab472d/Pkmds.Rcl/wwwroot/sprites/a). The six ORAS Cosplay Pikachu images come from [PKHeX Big Pokémon Sprites](https://github.com/kwsch/PKHeX/tree/393742353e7f679f5be8838b30acfd362e05bf98/PKHeX.Drawing.PokeSprite/Resources/img/Big%20Pokemon%20Sprites), renamed from b_25-1c through b_25-6c to the a_ prefix. Keep the c suffix to distinguish Alola caps.

To preview a refresh from an authorized sprite directory, run `python3 scripts/sync-sprites.py /path/to/sprites`. Add `--apply` to copy matching PNGs without deleting existing files. Use `--target DIR` to stage elsewhere.

## Project Structure

- [`src/PokeSaveManager.Core/`](src/PokeSaveManager.Core/) — Pure `.NET 11` library (testable on Linux and Windows):
  - `Saves/` — `SaveFileLoader`, `SaveDiscoveryService`, `SaveBackupService`, `SaveSession`.
  - `Editing/` — `PokemonSlotRef`, `PokemonEditorModel`, `ClassicPidIvGenerator`, `PidIvLiveGenerator`.
  - `Legality/` — `LegalityStatus`, `LegalityUiHelper`, `LegalityReportService`, `LegalityFixService`, `LegalizationService`, `PkmDiffer`.
  - `Trainer/` — `TrainerBadgeData`, `TrainerInfoService`.
  - `Bag/` — `BagService`.
  - `Bank/` — `BankModels`, `PokemonBankService` (`Microsoft.Data.Sqlite`).
  - `Trade/` — trade planning and evolutions.
  - `Pokedex/`, `Search/`, `Encounters/`, `MysteryGift/`, `Generation/`, and `Batch/` — Tools services.
  - `Rtc/`, `Feebas/`, and `Records/` — generation utilities.
  - `Runtime/` & `Sprites/` — `PkhexRuntimeInfo`, `SpritePaths`.
- [`src/PokeSaveManager.Android/`](src/PokeSaveManager.Android/) — Native Android app (`com.rgds.pokesavemanager`):
  - `Infrastructure/` — `AppSessionHolder`, `SpriteCache`, `GamepadInputHelper`, `UiHelpers`.
  - `UI/` — `MainActivity` (8 tabs), the Tools hub and screens, the Pokémon editor, and the main save-management tabs.
  - `Assets/sprites/` & `Resources/` — Offline pixel-art sprites and `640×480` dark-theme XML layouts/drawables.
- [`tests/PokeSaveManager.Core.Tests/`](tests/PokeSaveManager.Core.Tests/) — xUnit tests covering Gen 1–7 save fixtures, backup/restore, slot operations, editor mutations, `PID+IV` generation, legality scanning, Auto-Legalize, Bank and Trade, Pokédex and Search, Encounter and Mystery Gift, Batch, RTC, Feebas, and Records.
- [`scripts/`](scripts/) — Linux build and test scripts, shared RG DS preflight and deployment, and optional sprite sync.

## Credits & Acknowledgments

- [**PKMDS-Blazor**](https://github.com/codemonkey85/PKMDS-Blazor) — Primary inspiration and reference for PokéSaveManager, including editing workflows, legality diffing and trimmer preservation patterns, offline Gen 1–5 sprite assets, and test save fixtures.
- [**PKHeX.Core**](https://github.com/kwsch/PKHeX) — Core Pokémon save file parsing, editing, and legality analysis library.

## License

Licensed under **GPLv3** ([LICENSE.md](LICENSE.md)), compatible with [`PKHeX.Core`](https://github.com/kwsch/PKHeX) and components adapted from [`PKMDS-Blazor`](https://github.com/codemonkey85/PKMDS-Blazor).
