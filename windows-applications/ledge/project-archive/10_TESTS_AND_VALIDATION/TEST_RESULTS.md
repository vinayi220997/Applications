# Test results, all versions

Unit tests run with `dotnet test`. The UI self-test starts the real app on a Linux virtual display (1600×900) and drives it with real mouse and keyboard input, taking a screenshot of every panel. Full results (TRX file, `summary.txt`, `report.json`, screenshots) are in each `releases/vX.Y.Z/test-results/` folder.

| Version | Unit tests | UI self-test | Run on Windows | Full results |
|---|---|---|---|---|
| 3.0.0 preview 7 (in development) | 1341 (preview 4) | preview 7 steps pass | Partly: recording, side panel, downloads confirmed | [releases/previews/v3.0.0_preview7](../../releases/previews/v3.0.0_preview7/test-results) |
| 2.9.0_UI1 | 1326/1326 | 132/133 (one test-timing step, fixed in source) | Not yet | [releases/v2.9.0_UI1](../../releases/v2.9.0_UI1/test-results) |
| 2.9.0 | 1318/1318 | 131/131 | Not yet | [releases/v2.9.0](../../releases/v2.9.0/test-results) |
| 2.8.1 | 1302/1302 | 128/128 | Not yet | [releases/v2.8.1](../../releases/v2.8.1/test-results) |
| 2.8.0 | 1302/1302 | 127/127 | Not yet | [releases/v2.8.0](../../releases/v2.8.0/test-results) |
| 2.7.0 | 1300/1300 | 127/127 | Not yet | [releases/v2.7.0](../../releases/v2.7.0/test-results) |
| 2.6.0 | 1184/1184 | 108/108 | Not yet | [releases/v2.6.0](../../releases/v2.6.0/test-results) |
| 2.5.0 | 1172/1172 | 106/106 | Not yet | [releases/v2.5.0](../../releases/v2.5.0/test-results) |
| 2.4.0 | 1157/1157 | 101/101 | Not yet | [releases/v2.4.0](../../releases/v2.4.0/test-results) |
| 2.3.0 | 1132/1132 | 96/96 | Not yet | [releases/v2.3.0](../../releases/v2.3.0/test-results) |
| 2.2.0 | 1100/1100 | 93/93 | Not yet | [releases/v2.2.0](../../releases/v2.2.0/test-results) |
| 2.1.0 | 1089/1089 | 90/90 | Not yet | [releases/v2.1.0](../../releases/v2.1.0/test-results) |
| 2.0.0 | 1063/1063 | 85/85 | Started on Windows (app log) | [releases/v2.0.0](../../releases/v2.0.0/test-results) |
| 1.9.0 | 1032/1032 | 79/79 | Started on Windows (app log) | [releases/v1.9.0](../../releases/v1.9.0/test-results) |
| 1.8.0 | 998/998 | 66/66 | Started on Windows (app log) | [releases/v1.8.0](../../releases/v1.8.0/test-results) |
| 1.7.0 | 998/998 | 66/66 | Started on Windows (app log) | [releases/v1.7.0](../../releases/v1.7.0/test-results) |
| 1.6.0 | 993/993 | 59/59 | Started on Windows (app log) | [releases/v1.6.0](../../releases/v1.6.0/test-results) |
| 1.5.0 | 963/963 | 48/48 | Started on Windows (app log) | [releases/v1.5.0](../../releases/v1.5.0/test-results) |
| 1.4.0 | 951/951 | 41/41 | Started on Windows (app log) | [releases/v1.4.0](../../releases/v1.4.0/test-results) |
| 1.3.0 | 903/903 | 33/33 | Started on Windows (app log) | [releases/v1.3.0](../../releases/v1.3.0/test-results) |
| 1.2.0 | 903/903 | 33/33 | Not yet | [releases/v1.2.0](../../releases/v1.2.0/test-results) |
| 1.1.0 | 899/899 | 32/32 | Yes, self-test 41/41 (Win 11) | [releases/v1.1.0](../../releases/v1.1.0/test-results) |
| 1.0.0 | 650/650 | 28/28 | Yes, self-test 37/37 (Win 11) | [releases/v1.0.0](../../releases/v1.0.0/test-results) |
