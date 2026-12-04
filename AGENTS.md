# PokeSaveManager — Project Rules

## Architecture & Scope
- Native `.NET 11` Android app (`arm64-v8a`, `com.rgds.pokesavemanager`) for **Gen 1–5** Pokémon saves on the Anbernic RGDS.
- `src/PokeSaveManager.Core/` (`net11.0`): all save I/O, editing, PID+IV generation, legality, and sprite-path logic. Keep it 100% Android-free and covered by unit tests in `tests/PokeSaveManager.Core.Tests/`.
- `src/PokeSaveManager.Android/` (`net11.0-android`): native Android XML Views and `RecyclerView` — **no WebView** and no MAUI.
- Do not read sibling workspace projects unnecessarily (`../PKMDS-Blazer` is read-only reference only when explicitly needed; never read `../PokeStatsGen3`).

## Language
- All UI (`strings.xml`, XML layouts, Activities/Fragments/Dialogs/Toasts), user-facing Core messages, error/exception messages, and logs (`LogTag = "PokeSaveManager"`) must be in **English**, matching `PKHeX.Core` (`GameInfo.GetStrings("en")`).
- Runtime language switching / multi-language localization is out of scope for now.

## 640×480 UI & Controls
- Design for `640×480 @ 160 dpi` (landscape): keep labels and buttons concise so text never truncates.
- Every screen, list, and dialog must work with both **touch** and the **physical gamepad** (D-Pad, A/B/X/Y, L1/R1/L2/R2, Start). Always call `UiHelpers.AttachGamepadDialogHandlers` on new `AlertDialog`s.
- The Pokémon Editor always mutates a clone of the `PKM` until the user confirms with **Apply**.

## Trimmer (`Release`)
- `Release` builds enable `PublishTrimmed=true` (`TrimMode=partial`) with `src/PokeSaveManager.Android/PreservePkmTypes.xml`.
- Whenever adding reflection or dynamically accessed `PKM`/PKHeX types, update `PreservePkmTypes.xml` and verify a `Release` build on the device.

## Save Safety
- Never write to the user's original save files during manual or automated testing; use fixtures in `tests/PokeSaveManager.Core.Tests/TestFiles/` or copies in a test folder.
- Always preserve automatic `.bak` backups in `/storage/emulated/0/PokeSaveManager/backups/`, atomic writes (`.tmp` → size check → replace), and exclusion of `/Drastic/backup/` during save discovery.

## Build, Tests, Deploy & Screenshots
- Unit tests:
  `dotnet test tests\PokeSaveManager.Core.Tests\PokeSaveManager.Core.Tests.csproj -c Release`
- Full deploy (tests + Release APK + `adb install -r` + `MANAGE_EXTERNAL_STORAGE` + launch on `displayId 2`):
  `powershell -ExecutionPolicy Bypass -File .\scripts\deploy.ps1` (supports `-SkipTests`, `-Configuration Debug`, `-Serial`).
- Post-deploy logcat check: `adb logcat -d -s PokeSaveManager AndroidRuntime`
- Upper-screen screenshots (`displayId 2` / HWC `Display 1`): `adb shell screencap -d 1 -p /data/local/tmp/shot.png` (use `adb shell input -d 2 ...` to navigate without saving anything to disk).

## Commits
- Use simple Conventional Commit prefixes in English **without scopes** (e.g., `feat:`, `fix:`, `chore:`, `docs:`, `refactor:`, `test:`). Do not use parenthesized scopes like `chore(deps):`.
