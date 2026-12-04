# Ledge 2.6.0_UI1

Ledge is a dockable command bar for Windows 10 and 11. It is an **original, independent app**
with its own name, code and icon. It was written from WindowSill's *public* feature descriptions
and the behaviour of WindowSill's MIT-licensed extensions. It is not affiliated with WindowSill or
Veler, LLC, and contains none of their code, branding or art. The WindowSill app itself was **not**
decompiled: its terms (section 11) forbid reverse engineering, so REA was not run on it.

## Files

| File | What it is |
|---|---|
| `Ledge-Setup-2.6.0_UI1.exe` | Installer (per-user, no admin rights). Installs to `%LOCALAPPDATA%\Programs\Ledge`, adds Start menu entries and an uninstaller. Optional desktop shortcut and "start when I sign in". |
| `Ledge-2.6.0_UI1-portable.exe` | The same app without installing. Double-click to run. |
| `SHA256SUMS.txt` | Checksums of both files. |
| `test-results/` | Unit test results and the Linux UI self-test (summary, report, screenshots). |

Both executables are unsigned, so Windows SmartScreen will probably warn on first run ("More info" → "Run anyway").
They are self-contained 64-bit builds: no .NET install needed.

## Features

| Tool | What it does | Comparison with WindowSill's public behaviour |
|---|---|---|
| Bar | Full-width or floating (rounded, centered) style; docks to top, bottom, left or right of any screen; reserves screen space like the taskbar (Windows app bar) or floats; 4 sizes; light/dark/system theme; show/hide shortcut (default Ctrl+Alt+Space); tray icon; right-click menu; drag-and-drop | Same idea. WindowSill's exact look and sizes were not compared (not available here). |
| **Copy Deck** (new) | Collect several copies into named decks while collection is on, reorder them, and paste them all in order (details below) | Not a WindowSill feature; added at your request. |
| Clipboard history | Last items as chips right on the bar (0–8, default 3); Ctrl+Alt+V opens the panel from anywhere; text, links, colors, images, files, HTML/RTF; search; pin; delete; clear (keeps pinned); paste back into the app you were using; password-looking items masked; skips items password managers flag; panel hidden from screen capture | WindowSill uses Windows' built-in clipboard history; Ledge keeps its own (default 100 items). |
| Launcher (was App launcher) | App Groups (apps, files, folders, links and Ledge tools opened with one click, each with a bar button) and Tab Groups (up to 5 tools in one Maximum view tab) | WindowSill has app launcher groups; Tab Groups are Ledge's own. |
| Now playing | Title, artist, cover art; previous / play-pause / next on the bar; hidden when nothing plays | Same Windows media session API. |
| Teams meeting | Mute, camera, raise hand, blur, leave, reactions via Teams' official local API (pairing once); falls back to Teams shortcuts; bar controls only during a meeting | Same API. |
| Performance | CPU, memory, GPU % on the bar; 60-second graphs; open Task Manager | Same data sources. |
| Reminders | Countdown rings on the bar for each running reminder; text + minutes (default 30, 1–180, quick buttons); full-screen or popup alert with Dismiss, Snooze 5 min, open links | Same. |
| Focus timer | Pomodoro: focus / short / long break, configurable, countdown on the bar | Listed on WindowSill's site. |
| Units & currency | Length, mass, volume, area, speed, data, angle, time, temperature (C/F/K/Rankine/Delisle); 150+ currencies updated daily; type "5 km", "72 °F", "3.5 lb to kg", "€20 to INR"; copied text fills in automatically | Same rate source (fawazahmed0 exchange-api). WindowSill reacts to *selected* text; Ledge uses copied or typed text. |
| Link tools | Open (default or any installed browser), shorten (is.gd), QR code: copy, or save as PNG/JPG/WEBP/SVG | WindowSill uses its own short.io domain; Ledge uses is.gd. |
| Image tools | Resize (% or pixels, keep aspect), convert (PNG/JPEG/WEBP/BMP), compress (lossless or quality), combine into PDF; never overwrites | WindowSill uses ImageMagick and supports more formats (AVIF, HEIC, PSD, TIFF output). |
| Developer tools | JSON format (2/4/tab/minified), sort keys, JSON→YAML, XML format, Base64, escape/unescape, URL/HTML encode, hashes, GUID, Unix time | Same set, plus extras. |
| Text tools | Case changes, trim/join/sort/dedupe lines, slug, word count; optional AI actions with your own OpenAI-compatible key (encrypted with Windows DPAPI) | WindowSill also offers a paid AI plan; Ledge only uses your key. |
| Color picker | Pick any pixel on screen; HEX/RGB/HSL with copy; recent colors | Listed on WindowSill's site. |
| Browser zoom | Zoom in / reset / out buttons while Edge, Chrome, Firefox, Brave, Opera, Vivaldi or Zen is in front | Same. |
| My commands | Buttons that press a shortcut, run PowerShell, or open something; optionally only for one app | Same idea as WindowSill's custom commands. |
| Clock & calendar | Time and date on the bar (stacked on side bars), month calendar, week numbers, world clocks | Same idea. |
| **Selected text** (new) | Select text in any app: the bar shows a quick result (unit/currency conversion, color, link, JSON, word count) and action buttons; replace the selection in place (your clipboard is restored afterwards); password fields are ignored | WindowSill's headline feature. Ledge reads the selection with Windows UI Automation, so it works in apps that expose it (most). |
| **Upcoming meetings** (new) | Add Outlook or Google calendars by their private iCal address; next meeting on the bar with a countdown, alert before it starts, one-click Join for Teams, Zoom, Meet and Webex; repeating events supported | WindowSill signs in to accounts; Ledge uses the iCal address instead (no sign-in, nothing leaves your PC except fetching the feed). |
| **Find in text** (new) | Search the selection, clipboard or a dropped .txt/.docx/.pdf: exact words, regex, or similar words; highlights and counts matches | Same idea. |
| **File tools** (new) | Zip: list, extract, create. PDF: merge, split, pick pages, add or remove a password. Text files: detect and change encoding and line endings | Same idea; WindowSill's video converter is not included. |

Still not included in 1.5.0: calendar sign-in to accounts (iCal addresses instead), video conversion, inline terminal.
The exact look of WindowSill (spacing, icons, animations) could not be compared, because the original wasn't run or opened here.



## New in 2.6.0_UI1 (Windows 11 look)

A UI-only release: the app and its tools are the same as 2.6.0, so the version number stays 2.6.0 and the UI number goes up (`_UI1`). Ledge stays on Avalonia (no WinUI 3 rewrite), with the Windows 11 look added on top.

### Settings window in the Windows 11 style
- **Mica backdrop.** On Windows 11 the window uses Mica, so your desktop colour shows through softly, like the Windows Settings app. Where Mica isn't available (Windows 10, or Linux), it uses the Windows 11 plain background (#F3F3F3 light, #202020 dark).
- **Windows 11 title bar.** The content goes up into the title bar, with a **Back** button, the Ledge icon, "Settings" and the version. Windows' own minimize, maximize and close buttons stay. You can drag the empty title bar to move the window and double-click it to maximize.
- **Navigation like WinUI's NavigationView.** The selected page has a small accent-coloured bar on its left. Items have a soft highlight when you point at them, with 4 px corners and 36 px rows.
- **Find a setting.** A search box at the top of the sidebar searches every page and every setting (188 entries) by title, description and section. Results show "Page › Section". Click one, or press Enter for the first, to open the page and scroll to that setting, which is outlined in the accent colour for a moment. **Ctrl+F** or **F3** jumps to the box, **Esc** clears it, **↓** moves into the results.
- **Back.** The Back button and **Alt+←** return to the page you came from.
- **Settings cards like WinUI's SettingsCard.** Card fill, a 1 px outline, 4 px corners, 68 px minimum height, a hover tint, and grey secondary text. The content area is a lighter layer with a rounded top-left corner, as in Windows 11 apps. Page titles are 28 px.

### Accent colour
- Ledge now uses the **Windows accent colour** (Settings › Personalization › Colours in Windows) for switches, accent buttons, selections, focus outlines, the selected page marker, the bar's "in use" timer line, today in the calendar, the Maximum view tabs, launcher highlights and the image editor's markers. It changes as soon as you change it in Windows.
- **Settings › Personalization › Accent colour:** keep "Use Windows accent colour", pick one of 12 Windows colours, or choose Custom and type any #RRGGBB colour.
- The accent's lighter and darker shades are worked out the way Windows does, so text and indicators stay readable in light and dark mode.

