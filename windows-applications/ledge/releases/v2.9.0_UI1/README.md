# Ledge 2.9.0_UI1: UI and UX redesign

The same features and data as 2.9.0, with a new look and feel. Install it over 2.9.0; your settings, groups, extensions, wallet and notes are kept.

## Files
| File | What it is |
|---|---|
| `Ledge-Setup-2.9.0_UI1.exe` | Normal installer: Ledge + the 8 pre-installed extensions |
| `Ledge-Setup-2.9.0_UI1-full.exe` | Full installer: Ledge + every extension (30), for testing everything |
| `Ledge-2.9.0_UI1-portable.zip` / `-portable-full.zip` | Without installing: unzip and run `Ledge\Ledge.exe` (keep the `extensions` folder beside it) |
| `browser-extensions/` | Ledge Companion for Chrome and Edge (unchanged from 2.9.0, 1.1.0) |
| `UI_UX_CHANGELOG.md` | Everything that changed |
| `UI_UX_STATUS.md` | What's done and what's left |
| `EXTENSIONS.md` | Extensions guide (unchanged) |
| `SHA256SUMS.txt` | Checksums |
| `test-results/` | Unit tests, UI self-test screenshots (light and dark), restart check |

## Highlights
- **Panels stay open** until you click ✕, click their tool again, or press Esc. Settings › Appearance can make them close on an outside click.
- **Settings › Appearance:**
  - 8 colour themes, each light and dark
  - accent colour, density, corners and text size
  - bar glass and animations
- **A modern look:**
  - Fluent icons
  - no boxes everywhere
  - − value + steppers
  - rounded dropdowns, segmented choices and tiles
  - calm empty states
  - small animations
- **Every tool panel redesigned:**
  - Screen text, Screenshot, Recording
  - Currency
  - Reminders and Alarms
  - Extensions
  - Wallet and Notes
  - Profiles & spaces, with a live bar preview
- **Launcher:** a missing or uninstalled app, file or folder opens Ledge's own window instead of failing. It shows:
  - where Ledge looked and the likely reason
  - Find it again
  - Search the Microsoft Store or the web
  - Change launch settings
  - Remove from group
  - Missing items get an amber "!" badge.
- **Fixes:**
  - text cut off in rows
  - the last line of every panel cut off
  - the docked bar keeping the floating island's width after switching back

## Tests
- 1,326 unit tests pass.
- Linux UI self-test: 132 of 133 steps pass. The one failure is a test-timing issue in the new "can't open" window step: the click on "Remove from group" landed before the window was ready. The same step passes when run alone. The test is fixed in the source, but this build has the old test.
- The restart check passes (2 of 2).
- Built and tested on Linux. Mica, Acrylic and Windows pickers have not yet been run on Windows.
