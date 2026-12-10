# Ledge 2.8.1

Bug-fix release on top of 2.8.0 (Profiles and Spaces). Everything in the 2.8.0 README still applies.

## Fix
- **A Hug space scrolled when its content got wider**, e.g. the Date space after turning on "Show seconds", even with
  plenty of free room on the bar. The space kept the size it had before the clock grew. Now a space that needs more
  room tells the bar to lay out again, so a Hug space always grows to fit; only a space that truly has no room left
  scrolls.

## Files
| File | What it is |
|---|---|
| `Ledge-Setup-2.8.1.exe` | Installer (per user). Installing over 2.8.0 keeps everything. |
| `Ledge-2.8.1-portable.exe` | Same app without installing |
| `SHA256SUMS.txt` | Checksums |
| `test-results/` | Unit tests, UI self-test, restart check |

## Tests
- Unit tests: 1,302 passed. UI self-test: 128/128 passed on Linux, restart check passed.
- New test "2.8.1 hug space grows with the clock": seconds on, docked bar and island, 4 s of ticking: the Date space
  never scrolls. It failed on 2.8.0's code and passes now.
- Not run on Windows.
