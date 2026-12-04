# Ledge (WindowSill-style bar): progress log

Resume point: read this file, then `/mnt/project-files/rea/INSTRUCTION_LOG.md` (instruction 2) and `FEATURE_SPEC.md`.

## How to rebuild in a fresh container
1. `apt-get update && apt-get install -y dotnet-sdk-8.0 nsis xvfb imagemagick`
2. `mkdir -p /home/user/ledge && tar -xzf /mnt/project-files/ledge/source/ledge-src-<latest>.tar.gz -C /home/user/ledge`
3. `cd /home/user/ledge && ./build.sh <new version> /mnt/project-files/ledge/builds`
   (runs unit tests, Linux UI self-test, Windows publish, NSIS installer, writes `builds/v<version>/`)
4. Write `builds/v<version>/README.md` (features, changes, test results), snapshot source again, update this log.

Notes: Ubuntu's .NET SDK has no WPF/WinForms targets, so the UI uses Avalonia. Wine segfaults in this container, so Windows can't be exercised here.
Network: nuget.org works; Microsoft's dotnet download hosts and api.github.com are blocked.

## Log
- 2026-12-02 13:14 UTC: task received. 13:25: WindowSill found to be proprietary; terms forbid reverse engineering. Asked the person; coordinator relayed "next" = build an original app. No REA analysis of WindowSill.
- 13:20–13:30: toolchain: dotnet-sdk-8.0 + nsis via apt. WPF not possible (no WindowsDesktop SDK), Avalonia works for win-x64. Wine fails (segfault).
- 13:25: cloned MIT WindowSill extensions for behaviour reference only; spec in FEATURE_SPEC.md.
- 13:30–13:40: wrote Ledge.Core (logic), Ledge.App (Avalonia UI + Win32/WinRT platform layer), icon, NSIS script.
- 13:35: unit tests written by a Sonnet subagent: 650 cases, 3 library bugs found → fixed → 650/650.
- 13:41: Linux self-test 26/28 → fixed image panel crash; added sample data → 28/28; visual review found invisible calendar days → fixed.
- 13:45: dark theme self-test 28/28. Renamed visible "sills" wording to "tools".
- 13:47: **v1.0.0 built** → `builds/v1.0.0/` (installer, portable exe, README, tests). Source: `source/ledge-src-1.0.0.tar.gz`.

