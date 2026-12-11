# Ledge 3.0.0 preview 7 (in development)

> **Preview build.** 3.0 is still being developed and tested. Use 2.9.0_UI1 for everyday work; try this one if you want the newest features. Settings are converted on first start (a copy is saved as `settings-before-3.0.json`).

Preview 7 is the newest 3.0 build. It contains everything from previews 1–6 and from **3.0.0_UI1** (tool icon styles). The source of every preview is in [`../../../versions`](../../../versions) (`v3.0.0_preview1` … `v3.0.0_preview7`, `v3.0.0_UI1`).

## Files
| File | What it is |
|---|---|
| `Ledge-Setup-3.0.0_preview7.exe` | Normal installer: Ledge + 8 built-in extensions |
| `Ledge-Setup-3.0.0_preview7-full.exe` | Full installer: Ledge + all 30 extensions |
| `Ledge-3.0.0_preview7-portable-full.zip` | No install: extract, run `Ledge\Ledge.exe`, keep the `extensions` folder beside it |
| `extensions-3.0.0_preview7/` | Every extension as its own `.ledgeext` file |
| `browser-extensions-3.0.0_preview7/` | Ledge Companion 1.2.0 for Chrome and Edge |
| `test-results/` | Screenshots and self-test notes for the preview 7 changes |

The separate **Tasks** extension (1.0.0) works with the 3.0 previews: [`../../../extensions/separate/tasks`](../../../extensions/separate/tasks).

## What's new in 3.0 (previews 1–7)
**Bar, profiles and spaces**
- Pin means "in a space of the current profile"; pinned and not-pinned look different. Tools can be dragged anywhere in a space or to another space (Settings › Profiles & spaces), or moved on the bar with Alt + drag.
- **Pinned / Smart** per space: a Smart tool shows in its space only while it's in use, live or open, and stays while it shows a number on the bar.
- Spaces can be hidden without deleting them and reordered by dragging. A profile works as a workspace; a tool can be in several profiles.
- Tool **categories** with tabs, a Categories view on Settings › Home with one switch per category, and "Pin to…" any profile or space.
- Search in All tools. A Refresh button (profile menu, every tool's pop-up header, side panel) restarts failed tools and rebuilds the bar.

**Look (3.0.0_UI1)**
- Settings › Appearance › Tool icons: Normal, Colourful, 3D or Flat. Extensions can ship their own coloured, 3D and flat icons (rules in `extensions/CREATING_EXTENSIONS.md` › Tool icons).

**Extensions**
- One on/off switch per tool (the extension switch); a tool's settings page shows only while it's installed and on.
- Per-extension **Sync data** switch and a "What goes in this backup" list.
- Settings groups "LEDGE TOOLS" and "THIRD-PARTY"; Home shows a Third-party section.
- Screen recording 1.1.0: **Edit** window to trim the start/end and save a frame. Browser companion 1.2.0 (Ledge side) and Ledge Companion 1.2.0 (browser side): right-click menu, popup actions, Alt+Shift+L / Alt+Shift+R, strong-password suggestion on sign-up.

**Settings and safety**
- Keyboard shortcuts page with clash warnings; Find a setting also finds extension settings; safe mode after two failed starts; optional extensions start after the bar is shown; About › Copy diagnostics.

**Fixes found on a real Windows PC**
- Screen recording stopped right after the countdown (overflow on the first frame). Fixed and confirmed on Windows.
- Side panel moved by Windows when "Reserve space" was on. Fixed and confirmed on Windows.
- Browser downloads never reached Ledge (blocking pipe). Fixed; Chrome downloads confirmed on Windows.
- No device sound in recordings (COM support switched off). Fixed; not yet confirmed on Windows.
- Small and Medium bars grew over the taskbar; side-panel pages were cut off at the right edge; Copy Deck tab showed stale items.

## Tests
- Unit tests 1,341 pass (preview 4); the full self-test passes except one older layout step that is timing-sensitive (passes alone).
- Preview 7's new steps (All tools search, Sync data list, recording editor, side panel at 330 and 760 px, Smart tools with a number) pass on Linux.
- **Not yet checked on Windows:** recording trim and frame capture (uses Windows' media composition), recording device sound.
