# Applications

A collection of applications, one folder per project.

| Folder | Application | Description |
|---|---|---|
| [`web-applications/vectorforge`](web-applications/vectorforge) | Vectorforge | Self-hosted image-to-vector converter (PNG/JPG/GIF/BMP/WebP → SVG, PDF, EPS, DXF, PNG) with a web app, REST API and Windows desktop build. |
| [`web-applications/job-radar`](web-applications/job-radar) | Job Radar | Local job discovery agent for Windows: scans job boards and career pages, ranks matches and emails a daily report. All versions 1.4.0 → 1.9.0 with source and installers. |
| [`windows-applications/ledge`](windows-applications/ledge) | Ledge | Dockable command bar for Windows 10/11: clipboard history and Copy Deck, launcher, image editor, screenshots with OCR, screen recording, Keep Awake, ruler, Password Wallet and more, with 30 installable extensions plus the separate Tasks extension. All versions 1.0.0 → 2.9.0_UI1 and the 3.0 preview, with source, release notes, extensions and test results. |

## Downloads

Windows installers (`VectorforgeSetup.exe`) and portable builds are published on the [Releases](../../releases) page. Each version has a tag such as `vectorforge-v1.0.1`.

Job Radar installers for every version are in [`web-applications/job-radar/installers`](web-applications/job-radar/installers).

Ledge installers and portable builds for every version are in [`windows-applications/ledge/releases`](windows-applications/ledge/releases), one folder per version; the index is [`windows-applications/ledge/releases/RELEASES_ALL_VERSIONS.md`](windows-applications/ledge/releases/RELEASES_ALL_VERSIONS.md).

## Layout

```
applications/
├── .github/workflows/        build pipelines (Windows .exe for Vectorforge)
├── web-applications/
│   ├── job-radar/
│   │   ├── app/          current source (v1.9.0), tests, NSIS installer script
│   │   ├── versions/     source of every earlier version (1.4.0 → 1.8.0)
│   │   ├── installers/   Windows installers for every version
│   │   └── project-archive/  requirements, decisions, design, test evidence, history
│   └── vectorforge/
│       ├── vectorforge/      application source (engine, server, web UI, desktop launcher)
│       ├── tools/            corpus generator, benchmark, export matrix, UI smoke test
│       ├── packaging/        PyInstaller spec, Inno Setup installer, icon
│       ├── tests/            automated tests, test images, benchmark results
│       ├── docs/             investigation findings, API reference, test results
│       ├── build_windows.bat build Vectorforge.exe on a Windows PC
│       └── CHANGELOG.md      version history
└── windows-applications/
    └── ledge/
        ├── app/                 current source (v2.9.0_UI1): C#/.NET 8/Avalonia, tests, NSIS installer, build.sh
        ├── versions/            source of every earlier version (1.0.0 → 2.9.0)
        ├── releases/            one folder per version: exe files, notes, checksums, test results;
        │                        from 2.9.0 also full installer, portable zip and extensions;
        │                        previews/ = newest 3.0 preview
        ├── extensions/          built-in/, optional/, separate/ (Tasks): source, guide, ready package;
        │                        INSTALLING_EXTENSIONS.md and CREATING_EXTENSIONS.md
        ├── browser-extensions/  Ledge Companion for Chrome and Edge
        ├── project-archive/     brief, build history, instructions, logs, designs, test summary
        ├── CHANGELOG.md         version history
        ├── FEATURES_BY_VERSION.md  which version first has each feature and extension
        └── INSTALL.md           install guide
```
