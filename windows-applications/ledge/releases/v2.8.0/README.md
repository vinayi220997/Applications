# Ledge 2.8.0

Ledge is a dockable command bar for Windows 10 and 11. It is an original, independent app with its own name, code
and icon. It is not affiliated with WindowSill or Veler, LLC, and WindowSill was not reverse engineered.

2.8.0 turns 2.7's "Spaces" into **Profiles** and adds real **Spaces** (containers on the bar), as agreed from the two
mockups (`design/spaces-profiles-mockup.png`, `-2.png`). Everything from 2.7.0 is still in.

## Files

| File | What it is |
|---|---|
| `Ledge-Setup-2.8.0.exe` | Installer (per user, no admin rights) into `%LOCALAPPDATA%\Programs\Ledge`. **49.2 MB** |
| `Ledge-2.8.0-portable.exe` | The same app without installing (71.1 MB) |
| `SHA256SUMS.txt` | Checksums of both files |
| `EXTENSIONS.md`, `sample.tally.ledgeext` | Extension guide and sample (unchanged from 2.7) |
| `DEVELOPMENT_LOG.md` | What was changed and why |
| `test-results/` | Unit tests, the UI self-test (summary, report, screenshots) and the restart check |

Both executables are unsigned, so SmartScreen may warn on first run ("More info" › "Run anyway"). Self-contained
64-bit builds: no .NET install needed.

## Install
Run `Ledge-Setup-2.8.0.exe`. Installing over 2.6 or 2.7 keeps your settings and moves your layout into profiles
(see "Your old layout" below).

## New in 2.8.0: Profiles and Spaces (Settings › Profiles & spaces)

### Spaces: containers on the bar
- A **space** is a container that holds tools (and the date, if you put it there). The default profile has two, like
  before: **Tools** (Fill) and **Date** (Hug). Add as many as you like with **Add space**.
- Each space has **Width**: Hug (as long as its tools) or Fill (takes the free room), and **Tools position**: Left,
  Center or Right inside the space (Top/Center/Bottom on a side bar).
- The **whole panel** has a position: Left, Center or Right ("Panel position"). It matters when no space is Fill.
- Reorder spaces with the arrows, rename, delete, add or remove tools with the chips and **Add tool**.
- Right-click a tool on the bar › **Add to a space** to move it, or **Take off the bar**.
- **More (…) is always the very last button** and can't be moved into or between spaces.

### Overflow
- The bar never scrolls as a whole. Only a space with more tools than room scrolls, inside itself.
- Its indicator is a thin 2 px line with small ◀ ▶ arrows at the ends of that space (the arrows fade at the ends).
  The mouse wheel scrolls it too. The big 2.7 scrollbar that covered the date is gone.

### Profiles
- A **profile** is a whole bar layout: its own spaces and tools. E.g. "Work" with 3 spaces, "Focus" with one space
  and no date.
- The **profile space** is pinned first on the bar and is always Hug: picture (letter, icon or your image), name and
  tagline, and ▾. Click it to switch profile, make a new one or edit them. You can hide it per profile; switching
  then stays in right-click › Profiles.
- On a side bar the profile space shows only the picture and ▾; name and tagline are in the tooltip.
- **Each tool only once per profile**: on by default. Adding a tool to a space then moves it from the other space.
  Turn it off to have a tool in more than one space (it still shows once on the bar).
- New profiles start as a copy of the current one, with their own colour.

### Smart bar
- Tools you use that aren't in any space appear in the space that has the **All tools** button; if the profile has
  no All tools button, next to the profile space.

### Floating island
- All spaces are Hug on the island. It is at most **75 %** of the screen width when horizontal (90 % of the height
  when vertical); a long space scrolls inside it.

### Your old layout
- 2.6 settings: your kept tools become the Tools space, with "Center tools" carried over as its position; the date
  goes into a Date space.
- 2.7 settings: each 2.7 "space" becomes a profile with those tools; your bar sections' Left/Center/Right and
  Hug/Fill carry over.

## Tests
- **Unit tests: 1,302 passed** (bar row layout, migration from 2.6 and 2.7 settings, one tool per profile).
- **UI self-test: 127/127 passed** on Linux (Xvfb, real mouse clicks and wheel through xdotool). The new 2.8 step
  checks 48 layouts (bottom and left bar × panel Left/Center/Right × Hug/Fill for 3 spaces, tools left/centre/right,
  profile space on/off): profile space first, spaces in order without overlap, More last, Fill fills, position kept.
  It also checks a long space scrolling with its arrows, line and wheel, island limits, making and switching profiles
  through the profile menu, one tool per profile on/off, and the settings page. Smart bar and island tests pass.
- **Restart check: passed.** After a real restart the profile with 3 spaces, the centred panel, the sample extension
  in its space, Downloads off and the Wallet all came back.
- **Windows build:** compiled and published as these files, but **not run on Windows**.

## Known issues and limits
- **Not run on Windows** in this round. The bar layout code is the same on both systems, but please check spaces,
  scrolling and the profile switcher on your screen and DPI.
- Drag and drop of tools between spaces on the bar isn't there yet; use right-click › Add to a space, or the
  settings page.
- Profile pictures from files are copied into `%AppData%\Ledge\profiles`.
- Unsigned executables: SmartScreen warns on first run.
