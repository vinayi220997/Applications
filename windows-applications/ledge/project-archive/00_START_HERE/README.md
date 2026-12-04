# Start here

This archive holds everything about how Ledge was planned and built, so work can continue in a new session or by someone new.

| Folder | What's in it |
|---|---|
| [`01_PROJECT_BRIEF`](../01_PROJECT_BRIEF) | `FEATURE_SPEC.md`: the original feature spec, written clean-room from public sources |
| [`02_VERSIONS_AND_HISTORY`](../02_VERSIONS_AND_HISTORY) | `PROGRESS_LOG.md`: the full build log, version by version, with decisions and open items |
| [`03_PROMPTS_AND_INSTRUCTIONS`](../03_PROMPTS_AND_INSTRUCTIONS) | `INSTRUCTION_LOG.md`: every instruction given for Ledge, in order, and what was built for it |
| [`04_LOGS`](../04_LOGS) | Ledge's own app log from a Windows PC (user paths replaced with `%USERPROFILE%`) |
| [`10_TESTS_AND_VALIDATION`](../10_TESTS_AND_VALIDATION) | Test results for every version in one table |

## To continue development

1. Start from [`../../app`](../../app) (the newest source).
2. Read the newest entries in `02_VERSIONS_AND_HISTORY/PROGRESS_LOG.md` for open items and known limits.
3. Build with `./build.sh <next version> <output folder>` (see the main [`README.md`](../../README.md)).
4. Add a `releases/vX.Y.Z/` folder (README, DOWNLOAD.md, SHA256SUMS.txt, test-results), attach the two exe files to a GitHub Release tagged `ledge-vX.Y.Z`, and update `CHANGELOG.md`, `VERSION_HISTORY.md` and `releases/RELEASES_ALL_VERSIONS.md`.

## Rules kept throughout

- Ledge is an original app. WindowSill was never decompiled or reverse engineered (its terms forbid it); only public descriptions and its MIT-licensed extensions were used as reference.
- API keys are stored only with Windows DPAPI / Credential Manager. Models are never downloaded without asking.
