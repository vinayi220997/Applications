# Ledge 2.9.0_UI1: UI and UX changelog

2.9.0_UI1 changes only the look and the way Ledge feels to use. The features and data are the same as 2.9.0: your settings, groups, extensions, wallet and notes carry over as they are.

## Bugs fixed at the root

- **Panels closed on their own.** Tool panels were pop-ups that closed when anything else got focus, including file pickers, dialogs, Ledge's own windows and a bar rebuild. Panels are now their own small windows (`ToolPanel`). They stay open until you click ✕, click their tool on the bar again, or press Esc. If you prefer the old behaviour, turn on **Settings › Appearance › Close panels when clicking outside** (off by default).
- **Text ran past the edge or under buttons** in the wallet, notes, alarms and other rows. Horizontal rows used to give text unlimited width, so it never wrapped. A new row layout (`HRow`) measures buttons and icons first, then shares the width that's left among the text. The alarm list and the alarm editor use grids.
- **The last line of every panel was cut off by 8 px.** The scroll area's bottom padding wasn't counted in the scroll height. The gap is now part of the content, so the last line always shows.
- **Settings' left list** had the same 8 px cut at the bottom. Fixed the same way.
- **A warning icon showed as a bell** after the icon swap. Warnings now show a proper warning icon.

## Design system

- **Tokens:** background, surface, fill (with hover and pressed), stroke, three text levels, accent (soft, and on accent), success, warning, danger and shadow. Everything follows light and dark and the chosen colour theme.
- **8 colour themes:** Windows, Midnight, Graphite, Ocean, Sunset, Rose, Forest and High contrast. Each has a light and a dark version and its own accent.
- **Appearance page** (Settings › Appearance) has:
  - App theme (Light / Dark / Windows)
  - Colour theme cards
  - Accent swatches plus a custom hex value
  - Density (Comfortable / Compact)
  - Corners (Square / Rounded / Round)
  - Text size (90–125 %)
  - Bar glass (Mica / Acrylic / Solid)
  - Animations on or off
  - Close panels when clicking outside
- **Text size** now applies across panels and Settings. Fixed font sizes go through one scale (`Ty`).
- **Fluent icons** everywhere. Each Material icon is mapped to its Fluent System icon, so extensions get the new icons without any change. A selected or active state uses the filled version.
- **Controls:**
  - filled, borderless controls instead of boxes everywhere
  - **− value +** steppers instead of ▲▼ number boxes
  - rounded dropdowns with a tinted selection
  - segmented choices (Hug / Fill, Left / Centre / Right, tabs)
  - tiles for capture and read modes
  - pills for quick values
  - expandable sections
  - soft badges
  - calm empty states with an icon, a title and a hint
- **Micro-animations (calm, no jumps):**
  - panels fade and slide in
  - buttons ease on hover and press slightly
  - the open tool shows an accent line under it
  - toasts slide in
  - new sections fade in
  - the alarm gently shakes instead of vibrating
  - all of it is off when Animations is off

## Layout

- **Bar:**
  - the tool whose panel is open gets an accent tint and a short accent line
  - a running tool gets a small dot
  - the floating island has softer corners and a shadow
  - the bar glass uses the colour theme
- **Settings:**
  - the sidebar is grouped (LEDGE, DATA & PRIVACY, TOOLS)
  - each card icon sits in a tinted tile
  - search highlights the matching card
  - "Personalization" is now **Bar & panels**, and the theme and colour options moved to **Appearance**
- **Maximum view** uses the colour theme's background.

## Tools

- **Screen text:**
  - 8 tiles (Area, Window, Screen, Free draw, and more); one click reads
  - **Read … again** repeats the last mode
  - language in a row
  - history as cards
- **Screenshot:**
  - 6 capture tiles and **Capture … again**
  - delay as pills
  - a rounded thumbnail gallery with an empty state
- **Recording:**
  - 4 mode tiles
  - microphone, device audio and pointer switches in one group
  - recordings as cards
- **Currency:**
  - big amount field and From / To groups with a round swap button
  - a large result with **Copy result**
  - refresh, favourites as pills, history cards
- **Reminders and Alarms:**
  - Reminders / Alarms tabs
  - a stepper and pills for quick times
  - running reminders as cards
  - alarm cards with a big time, the schedule, and edit, delete and on/off
  - the alarm editor is split into expandable sections; When, Sound and Try it are open, the rest is folded
- **Extensions:**
  - filters (All / On / Off / Third-party) and search
  - each card shows the icon, the version, the kind (Pre-installed / Optional / Third-party) and any problem
  - folder, uninstall and on/off buttons, with inline Settings
- **Password Wallet and Secure Notes:**
  - a clean lock screen with an icon tile and a full-width Unlock button
  - search with an icon beside the folder dropdown
  - entries as cards with a letter avatar and quick actions
  - strength meter colours from the theme
  - empty states
- **Profiles & spaces:**
  - a **live preview of the bar** at the top that changes as you edit
  - Panel position, space width (Hug / Fill) and tool position (Left / Centre / Right) as segmented choices; tool position only applies to a Fill space
  - tools as chips with a tinted **Add tool**
- **Launcher: Ledge's own "can't open" window (new).** It opens when a group item (an app, file or folder) is missing, was uninstalled, or Windows can't open it. It shows:
  - what's missing and the exact path Ledge looked for
  - the **likely reason**:
    - uninstalled or updated
    - moved, renamed or deleted
    - the folder it was in is gone
    - the drive isn't connected
    - the shortcut was removed
    - what Windows said
  - anything similar found in the same folder, with **Use this**
  - **Find it again** (pick where it is now; it keeps its place in the group)
  - **Search for the app** (Microsoft Store or the web, to install it again), or **Search this PC** for files and folders
  - **Change launch settings** (path, start options, name)
  - **Remove from group**
  - **Try again**
  - Missing items get a small amber **!** badge on the bar, in the group list and in the editor.

## Keyboard

- In a tool panel, Tab and Shift+Tab go round inside the panel, and Esc closes it.
- Arrow keys move a segmented choice. On tiles, arrow keys only move the focus, because a tile may act at once; press Enter or Space to choose.
- Esc closes the Launcher's "can't open" window.

## Files

New:
- `src/Ledge.App/Ui/Design.cs` (tokens, themes, styles, icon map)
- `Ui/UiKit.cs` (components)
- `Ui/ToolPanel.cs` (panel window)
- `Ui/SettingsWindow.Appearance.cs`
- `extensions/pre-installed/launcher/src/MissingItemWindow.cs`
- `tests/Ledge.Tests/LaunchHealthTests.cs`

Nothing was deleted or renamed. The old `LedgeFlyout` pop-up class inside `BarWindow.cs` was replaced by `ToolPanel`.
