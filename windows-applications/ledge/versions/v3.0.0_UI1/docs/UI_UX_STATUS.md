# Ledge 2.9.0_UI1: UI and UX status

Where each part of the redesign stands, and what is left for a later _UI2.

| Area | Status | Notes |
|---|---|---|
| Panels stay open (root fix) | Done | Panel window; closes with ✕, the tool's bar button or Esc; optional close on outside click |
| Text clipping | Done | `HRow` row layout; grids in the alarm list and editor; scroll padding fix |
| Design tokens + 8 colour themes | Done | Light and dark for each; accent can be custom |
| Appearance page | Done | Theme, colour theme, accent, density, corners, text size, bar glass, animations |
| Fluent icons | Done | Material → Fluent map with 316 entries; unmapped icons keep the Material drawing |
| Steppers, dropdowns, segmented, tiles, pills | Done | In `UiKit.cs` / `Design.cs` |
| Micro-animations | Done | Fade and slide, eased hover and press, open-tool line, toast, alarm shake; respects the Animations switch |
| Bar indicators | Done | Open tool: accent tint and line; running tool: dot |
| Settings layout | Done | Grouped sidebar, tinted icon tiles, Appearance and Bar & panels split |
| Screen text, Screenshot, Recording | Done | Tiles and "… again" buttons |
| Currency | Done | |
| Reminders and Alarms | Done | Tabs, cards, expandable editor |
| Extensions page | Done | Filters, search, badges, inline settings |
| Wallet and Secure Notes | Done | Lock screen, list cards, empty states |
| Profiles & spaces | Done | Live bar preview, segmented choices, chips |
| Launcher "can't open" window | Done | Reasons, Find it again, Store/web search, launch settings, remove, warning badges |
| Keyboard | Done | Tab cycles in panels, arrow keys on choices, Esc |
| Text size everywhere | Mostly | Panels and Settings follow it; the bar itself and capture overlays keep fixed sizes so they line up with the bar height |
| Drag and drop of tools between spaces | Not started | Still Add tool / ✕ chips (same as 2.8) |
| Backup and security-question forms as step-by-step cards | Not started | They use the new controls and colours, but are still one long form |
| Windows check | Not done | Built and tested on Linux (xvfb). Mica, Acrylic and real Windows pickers need a check on your PC |

## Tests

- Unit tests: 1,326 passed (8 new for the Launcher checks).
- Linux self-test: see `test-results/linux-selftest/summary.txt` in the build folder. New steps:
  - "UI1 keyboard"
  - "UI1 launcher: a missing app…"
- Screenshots of every panel and page, light and dark, are in `test-results/linux-selftest/`.