## Open items
- Real Windows test not done (needs the person's PC and OK). Run the self-test there, then fix what fails and build 1.0.1.
- Not implemented: calendar accounts, text finder, PDF/doc/video tools, terminal, selection-aware activation.
- 13:57 UTC: copied Ledge-Setup-1.0.0.exe to the person's PC (%USERPROFILE%\Downloads), SHA-256 verified. Not run or installed.
- 14:06 UTC: feedback: "lot of thing are missing, looking different, working not same". Self-test 1.0.0 on the person's PC: 37/37 (Win 11, 1920x1080 @100%); screenshots looked garbled (capture issue suspected).
- 14:10–14:22: 1.1.0: selection actions (UIA), clipboard chips + Ctrl+Alt+V, floating style, reminder rings, cover art, vertical clock, meetings (iCal), text finder, file/PDF/zip tools, new settings; settings migration (knownSills). Tests 899/899 (Sonnet added 249), Linux self-test 32/32, meetings Add button clipped → fixed.
- 14:22: **v1.1.0 built** → `builds/v1.1.0/`. Source: `source/ledge-src-1.1.0.tar.gz`. Not yet run on Windows. Live-screenshot check on the PC was denied (no one approved the control prompt).
- 18:10 UTC: 1.1.0 Windows self-test on the person's PC: 41/41 pass; text crisp. Fixed scroll padding (clipboard search under scrollbar, settings last row clipped) in source for next build. Person installed real WindowSill; tried to observe via computer use but it showed no bar/window/tray icon; asked for screenshots.
- 18:10 UTC: person sent screenshots of real WindowSill (saved in reference/). Observed: thin bar (~26px) directly above the taskbar; left grid icon, key chips (Ctrl, Esc), back arrow, clipboard items as text chips with tiny icons, "72 °F" conversion chip, links with ↗, "…" overflow at right. Settings: WinUI NavigationView sidebar (General, Personalization, Manage Extensions, Get WindowSill+, About; "Sills" section: AI Writing & Analysis, Clipboard History, Currency Converter, Media Control, Short Term Reminders, Universal Commands). Options are cards: icon, title, description, "On" + toggle right. General: Language, Start with Windows; Interaction: Keyboard navigation (Win+Ctrl+[Num]); Privacy: Screenshot & Recording protection (likely why it was invisible to capture earlier), Telemetry. Person pressed emergency stop on computer use: don't use their screen again unless they ask.
- 18:35 UTC: **v1.2.0 built** (compact bar, chips, tools grid, … menu, sidebar settings with cards/switches, instant apply, Win+Ctrl+N, capture protection). Tests 903/903, Linux self-test 33/33. Source: source/ledge-src-1.2.0.tar.gz. Not yet run on Windows.
- 18:20 UTC: looked at WindowSill live (person approved; WindowSill only, settings pages + bar menus, nothing changed). Personalization: App theme; Backdrop style (Same as taskbar); Corner style (Flat); Bar position; Bar size (Medium, "when not in touch mode"); Show the bar on every monitor (On); Automatically hide the bar (Off); Bar content: Center sills (Off), Show Win+Ctrl indicator (On), Show More button (On; else right-click empty spot); Manage Sills: Reset order, rows with drag handle, icon, name, per-sill monitor combo ("Show on every monitor"/"primary monitor"), toggle "Enabled". Sills: Media Control, Short Term Reminders, AI Writing & Analysis, Temperature/Currency/Dimension Converter, Video Helper, Clipboard History, Universal Commands (+app-specific). "…" menu: What's New, Settings, Exit. Clipboard icon click → small menu "Clear History"; items are plain text chips. Clipboard page: Compact mode (one popup instead of items on bar) Off, Maximum items 25, Hide passwords On, Open Windows clipboard settings ↗. Reminders: Notification mode toggle "Full-screen notification". Currency: Favorite currencies list (+ Add, name + code, delete). Media: "Show the media name and thumbnail". AI: General / AI Providers / Prompts subpages. Universal Commands: "+ Add command", empty state. Manage Extensions: list with author/version and buttons.
- 18:45 UTC: **v1.3.0 built** from live look at WindowSill (personalization, clipboard compact mode, reminders mode, currency list). Tests 903/903, self-test 33/33. Source snapshot saved.
- 18:36 UTC: could not copy 1.3.0 to the PC (device folder tools not offered to the session after computer use); person told to download from thread. LS folder holds 1.0.0 installer + 1.1.0 portable (hashes verified).
- 2026-12-03 02:57 UTC: copied Ledge-Setup-1.3.0.exe to %USERPROFILE%\Downloads\LS (sha256 verified, temp chunks removed). Not installed.

## 2026-12-03: v1.4.0 Copy Deck
- New files:
  - src/Ledge.Core/CopyDeck.cs: DeckStore, DeckRules, DeckPaster, IPasteTarget, HotkeyConflicts.
  - src/Ledge.App/CopyDeckService.cs: collection, paste runs, shortcuts.
  - src/Ledge.App/Ui/CopyDeckSill.cs: bar chip and popup.
  - tests/Ledge.Tests/CopyDeckTests.cs.
- Changed files:
  - Settings.cs: Deck* settings, the "deck" tool id, arrow keys in hotkeys.
  - IPlatform, WindowsPlatform, FallbackPlatform and Native: FocusPasteTarget, PasteTargetInFront, SendChordNow, WaitForModifiersReleasedAsync.
  - AppHost.cs: init, collect hook, apply settings.
  - App.cs: register and unregister hotkeys, flush on exit.
  - BarWindow.cs: hide the chip when the feature is off.
  - SettingsWindow.cs: Copy Deck page.
  - SelfTest.cs: 8 new steps.
  - Sill.cs: registration.
- Gotcha: never touch Dispatcher.UIThread before Avalonia starts. CopyDeckService.Raise guards on Application.Current, because Init runs in AppHost.Init before the app is built.
- Gotcha: setting Foreground = null makes text and icons invisible. Use ClearValue.
- Results: 951/951 unit tests, 41/41 Linux self-test. Windows not run yet.

## 2026-12-03: v1.5.0 smart bar + Fluent popups
- New files:
  - src/Ledge.Core/SmartBar.cs: ActivityTracker (per-tool last use, window, fraction) and SmartLayout (Arrange into active/pinned/background, RecentClips).
  - tests/Ledge.Tests/SmartBarTests.cs.
- BarWindow:
  - New _activeHost section and ArrangeActive(), run every tick and on Activity.Used. Nothing already shown moves while a flyout is open.
  - Timer line under active tools, and a ToolMenu (right-click) with keep on bar and settings.
  - ShowPanel(id) brings a background tool to the front before opening its popup. Without that, the popup has no anchor and renders at zero size.
  - New PanelHeader and screen-based PanelSize; All tools grid split into sections.
- Ui.cs:
  - New Motion helper (In, Out, RevealOnHover).
  - U.Card now uses the "card" style class (hover highlight in App.cs styles); FlyoutPresenter gets a Fluent style.
- Settings: SmartBar, PinnedSills, ActiveToolMinutes, MaxActiveTools, ClipboardVisibleMinutes, Animations. ClipboardItemsOnBar is now 0–20, default 8.
- Sill.IsLive: overridden for media, meeting, browser, selection, meetings, reminder, pomodoro and deck.

## 2026-12-03 19:12 UTC — v1.6.0 (floating island + Manage tools fix)
- New Bar position "Floating": draggable island, horizontal/vertical, Free / Snap to edge / Snap to corner, position saved as a screen fraction.
- Hide (transparency, 3 s hover reveal / 3 s fade, click reveal, auto-transparency switch) and Minimize (round button, own saved place, optional auto-minimize, off by default), independent.
- Settings: reserve space and center tools greyed out while floating, values kept for docking again; floating-aware descriptions; Floating section.
- Fix: re-enabling a tool in Manage tools now pins it back on the smart bar; Turned-off sections; right-click Turn on/off.
- Tests: 993/993 unit, 59/59 Linux self-test. Not run on Windows.
- Installer copied to %USERPROFILE%\Downloads\LS\Ledge-Setup-1.6.0.exe, sha256 5751ab50…0bbc verified.
- Source: source/ledge-src-1.6.0.tar.gz

## 2026-12-03 — v1.7.0 (floating island bug fixes)
- Hide/Unhide toggle on the island (was Hide-only), right-click and tray safety net; hidden island stays clickable (first click no longer swallowed); hover timer starts when hiding with the pointer already on the island; Windows polls the real cursor.
- Minimize: square with 2×2 grid icon (no logo); Maximize button on hover (at once when visible, after 3 s reveal when hidden); hover never expands.
- Hide and Minimize fully independent; reveals never change the Hide setting. Circle visibility setting removed; hidden opacity ≥ 5%.
- Tests: 998/998 unit, 66/66 Linux self-test (10 combination steps, pointer simulated). Not run on Windows.
- Installer in %USERPROFILE%\Downloads\LS\Ledge-Setup-1.7.0.exe, sha256 0bb1415d…f3ad verified. Source: source/ledge-src-1.7.0.tar.gz

## 2026-12-03 — v1.8.0
- Fix: Manage tools "Turned off" switches were greyed out (ToggleSwitch is a Button, caught by the loop disabling pin/move buttons). Test now checks the switch is enabled.
- Minimize/Maximize morph in place (0.24 s size+position animation, centre kept, edge/corner kept); no jump to old saved places.
- Hover reveal / fade timers limited to 2–10 s.
- 998/998 unit, 66/66 self-test. Installer in Downloads\LS, sha 7c315c92…030a verified. Not run on Windows.

## 2026-12-03 22:15 UTC — v1.9.0 (upgrade spec sections 1–4)
- Maximum view side panel (SidePanelWindow): right default, bottom-anchored, width drag 320–1000, height %, fixed Clipboard History + Copy Deck tabs, + adds any tool as a tab, close/move/close others/back to pop-up, saved. Maximum button in every pop-up header.
- Settings › Home dashboard (SettingsWindow.Home.cs): stats, quick open, tool cards with use counts (ToolUses/ToolLastUsed), shortcuts, on/off; full shortcut list.
- Image tool rewritten (Ui/Images/): thumbnails, batch, Paste (clipboard/Explorer files/history), preview window (original, settings, expected, final), editing canvas (crop/rotate/flip/straighten/skew/stretch/resize/adjust/looks, undo), Copy on results. Core: ImageJobs.cs, PngOptimizer.cs (palette PNG), ImageEdit.cs.
- Fixed: compress often did nothing (lossless default), PDF needed 2+ images and was huge, jagged big downscales.
- 1,032/1,032 unit, 79/79 self-test. In Downloads\LS, sha fcbcfc85…f829 verified. Not run on Windows.
- PowerToys/Hex analysis is in a separate thread (Hex = Anomaly's voice dictation app).

## 2026-12-04 04:45 UTC — v2.0.0 (master update, phase 1)
- SidePanelWindow tabs rebuilt: tab = Border with sibling select / dropdown / × buttons (no nested buttons); WrapPanel instead of a horizontal scroller; tab keys are tool ids or "group:<id>"; empty state. Settings.TabsVersion 2 migrates the 1.9 fixed tabs to "group:clipboard".
- Core/Launcher.cs: versioned launcher.json {version 2, appGroups, tabGroups}; v1 list is migrated and backed up as launcher.v1.json; default Clipboard Tab Group; 5-tool limit; LaunchKind.Tool. LauncherSill rewritten (main view cards + App/Tab group editors). IPlatform.FocusRunning avoids duplicate app instances.
- Reserve Screen Window (Settings.ExpandedReserve): IPlatform.ReserveSide/ReleaseSide (second Windows app bar); BarWindow.AvoidSidePanel moves pop-ups via LedgeFlyout.Inner.HorizontalOffset.
- Clipboard: SetClipboardText/ImageAsync(addToHistory); Windows watcher records Ledge's own copies unless the clipboard sequence number matches a quiet (restore/paste) write; busy-clipboard retry; Files items get ThumbFile + FileBytes; AppHost.RecordCopy.
- Crop: Core CropMath (Drag, HitTest, Presets) with 8 handles, ratios + custom, Shift/Alt; PerspQuad + ImageEdit.Perspective/Homography; editor perspective mode.
- Self-test uses xdotool real clicks/drags (installed in the container), LEDGE_SELFTEST_ONLY filter; build.sh self-test timeout 600 s.
- 1,063/1,063 unit, 85/85 self-test. Not run on Windows. Decision: background tools / Magical Brush = built-in classic methods now, models optional later (Phase 3).

## 2026-12-04 — v2.1.0 (image editor layers, background, Magic Eraser, popup fix)
- Core/Layers.cs: LayerDoc (bottom-first EditLayer list + PNG assets by hash; JSON without assets), LayerKind Text/Brush/Line/Shape/Background/MagicEraser/Image, LayerGeometry (bounds, hit, translate, scale, rotate), LayerRenderer (all shapes, text with outline/background, brush with soft edge/eraser/highlighter/spray, dashed lines with caps, background remove/blur/colour by mask, patches).
- Core/Selection.cs: PixelBuf (straight RGBA read/write, box mean) + SelectionMask (brush add/subtract with hardness, feather, invert, resize, PNG, AutoSubject = border colour model + k-means rounds + main component + hole fill + guided-filter refine).
- Core/Inpaint.cs: multi-scale PatchMatch + weighted voting with Wexler confidence, parallel bands; region = hole bbox + margin, work ≤1000 px, soft-edged RGBA patch at full res. Bug found and fixed: Dilate overflowed with int.MinValue sentinels.
- ImageEditState.Layers holds the LayerDoc JSON → one undo history. ImageEditorWindow is now partial; ImageEditorWindow.Layers.cs has the tabs (Drawing & Elements, Background, Magic Eraser), Layers panel, canvas tools/handles, render caches, full-res eraser, merge down, sidecar project in %LOCALAPPDATA%\Ledge\edits\<hash>. ColorField.cs = colour picker.
- Manage tools: SettingsWindow.ManageToolsOrder groups Pinned / Other / Turned off. Popup fix: IPlatform.WorkArea/PlaceWindow (Windows: MonitorFromWindow + GetMonitorInfo rcWork, SetWindowPos); re-place after release (+250/900 ms). Height % disabled while reserved.
- Tests: 1,089 unit (26 new in LayersTests), self-test 4 new steps (real xdotool drags). build.sh self-test timeout 900 s.

## 2026-12-04 — v2.2.0 (free workspace, saved crop ratios)
- ImageEditorWindow.Canvas.cs (new): view state separate from the picture (_s, _ox/_oy, fit modes), wheel zoom to cursor, middle/Space/Hand pan, pinch, Fit/100%/Reset, toolbar, Add pictures (LayerKind.Image), multi-select (_sel set, marquee, Shift/Ctrl), move together, align/distribute, copy/cut/paste (internal layers vs clipboard image by time), arrow nudge, "Picture area / Whole canvas" save area (ContentBounds; whole canvas forces PNG).
- Crop: CropMath.RatioName/Reduced/TryAddRatio/CleanRatios, Settings.CustomCropRatios; ratio list + Width/Height + Save ratio + chips with ×.
- Bugs fixed during testing: Paste overflowed DateTime.MinValue.AddSeconds(-1) with empty clipboard history; layer thumbnail blank for pictures outside the picture area; status Output now shows whole-canvas size.
- Tests: 1,100 unit (CustomRatioTests new), 3 new self-test steps with real xdotool wheel/middle-drag/Shift-click.

## 2026-12-04 — v2.3.0 (AI Models, local models)
- Core/AiModels.cs: AiConnection (OpenAI-compatible / Ollama / LM Studio, KeyProtected via Platform.Protect), AiModel (category, source, capabilities, details, OnnxKind, CanDo(task)), AiModelStore (models.json, task defaults, MigrateAiWriting moves Settings.AiApiKeyProtected once), ModelDiscovery (/models, /api/tags + /api/show, /api/v0/models → /v1/models), OllamaImporter (HEAD/POST /api/blobs/sha256, /api/create with files).
- Core/LocalModels.cs: GGUF kv reader, Safetensors header + config.json, minimal ONNX protobuf reader (inputs/outputs/opset), Classify → Segmentation/Inpainting, Scan (pickles refused), CopyInto.
- Core/OnnxModels.cs: OnnxEngine (Microsoft.ML.OnnxRuntime.Managed 1.24.4; App uses .DirectML on Windows, CPU package on net8.0), session cache, Segment, InpaintModel plugged into Inpaint.Fill(model:).
- App: Platform/Hardware.cs (registry CPU, GlobalMemoryStatusEx, DXGI EnumAdapters1 vtable, SetupAPI ComputeAccelerator class for NPUs; /proc fallback). SettingsWindow.Models.cs replaces AiPage (id "ai"). AppHost.AiWriteAsync used by SillsC/SillsD. Editor Background/Magic Eraser use the task model.
- Tests: 1,132 unit (real PaddleOCR/Silero ONNX in tests/Ledge.Tests/Models); self-test 96/96 with tests/selftest/ollama_standin.py and real llama.cpp (pip llama-cpp-python[server], built from source in the container) on tests/selftest/ledge-test-tiny-llama.gguf (make_test_gguf.py).

## 2026-12-04 — v2.4.0 (Keep Awake, Screen ruler)
- Core/KeepAwake.cs: AwakeOptions (defaults, custom presets, startup, plugged-in, battery, warning, history, Last* for resume), KeepAwake (Start/Stop/Shutdown/Extend/Reset/SetDisplay/Tick/Restore, presets, JSON history ≤200 and HistoryDays). Bug found by tests: Restore read LastMode after Start() had overwritten it.
- Core/Ruler.cs: RulerOptions, RulerMath (Ticks with 3 px / 40 px rules, Format, PxPerMm order, Calibrate, KnownObjects). Pixel ticks changed to 5 px steps (2 px were always hidden).
- Platform: SetKeepAwake (SetThreadExecutionState), GetPowerState (GetSystemPowerStatus), MonitorPxPerMm (HORZSIZE), SetWindowShape (CreatePolygonRgn + SetWindowRgn). Fallback records AwakeRequest/LastShape; LEDGE_TEST_POWER / FallbackPlatform.TestPower.
- UI: SillsE.cs KeepAwakeSill/panel; SillsF.cs RulerSill/panel + RulerWindow (drag move, ↔ stretch keeping grab offset, ⟳ turn with snap, marker, readout, keys, context menu); SettingsWindow.Tools.cs pages "awake" and "ruler". Panels save with Settings.Save() (AppHost.SaveSettings rebuilds the bar and closes the popup).
- Tests: 1,157 unit (KeepAwakeRulerTests), self-test 101/101 (3 new steps with real xdotool clicks/drags/keys; manage-tools step fixed for the new "Screen ruler" sidebar page with the same name).

## 2026-12-04 — v2.5.0 (Screenshot, Screen text, Storage & permissions)
- Core/Capture.cs: ScreenshotOptions, OcrOptions, OcrOutcome (Confidence), OcrHistory (pictures in DataDir/ocr), OcrText (Clean, Score with accent bonus, Best by confidence or score, FromTsv), Screenshots (NewPath, Save, List, Box, Crop, PrepareForOcr ×2/×3), StorageUsage.
- Platform: CaptureScreen (Windows GDI BitBlt+CAPTUREBLT, alpha fixed; X11 `import`), OcrLanguages/RecognizeAsync (Windows.Media.Ocr under #if WINDOWS; Tesseract TSV stand-in), Share (DataTransferManagerInterop), Recycle (VB FileSystem), Permissions (ConsentStore microphone).
- UI: Ui/Capture.cs (CaptureService, AreaOverlay with frozen screen, CapturePreviewWindow, ScreenTextWindow), Ui/SillsG.cs (ScreenshotSill, ScreenTextSill), SettingsWindow.Tools.cs pages screenshot/ocr/storage; General: notifications (Toast gate), Settings opens on last page, Reset all (AppHost.ResetSettings); About & support: help/privacy/terms/updates.
- Bugs found by tests: ScreenTextWindow emptied the entry on first load (Commit before text shown); auto language chose German for French (fixed with Tesseract confidence + accent bonus).
- Tests: 1,172 unit, self-test 106/106 (tesseract-ocr eng/deu/fra/hin installed in the container).

## 2026-12-04 — v2.6.0 (Screen recording)
- Core/Recording.cs: RecordingOptions, RecordingClock (pauses left out), RecordingMath (OutputSize even, Bitrate, NewPath, List, BgraToNv12 BT.601), AudioConverter (float/16/24/32-bit, any channels → 48 kHz stereo, linear resampling across buffers), AudioMixer (gains, silence fill, clip, backlog cap).
- Platform/WindowsRecorder.cs (#if WINDOWS): GDI BitBlt/StretchBlt (HALFTONE) + DrawIconEx pointer → NV12 → MediaStreamSource (video + 48 kHz PCM) → MediaTranscoder MP4 H.264/AAC (HW accel); NAudio.Wasapi 2.2.1 WasapiCapture (mic) + WasapiLoopbackCapture (device); audio paced in 20 ms blocks by the recording clock. Platform/Recorder.cs: IScreenRecorder + FfmpegRecorder stand-in (x11grab segments per pause, concat; sine as device audio).
- UI: Ui/Recording.cs (RecordingService, RecordingIndicator excluded from capture, RecordingDoneWindow, RecordingSill "record"), Settings page "record". App.Exit finishes a running recording.
- Bugs found by the self-test: Pause deadlocked (sync wait on UI context → Task.Run), FFmpeg stand-in's LastFrame was disposed twice (now returns a copy).
- Tests: 1,184 unit, self-test 108/108.
