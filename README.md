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
  - Always creates a timestamped `.bak` backup in `/storage/emulated/0/PokeSaveManager/backups/` and performs atomic writes (`.tmp` → size check → replace) before overwriting any save on disk, with an integrated backup browser and restore workflow.
- **Party / Box Split View (`640×480`):**
  - Compact `2×3` Party grid + selected Pokémon overview card (sprite, level, nature, ability, held item, live stats/IVs/EVs, and async legality badge) alongside a `6×5` (Gen 3–5) or `5×4` (Gen 1–2) Box grid.
  - Supports **Swap / Move**, **Clone to empty Box slot**, and **Delete** (protecting the last remaining Party member).
- **Full Gen 1–5 Pokémon Editor:**
  - Edits a safe clone in `Main`, `Stats` (IVs/EVs in Gen 3–5; DVs/Stat EXP in Gen 1–2), `PID+IV`, `Moves`, `Met/OT`, and `Legal` tabs until **Aplicar** is pressed.
  - Automatically adapts visible fields to the Pokémon's generation.
- **Live `PID + IV` Generator:**
  - **Gen 3–4:** `Method 1`, `Method 2`, and `Method 4` LCRNG generation (with automatic encounter method suggestion), `Keep Nature / Gender / Ability / Exact IVs`, Shiny mode (`Avoid` / `Any` / `Force`), optional per-stat / total IV filters, live recalculated stats with deltas, Hidden Power, and legality preview.
  - **Gen 5:** independent PID generation preserving Nature/Gender/Ability/Shiny without changing IVs.
  - **Gen 1–2:** fast DV presets (`Normal`, `Shiny Gen 2`, `Max DVs`).
  - Includes a **15-roll Undo stack** (`Desfazer`) so great rolls are never lost.
- **Save-Wide Legality Report & Auto-Legalize:**
  - Scans Party and all Boxes in the background with progress/cancellation and clickable `Legal` / `Fishy` / `Illegal` filters.
  - Provides one-tap Quick Fixes (`Moves`, `Ball`, `Met Location`, `Ribbons`), individual and batch **Auto-Legalize** (`preserve-details` surgical/encounter repair with `rebuild` fallback), and a field-by-field `Diff` summary dialog.

## RGDS Controls (Gamepad & Touch)

All screens work via touch or the RGDS physical controls (`gammapad`):

| Input | Main Screen (`Saves` / `Party / Box` / `Legality`) | Pokémon Editor | Dialogs |
|---|---|---|---|
| **D-Pad** | Navigate lists, slots, and buttons | Navigate fields and tabs | Move selection |
| **A** | Open save / Edit selected slot (`Party / Box`) / Activate focused view | Activate focused field or button | Confirm / Select item |
| **B / Back** | Cancel `Mover` mode / Cancel active scan or batch / Exit prompt | Cancel active `PID+IV` search or `Auto-Legalize` / Close prompt | Dismiss dialog |
| **X** | Open `PID+IV` tab directly for selected Pokémon | Roll `PID+IV` / Cancel search (on `PID+IV` tab) | — |
| **Y** | Start / Confirm / Cancel `Mover/Trocar` | — | — |
| **L1 / R1** | Previous / Next Box (`Party / Box`) or switch main tabs (other tabs) | Previous / Next Editor sub-tab | — |
| **L2 / R2 / Select** | Previous (`L2`) / Next (`R2`, `Select`) main tab | — | — |
| **Start** | Save changes to disk (when dirty) | Apply changes and return | — |

## Default Directories on RGDS

| Purpose | Path on RGDS | Notes |
|---|---|---|
| **GBA (RetroArch / gpSP)** | `/storage/emulated/0/ROMs/gba/` | Scans `.srm` / `.sav` (ignores `.state.auto`) |
| **NDS (DraStic-nano)** | `/storage/emulated/0/Drastic/saves/` | Scans `.sav` / `.dsv` (**excludes** `/storage/emulated/0/Drastic/backup/`) |
| **GB / GBC / NDS / RetroArch** | `/storage/emulated/0/ROMs/gb/`, `/storage/emulated/0/ROMs/gbc/`, `/storage/emulated/0/ROMs/nds/`, `/storage/emulated/0/RetroArch/saves/` | Scanned as additional save roots (`RetroArch/saves` recursively) |
| **App Backups** | `/storage/emulated/0/PokeSaveManager/backups/` | Timestamped `.bak` backups created automatically before writes |

## Build & Deploy Prerequisites

- **Windows** with PowerShell
- **`.NET 11 SDK`** (`net11.0`) with the **`maui-android`** workload installed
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

Optional parameters:
- `-Configuration Debug` — build/deploy Debug instead of Release.
- `-Serial <device_serial>` — target a specific ADB device serial.
- `-SkipTests` — skip running `dotnet test` before building the APK.

To run the Core unit tests standalone:

```powershell
dotnet test .\tests\PokeSaveManager.Core.Tests\PokeSaveManager.Core.Tests.csproj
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
  - `Runtime/` & `Sprites/` — `PkhexRuntimeInfo`, `SpritePaths`.
- [`src/PokeSaveManager.Android/`](src/PokeSaveManager.Android/) — Native Android app (`com.rgds.pokesavemanager`):
  - `Infrastructure/` — `AppSessionHolder`, `SpriteCache`, `GamepadInputHelper`, `UiHelpers`.
  - `UI/` — `MainActivity`, `Saves/`, `PartyBox/`, `Editor/`, and `LegalityReport/`.
  - `Assets/sprites/` & `Resources/` — Offline pixel-art sprites and `640×480` dark-theme XML layouts/drawables.
- [`tests/PokeSaveManager.Core.Tests/`](tests/PokeSaveManager.Core.Tests/) — xUnit tests covering real Gen 1–5 save fixtures, backup/restore, slot operations, editor mutations, `PID+IV` generation, legality scanning, and Auto-Legalize.
- [`scripts/`](scripts/) — `deploy.ps1` and `sync-sprites.ps1` (optional manual sprite sync helper).

## Credits & Acknowledgments

- [**PKMDS-Blazor**](https://github.com/codemonkey85/PKMDS-Blazor) — Primary inspiration and reference for PokéSaveManager, including editing workflows, legality diffing and trimmer preservation patterns, offline Gen 1–5 sprite assets, and test save fixtures.
- [**PKHeX.Core**](https://github.com/kwsch/PKHeX) — Core Pokémon save file parsing, editing, and legality analysis library.

## License

Licensed under **GPLv3** ([LICENSE.md](LICENSE.md)), compatible with [`PKHeX.Core`](https://github.com/kwsch/PKHeX) and components adapted from [`PKMDS-Blazor`](https://github.com/codemonkey85/PKMDS-Blazor).
