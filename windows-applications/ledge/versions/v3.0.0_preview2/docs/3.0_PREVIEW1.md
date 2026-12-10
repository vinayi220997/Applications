# Ledge 3.0.0 preview 1

Based on 2.9.0_UI1. Codes refer to the 3.0 audit (approved 2026-12-10).

## Fixed
- **B1 / P1** Pin now means "this tool is in a space of the current profile". Pinning from a panel or the right-click menu puts it in the main space; unpinning sends it back to All tools. The old 2.7 pin list is no longer used.
- **B2** Pinned and not-pinned look different (filled pin vs outline pin).
- **B3 / P2** Tools can be dragged to any place in a space, or to another space, in Settings › Profiles & spaces. Right-click a tool there for Move to the start / left / right / end / to another space. Saved per profile and kept after restart.
- **B4** Side panel "Reserve space for the side panel": the strip is reserved once per screen, side and width instead of on every placement, and Ledge re-registers cleanly if Windows pushes it inward. Space left reserved by a Ledge that crashed or was killed is released at the next start. Every reservation is written to the log.
- **B5** Small and Medium bars no longer grow down over the taskbar: Windows' minimum window height (about 36–39 px) is lifted for the bar, and the profile space shows its tagline only on the Large bar.
- **B6** Bar build and profile switch times are logged (with the slow tools named).
- **B7 / F2** "Remove picture" next to "Change picture": back to the letter, and Ledge's copy of the picture is deleted.
- **B8 / P3** One on/off switch per tool: the extension switch. Turning a tool off from the bar turns its extension off. Copy Deck's own switch is gone (its state moved to the extension once, on first start).
- **B9 / P6** A tool's settings page shows only while that tool is installed and on. The gear on an uninstalled tool opens a short note with "Open Extensions".
- **B10 / P10** Home counts pinned tools correctly; old page names fixed.

## Moved (no feature removed)
- **P4** Manage tools on the Bar page is gone; Profiles & spaces does all of it.
- **P5** "Show the all-tools button" switch removed: All tools is an item in a space (add or remove it there). A hidden button becomes "not in any space" once.
- **P7** Copied items on the bar → Clipboard history page. **P8** Bar corner style → Appearance. **P9** "Actions for selected text" only on the Selected text page; every shortcut listed on the new Keyboard shortcuts page.

## New
- **F1** Refresh (↻ next to the profile list, and in the profile menu on the bar): saves, restarts any tool that failed, rebuilds the bar. Spins while it runs; a second press is ignored.
- **F3** Each space can be hidden from the bar without deleting it, and spaces can be dragged up and down (grip at the left of each space).
- **F4** Hold Alt and drag a tool on the bar to move it (saved per profile).
- **I1** Keyboard shortcuts page with clash warnings. **I2** Find a setting also finds extensions and words on their settings pages. **I3** Safe mode after two failed starts in a row. **I4** Optional extensions start after the bar is on screen. **I5** About › Copy diagnostics. **I6** settings-before-3.0.json is saved before anything is converted.
- Tools whose extension is off keep their place in their space (shown as "(off)" in Settings).
- Renames T1–T6: Pinned; "Bar & panels" → Bar; "Maximum view" → Side panel; "Reserve Screen Window" → Reserve space for the side panel; "in front" → Recently used; All tools.

## Not done yet (next previews)
A1–A7 architecture (tools on the SDK, settings ownership), merges M1–M9, browser W1–W17, widgets (mockups first).
B4 and B5 still need a check on Windows (Remote Control test approved).
