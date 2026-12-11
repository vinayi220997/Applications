# Ledge 2.8.0 development log

Request (2026-12-06 16:44 IST): "space" means a container on the bar (2.6 had the toolbar space and the date + More
space). Users add spaces, each Hug or Fill. 2.7's "Spaces" (sets of tools) become **Profiles**, each with its own
spaces; the first space is the **profile space**. Mockups were sent first and confirmed ("Confirm", 17:01; answers
17:47 and 17:53 IST).

Decisions from the answers:
1. Profile space pinned first; other spaces can be reordered.
2. Each space: Hug/Fill + Left/Center/Right for its tools. Whole panel: Left/Center/Right.
3. The bar never scrolls; only an overflowing space scrolls inside, with a thin line + small arrows at its ends.
4. One tool per profile: a setting, on by default.
5. More (…) fixed at the very end.
6. Used tools go to the space with All tools, else the profile space.
7. Side bar: old look, profile picture + ▾ only, name on hover. Island: all Hug, max 75 % width / 90 % height.

## Changes
- **Model (`Ledge.Core/Settings.cs`)**: `BarProfile` (name, tagline, picture letter/icon/image, colour, show profile
  space, spaces) and `BarSpaceDef` (name, width, align, items; `alltools` marks the All tools button). Settings:
  `Profiles`, `ActiveProfile`, `PanelPosition`, `OneToolPerProfile`. `MigrateToProfiles()` converts 2.6 pinned tools
  and Center tools, and 2.7 spaces and sections; `NormalizeProfiles()` removes unknown/duplicate tools.
- **Layout (`BarRowMath`, `BarRowPanel`)**: one row = [profile space, spaces…, More]. Pinned ends keep their size,
  Fill spaces share the free room, short spaces stay whole when space runs out and long ones share the rest; with no
  Fill the row is placed by the panel position. Replaces 2.7's two-section panel.
- **`SpaceScroller`**: each space scrolls inside itself; hidden scrollbars, 2 px track + accent thumb, ◀ ▶ arrows that
  fade at the ends (no grey disabled box), wheel scrolls sideways on a horizontal bar.
- **Bar (`BarWindow.cs`, `BarWindow.Profiles.cs`)**: builds spaces from the active profile; profile space with menu
  (switch, New profile…, Edit profiles and spaces…); tool menu "Add to a space"; smart bar host chosen as above.
- **Island**: all Hug, max width 75 % (was 90 %).
- **Settings**: new page "Profiles & spaces" (panel position, one tool per profile, profile picker, new/delete,
  name, tagline, picture, colour, show profile space, per-space name/width/position/order/tools). Personalization
  links to it. "What's new" updated.
- Extensions: uninstalling removes the tool from every profile; "Add to bar" puts it in the main space.

## Bugs found on the way
- Self-test: a leftover line used an API that doesn't exist (`PopupRoot.LastOpened`); replaced with a real check that
  the profile menu opens and lists the profiles.
- Older smart bar tests read the 2.6 pinned list; they now use the profile ("kept" = in a space of the current profile).
- Disabled scroll arrows showed a grey box on the island; styled to just fade.

## Tests
See README › Tests.