### Theme colours
- Light and dark colours now come from the WinUI 3 colour set (card, stroke, layer, subtle fill, secondary text) as theme resources. Cards and pages switch colour instantly when the theme changes, without being rebuilt.
- Buttons, boxes and lists use the WinUI corner sizes (4 px controls, 8 px pop-ups).

### Faster long lists
- The **Earlier** list in Clipboard history is now virtualized: only the rows you can see are built. With 400 items, 10 rows are built and the panel opens in under a second. The list now shows every item kept (up to 1,000), not just the first 200, in its own scroll area.

### Version numbers
- From now on, app or feature changes raise the version number, and UI-only changes raise the UI number (2.6.0_UI1, 2.6.0_UI2...). The installer, the uninstall entry, Settings and the About page show the full version, e.g. "2.6.0_UI1". The Windows file version stays 2.6.0.0, as Windows needs numbers only.

## New in 2.6.0 (Screen recording)

### Screen recording (new tool on the bar)
- **Record area:** the screen freezes so you can drag the area, then recording starts after a 3, 2, 1 countdown. **Full screen** records the monitor the pointer is on.
- **Sound:**
  - **Microphone:** your default microphone.
  - **Device audio:** everything the PC plays, through Windows' loopback capture.
  - Each has its own switch and a volume from 0 to 200%. When both are on they are mixed together.
  - If a sound source can't be used (no microphone, or the microphone is turned off in Windows privacy settings), Ledge records without it and tells you why.
- **While recording:**
  - A small bar on top shows the time, **Pause/Resume** and **Stop**. On Windows it is left out of the video.
  - The tool on the bar shows ● 1:23 (❚❚ while paused). Its panel has the time, the state, Pause/Resume and Stop.
  - Paused time is left out of the video.
- **The file:** an MP4 with H.264 video and AAC sound, encoded by Windows' own encoder (on the graphics card where Windows can), so no FFmpeg is bundled.
  - Sizes are made even, as H.264 needs.
  - Larger areas can be scaled down to 1080p, 720p or 480p.
  - 15, 24, 30 or 60 fps, at Low, Medium or High quality.
  - The mouse pointer is drawn in if you want it.
- **When it's done:** a window with a picture from the recording, its length and size, and **Play** (your video player), **Rename**, **Save a copy…**, **Share**, **Show in folder** and **Delete** (to the Recycle Bin).
- **Recordings list** in the panel: Play, Share, Show in folder and Delete, plus Open folder (Videos\Ledge Recordings).
- **If you close Ledge while recording**, the video is finished and saved first.
- **Settings › Screen recording:** resolution, frames per second, quality, mouse pointer, microphone and its volume (with the Windows privacy status), device audio and its volume, countdown, recording indicator, showing the recording when done, folder, reset.

## New in 2.5.0 (Screenshot, Screen text, Storage & permissions)

