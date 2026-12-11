# Version history

Every Ledge version at a glance. "Windows run" says whether that build was run on a real Windows PC; all builds were unit-tested and UI self-tested on Linux before release.

| Version | Date | Highlights | Unit tests | UI self-test | Windows run |
|---|---|---|---|---|---|
| [3.0.0 preview 7](releases/previews/v3.0.0_preview7) | 2026-12-10 | **In development.** Pinned/Smart tools, categories, search, icon styles, Sync data, recording Edit, Windows fixes | 1341 (preview 4) | new steps pass | Partly (recording, side panel, downloads confirmed) |
| [2.9.0_UI1](releases/v2.9.0_UI1) | 2026-12-09 | New look: panels stay open, 8 colour themes, modern controls, redesigned tool panels, Launcher missing-item window (UI only) | 1326/1326 | 132/133 ¹ | Not yet |
| [2.9.0](releases/v2.9.0) | 2026-12-08 | Every tool is an extension (8 pre-installed, 22 optional), Wallet security questions, encrypted backups, Google Drive, Chrome/Edge password suggestions | 1318/1318 | 131/131 | Not yet |
| [2.8.1](releases/v2.8.1) | 2026-12-08 | Fix: Hug space scrolling when its content grew | 1302/1302 | 128/128 | Not yet |
| [2.8.0](releases/v2.8.0) | 2026-12-06 | Profiles & Spaces on the bar | 1302/1302 | 127/127 | Not yet |
| [2.7.0](releases/v2.7.0) | 2026-12-06 | Extensions, Downloads + browser extension, Password Wallet, Secure Notes, Alarms, capture modes, currency rework, smaller installer | 1300/1300 | 127/127 | Not yet |
| [2.6.0_UI1](releases/v2.6.0_UI1) | 2026-12-04 | Windows 11 look: Mica Settings, accent colour, Find a setting, faster clipboard list (UI only) | 1202/1202 | 112/112 | Not yet |
| [2.6.0](releases/v2.6.0) | 2026-12-04 | Screen recording (area or full screen, mic + device sound, pause, MP4) | 1184/1184 | 108/108 | Not yet |
| [2.5.0](releases/v2.5.0) | 2026-12-04 | Screenshot, Screen text (OCR), Storage & permissions settings | 1172/1172 | 106/106 | Not yet |
| [2.4.0](releases/v2.4.0) | 2026-12-04 | Keep Awake and Screen ruler | 1157/1157 | 101/101 | Not yet |
| [2.3.0](releases/v2.3.0) | 2026-12-04 | Settings › AI Models, local models (GGUF/ONNX/Safetensors), ONNX Runtime | 1132/1132 | 96/96 | Not yet |
| [2.2.0](releases/v2.2.0) | 2026-12-04 | Image editor free workspace, saved custom crop ratios | 1100/1100 | 93/93 | Not yet |
| [2.1.0](releases/v2.1.0) | 2026-12-04 | Image editor layers, drawing, Background tools, Magic Eraser | 1089/1089 | 90/90 | Not yet |
| [2.0.0](releases/v2.0.0) | 2026-12-04 | Tab Groups, Launcher, Reserve Screen Window, crop + perspective crop | 1063/1063 | 85/85 | Started on Windows (app log) |
| [1.9.0](releases/v1.9.0) | 2026-12-03 | Maximum view side panel, Settings Home, Image tool rewrite | 1032/1032 | 79/79 | Started on Windows (app log) |
| [1.8.0](releases/v1.8.0) | 2026-12-03 | Manage tools fix, in-place minimize/maximize, 2–10 s hover timers | 998/998 | 66/66 | Started on Windows (app log) |
| [1.7.0](releases/v1.7.0) | 2026-12-03 | Floating island fixes (Hide/Unhide, minimized square) | 998/998 | 66/66 | Started on Windows (app log) |
| [1.6.0](releases/v1.6.0) | 2026-12-03 | Floating island bar position, Manage tools fix | 993/993 | 59/59 | Started on Windows (app log) |
| [1.5.0](releases/v1.5.0) | 2026-12-03 | Smart minimal bar, Fluent popups | 963/963 | 48/48 | Started on Windows (app log) |
| [1.4.0](releases/v1.4.0) | 2026-12-03 | Copy Deck (multi-item clipboard) | 951/951 | 41/41 | Started on Windows (app log) |
| [1.3.0](releases/v1.3.0) | 2026-12-02 | Personalization page, clipboard compact mode, currency favourites | 903/903 | 33/33 | Started on Windows (app log) |
| [1.2.0](releases/v1.2.0) | 2026-12-02 | Compact bar, sidebar settings with cards and switches | 903/903 | 33/33 | Not yet |
| [1.1.0](releases/v1.1.0) | 2026-12-02 | Selected-text actions, clipboard chips, meetings, file/PDF tools | 899/899 | 32/32 | Yes, self-test 41/41 (Win 11) |
| [1.0.0](releases/v1.0.0) | 2026-12-02 | First build | 650/650 | 28/28 | Yes, self-test 37/37 (Win 11) |

¹ The one failing step in 2.9.0_UI1 is a test-timing issue (a click landed before the new Launcher window was ready); it passes when run alone, and the test is fixed in the source.
