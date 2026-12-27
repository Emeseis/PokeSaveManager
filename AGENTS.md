# PokeSaveManager — Project Rules

## Architecture & Scope
- Native `.NET 11` Android app (`arm64-v8a`, `com.rgds.pokesavemanager`) for the Anbernic RG DS running **GammaOS Core 1.5.2**. Project scope is **Gen 1–7** through Ultra Sun/Ultra Moon. Gen 6–7 support validated SaveSession loading, Party/Box, Trainer, Bag, Bank, Trade, Pokédex, Advanced Search, Encounter Database, Mystery Gift (WC6/WC7), Batch Editor (including legality repairs, skipping protected Battle Team Box slots), save-wide legality reports, Auto-Legalize, Quick Fixes, and all six editor tabs (Main, Stats, PID+IV, Moves, Met/OT, and Legal). Legacy generation-specific utilities (RTC, Feebas, Records) remain Gen 2–5 only.
- Target mainline X/Y, Omega Ruby/Alpha Sapphire, Sun/Moon and Ultra Sun/Ultra Moon only for 3DS. Exclude demos, Let's Go and later titles. Gate capabilities by concrete save type and version. Do not enable new formats by raising the generation ceiling alone.
- For PK6 and PK7, preserve the encryption constant and require a valid PKHeX result matching the original encounter before applying a PID roll. Exclude transfers, event gifts and unknown encounters.
- Use the save's actual limits for species, moves and abilities. Require a checksum-valid mainline save, verified backup and source hash before 3DS replacement. Require original path metadata to restore a 3DS backup. SAF always exports a new copy. Add fixture tests for each new family and regression tests for existing generations.
- `src/PokeSaveManager.Core/` (`net11.0`): all save I/O, editing, PID+IV generation, legality, and sprite-path logic. Keep it 100% Android-free and covered by unit tests in `tests/PokeSaveManager.Core.Tests/`.
- `src/PokeSaveManager.Android/` (`net11.0-android`): native Android XML Views and `RecyclerView` — **no WebView** and no MAUI.
- Do not read sibling workspace projects unnecessarily (`../PKMDS-Blazer` is read-only reference only when explicitly needed; never read `../PokeStatsGen3`).

## Language
- All UI (`strings.xml`, XML layouts, Activities/Fragments/Dialogs/Toasts), user-facing Core messages, error/exception messages, and logs (`LogTag = "PokeSaveManager"`) must be in **English**, matching `PKHeX.Core` (`GameInfo.GetStrings("en")`).
- Runtime language switching / multi-language localization is out of scope for now.

## 640×480 UI & Controls
- Design for `640×480 @ 160 dpi` (landscape): keep labels and buttons concise so text never truncates.
- Every screen, list, and dialog must work with both **touch** and the **physical gamepad** (D-Pad, A/B/X/Y, L1/R1/L2/R2, Start). Always call `UiHelpers.AttachGamepadDialogHandlers` on new `AlertDialog`s.
- GammaPad on Core 1.5.2 reports printed X as ButtonX (PID+IV on Gen 1–7) and Y as ButtonY (swap). Keep digital triggers and analog fallback deduplicated. Check HAT_X/Y navigation on hardware before adding synthetic D-Pad events.
- The Pokémon Editor always mutates a clone of the `PKM` until the user confirms with **Apply**.

## Trimmer (`Release`)
- `Release` builds enable `PublishTrimmed=true` (`TrimMode=partial`) with `src/PokeSaveManager.Android/PreservePkmTypes.xml`.
- Whenever adding reflection or dynamically accessed `PKM`/PKHeX types, update `PreservePkmTypes.xml` and verify a `Release` build on the device.

## Save Safety
- Never write to the user's original save files during manual or automated testing; use fixtures in `tests/PokeSaveManager.Core.Tests/TestFiles/` or copies in a test folder.
- Always preserve automatic `.bak` backups in `/storage/emulated/0/PokeSaveManager/backups/`, atomic writes (`.tmp` → size check → replace), and exclusion of `/Drastic/backup/` during save discovery.
- Scan both `/storage/emulated/0/drastic-nano/saves/` and legacy `/storage/emulated/0/Drastic/saves/` non-recursively for NDS saves. Skip save states.
- Azahar Nano can relocate its data folder. Match extensionless `main` only under a verified title save path. Never infer backup ownership from that basename. Preserve source identity, hash and version. Use isolated copies with the emulator closed.

## Linux build and RG DS validation
- Linux is the primary development host. See README for SDK requirements. Run `./scripts/test.sh` and `./scripts/build.sh` for Release. Use `./scripts/build.sh Debug` for local troubleshooting.
- Start with `./scripts/deploy.sh status` (read-only). Recheck model, variant, firmware, displays, Nano and package state. The observed upper Android display is 2 and the lower is 0. Android focus alone cannot confirm visibility.
- Follow the RG DS workspace rules. Before each change save prior state, explain impact and reversal, and obtain explicit authorization for that operation. Recheck afterward. No standing permissions. Never persist identifiers, raw dumps, screenshots or sensitive input.
- `./scripts/deploy.sh install` and `./scripts/deploy.sh grant` are separate interactive operations. Never silently uninstall, write Nano properties, move tasks or grant storage. Open through Nano → Game → Applications. Check status, physical visibility, touch, X/Y, D-Pad, triggers, dialogs, IME and focus recovery. Do not infer app storage access from ADB.

## Commits
- Use simple Conventional Commit prefixes in English **without scopes** (e.g., `feat:`, `fix:`, `chore:`, `docs:`, `refactor:`, `test:`). Do not use parenthesized scopes like `chore(deps):`.
