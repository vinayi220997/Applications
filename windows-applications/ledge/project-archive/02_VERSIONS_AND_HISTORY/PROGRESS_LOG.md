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

## 2026-12-04 — v2.6.0_UI1 (Windows 11 look, UI only)
- Versioning: build.sh takes `2.6.0_UI1`; `<Version>` gets the number, `<InformationalVersion>` the full text; AppHost.Version reads InformationalVersion; NSIS `NUMBER` define for VIProductVersion/FileVersion.
- Ui/Win11Theme.cs: Win11 (WinUI 3 light/dark tokens as ThemeDictionaries: LedgeCardBackground/Stroke/Layer/SubtleFill/TextSecondary…; accent from Settings.AccentColor → Windows PlatformSettings AccentColor1 → #0078D4; sets SystemAccentColor + Light1-3/Dark1-3; LEDGE_TEST_ACCENT env stand-in; `Res()` binds DynamicResource in code), Win11Styles (nav, titlebar, settingscard, secondary).
- SettingsWindow: Mica + ExtendClientAreaToDecorationsHint (48 px title bar with Back, icon, version; drag/double-click), NavigationView pill, "Find a setting" (Core/SettingsSearch.cs; index built from a hidden indexOnly instance collecting Card/Header titles; Ctrl+F/F3, Enter, Esc), Back history (Alt+Left), cards = WinUI SettingsCard. Personalization › Accent colour picker.
- Hard-coded accents (#3B82F6/#0078D4) now Win11.Accent; bar rebuilds on AccentChanged.
- Clipboard Earlier list virtualized (ItemsControl + VirtualizingStackPanel in a 380 px ScrollViewer), no 200 cap.
- Tests: 1,202 unit (Win11UiTests), self-test 112/112 (4 UI1 steps). The OCR step needs `apt-get install tesseract-ocr tesseract-ocr-{eng,deu,fra,hin}`.
- Repo: PR https://github.com/vinayi220997/Applications/pull/2 (branch claude/ledge-2.6.0-ui1; app/ = UI1, versions/v2.6.0 = old app).

## 2026-12-06 — v2.7.0 (extensions, wallet, notes, downloads, alarms, spaces, bar sections, smaller installer)
- Request: "Development Prompt – Existing Application Improvements and New Features" (dev only; UI/UX in another thread; no Cinema 4D).
- Fixed pop-ups closing (Build deferred while a flyout is open; BarWindow.HoldPopup for pickers); alarm bugs (extra 08:00, "A" date format, unreadable buttons, fired alarms re-ringing at start).
- Screen text selection tools + deskew; window/screen capture; currency rework; alarm editor + full-screen alarm + Lottie.
- Extension system: Ledge.Sdk, ExtensionCatalog/Manager, .ledgeext packages, Settings › Extensions; built-ins Downloads (MV3 Chrome/Edge extension over native messaging), Password Wallet (AES-256-GCM, PBKDF2 600k, recovery key, auto-lock, secret clipboard), Secure Notes (ISecretVault). Guide: docs/EXTENSIONS.md (embedded).
- Spaces (Settings › Spaces, layers button) and bar sections (ToolsSection/InfoSection Position Left/Center/Right, Width Hug/Fill; BarSectionMath + BarSectionsPanel, scrolling); CenterTools migrated.
- Size: installer 65.0 → 49.3 MB (uncompressed single-file inside NSIS LZMA; debug-only files dropped). Fixed publish break NETSDK1152 (extension.json).
- Tests: 1,300 unit; self-test 127/127; new restart check (phase 2 run on the same data) passed. Windows build compiled, not run on Windows.
- Build: builds/v2.7.0 (README, DEVELOPMENT_LOG, EXTENSIONS.md, sample.tally.ledgeext); source/ledge-src-2.7.0.tar.gz.

## 2026-12-06 18:25 IST — v2.8.0 Profiles and Spaces delivered
- 2.7 "Spaces" renamed Profiles; real Spaces = bar containers (Hug/Fill + Left/Center/Right), panel position, profile space pinned first, More fixed last, per-space scrolling (2 px line + arrows), one tool per profile (default on), island max 75 %.
- 1302 unit tests, self-test 127/127 (48 layout combinations), restart check passed. Not run on Windows.
- builds/v2.8.0: setup 49.2 MB sha 97c36c30…; copied to Downloads\LS and verified. Source: source/ledge-src-2.8.0.tar.gz.

## 2026-12-09 IST — v2.8.1 (fix) + 2.9 plan sent
- Fix: Hug space (Date with seconds) scrolled although there was room; SpaceScroller now asks the row to re-measure when its tools grow past its size. New self-test "2.8.1 hug space…" (fails on 2.8.0 code). 1302 unit, 128/128 self-test, restart OK. Setup sha 6bd17e1a…, in Downloads\LS, verified.
- 2.9 plan (design/2.9-plan.md): all tools → extensions (pre-installed/optional), folder structure, wallet security questions, .ledgebackup, Google Drive, Chrome/Edge autofill. Waiting for answers. UI redesign later in another thread as 2.9.0_UI1.

## 2026-12-09 IST — v2.9.0 delivered
- Every tool is an extension (8 pre-installed, 22 optional + wallet/notes/companion), packages beside the exe, .ledgeext and .zip, per-extension README/GUIDE/CHANGELOG/package, CREATING_EXTENSIONS.md + template.
- Wallet security questions (3, needed 1–3, 3–48 h wait, answer again, shows master password); .ledgebackup with password or questions, restore on restart; Google Drive upload/list/restore/share-link (fake-server tested only); Ledge Companion for Chrome/Edge with password suggestions (real Chromium test).
- 1318 unit, 131/131 self-test, restart check 2/2. Two installers: Ledge-Setup-2.9.0.exe (sha 5495b77c…), Ledge-Setup-2.9.0-full.exe (sha b61ea143…), both in Downloads\LS, verified. Portable zips. Source: source/ledge-src-2.9.0.tar.gz. Not run on Windows. Not pushed to GitHub.

## 2026-12-09 IST — v2.9.0_UI1 delivered (UI/UX redesign)
- Panels stay open (ToolPanel window), design tokens + 8 colour themes, Appearance page, Fluent icons, steppers/segmented/tiles, micro-animations, all tool panels redesigned, Profiles & spaces live preview, Launcher "can't open" window (LaunchHealth) with warning badges, keyboard (Tab cycles in panels, arrows on choices), text clipping and panel-bottom cut fixes, docked bar keeping island width fix.
- 1326 unit, self-test 132/133 (launcher remove-click timing in the full run; fixed in source, passes alone), restart 2/2. Installers in builds/v2.9.0_UI1 (setup sha 79386df7…, full sha f90d8d27…). Source: source/ledge-src-2.9.0_UI1.tar.gz. Docs UI_UX_CHANGELOG.md, UI_UX_STATUS.md. Not run on Windows. Not pushed.

## 2026-12-10 01:20 IST — v3.0.0_preview1 delivered (3.0 audit fixes)
- Approved codes done: B1–B10 (B11 = A4, later), P1–P10, F1–F4 (per-space tool limit dropped after Q2), I1–I6, T1–T6. Notes: builds/v3.0.0_preview1/CHANGES.md.
- 1334 unit; self-test 136/136 in the dev run, 135/136 in the release run (2.8 layout step failed once on xvfb window resize timing; passed alone twice); restart 2/2. Installers sha 535c86a1… (normal), 58d75edf… (full), both in Downloads\LS, verified. Source: source/ledge-src-3.0.0_preview1.tar.gz. Not run on Windows. Not pushed.

## 2026-12-10 ~03:15 IST — v3.0.0_preview2 (fixes after the person tested preview 1)
- Person reported: mouse drag didn't work (only right-click moves), reserved space still wrong (recording: side panel one width from left edge), screen recorder "not working" (their Ledge recording has silent audio, 1918×1034), "DO OTHER UPDATE".
- Fixed: Settings drag (PointerMoved swallowed + capture-lost reset), bar drag without Alt; real-mouse xdotool self-test added. B4 root cause: installer taskkill /F → left-over appbar strips; now `Ledge.exe --exit`, left-over detection + Restart Explorer (toast + Settings › Bar), re-register on TaskbarCreated.
- 1334 unit, self-test 136/137 (2.8 layout step flaky on xvfb again), restart 2/2. sha 62d84eb5… / full 6cbdf94b…, in Downloads\LS, verified. Source: source/ledge-src-3.0.0_preview2.tar.gz.

## 2026-12-10 ~03:10 IST (3.0 after preview 2)
- A4 step 1: ToolGuard (broken extension named or turned off, never crashes Ledge). Committed.
- A5: action bus. Extensions get IActionBus via GetService; actions removed on stop. Built-in actions while their tool is on: clipboard.add, link.clean (new LinkCleaner), link.shorten, reminder.add, launcher.add-group. Companion route in Downloads extension: "actions-list" / "action-run" → "action-result". Unit 1341/1341; self-test step "3.0 actions" passes. Commit b163c01 + docs.
- Recorder: user's file had a silent sound track. Microphone is OFF by default (only device audio), so a voice is not recorded unless the Microphone switch in the recorder panel is on. Asked the user.
- Waiting: mockup OK (merges/widgets/browser), recorder answer, RC check on the PC.

## 2026-12-10 ~10:30 IST — 3.0.0_preview3 delivered
- Mockups 1–3 approved by the user (09:51 IST).
- Recorder root cause (from the PC's ledge.log): `lastThumb = TimeSpan.MinValue` → `now - lastThumb` overflowed on the first frame → every recording stopped after the countdown, empty mp4. Fixed; a failure with 0 frames now deletes the file and says why. `Ledge.exe --record-test <folder>` added.
- Side panel (B4): log shows strip reserved correctly (0,0,360,992) but the panel window ended at x=360. Fix: WM_WINDOWPOSCHANGING clamp to the strip + "side panel 1 s later" log line.
- Also in: ToolGuard, ActionBus (A5). publish/ was accidentally tracked in git → untracked.
- builds/v3.0.0_preview3: setup sha 4d675638…, full 41e13e2a…, both in Downloads\LS, sha checked. Unit 1341/1341; self-test 137/138 (same flaky 2.8 layout step). Source: source/ledge-src-3.0.0_preview3.tar.gz.

## 2026-12-10 ~17:00 IST — 3.0.0_preview4 delivered
- Preview 3 confirmed working on the PC by the user (recorder + side panel; log shows the clamp kept the panel at 0).
- M1–M9 + widgets: Core/ToolCategories.cs (9 categories), BarWindow.ShowCategoryPanel (tabs, opens on the clicked widget), Settings Home "Categories" view with one switch per category, "Pin to…" (any profile/space).
- Companion 1.2.0: context menu, popup actions, Alt+Shift+L / Alt+Shift+R, strong password on sign-up (W17); new permissions contextMenus + tabs.
- builds/v3.0.0_preview4: setup cee71b5a…, full 95793128…, in Downloads\LS, sha checked. Unit 1341/1341; self-test 138/139: the new categories step missed one real click while the bar was still moving (passes alone; test now clicks again). Source: source/ledge-src-3.0.0_preview4.tar.gz (before the test fix commit 7dbfd6b).

## 2026-12-10 ~18:30 IST — 3.0.0_preview5 delivered (Pinned / Smart)
- Mockup 4 approved: BarSpaceDef.Smart; Smart tools shown in their own space only while used/live/open; pin before ✕ in Profiles & spaces; Home Space popup (Pinned/Smart/Not here); existing tools stay Pinned, new adds Smart.
- New user rules (all threads): change to one tool → bump only that extension's version; test only what a change touches.
- Colour icons on soft tiles chosen → 3.0.0_UI1 next, show a sample first.
- builds/v3.0.0_preview5: setup f8d517ae…, full 12f16c26…, in Downloads\LS, sha checked. Full run 137/140: 3 older tests expected "unpin = out of the space"; updated to the new rule (commit 356d4de), all 3 pass now. Product code in the exe unchanged by that fix.
- Downloads not reaching Ledge on the PC: native host registered, but no history file → Chrome never connected; asked for the companion popup screenshot.

## 2026-12-10 ~18:45 IST: 3.0.0 preview 6 (app fixes from the person's recording)
- Downloads never reached Ledge on Windows: the native host's pipe client was synchronous, so its blocking read stopped every write (browser → Ledge). Now PipeOptions.Asynchronous (BrowserBridge.RunHost). Linux sockets are full duplex, which is why tests passed.
- Recording device sound: "Built-in COM has been disabled via a feature switch": BuiltInComInteropSupport=true in Ledge.App.csproj (NAudio WASAPI loopback).
- Only the 2.7 browser downloads self-test step was re-run (Linux, passed). Windows behaviour to be confirmed by the person.
- Setup e835a89a…, full 597297dd…, in Downloads\LS (sha checked). Source: source/ledge-src-3.0.0_preview6.tar.gz (commit 7fa0fe3).

## 2026-12-10 ~19:05 IST: 3.0.0_UI1 (tool icon styles), on top of preview 6
- Settings › Appearance › Tool icons: Normal / Colourful / 3D / Flat (LedgeSettings.IconStyle). Own tools: Core/ToolIconColours.cs + Assets/tool-icons/{3d,flat}/<id>.png (Microsoft Fluent Emoji, MIT; licence in installer/license.txt).
- Extensions: tools[].iconColor / icon3d / iconFlat; rules in Core/ToolIconRules.cs (PNG, square, 32-256 px, <=200 KB, inside package) and extensions/CREATING_EXTENSIONS.md + docs/EXTENSIONS.md › Tool icons. Sample Tally 1.1.0 shows all.
- Tested only: self-test "3.0 UI1 tool icon styles" (pass) + 45 settings/extension unit tests (pass).
- Setup 528520eb…, full 6cc6ca7f…, in Downloads\LS (sha checked). Source source/ledge-src-3.0.0_UI1.tar.gz (commit bb3ef94, branch ui1-colour-icons). Samples: design/3.0-mockups/5-*, 6-icon-styles-sample.png.

## 2026-12-10 ~21:00 IST: 3.0.0_preview7 built
- Approved mockups 7-9 built: search in All tools; per-extension "Sync data" switch + "What goes in this backup" list + guide section; recording Edit window (trim start/end, capture frame; recording ext 1.1.0).
- Refresh button in every tool's pop-up header and in the side panel; side-panel tabs now rebuild when brought to front (Deck stale bug).
- Side panel: shared cause of cut-off right edges (ScrollViewer padding made pages 10 px too wide) fixed; all 26 tools checked at 330 and 760 px. Downloads ext 1.2.0 (no fixed width/height).
- Settings: "LEDGE TOOLS" group + "THIRD-PARTY" group (only when installed); Home All tools gets a Third-party section.
- Self-test: 3 new p7 steps pass. Setup sha 287a5cba…, full dcf4af3b…. Source ledge-src-3.0.0_preview7.tar.gz. Not copied to PC (device offline). Trim/frame on Windows uses MediaComposition: only ffmpeg path tested here.
- 01:25 IST 12-11: user chose to keep Smart tools visible while they show a number; p7 rebuilt (setup 8a46e52c…, full 93a453cc…), copied to Downloads\LS, sha matches.
