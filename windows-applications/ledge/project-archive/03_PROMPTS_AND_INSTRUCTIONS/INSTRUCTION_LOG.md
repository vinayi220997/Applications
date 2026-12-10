# Ledge: instruction log

Every instruction given for Ledge, in order, with what was built for it. Times are UTC unless marked IST. Copied from the project's instruction log (the earlier REA setup steps are left out).

## Instruction 2: Recreate WindowsSill (2026-12-02 13:14 UTC)
"Use REA to analyze the original WindowsSill application and recreate it as a functional Windows application", with a Windows .exe installer, a versioned folder per build (exe + README), instruction and progress logs, cheap models for easy steps.

### Step 1: Identify WindowsSill (done, 13:25 UTC)
- WindowSill (getwindowsill.app) is a proprietary freemium command bar for Windows 10/11 by Etienne Baudoux / Veler, LLC, distributed through the Microsoft Store (9PG6CJPXTPZ0).
- Its Terms & Conditions (https://getwindowsill.app/terms-conditions, section 11) say users must "Not reverse engineer, decompile, or disassemble the Application".
- The extensions (github.com/WindowSill-app/Extensions) and the SDK (NuGet WindowSill.API) are MIT licensed.
- STOPPED before any REA analysis of the main app. Asked the person to choose: clean-room original app built from public feature descriptions and the MIT extension sources, or stop.
- Public feature list: dockable bar on any screen edge; clipboard history (password hiding); reminders (full-screen/toast); media + Teams meeting controls; URL shortener + QR code; image resize/convert/compress; AI text actions; app launcher groups; performance counter (CPU/RAM/GPU); unit/currency converter; browser zoom; color picker; Pomodoro timer; calendar.
- 13:17 UTC: the person answered "next" (relayed by the coordinator), taken as option 1: build an original app, no decompiling.
- Built "Ledge" v1.0.0, an original WindowSill-style bar. Details and resume steps: /mnt/project-files/ledge/PROGRESS_LOG.md. Build: /mnt/project-files/ledge/builds/v1.0.0/.
- Pending: testing on the person's real Windows PC (needs their OK before installing anything there).

## Instruction 3: "it is good but... lot of thing are missing... looking different and working not same... pleas go on" (2026-12-02 14:06 UTC)
- Same rules: no decompiling WindowSill; Ledge keeps its own name and look.
- 14:22 UTC: built v1.1.0 (/mnt/project-files/ledge/builds/v1.1.0/). Next: run 1.1.0 self-test on the person's PC (needs OK), get their specific gaps or screenshots.
- 2026-12-02 18:04 UTC instruction 4: person installed real WindowSill; observe it and match UI/behaviour. Built v1.2.0 from their screenshots.
- 2026-12-02: v1.3.0 built from live observation of WindowSill on the person's PC; installer copied to Downloads\LS on their PC.

## Instruction 5: add Copy Deck (multi-item clipboard collection and sequential paste) (2026-12-03)
- Built into v1.4.0 on top of 1.3.0; existing features unchanged.
- Default shortcuts Ctrl+Alt+Shift+C/D/V/P/N/Right instead of the suggested Ctrl+Shift+C/D/V (those clash with browsers, Office, terminals).
- 03:57 UTC: v1.4.0 built (/mnt/project-files/ledge/builds/v1.4.0/): 951/951 unit tests, 41/41 Linux self-test. Not yet run on Windows.

## Instruction 6: smart, minimal Windows 11 Fluent redesign of the panel (2026-12-03 04:20 UTC)
- Read "panel" as the Ledge bar plus its popups, and "applications" as Ledge's tools (not other Windows apps).
- 04:35 UTC: v1.5.0 built (/mnt/project-files/ledge/builds/v1.5.0/). 963/963 unit tests; 48/48 Linux self-test at 1600x900 and at 1280x720. Not yet run on Windows.

- 2026-12-03: "Floating Island Panel – Complete Feature Requirements" (floating bar position, drag, orientation, snap, Hide, Minimize, settings rework, persistence) → Ledge 1.6.0.
- 2026-12-03: "in manage tool i was Disable some tool i am un able to enable it. check it once" → fixed in 1.6.0.
- 2026-12-03: "Floating Island – Bug Fixes and Behaviour Improvements" (Hide stuck, 2×2 grid square for Minimize, hover Maximize, independent states, 10-case tests) → Ledge 1.7.0.
- 2026-12-04 02:13 IST: Manage tools turned-off switches don't work; smooth in-place minimize/maximize transition → 1.8.0.
- 2026-12-04 02:16 IST: hover/fade seconds configurable, min 2 max 10 → 1.8.0.
- 2026-12-04 03:17 IST: "Application Upgrade – Feature Enhancements and Development Plan": Maximum view with tabs, Settings Home, Image tool upgrade + editing canvas + fixes + Copy (→ 1.9.0); PowerToys/Hex analysis and roadmap (separate thread, no implementation yet).
- 2026-12-04 09:40 IST: "MASTER APPLICATION UPDATE & DEVELOPMENT INSTRUCTIONS" (two specs merged: tab X fix, Clipboard tab with dropdown, Reserve Screen Window, clipboard audit, crop handles/ratios/perspective crop, layers/brush/text/shapes, background tools, Magical Brush, Models, AI Configuration, Launcher with App Groups and Tab Groups). Overlaps merged (2.2 = default Clipboard Tab Group; AI writing moves into AI Configuration). Phased: Phase 1 → 2.0.0 (tabs, Tab Groups, Launcher, reserve, clipboard audit, crop, perspective crop); Phase 2 layers/brush/text/shapes; Phase 3 background/Magical Brush/Models/AI Configuration. Decision asked: how AI-dependent image features work (recommended built-in classic methods + optional models later).
- 2026-12-04 03:33 IST: add OpenWhispr (installed) and Wispr Flow (website) to the PowerToys/Hex comparison; note any other copies found → added to the roadmap doc (https://claude.ai/artifact/DWPyaSMJLdUTgUJRbrFqJY); also found Whisper Local, SpeakoFlow leftovers, "nod".
- 2026-12-04 10:30 IST: complete feature list of all compared apps, what Ledge can integrate and how, new/advanced ideas (AI, automation, reporting), development plan/priorities, and feasibility of a browser/app download tracker (status, progress, completion, failure; browsers; permissions) → same doc.
- 2026-12-04 11:32 IST: "Development Update Instructions – Image Editor, Personalization & Popup Window Bug Fix": pinned tools together on top in Manage tools; Drawing & Elements (text, brush, line, shapes) as editable layers with a layers panel; Background section (remove / blur / colour, subject and background selection, selection brush, non-destructive); one layer system; popup position after Reserve Screen Window is turned off; Height % disabled while reserved; Magic Eraser that reconstructs content (not a colour fill). Existing code checked first: none of the layer/drawing/background/eraser features existed. Built offline (classic methods, per the earlier decision) → Ledge 2.1.0.
- 2026-12-04 13:53 IST: "Final Application Development Instructions": infinite canvas / free workspace (zoom, pan, Fit/100%/Reset, Hand/Selection, several pictures as layers, multi-select, copy/paste, align/distribute; navigation never changes the picture), Settings › AI Models (categories, search, enable, API connections, task defaults, only real models actually used), local models (GGUF/ONNX/Safetensors import and scan, Ollama, LM Studio, ONNX Runtime, Windows ML, CPU/GPU/NPU detection), crop Add Custom Ratio (Width + Height only, auto name, no duplicates, × to remove, persistent). Phased: 2.2.0 = workspace + custom ratios; 2.3.0 = AI Models + local models.
- 2026-12-04 15:05 IST: delivered 2.2.0 (workspace + custom ratios) and 2.3.0 (AI Models page, connections, local models, hardware detection, ONNX Runtime/DirectML, models wired to AI writing, subject detection, Magic Eraser).
- 2026-12-04 15:52 IST: "Complete Application Development Instruction": Screen Text (OCR), Keep Awake (PowerToys Awake reference), Screen Ruler, Screenshot and Screen recording, Main Settings (general, tools, storage & permissions, about & support), no placeholders. Plan: 2.4.0 Keep Awake + Ruler; 2.5.0 Screenshot + OCR + storage/permissions/privacy pages; 2.6.0 recording. Left out and said so: app language picker, check for updates (no update server).
- 2026-12-04 16:50 IST: built 2.4.0 (Keep Awake + Screen ruler).
- 2026-12-04 17:00 IST: built 2.4.0 (delivered) and 2.5.0 (Screenshot, Screen text OCR, Storage & permissions, General/About additions).
- 2026-12-04 17:25 IST: built 2.6.0 (Screen recording); the 4-tool instruction is complete (2.4.0–2.6.0).
- 2026-12-06 09:55 IST: "Development Prompt – Existing Application Improvements and New Features" (bugs, Screen Text, screenshot/recording, currency, alarms, extension system + browser downloads, Password Wallet, Secure Notes, Parallel Space settings, installer size, testing, docs) → Ledge 2.7.0 built (installer 49.3 MB, 1,300 unit tests, 127/127 self-test, restart check).

- 2026-12-06 16:44–17:53 IST: "space" = bar container; 2.7 spaces → profiles; confirmed mockups and answers → built Ledge 2.8.0 (delivered 18:25 IST).

- 2026-12-09 00:04 IST: Hug date space scrolls with seconds (fixed in 2.8.1); tools → extensions (.zip packages, pre-installed vs manual, per-extension README/guides, creation guide, browser-extension folders; no GitHub push until told); wallet security questions; backup file; Google Drive backup/sync; Chrome-like password suggestions; UI redesign after features in a separate thread (_UI version).

- 2026-12-09 01:43–01:48 IST: answers for 2.9: accept .ledgeext and .zip; pre-installed set + a "full" installer with everything; versioned extensions, updates keep data; questions 3 by default, setting for 1 or 2; backup password main, questions with waiting period (3–48 h) then answer again; optional "Google sign-in before export"; one combined Chrome/Edge companion; show forgotten master password after recovery. Built and delivered Ledge 2.9.0.

2026-12-10 00:15–00:27 IST (Ledge 3.0): person approved F1–F4, I1–I6, T1–T6, A1–A7 ("do it your best way"); Q1 = side panel left/right, Q2 = no per-space tool limit, Q3 = Remote Control test OK, Q4 = M1–M9 approved. 01:20 IST v3.0.0_preview1 delivered to Downloads\LS.
