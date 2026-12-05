# PokéSaveManager

Native **`.NET 11 for Android` (`arm64-v8a`)** Pokémon save manager and editor (**Gen 1–5**) built specifically for the **Anbernic RGDS** running **GammaOS Core 1.4.4** (`640×480` @ `160 dpi`).

Powered natively by [**`PKHeX.Core`**](https://github.com/kwsch/PKHeX) and inspired by / based on [**`PKMDS-Blazor`**](https://github.com/codemonkey85/PKMDS-Blazor), reimagined with native Android XML Views and `RecyclerView` — **zero WebView, zero WebAssembly**, full **touch + physical gamepad (`gammapad`)** support, and offline nearest-neighbor pixel-art sprites.

## Screenshots

| Saves Discovery | Party / Box Split View | Pokémon Editor |
|---|---|---|
| ![Saves Discovery](docs/screenshots/01-saves.png) | ![Party and Box Split View](docs/screenshots/02-party-box.png) | ![Pokémon Editor](docs/screenshots/03-editor-main.png) |

| Live PID + IV Generator | Save-Wide Legality Report | Pokémon Legality & Auto-Legalize |
|---|---|---|
| ![Live PID + IV Generator](docs/screenshots/04-editor-pid-iv.png) | ![Save-Wide Legality Report](docs/screenshots/05-legality-report.png) | ![Pokémon Legality and Auto-Legalize](docs/screenshots/06-editor-legality.png) |

## Features

- **RGDS Save Discovery, SAF & Automatic Backups:**
  - Automatically scans RGDS emulator save directories for valid **Gen 1–5** Pokémon saves (`.srm`, `.sav`, `.dsv`), filtering out non-Pokémon saves, zero-byte files, and Gen 6+ files.
  - Supports manual file selection via Android Storage Access Framework (SAF).
  - Direct saves use timestamped `.bak` backups in `/storage/emulated/0/PokeSaveManager/backups/` and same-directory temporary files. Saves opened with SAF export to a new, byte-verified copy. The backup browser lists and restores local backups.
- **Party / Box Split View (`640×480`):**
  - Compact `2×3` Party grid + selected Pokémon overview card (sprite, level, nature, ability, held item, live stats/IVs/EVs, and async legality badge) alongside a `6×5` (Gen 3–5) or `5×4` (Gen 1–2) Box grid.
  - Supports **Swap / Move**, **Clone to empty Box slot**, and **Delete** (protecting the last remaining Party member).
- **Full Gen 1–5 Pokémon Editor:**
  - Edits a safe clone in `Main`, `Stats` (IVs/EVs in Gen 3–5; DVs/Stat EXP in Gen 1–2), `PID+IV`, `Moves`, `Met/OT`, and `Legal` tabs until **Apply** is pressed.
  - Automatically adapts visible fields to the Pokémon's generation.
- **Live `PID + IV` Generator:**
  - **Gen 3–4:** `Method 1`, `Method 2`, and `Method 4` LCRNG generation (with automatic encounter method suggestion), `Keep Nature / Gender / Ability / Exact IVs`, Shiny mode (`Avoid` / `Any` / `Force`), optional per-stat / total IV filters, live recalculated stats with deltas, Hidden Power, and legality preview.
  - **Gen 5:** independent PID generation preserving Nature/Gender/Ability/Shiny without changing IVs.
  - **Gen 1–2:** fast DV presets (`Normal`, `Shiny Gen 2`, `Max DVs`).
  - Includes a **15-roll Undo stack** (`Undo`) so great rolls are never lost.
- **Save-Wide Legality Report & Auto-Legalize:**
  - Scans Party and all Boxes in the background with progress/cancellation and clickable `Legal` / `Fishy` / `Illegal` filters.
  - Provides one-tap Quick Fixes (`Moves`, `Ball`, `Met Location`, `Ribbons`), individual and batch **Auto-Legalize** (`preserve-details` surgical/encounter repair with `rebuild` fallback), and a field-by-field `Diff` summary dialog.
- **Trainer Info & Gym Badges (`Trainer` tab):**
  - Edit OT Name, Gender, TID, SID (with read-only TSV), Rival Name, Money, Coins, Battle Frontier / Battle Subway BP, Pokéathlon Points, and Playtime (`HH:MM:SS` + Reset), with optional automatic sync of OT/TID/SID/Gender to owned Pokémon.
  - Toggle 8-badge (Kanto, Hoenn, Sinnoh, Unova BW/B2W2) and 16-badge (Johto + Kanto in GSC/HGSS) layouts with pixel-art badge sprites.
- **Bag / Items Editor (`Bag` tab):**
  - Browse every pouch across Gen 1–5 with pixel-art item sprites, fast `-10/-1/+1/+10` & exact numeric quantity edits, searchable Add Item picker, sorting (`Name` / `Count` / `Index`), and Key Items safeguards.
- **Local Pokémon Bank (`Bank` tab — SQLite):**
  - Persistent offline SQLite database (`/storage/emulated/0/PokeSaveManager/bank.db`) with WAL mode, SHA-256 duplicate detection, custom Box tags, generation/shiny/text filtering, direct Deposit/Move from `Party / Box`, cross-generation withdrawal previews, and JSON backup export/import. `Copy to Box` keeps the Bank entry. `Move and Save` removes it only after a local destination is saved.
- **Local Trade Between 2 Saves (`Trade` tab):**
  - Side-by-side dual-save trading (`Save A ↔ Save B`) supporting same-generation swaps/moves with **optional Trade Evolutions** (including held-item evolutions and Gen 5 Karrablast ↔ Shelmet, respecting Everstone), cross-generation conversion (`Gen 1 ↔ 2`, `Gen 3 → 4 → 5`) with held-item bag return and a legality preview.
  - Trade requires two distinct local save files. `Save Both` prepares both backups and temporary files, then records the operation so an interrupted replacement can be recovered. Export a local copy before trading from a SAF document.

- **Tools Hub, Pokédex & Advanced Search:**
  - The eighth tab hosts generation-aware Pokédex editing and combined search across Party, Boxes, and Bank. Search results can open the matching Pokémon in the editor.
- **Encounter Database & Mystery Gift:**
  - Browse Gen 1–5 encounters and built-in events. Generate a Pokémon, inspect legality, then place it in a free Box or Party slot or store it in the Bank.
  - Inspect and edit supported Wonder Card slots. Import `.pcd`, `.pgt`, `.pgf`, or `.wc3` through SAF. Gen 3 card data alone may require a matching event script to work in the game.
- **Batch Editor:**
  - Use presets, typed rules, and shared search filters. Review the dry-run diff before applying. Apply creates a safety backup and stages the edited save in memory until you save it.
  - Advanced PKHeX scripts are available when the runtime reflection check passes.
- **Generation Utilities:**
  - RTC fields and reset options for GSC and RSE, Feebas spot and seed tools for RSE and DPPt, and record editing for Gen 3–5.

## RGDS Controls (Gamepad & Touch)

Use touch or the RGDS physical controls (`gammapad`). Text entry and the Android document picker may use the system keyboard. X and Y below refer to the labels on the RGDS.

| Input | Main Screen | Pokémon Editor | Dialogs |
|---|---|---|---|
| **D-Pad** | Navigate lists, slots, and buttons | Navigate fields and tabs | Move selection |
| **A** | Open save / Edit selected slot (`Party / Box`) / Activate focused view | Activate focused field or button | Confirm / Select item |
| **B / Back** | Cancel the active operation, return from a tool to the hub, or show the exit prompt | Cancel active `PID+IV` search or `Auto-Legalize` / Close prompt | Dismiss dialog |
| **X** | Open `PID+IV` tab directly for selected Pokémon | Roll `PID+IV` / Cancel search (on `PID+IV` tab) | — |
| **Y** | Start / Confirm / Cancel `Move/Swap` | — | — |
| **L1 / R1** | Change boxes, pouches, or tool modes where supported, or switch tabs from Saves, Trainer, Legal, and the Tools hub | Previous / Next Editor sub-tab | — |
| **L2 / R2 / Select** | Previous (`L2`) / Next (`R2`, `Select`) main tab | — | — |
| **Start** | Save changes or export a SAF copy. In Trade, run Save Both | Apply changes and return | — |

## Default Directories on RGDS

| Purpose | Path on RGDS | Notes |
|---|---|---|
| **GBA (RetroArch / gpSP)** | `/storage/emulated/0/ROMs/gba/` | Scans `.srm` / `.sav` (ignores `.state.auto`) |
| **NDS (DraStic-nano)** | `/storage/emulated/0/Drastic/saves/` | Scans `.sav` / `.dsv` (**excludes** `/storage/emulated/0/Drastic/backup/`) |
| **GB / GBC / NDS / RetroArch** | `/storage/emulated/0/ROMs/gb/`, `/storage/emulated/0/ROMs/gbc/`, `/storage/emulated/0/ROMs/nds/`, `/storage/emulated/0/RetroArch/saves/` | Scanned as additional save roots (`RetroArch/saves` recursively) |
| **App Backups** | `/storage/emulated/0/PokeSaveManager/backups/` | Timestamped `.bak` backups and Bank JSON exports |
| **QA saves** | A dedicated test folder | Use copies when testing edits, restore, SAF, or Trade |
| **Pokémon Bank DB** | `/storage/emulated/0/PokeSaveManager/bank.db` | Offline SQLite database storing banked Gen 1–5 Pokémon |

## Build & Deploy Prerequisites

- **Windows** with PowerShell
- **`.NET 11 SDK`** (`net11.0`) with the **`android`** workload installed (`dotnet workload install android`)
- **Android SDK** (`net11.0-android`, `android-arm64`)
- **ADB** in `PATH` with the Anbernic RGDS connected over USB

## Building, Testing & Deploying

With the RGDS connected over USB, run from the `PokeSaveManager/` directory:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\deploy.ps1
```

The deploy script automatically:
1. Runs the unit test suite (`PokeSaveManager.Core.Tests`) in `Release` configuration.
2. Compiles the trimmed `Release` APK (`net11.0-android`, `android-arm64`).
3. Installs or updates `com.rgds.pokesavemanager` via `adb install -r`.
4. Grants `MANAGE_EXTERNAL_STORAGE` via `appops`.
5. Launches `MainActivity` on the RGDS upper screen (`displayId=2`, falling back to default display if unavailable).
6. Hands off from the resident GammaOS Nano overlay when it is running, then checks that the app has focus on the target display and Nano has released input.

If Nano is still in its initial boot menu, open PokéSaveManager from **Game > Applications** and select **Run on Primary Screen** in its options.

Optional parameters:
- `-Configuration Debug` — build/deploy Debug instead of Release.
- `-Serial <device_serial>` — target a specific ADB device serial.
- `-SkipTests` — skip running `dotnet test` before building the APK.

To run the Core unit tests standalone:

```powershell
dotnet test .\tests\PokeSaveManager.Core.Tests\PokeSaveManager.Core.Tests.csproj -c Release
```

Offline Gen 1–5 pixel-art sprites are already bundled in `src/PokeSaveManager.Android/Assets/sprites/`. If you ever want to manually re-sync sprites from an external sprites directory (e.g. a local `PKMDS-Blazor` checkout), use the optional helper script (not required to build, test, or run the project):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\sync-sprites.ps1 -SourceRoot <path-to-sprites-root>
```

## Project Structure

- [`src/PokeSaveManager.Core/`](src/PokeSaveManager.Core/) — Pure `.NET 11` library (100% testable on Windows):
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
- [`tests/PokeSaveManager.Core.Tests/`](tests/PokeSaveManager.Core.Tests/) — xUnit tests covering real Gen 1–5 save fixtures, backup/restore, slot operations, editor mutations, `PID+IV` generation, legality scanning, Auto-Legalize, Bank and Trade, Pokédex and Search, Encounter and Mystery Gift, Batch, RTC, Feebas, and Records.
- [`scripts/`](scripts/) — `deploy.ps1` and `sync-sprites.ps1` (optional manual sprite sync helper).

## Credits & Acknowledgments

- [**PKMDS-Blazor**](https://github.com/codemonkey85/PKMDS-Blazor) — Primary inspiration and reference for PokéSaveManager, including editing workflows, legality diffing and trimmer preservation patterns, offline Gen 1–5 sprite assets, and test save fixtures.
- [**PKHeX.Core**](https://github.com/kwsch/PKHeX) — Core Pokémon save file parsing, editing, and legality analysis library.

## License

Licensed under **GPLv3** ([LICENSE.md](LICENSE.md)), compatible with [`PKHeX.Core`](https://github.com/kwsch/PKHeX) and components adapted from [`PKMDS-Blazor`](https://github.com/codemonkey85/PKMDS-Blazor).
