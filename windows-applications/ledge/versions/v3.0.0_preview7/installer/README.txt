Ledge - a dockable command bar for Windows 10 and 11
=====================================================

After install, Ledge sits on the bottom edge of your screen.

  * Click the Ledge logo (left end of the bar) for Settings: dock edge, screen, size, which tools show.
  * Ctrl+Alt+Space shows or hides the bar (change it in Settings).
  * Right-click the bar for quick docking and Exit. Ledge also has a tray icon.
  * Drag images onto the bar to resize, convert, compress or combine them into a PDF.

Tools are extensions (since 2.9.0). The normal installer brings Clipboard, Launcher, Screen text,
Screenshot, Media, Calendar, Reminders and Focus timer; the "full" installer brings every extension.
Add more in Settings > Extensions > Install from file (.ledgeext or .zip). Packages that came with Ledge
are in the "extensions" folder next to Ledge.exe.

Your data (settings, clipboard history, launcher groups, reminders) is kept in %APPDATA%\Ledge.
The log file is %APPDATA%\Ledge\ledge.log.

Self-test: run  "%LOCALAPPDATA%\Programs\Ledge\Ledge.exe" --selftest "%TEMP%\ledge-selftest"
It opens every panel, docks the bar on each edge, checks clipboard, hotkey, performance counters and
media, then writes summary.txt, report.json and screenshots to that folder and exits. It uses its own
data folder and does not touch your history or settings.

Windows SmartScreen may warn that the installer is from an unknown publisher because it is not code-signed.
Choose "More info" then "Run anyway" if you trust this build.