### Screenshot (new tool on the bar)
- **Area:** the screen freezes and dims, and you drag a box (its size shows as you drag). Enter takes the whole screen and Esc cancels. **Full screen** takes every monitor.
- **Delay:** none, 3, 5 or 10 seconds, so you can open a menu first.
- **After capturing:** it's saved, copied to the clipboard and shown in a preview. Each of these can be turned off.
- **The preview** has Save (when auto-save is off), Save as… (PNG, JPEG, WEBP or BMP), Copy, Edit (opens Ledge's picture editor), Extract text, Share, Show in folder and Delete.
  - Share uses the Windows share sheet.
  - Delete moves the picture to the Recycle Bin.
- **Gallery:** your screenshots as thumbnails, newest first, with how many there are and their size, and Show more.
  - Click one to open its preview.
  - Right-click one to Open, Copy, Extract text, Share, Show in folder or Delete.
  - Open folder goes to the screenshots folder.
- **Settings › Screenshot:** delay, preview, copy, save automatically, format, quality, folder, reset.

### Screen text / OCR (new tool on the bar)
- **Read text from:** an area you select, the full screen, a picture file, a picture on the clipboard, or a picture dropped on the tool. The preview's **Extract text** reads a screenshot.
- **How it reads:** with **Windows' own OCR** (Windows.Media.Ocr), on your PC, in the languages installed in Windows. Nothing is uploaded.
- **Automatic language:** each installed language (up to 6) reads the picture, and Ledge keeps the most believable result. That's real words, with accents counting when a reader keeps them. You can also pick a language.
- **The result window:**
  - The picture, with its source, language, line count and word count.
  - The text, which you can edit: select, change and copy all or part of it. Your edits are kept.
  - Copy, Share, Save as .txt, **Extract again** (for example in another language), and New area.
- **History:** recent text with its picture. Click to open it, copy it, or remove it with ×. Clear history empties it.
- **Settings › Screen text:**
  - Default language, detect the language, copy automatically, keep line breaks (or join lines into paragraphs).
  - Keep history and how many entries; clear; reset.

### Settings
- **Storage & permissions (new page):**
  - Space used by settings, screenshots, screen text pictures, clipboard pictures, picture edits, logs and temporary files, each with Open. Clear removes Ledge's temporary files.
  - Clear clipboard, screen text and Keep Awake history.
  - Permissions:
    - Screen capture.
    - The Windows **microphone** privacy switch (read from Windows, with a link to its settings), for recording in 2.6.
    - Notifications and Start with Windows.
- **General:** Notifications (Ledge's short messages; errors and reminders always show), Settings opens on Home or the last page, and **Reset all settings** (asks first; your histories, lists and files stay). The Language row says Ledge is English only, as agreed.
- **About & support:** Help (how the tools and shortcuts work, and the log file), Privacy, Terms, and how to update (there's no update server, so no "check for updates" button).

## New in 2.4.0 (Keep Awake and Screen ruler)

This is the first of three builds for your "Complete Application Development Instruction". 2.5.0 adds Screenshot and Screen text (OCR) with the Storage & permissions pages, and 2.6.0 adds screen recording.

### Keep Awake (new tool on the bar)
Works like PowerToys Awake: Ledge holds a Windows power request (`SetThreadExecutionState`), so your PC doesn't sleep. Your organisation's lock and screen saver rules still apply.
- **Modes:** Off, Indefinite (starts straight away), Timed (hours and minutes, up to 7 days), Until a date and time (within 7 days).
- **Presets:** 5, 15, 30 min and 1, 2, 4, 8 h. Make your own with **Save as preset**, delete them with ×, and change their minutes in Settings.
- **While it runs:** a live countdown with a progress bar, and the time left next to the icon on the bar (∞ for Indefinite).
  - **Start again**, **Stop**, **Extend** (+5, 15, 30 min, 1 or 2 h) and **Reset** (starts the same length again).
  - **Keep the display on** is separate from keeping the PC awake, and can be switched while running.
- **Ends by itself** when the time is up, with a warning N minutes before (default 5).
- **Recent sessions:** each with its mode, length and why it ended (Stopped, Time's up, On battery, Battery 14%, Unplugged, Ledge closed). **Clear history** empties it.
- **Settings › Keep Awake:**
  - Default mode, duration and display.
  - Your presets (add, change minutes, delete).
  - When Ledge starts: do nothing, resume the last session (if its time hasn't passed), or start the default mode.
  - Keep awake while plugged in (starts when the charger goes in, stops when it comes out).
  - Stop on battery; stop when the battery falls to a level.
  - Warning minutes; started and stopped messages; countdown on the bar.
  - Keep history and for how many days; reset.

### Screen ruler (new tool on the bar)
- **Show ruler** puts a ruler on top of everything. On Windows the window is cut to the ruler's exact outline, so clicks around a turned ruler still reach the apps under it.
- **Using it:**
  - Drag the ruler to move it; arrow keys nudge it by 1 px (Shift: 10 px).
  - Drag the **↔** grip to stretch it (the 0 end stays put); + and − also change the length.
  - Drag the **⟳** grip to turn it to any angle. It snaps to straight within 3°, and Shift turns it in 15° steps.
  - **R** turns it 90°, **H** makes it horizontal and **V** vertical.
  - The panel has Horizontal, Vertical, Turn 90°, an Angle box and a Length box.
- **Measuring:**
  - Tick marks and numbers in **px, mm, cm or inches** (U changes units). Ticks too close to see are left out, and numbers are spaced so they don't overlap.
  - Point at the ruler to see the distance from 0.
  - **Click** to drop a red marker; then it shows the distance from the marker. Esc clears the marker, and a second Esc closes the ruler.
- **Real sizes:**
  - Ledge uses your calibration if you made one. If not, it uses the size the monitor reports to Windows, and if there's none, 96 dpi × your Windows scaling.
  - **To calibrate:** lay the ruler along a bank card, A4 or Letter paper, or a coin (or type any length in mm). Stretch it to cover the object exactly, then press **Calibrate**.
  - Right-click › Calibrate to this length does the same. The panel shows the scale in use and where it came from.
- **Right-click menu:** units, horizontal, vertical, turn, calibrate, clear marker, settings, close.
- **Settings › Screen ruler:** orientation, length, thickness, units, colour (7 swatches or any #RRGGBB), opacity, numbers on/off, markings on/off, calibration (shown, typed or cleared), reset. Position, angle and size are remembered.

## New in 2.3.0 (AI Models and local models)

Checked first, as you asked: Ledge had one AI feature, **AI writing** (Text tool and Selected-text actions) with a single endpoint, model and key under Settings › AI writing. The image editor's subject detection and Magic Eraser were built-in, offline methods. That page is now **Settings › AI Models**, and your saved key, endpoint and model move into it automatically (still encrypted). Nothing is duplicated.

### Settings › AI Models
- **This PC:** processor and threads, memory, each graphics card with its own memory (read through DirectX, the same list DirectML uses), NPUs (Windows' "Neural processors" devices) and what Ledge itself can run on (ONNX Runtime: CPU, plus GPU through DirectML). **Run ONNX models on:** Automatic (GPU if it works, else CPU), CPU only, or GPU. Ledge only lists hardware Windows reports.
- **Use for:** pick the model for each AI feature Ledge really has, with a **Test** button that runs the chosen model on a small sample:
  - **AI writing:** any text or multimodal model from a cloud API, Ollama or LM Studio.
  - **Background › Detect subject:** an ONNX picture-to-mask model (U²-Net, ISNet, RMBG, BiRefNet and similar), or Built-in.
  - **Magic Eraser:** an ONNX inpainting model (LaMa, MI-GAN and similar), or Built-in.
  - The editor's Background and Magic Eraser tabs say which one they're using, and their status line names the model and the device it ran on.
- **Connections:**
  - **Cloud API:** any OpenAI-compatible service (OpenAI, Groq, Mistral, OpenRouter and so on). The key is encrypted for your Windows account (DPAPI) and never shown, logged or put on the clipboard. A plain `http://` address is refused for a cloud key, except on this PC.
  - **Ollama** (`localhost:11434`) and **LM Studio** (`localhost:1234`, start its server in the Developer tab).
  - **Refresh models** asks the server what it has. Ollama also reports each model's capabilities, size, parameters, quantization and context length. A server that isn't running says so.
- **All models:**
  - Search, filter by category (Text, Image generation, Image editing, Audio, Video, Multimodal, Embedding, Other) and by source.
  - An **On/Off switch** per model, plus **Details** (capabilities, format, size, parameters, quantization, inputs and outputs, file path, and which Ledge features can use it).
  - **Only real models are listed:** ones a connection reported, or files Ledge has read. A model no Ledge feature can use (for example an audio or embedding model) is listed with "No Ledge feature uses this kind of model yet" and can't be picked for a task.

### Local models
- **Models folder:** choose where imported models go (for example `D:\AI-Models`). **Copy imported models into the models folder** can be turned on; when it's off, Ledge remembers where each file is and leaves it there.
- **Import model files…** and **Scan a folder…** (up to 6 levels deep, remembered, with "Scan these folders again"):
  - Formats: **GGUF**, **ONNX** and **Safetensors**.
  - Ledge reads only each file's header (name, architecture, parameters, quantization, context, inputs and outputs) and **never runs a model file as code**.
  - Python pickle files (`.pt`, `.pth`, `.ckpt`, `.bin`) are refused, because loading them can run code. A Safetensors model split into parts is listed once.
- **What runs where:**
  - **ONNX** runs inside Ledge with ONNX Runtime (DirectML GPU or CPU).
  - **GGUF** (and Safetensors for supported architectures) runs in Ollama or LM Studio. **Add to Ollama** sends the file to your Ollama and creates the model, which then appears under the Ollama connection, ready to pick.
  - Imported models and every choice are kept in `models.json` in Ledge's data folder.

### Honest limits
- **No models are downloaded.** You bring the model files or use the ones in Ollama or LM Studio. Ledge doesn't fetch models from the internet.
- **NPU:** detected and shown. Ledge's own ONNX models run on the GPU (DirectML) or CPU. The full **Windows ML** runtime, which can also target NPUs, needs the Windows App SDK installed separately and isn't bundled. DirectML is the GPU layer Windows ML uses.
- **Not tested on your PC yet:** Ollama, LM Studio and the GPU path.
  - They couldn't be installed in the build container. Their sites and downloads are blocked there.
  - Ollama's API was tested against a stand-in that answers in Ollama's documented format.
  - LM Studio's API was tested against **llama.cpp**, the engine LM Studio is built on, running a real (tiny) model.
- **Pick models that match the task.** A subject or inpainting model has to take a picture (and, for inpainting, a mask) and return a mask or a picture. Ledge checks this from the model's inputs and outputs. Quality depends on the model you choose.

## New in 2.2.0 (free workspace and saved crop ratios)

Checked first, as you asked: the editor already had layers, a select tool with move / resize / rotate handles, duplicate, delete and undo, so the workspace **builds on those** instead of adding a second system. What was missing was zooming, panning, more than one picture, selecting several layers, align / distribute and saving your own crop ratios.

### Free workspace (image editor)
- **Zoom:** mouse wheel zooms **towards the cursor** (the point under the mouse stays put), Ctrl + / Ctrl − and the − / + buttons, and the zoom % on the toolbar opens a menu (25% to 400%). Zoom goes from 1% to 3200%.
- **Pan:** drag with the **middle mouse button**, hold **Space and drag**, or switch to the **Hand tool** (H, or the hand button; V or the arrow goes back to Selection). Shift + wheel and a trackpad's sideways swipe pans; a trackpad pinch zooms.
- **Fit to screen** (Shift+1, shows everything on the canvas), **100%** (Ctrl+1, one screen pixel per picture pixel) and **Reset view** (Ctrl+0, the picture fitted and centred).
- **Navigation never touches the picture:** zooming and panning only change the view. The picture keeps its size and resolution, nothing is resampled, and the status line keeps showing the real "Original" and "Output" sizes.
- **Toolbar** at the bottom of the canvas: Selection, Hand, zoom −, zoom %, zoom +, Fit, 100%, Reset, Add pictures and Align.

### Several pictures on one canvas
- **Add pictures** (toolbar button, drag files onto the canvas, or paste a picture) puts each one on its **own layer** at its own size (scaled down only if it would cover most of the main picture). Overlapping pictures stay independent: reorder them in the Layers panel.
- **Select several:** drag a selection box over empty space, or Shift/Ctrl + click on the canvas or in the Layers panel. Ctrl+A selects all. Each selected layer gets an outline and the group gets a dashed box.
- **Move together** by dragging any of them or with the arrow keys (Shift = 10 px). Move, resize and rotate a single one with its handles, as before.
- **Copy, cut, paste, duplicate, delete** (Ctrl+C / X / V / D, Delete) work on the whole selection. Locked layers are never moved or deleted.
- **Align** (left, centre, right, top, middle, bottom) and **Distribute** horizontally or vertically (needs 3 or more) from the Align button.
- **Save area:** "Picture area" (default) saves just the picture, as before. **"Whole canvas"** also keeps pictures you dragged outside it; the extra space is transparent, so it saves as PNG. The status line shows the size that will be saved.

### Crop: your own ratios
- In the Ratio list choose **Add custom ratio…**, type **Width** and **Height**, press **Save ratio**. There is no name field: 3 × 4 is saved as **3:4**, and the note under the boxes shows the name before you save.
- Saved ratios appear in the list right after the built-in ones and as small chips with an **×** to remove them. Built-in ratios have no × and can't be removed.
- **No duplicates:** a ratio with the same shape as a built-in or saved one is refused and the existing one is selected (10 × 14 is the same as 5:7; 4 × 3 is built in).
- Ratios are kept in Ledge's settings, so they are there after closing Ledge and in every editor window. The crop box keeps the ratio while you move and resize it.

### Honest limits
- The editor works on a preview of up to 1400 px across. At 100% or more on a bigger photo the view is the preview enlarged, not every original pixel. Saving always uses the full-size picture.
- Trackpad pinch and two-finger panning were tested with emulated events on Linux, not with a real Windows trackpad.

## New in 2.1.0 (image editor layers, background, Magic Eraser, personalization fixes)

Checked first, as you asked: the editing canvas had crop, perspective, transform and adjust, but **no layers, drawing, text, shapes, background tools or object removal**, so all of those are new. Nothing that already worked was duplicated.

### One layer system for the whole editor
- Every text, brush drawing, line, shape, background change and Magic Eraser removal is **its own layer**, in one list shared by the Drawing & Elements, Background and Magic Eraser tabs.
- **Layers panel** (right side of the editor): click a layer to select it, double-click (or the pencil button) to rename it, eye to hide or show, padlock to lock (a locked layer can't be moved, changed or deleted), arrows to reorder, duplicate, delete, **merge down** (two drawn layers become one picture layer, same look) and an opacity slider. The picture itself is the bottom row and is marked "Original, untouched".
- **Non-destructive:** the picture file is never changed. Layers are flattened only when you press Save copy, Save as or Copy (or Merge down). Hide or delete a layer and the picture is back exactly as it was.
- **One undo history** (Ctrl+Z / Ctrl+Y) covers picture edits and layers together: one step per stroke, move, resize, colour change and so on.
- **Saved with the picture:** close the editor and open the same picture again later, and your layers come back (kept in Ledge's own data folder, not inside the picture). Reset all clears them.

### Drawing & Elements tab
- **Text:** click on the picture, type. Font (every installed font), size, colour, bold, italic, underline, left/centre/right alignment, opacity, background colour (or none), outline colour and width, letter and line spacing, rotation and position. Corner handles resize it (the font grows), the round handle rotates it.
- **Brush:** size, colour, opacity, hardness, type (round, square, highlighter, spray). Several strokes go on one brush layer; **New brush layer** starts another. **Eraser** rubs out paint on the selected brush layer only (never the picture). Undo and redo take back one stroke at a time.
- **Line and arrow:** colour, thickness, opacity, style (solid, dashed, dotted, dash-dot) and start / end (none, arrow, round, square, dot). Drag the two end handles to change it. Shift keeps it straight (every 45°).
- **Shapes:** rectangle, rounded rectangle, circle, ellipse, triangle, polygon, star, arrow, diamond, heart and speech bubble. Fill on/off, fill colour and opacity, outline colour, thickness and opacity, sides or points, corner rounding, width, height, rotation and position. Drag to draw (Shift for a square or circle) or click for a standard size.
- **Select tool:** click a layer on the picture to select it, drag to move, corner handles to resize (the opposite corner stays put), the round handle to rotate (Shift snaps to 15°). Delete removes the selected layer, Esc deselects.
- **Colour picker** on every colour: 24 swatches, recent colours, hex, red / green / blue and opacity sliders, and "None / transparent" where it makes sense.

### Background tab
- **Detect subject** finds the main subject; **Select background** does the same and works on the background side; **Invert** swaps them; **Clear** starts empty.
- **Selection brush:** works on the subject or on the background, Add or Subtract, size and hardness, its own undo/redo, and the blue overlay (can be turned off) shows what is selected. **Refine edges** snaps the selection to edges in the picture (guided filter), and **Edge softness** feathers it.
- **Remove** (transparent), **Blur** (strength slider; the subject is cut out before blurring, so it doesn't leave a coloured halo) or **Colour** (any colour, with opacity).
- All of it lives on a **Background layer**: hide it or delete it to get the original back. A removed background saves as PNG automatically (JPEG can't hold transparency).
- **How it works (honest):** as you chose, this is built in and offline, with no AI model. It treats the picture border as background, learns the colours of the background and the subject, refines them over several rounds, keeps the main region and fills holes. It is reliable when the subject stands out from its surroundings (a person in front of a wall, a product on a table, a sign against the sky). When the subject has the same colours as the background (green leaves on grass), it misses parts, and the selection brush is how you fix them. A downloadable subject model can be added later through the Models page.

### Magic Eraser tab
- Brush over what you want gone and let go: the area is **rebuilt from the rest of the picture**, not painted over with a colour. It uses content-aware fill (multi-scale PatchMatch with patch voting, the same family of techniques photo editors used before AI models): every small patch in the area is matched to the most similar patch elsewhere in the picture, coarse to fine, so skies, grass, walls, water and other textures continue across the hole, and edges such as a horizon line carry on.
- Brush size, hardness and opacity, a **ring cursor** that shows the brush size, Add / Subtract, several strokes before removing (turn off "Remove as soon as I let go" and press **Remove now**), undo/redo of strokes.
- **Progress bar and Cancel** while it works. It runs in the background, so the window keeps responding.
- **Full resolution:** the area is rebuilt on the full-size picture (large areas are worked on at up to 1000 px across and blended back), and blended into the surroundings with a soft edge.
- **Each removal is its own layer** (Magic Eraser 1, 2, …). **Compare with original** shows the picture without them, **Retry selected** rebuilds the selected removal differently, and hiding or deleting a removal layer undoes just that one.
- **Limits (honest):** this isn't AI inpainting, which you chose to leave for later. It is excellent on backgrounds and textures. For a big object in front of a detailed, one-of-a-kind scene (a person in front of a crowd), there may not be a matching patch elsewhere in the picture, and the result can show repeated texture. A second, smaller pass or Retry usually helps. An AI inpainting model can plug in later through the Models page.

### Manage tools: pinned tools together on top
- In Settings › Manage tools, **pinned tools (kept on the bar) are listed together at the top** under "Pinned (kept on the bar)", the other enabled tools follow under "Other tools" in their own order, and turned-off tools are last.
- Unpinning a tool puts it back among the others in its proper place. Moving a tool up or down moves it within its own group, and the order is saved.

### Maximum view popup position fix
- **The bug:** with Maximum view open, turning Reserve Screen Window on and then off left the popup in the centre or at the wrong place, because it was positioned using the smaller screen area from while the space was reserved.
- **The fix:** when the reserved space is released, Ledge reads the screen's **current** work area again (from Windows directly, not a cached copy) and places the panel from that. It checks again shortly afterwards, because Windows can take a moment to update the work area after a reserved strip is removed.
- **Height % is disabled while Reserve Screen Window is on** (a reserved strip always uses the full height) and is enabled again when it's off.

## New in 2.0.0 (master update, phase 1)

### Tabs in Maximum view: the X button works
- Each tab's **×** now closes it. Before, the × sat inside the tab's own button and could miss the click, and long tab rows scrolled sideways, so the × could end up out of sight. Tabs now wrap onto a second row instead.
- Every tab can be closed, including the Clipboard tab. Closing a group's tab keeps the group: open it again with **+**. With no tabs open, the panel offers "Open Clipboard".
- Middle-click and the right-click menu still work (close, close others, move left or right, open as a pop-up).

### Tab Groups (and the Clipboard tab with a dropdown)
- A **Tab Group** puts up to **5 tools** in one tab. The tab shows the group's name and the tool on screen, a count badge and a blue bar on its left edge, so it's easy to tell apart from single tabs.
- The **▾** button on the tab switches between its tools. Each tool keeps what you were doing in it, and the group remembers the last tool you picked.
- The built-in **Clipboard** group holds **Clipboard History** and **Copy Deck**. It replaces the two fixed tabs from 1.9.0 and is what Maximum opens by default. You can rename it and change its tools or icon, but it can't be deleted.
- Opening a tool that belongs to an open group switches that group to it instead of opening a second tab. For example, Maximum in the Copy Deck pop-up opens the Clipboard group on Copy Deck.
- **+** lists your Tab Groups first, then every tool. Tools that open their own windows for some parts (Image tools, Color picker) are marked "(own window)".

### Launcher (was "App launcher")
- The main view has **Create App Group** and **Create Tab Group**, and lists your groups as cards with an icon, name, item count and preview. Each card has buttons to open, edit, duplicate, move up or down, and delete.
- **App Groups**: apps, files, folders, web links, and now **Ledge tools**, opened together with one click. "Open all" opens each item once. An app that's already running comes to the front instead of starting a second copy; right-click it in the bar list and choose "Open a new copy" to start another anyway. Ledge tools open as tabs in Maximum view. Each App Group still gets its own bar button.
- **Tab Groups**: choose up to 5 tools with check boxes, then reorder or remove them. Once 5 are ticked the other boxes turn off ("5 of 5 (full)"), and the saved data enforces the same limit.
- Edit a group's name, icon (16 choices) and items, and reorder items and groups. Deleting a group removes only the group, never the tools' own data.
- Your existing launcher groups are kept as App Groups. The old file is upgraded to a versioned format, and a copy of it is saved as `launcher.v1.json`.

### Reserve Screen Window
- **Settings › Personalization › Maximum view › Reserve Screen Window**. When it's on, Maximum view keeps a full-height strip at the side of the screen, the way the taskbar does. Maximized windows shrink to fit beside it, and Ledge pop-ups open beside it instead of on top of it.
- When it's off, the panel works as before: it floats on top and rests on the bottom of the screen. Focus and stacking are consistent: opening Maximum closes any open pop-up, and clicking into the panel closes a pop-up that would cover it.

### Clipboard history (audit and fixes)
- **Copy buttons inside Ledge now appear in Clipboard history**: the image editor's Copy, Image tool results, Color picker, QR image and any "copy" button. Before, Ledge ignored every copy it made itself.
- **No loops or duplicates**: when Ledge pastes from history or Copy Deck, or puts your clipboard back, that isn't recorded again. The same picture copied twice is one item.
- **Copies from websites**: when a browser is still holding the clipboard, Ledge now retries for about 3 seconds instead of dropping the copy. Text and HTML from web pages and site "Copy" buttons are recorded, and rich text keeps its formatting.
- **Files copied in Explorer**: one item per copy, with a thumbnail (the first picture, or the file's icon), the names, the count, the total size and the folder. This works for several files and for documents. Pasting one picture file into a chat or Paint pastes the picture; pasting into Explorer pastes the file.

### Crop
- **8 handles**: four corners and four edges. Hovering over each one shows a matching resize cursor.
- **Ratios**: Free, Original, 1:1, 4:3, 3:4, 16:9, 9:16, 3:2, 2:3 and **Custom** (type width : height).
- **Shift** keeps the current shape while dragging. **Alt** resizes from the centre.
- The box shows the output size in pixels. Apply with the button, Enter or a double-click; Esc cancels.

### Perspective crop
- In the editor's Crop tab, choose **Perspective crop…** and drag the 4 corners onto the corners of a document, screen or sign photographed at an angle. Then **Apply** (or press Enter) to straighten it into a rectangle.
- **Cancel** leaves the picture unchanged. **Reset corners** starts over, and **Remove** takes the perspective off later. Undo works too.
- Corners that cross or fold over are shown in red and can't be applied.

## New in 1.9.0

### Maximum view (Clipboard History, Copy Deck and tool tabs)
- Every pop-up's header has a **Maximum** button (the two-arrow icon). It opens the same tool in a larger panel at the side of the screen.
- The panel sits on the **right** by default and rests on the bottom of the screen, like the bar's pop-ups. Switch sides with the dock buttons in its header or in Settings › Personalization › Maximum view.
- Change the **width** by dragging the panel's inner edge (320–1000 px) or in Settings. The height is 80% of the screen by default (40–100%).
- Two fixed tabs: **Clipboard History** and **Copy Deck**, with everything they can do in the pop-ups (pasting, pinning, starting collection, decks, Paste Entire Deck…).
- The **+** button lists every tool; pick one to open it in its own tab. Open several, switch between them, close one with its × (or middle-click), or right-click a tab to close others, move it left or right, or open it as a pop-up again.
- Open tabs, the active tab, side and width are saved.

### Settings › Home (dashboard)
- The first page in Settings. Shows how many tools are on, kept on the bar, in front now, and the most used tool.
- Quick-open buttons, and a card for every tool: what it does, on/off, how often and when it was last used, its keyboard shortcuts, and Open, Open in Maximum view, Settings and an on/off switch. Search and sort (bar order, most used, recently used, A to Z).
- A list of every keyboard shortcut.

### Image tool
| What | How it works now |
|---|---|
| Pictures list | **Thumbnails** with name, size and dimensions (and the result's size after processing). Browse picks **many pictures at once**; drag-and-drop on the bar still works. Each picture has Preview, Editing canvas, Copy and Remove; **Remove all** clears the list. |
| Paste | **Paste** button beside Browse: adds the picture on the clipboard (or image files copied in Explorer). Press again to paste more. The arrow beside it lists recent **pictures from Clipboard history** (pick one or add all). Pasted pictures are saved in Pictures › Ledge › Pasted images, so the results have a place to go. |
| Preview window | Large picture with **Original / Result** switch and arrows to step through the list. Shows the original's file size, dimensions, format and folder; the **current settings**; the **expected output** (worked out with exactly those settings: size, dimensions, format and % saved); and the **final result** once processed. Copy original, Copy result, Save result, open in the editing canvas. |
| Editing canvas | Separate window. **Crop** (drag the box or its corners, shape presets Free/Original/1:1/4:3/3:2/16:9/9:16, size label, Enter/Esc), **rotate** left/right, **flip** horizontal/vertical, **straighten** (±45°), **free transform** (skew and stretch), **resize** (pixels, 50%, 25%), **brightness, contrast, saturation, warmth**, looks (grayscale, sepia, invert, vivid, cool, warm). Undo/redo (Ctrl+Z / Ctrl+Y), Reset all. **Save copy** (next to the original, added to the list), **Save as…** (PNG/JPEG/WEBP/BMP) and **Copy**. The status line shows the final size. |
| Copy | Every result row has **Copy** (puts the processed picture on the clipboard as an image you can paste into any app), with a message when it worked or failed. Save as… and Show in folder are still there. |

### Image tool fixes (what was not working)
| Function | Problem | Fix |
|---|---|---|
| Compress | Lossless was on by default, and for PNG and JPEG that usually gave the same file size (it was re-encoded, then kept as the original because it wasn't smaller). It looked as if nothing happened. | Levels: Lossless, Light, Balanced (default), Strong, Custom. PNGs stay PNG and really shrink (colours reduced to a palette of up to 256, like popular PNG shrinkers). Optional **target size in KB** (quality is searched to fit), **longest side**, and "Allow WEBP if smaller". Lossless mode never makes a file bigger. In the self-test: JPEG 261→69 KB, PNG 216→69 KB, WEBP 115→16 KB, BMP 469→43 KB. |
| Image to PDF | Needed at least two pictures; pages were always the picture's pixel size; order was by file name only; photos made very large PDFs. | Works with one picture. Page size: each image, A4 or Letter (turned for wide pictures), margin, list order or name order. JPEGs are embedded as they are, which roughly halves the PDF size. |
| Resize | Big reductions in one step could look jagged. | Large reductions are done in steps for a smoother result. Exact sizes checked for every format. |
| Convert | Worked; now part of the same engine, with the preview and Copy. | Same. |

## Fixes in 1.8.0

| Problem you saw | Cause | Fix |
|---|---|---|
| In Settings › Manage tools, the switches in the "Turned off" list could not be switched on | The code greyed out the pin and move buttons of turned-off tools. The switch is technically a button too, so it was greyed out as well. My earlier test flipped the switch from code, which works even on a greyed-out switch, so it missed this. | The switch is never greyed out now. The test now also checks that the switch is enabled and clickable. |
| Minimize jumped to the square's old place, and Maximize jumped to the island's old place, with no animation | Each form had its own saved position, used on every switch | Minimize now shrinks the island into the square **right where it is** (same centre; an island on an edge or corner stays there). Maximize grows the square back into the island from where the square is, kept on screen. It is one smooth 0.24 s size-and-position animation: the grid icon appears as the box compresses, and the tools appear once it has grown. |
| Hover timers need limits | Request | "Show after hovering" and "Fade again after leaving" are both set in Settings › Personalization › Floating island, from **2 to 10 seconds** (default 3). Older values outside that range are moved to the nearest limit. |

## Floating island bug fixes (1.7.0)

What was wrong, and the fix:

| Problem you saw | Cause | Fix |
|---|---|---|
| A hidden island could not be switched back reliably | The island's eye button could only turn Hide **on**; there was no Unhide button on the island | The button is now a Hide / Unhide toggle and changes icon; Unhide is also in the right-click menu and the tray |
| Hovering on the hidden island did nothing | If the pointer was already on the island when you pressed Hide, the hover timer never started until the pointer left and came back. Windows can also miss "pointer entered/left" when the window changes size under the pointer | Hiding with the pointer on the island starts the 3 s timer at once. On Windows the island also checks the real pointer position 10 times a second |
| Controls didn't respond while hidden | The first click on a faint island was swallowed (used only to reveal it) | Clicks always reach the buttons; the click also shows the island |
| Showing a hidden island could silently turn Hide off | With automatic transparency off, a reveal changed the Hide setting | A reveal is always temporary; only Hide / Unhide changes the setting |
| Minimized island used the Ledge logo in a circle | Design | Square control with a generic 2×2 grid icon and a Maximize button on hover |
| Minimized circle had its own transparency | Design | The square is at normal opacity unless Hide is on; the same Hide rules apply expanded or minimized |

## Floating island (added in 1.6.0)

Turn it on in **Settings › Personalization › Bar position › Floating**, or right-click the bar › Dock to › Floating.
The bar becomes a small rounded island that sits on top of other windows and does not reserve screen space.

| What | How it works |
|---|---|
| Move | Drag the grip (⋮⋮) at the start of the island, or any empty part of it. It always stays fully on screen. The position is saved as a fraction of the screen, so it comes back in the same place after a restart, a resolution change or a different display scale. |
| Orientation | Horizontal or Vertical (Settings, or right-click › Island). Switching keeps the island where it is, around its centre. |
| Placement | **Free** (stays where you drop it), **Snap to edge** (slides to the nearest edge, keeps the other position) or **Snap to corner** (slides to the nearest corner). Snapping is animated. |
| **Hide / Unhide** | Changes only transparency. The eye button on the island toggles it (it shows **Unhide** while hidden), and so do right-click › Hide / Unhide and the Settings switch. A hidden island keeps its size, shape and place, drops to a low opacity (default 12%, at least 5%), and **stays fully clickable**. Rest the pointer on it for 3 s (adjustable, 2–10 s) and it shows at full opacity; move away for 3 s (2–10 s) and it goes faint again. A click on it also shows it at once. A temporary reveal never turns the Hide setting off. With "Automatic transparency" off it stays faint until you Unhide. |
| **Minimize / Maximize** | Changes only size and appearance. The island becomes a small square with a generic 2×2 grid icon (no logo). Point at the square and the grid icon turns into a **Maximize** button; click it to bring the island back. Hovering never expands it by itself. Drag the square anywhere; it snaps like the island. Maximize grows the island from where the square is. Auto-minimize (off by default) can be switched on. |
| Hide + Minimize | Two separate settings that never change each other. Minimize + Hide: the square is faint; after 3 s of hovering it shows at full opacity and then the Maximize button appears; a click on the faint square shows it (it does not expand it). Maximizing keeps Hide as it was. |
| Safety net | Tray icon › "Show the island normally" turns off Hide and Minimize in one click. |
| Back to docked | Pick Top, Bottom, Left or Right. The docked bar comes back with your earlier docked settings. |

### How the other settings behave while floating

| Setting | While floating | When docked again |
|---|---|---|
| Reserve screen space | Turned off and greyed out, with a note (an island can't reserve space) | Your previous value applies again (it is never overwritten) |
| Center tools / alignment | Greyed out (the island is sized to its tools) | Your previous value |
| Bar size (small / medium / large) | Sets the island's thickness | Same |
| Display (monitor) | The island lives on that display; dragging it to another display updates this | Same |
| Always on top | The island is always on top | Same as before |
| Corner style | Rounded = 12 px corners, Flat = 6 px | Same |
| Backdrop, theme, animations | Apply to the island and the square | Same |
| Popups | Open beside the island, on whichever side has room | Open from the bar as before |

All island preferences (on/off, orientation, placement, island position, square position, Hide, Minimize, and every timer and level) are saved and restored.

## Manage tools fix (1.6.0)

You reported that a tool turned off in Manage tools could not be turned back on. Cause: since 1.5.0 the smart bar only shows kept tools and recently used ones. A tool switched back on was enabled but was not kept, so it went into **All tools** instead of the bar and looked as if it were still off.

Fixed:
- Switching a tool back on keeps it on the bar again and puts it back in its usual place.
- Turned-off tools are listed in their own **Turned off** section in Settings › Manage tools and in the All tools grid.
- Right-click any tool for **Turn off this tool**; right-click a turned-off tool in All tools for **Turn on this tool**.

If it still fails on your PC, tell me which tool and what you see.

## Smart, minimal bar (new in 1.5.0)

**How I read your request.** "Panel" means the Ledge bar and the popups that open from it. "Applications and features" means Ledge's tools: clipboard, Copy Deck, unit converter, color picker and so on. It does **not** mean other Windows apps you have open. If you also want recently used Windows apps shown on the bar, say so and I'll add it as a separate section.

**What changed on the bar**
- **Only the tools you keep are always shown.** The defaults are clipboard, Copy Deck, app launcher and clock. Every other tool lives under **All tools**, the grid button at the start of the bar.
- **Tools you use come to the front.** When you open a tool, it slides into an "in use" section at the start of the bar, most recent first.
  - A thin blue line under it shrinks to show how long it stays there.
  - Every use resets the timer (default **10 minutes**).
  - When the timer runs out, the tool fades back into All tools. The next use brings it straight back.
  - At most **5** tools are in front at once; older ones go back first.
  - Tools that are doing something right now stay in front while they are busy: music playing, a reminder or focus timer running, a Teams call, a meeting starting soon, text selected, a browser in front, or Copy Deck collecting.
- **Copied items show on the bar for a limited time.** Copies from the last **30 minutes** (default), up to **8** items, newest first.
  - The strip scrolls sideways with the mouse wheel and never takes more than 40% of the bar.
  - New copies slide in and expired ones fade out. They stay in clipboard history.
  - Pinned items always stay on the bar.
  - Click a copy to paste it; right-click for Copy, Pin, Remove and Open history.
- **Keep a tool on the bar, or stop keeping it:** right-click it, use the pin in its popup header, or use the pin icon in Settings › Personalization › Manage tools.
- While a popup is open, nothing on the bar moves, so the popup never jumps. Changes wait until it closes.

**Popups (Windows 11 Fluent style)**
- Rounded corners, a hairline border, and a compact header: icon and title, then pin, settings and close. Popups slide and fade in.
- Width and height follow your screen size, with a narrower and shorter popup on small screens.
- Cards highlight softly under the pointer. Their action buttons appear **only on hover**, so lists are clean.
- **Clipboard history:**
  - Search box and filter chips (All, Text, Links, Images, Files, Pinned) at the top.
  - A **sideways-scrolling row of recent cards** with readable previews (the last 30 minutes).
  - A compact one-line list of everything earlier.
  - Click any item to paste it. Right-click for Copy, Pin, Add to Copy Deck and Delete. "Clear history" moved into the … menu.
- **Copy Deck:**
  - Only the deck picker, a "+" button and Paste Entire Deck / Paste next stay visible.
  - Rename, Default, Delete deck, Copy all as text and Clear deck moved into the … menu.
  - Item actions show on hover, and the shortcuts moved into one tooltip line, so more items fit on screen.
- **All tools** is split into **In use now** (with the minutes left), **Kept on the bar** and **More tools**. Right-click any tile to keep it on the bar or open its settings.

**Settings › Personalization › Smart bar** (all apply immediately)

| Setting | Default | Range |
|---|---|---|
| Smart bar on/off (off = the classic bar with every tool) | On | |
| Keep used tools in front for | 10 min | 1–240 |
| Most tools in front at once | 5 | 1–12 |
| Show copied items on the bar for | 30 min | 0–1440 (0 = no time limit) |
| Copied items on the bar | 8 | 0–20 |
| Animations | On | |

The theme still follows Windows, or can be set to Light or Dark. Both were checked in screenshots.

**Kept from earlier versions:** every tool, Copy Deck, all shortcuts and all settings work as before. Win+Ctrl+1…9 follows the order on the bar, including tools in the front section. Turning off Smart bar brings back the exact 1.4 bar.

## Copy Deck (added in 1.4.0)

Copy Deck is a multi-item clipboard. While **collection is ON**, every normal copy (Ctrl+C, right-click Copy, screenshots) is also added to the current deck. Your clipboard, Ctrl+V and clipboard history work exactly as before. While it is OFF, nothing is collected.

**On the bar** (styled like the Now playing chip): deck icon, a red dot while collecting, the item count, a record/stop button to turn collection on or off, and a paste button for Paste Entire Deck. Click the deck icon for the popup.

**Popup:**
- Deck picker with item counts (★ marks the default deck), plus New, Rename, Set default and Delete buttons.
- Collecting switch with a one-line status.
- Paste Entire Deck (becomes "Stop pasting" while running), Paste next (n), Copy all as text, Clear deck.
- Numbered item cards with previews: text (3 lines), formatted text, links (blue, with a link icon), image thumbnails with their size, and files and folders (name, plus "+n more").
- Each card has a drag handle (drag onto another card to move it there), up and down buttons, Paste this item, and Remove. Double-click a card to paste it.
- Delete and Clear ask for a confirmation inside the popup. You can turn that off.
- Light and dark themes follow the app theme.

**Paste Entire Deck:** click where the items should go, then press Ctrl+Alt+Shift+V, or click the button (it pastes into the app you were using before the popup). For each item, in order, Ledge:
1. puts the item on the clipboard (it retries up to 4 times if another app holds the clipboard);
2. presses Ctrl+V and waits 350 ms (adjustable) so the app can read it;
3. presses Enter between items (can be turned off).

Progress shows as "Pasting 3 of 8…". Press the shortcut again to stop. If the target app loses focus, or the clipboard stays busy, pasting **stops at that item and says which one**. Nothing is skipped or removed. Paste next then continues from there. Afterwards your latest normal copy is put back on the clipboard.

**Fallbacks** for apps that miss items:
- **Paste next** (Ctrl+Alt+Shift+P) pastes one item per press and moves on. The next item is marked on its card.
- **Copy all as text** puts every text, link and file path on the clipboard as one block, one per line. It says how many images were left out.

**Shortcuts** (all changeable or removable in Settings › Copy Deck):

| Action | Default |
|---|---|
| Start/stop collecting | Ctrl+Alt+Shift+C |
| Open Copy Deck | Ctrl+Alt+Shift+D |
| Paste entire deck (press again to stop) | Ctrl+Alt+Shift+V |
| Paste next item | Ctrl+Alt+Shift+P |
| New deck | Ctrl+Alt+Shift+N |
| Switch to next deck | Ctrl+Alt+Shift+Right |

The suggested Ctrl+Shift+C / D / V were **not** used. A global shortcut takes the key away from every app, and those keys are already used:
- Ctrl+Shift+C opens developer tools in browsers and copies in terminals.
- Ctrl+Shift+V pastes as plain text in browsers, Office and terminals.
- Ctrl+Shift+D bookmarks all tabs.

Settings checks new shortcuts in three ways:
- It refuses a shortcut that another Ledge shortcut already uses.
- It warns about one that common apps use (Ctrl+Shift+C/V/D/N/T/S/Z/P/I/J, Win+V, Win+Shift+S and others).
- At startup it reports any shortcut Windows says another app has already registered.

**Settings › Copy Deck:**
- General:
  - Turn the feature on or off. Off hides the chip and its shortcuts.
  - Collection when Ledge starts: off (default), on, or remember last state.
  - Default deck, auto-save, and maximum items per deck (100, range 5–1000).
- What to collect: text, images, links and files, each on or off.
- Pasting: new line between items, delay between items, clear deck after a fully successful paste, and confirm before delete/clear.
- Shortcuts: all six.
- Storage:
  - Limit (500 MB), with a warning at 80%.
  - Usage line, Clean up (removes unused image files), Open folder, and Delete all decks (asks twice).

**Storage:** decks are kept only on this PC, in Ledge's data folder (`%APPDATA%\Ledge`):
- `decks.json` holds deck names, item order and text.
- Each image is a separate PNG in the `decks` folder, named by its content hash, so identical images share one file.
- Deck images are separate from clipboard history images, so trimming or clearing the history never touches a deck.
- Duplicates are kept as separate items.
- Images over 25 MB, and images that would pass the storage limit, are refused with a notice.
- File items store the paths, not copies of the files.
- Saving uses a temporary file and then replaces the old one, so a crash can't leave half a file. A damaged file is set aside and you start with an empty deck instead of a crash.
- Nothing is sent anywhere.

**Windows limits (honest):**
- Windows has one clipboard and no way to "paste a list". Paste Entire Deck works by putting items on the clipboard one at a time and pressing Ctrl+V for you.
- Ledge can check that the target window is still in front, but **Windows can't tell Ledge whether the app actually accepted each paste**. A slow app may miss an item if the delay is too short. Raise the delay, or use Paste next.
- Apps running as administrator don't accept keys sent from a normal app, unless Ledge also runs as administrator.
- Some games, remote desktops and secure fields ignore sent keys.
- Rich formatting and images paste only where the target app supports them.
## Testing results (build 2.6.0_UI1, 2026-12-04)

| Test | Where | Result |
|---|---|---|
| Unit tests (1,202 cases, 18 new) | Linux cloud container | **1,202 / 1,202 pass.** Accent colour setting (#RRGGBB kept, anything else follows Windows); "Find a setting" ranking (title start first, every word must match, a page above its own cards, same title on two pages kept, duplicates dropped, case ignored, result limit). |
| UI self-test (112 steps, 4 new), 1600×900 | Linux virtual display | **112 / 112 pass, with real mouse and keyboard input.** Settings: content in the title bar, 3×16 accent pill on the selected page, WinUI cards (1 px outline, 4 px corners), solid Windows 11 background where Mica isn't available, light and dark. "Find a setting": real click in the box and typed "accent" → first result Personalization › Accent colour, which opens the page; "keep awake" → Keep Awake page; nonsense → no results; Back (Alt+←) returns. Accent: a test "Windows accent" (#8764B8) is used, a custom #E3008C is saved and applied to the Fluent controls, then back to Windows. Clipboard history with 403 items: 9 rows built, panel opens in about 1 s. All 108 earlier steps still pass. |
| Windows build | Cross-compiled | Clean `win-x64` build and installer. |
| Running on real Windows | Your PC | **2.6.0_UI1 has not run on Windows yet.** Mica and the Windows accent colour only exist on Windows, so the cloud test used the fallback background and a stand-in accent. Not seen yet: Mica itself, Windows' caption buttons over the extended title bar, and the accent changing live when you change it in Windows. |

Screenshots in `test-results/linux-selftest/`: `settings-win11-light.png`, `settings-win11-dark.png`, `settings-win11-search.png`, `settings-win11-search-screen.png` (the results list), `settings-win11-accent-pink.png`, `panel-clipboard-long.png`, plus every Settings page (`settings-*.png`) and the earlier ones.

### To try it on your PC
1. Open Settings from the Ledge logo. On Windows 11 the background should show Mica (a soft tint of your wallpaper), with Windows' minimize, maximize and close buttons at the top right. Drag the empty title bar to move it.
2. Type "accent" in **Find a setting** and press Enter. Pick a colour, then switch back to "Use Windows accent colour" and change the accent in Windows Settings › Personalization › Colours: Ledge should follow.
3. Open Clipboard history with a long history and scroll the Earlier list.

## Changes

2.6.0_UI1 (UI only):
- Windows 11 look: Settings with Mica, content in the title bar with Back, NavigationView-style sidebar with an accent pill, WinUI SettingsCard-style cards, "Find a setting" (Ctrl+F).
- Accent colour: follows Windows live, or 12 colours / any #RRGGBB in Settings › Personalization.
- WinUI 3 light/dark colour tokens as theme resources; WinUI corner sizes.
- Clipboard history: virtualized Earlier list.
- Version shown with the UI suffix (installer, Settings, About).

2.6.0:
- Screen recording tool: area or full screen, microphone and device audio (mixed, with volumes), pause/resume, countdown, indicator, MP4 (H.264 + AAC) by Windows' encoder, result window (play, rename, save a copy, share, show, delete), recordings list, settings.

2.5.0:
- Screenshot tool: area or full screen, delay, preview (save, save as, copy, edit, extract text, share, show, delete), gallery, settings.
- Screen text (OCR) tool: area, full screen, picture file, clipboard or dropped picture; Windows OCR with automatic language; editable result, extract again, history, settings.
- Settings: Storage & permissions page; General gains notifications, opening page and Reset all; About & support gains help, privacy, terms and updates.

2.4.0:
- Keep Awake tool: Off, Indefinite, Timed, Until; presets and your own; countdown on the bar; Extend, Reset; separate display option; battery and plugged-in rules; warning before the end; history; Settings › Keep Awake.
- Screen ruler tool: move, stretch, turn to any angle; px, mm, cm, inches; pointer readout and marker; calibration; colour, opacity, size; Settings › Screen ruler.

2.3.0:
- Settings › AI Models (replaces Settings › AI writing; key, endpoint and model moved over, still encrypted): hardware, model per task with Test, cloud API / Ollama / LM Studio connections, search and filters by category and source, on/off per model, details.
- Local models: models folder, import (optionally copied) and folder scan for GGUF, ONNX and Safetensors (headers only, pickles refused), Add to Ollama.
- ONNX Runtime with DirectML inside Ledge: chosen ONNX models are used by Background › Detect subject and the Magic Eraser.

2.2.0:
- Image editor free workspace: zoom to cursor, pan (middle button, Space, Hand tool, trackpad), Fit / 100% / Reset, toolbar; several pictures as layers, multi-select (box, Shift/Ctrl + click), move together, align and distribute, copy / cut / paste / duplicate / delete, Picture area or Whole canvas when saving.
- Crop: Add custom ratio (Width × Height, named automatically, no duplicates, × to remove, kept in settings).

2.1.0:
- Image editor: one layer system (Layers panel with select, rename, hide, lock, reorder, duplicate, delete, merge down, opacity; saved per picture; one undo history), Drawing & Elements (text, brush/eraser, line/arrow, 11 shapes, colour picker, move/resize/rotate handles), Background (detect subject, select background, selection brush, invert, refine, remove/blur/colour), Magic Eraser (content-aware fill at full resolution, progress, cancel, compare, retry, one layer per removal).
- Manage tools: pinned tools listed together on top, others below in order, turned-off last.
- Fix: Maximum view popup placed from the current screen area after Reserve Screen Window is turned off. Height % disabled while reserved.

2.0.0:
- Maximum view tabs: × closes every tab (it sat inside the tab button before), tabs wrap instead of scrolling out of view, empty state.
- Tab Groups (up to 5 tools, dropdown, state kept, last tool remembered); the default Clipboard group replaces the fixed Clipboard History and Copy Deck tabs.
- App launcher renamed Launcher: App Groups (now with Ledge tools, no duplicate app instances) and Tab Groups; create, edit, icon, reorder, duplicate, delete; the data file is versioned and upgraded with a backup.
- Reserve Screen Window setting for Maximum view; pop-ups open beside it.
- Clipboard: Ledge's own Copy buttons (image editor, Image tool, Color picker, QR) recorded; no loops from pastes or restores; retry when a browser holds the clipboard; Explorer files as one item with a preview and size; a pasted picture file also pastes as a picture.
- Crop: 8 handles, ratios Free, Original, 1:1, 4:3, 3:4, 16:9, 9:16, 3:2, 2:3 and Custom; Shift keeps the shape, Alt resizes from the centre. New Perspective crop.

1.9.0:
- Maximum view: side panel with Clipboard History, Copy Deck and + tool tabs; left/right, width, height; saved.
- Settings › Home dashboard with every tool, use counts and shortcuts.
- Image tool: thumbnails, batch add, Paste (clipboard and history), preview window with expected and final sizes, editing canvas, Copy on every result.
- Fixed compression (it often did nothing), PDF (one picture, page sizes, smaller files) and smoother resizing.

1.8.0:
- Fix: Manage tools switches in the Turned off list work again.
- Minimize / Maximize animate in place (no jump to old saved places).
- Hover reveal and fade timers limited to 2–10 seconds.

1.7.0:
- Hide / Unhide toggle on the island, in the right-click menu and in the tray; a hidden island stays clickable; hover timer fixed.
- Minimize shows a square with a 2×2 grid icon (no logo); Maximize button on hover; hovering never expands it.
- Hide and Minimize are fully independent; temporary reveals never change the Hide setting.
- "Circle visibility" setting removed (the square is normal unless hidden). Hidden opacity is at least 5%.

1.6.0:
- Floating island: drag anywhere, horizontal or vertical, free / edge / corner snapping, saved position.
- Hide (transparency with hover reveal and fade timers) and Minimize (round button, auto-minimize optional and off by default), independent of each other.
- Settings reworked for floating; reserve-space and alignment are kept for when you dock again.
- Fix: turning a tool back on in Manage tools now puts it back on the bar. Turned-off tools have their own section and right-click Turn on / Turn off.


1.5.0:
- Smart bar: recently used and busy tools come to the front for a set time (timer line, reset on use, cap), then go back to All tools. Kept tools are always shown, with keep/unkeep from the right-click menu, the popup header or Settings.
- The clipboard strip on the bar shows only recent copies (time limit, up to 20 items), scrolls sideways, and animates items in and out.
- Fluent popups: compact header with pin, settings and close; screen-based size; hover-only card actions; less-used actions in … menus.
- Clipboard popup: filter chips, a sideways-scrolling row of recent cards, and a compact list of earlier items.
- All tools grid split into In use now, Kept on the bar and More tools.
- New Personalization settings for every timer and limit, plus animations on/off. Nothing removed.

1.4.0:
- New Copy Deck: bar chip, popup, multiple decks, sequential Paste Entire Deck with progress, stop and error reporting, Paste next and Copy all as text fallbacks, six shortcuts with conflict checks, and a Settings › Copy Deck page with storage management.
- Shortcuts can now use arrow keys.

1.3.0 (after looking at WindowSill on your PC):
- Personalization page like WindowSill's: backdrop style (same as taskbar / acrylic / solid), corner style (flat / rounded), bar position, bar size (small / medium / large), bar content (center tools, all-tools button, More button), and the tool list with Reset order and Enabled switches.
- Clipboard: compact mode (one popup instead of chips on the bar), "Maximum number of items", link to Windows clipboard settings.
- Reminders: "Notification mode" switch. Currency: favourites list with Add and Remove. About: What's new.
- More (…) menu now starts with What's new.

1.2.0 (from the real WindowSill screenshots you sent):
- Bar: compact by default (30 px, was 44), sits flush above the taskbar; text chips for clipboard items (links marked ↗); grid button at the start opens all tools; "…" button at the end opens the menu (all tools, settings, dock, hide, exit). Existing installs on the old default height move to compact once.
- Settings rebuilt: sidebar (General, Personalization, Manage tools, About, then one page per tool); each option is a card with icon, title, description and an On/Off switch or picker; changes apply immediately (no Save button).
- New: keyboard navigation (Win+Ctrl+1…9 opens the tool at that position), screenshot & recording protection for the whole bar and its panels.
- Fixes: clipboard search box no longer runs under the scrollbar; settings no longer clip the last row.

1.1.0 (from your feedback that things were missing and worked differently):
- New: actions on text selected in any app, shown on the bar.
- New: clipboard items on the bar, and a clipboard shortcut (Ctrl+Alt+V).
- New: floating bar style; reminder countdown rings; cover art in Now playing; clock stacked on side bars.
- New tools: upcoming meetings with Join buttons, find in text, zip/PDF/text-file tools.
- Settings: bar style, clipboard shortcut, items on bar, selection actions on/off. Existing settings are upgraded and the new tools are switched on.

1.0.0: first build.

## Source and rebuilding

Source: [`../../app`](../../app) (C#, .NET 8, Avalonia 11).
Rebuild on Linux with .NET 8 SDK, NSIS and Xvfb: `./build.sh <version> <output folder>`, e.g. `./build.sh 2.6.0_UI1 out` (the `_UI` suffix goes into the displayed version; the Windows file version stays numeric).
