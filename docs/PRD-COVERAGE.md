# PRD v2.0 coverage

Status of this build against the functional requirements in PRD v2.0. "Partial" names what is missing.

| ID | Requirement | Status | Where |
| --- | --- | --- | --- |
| FR-001 | Tray app, single instance | Done | `App.xaml.cs`, `SingleInstance.cs`, `TrayIcon.cs` |
| FR-002 | Trigger during a file drag shows the wheel | Done, needs M0 validation on real drag sources | `InputMonitor.cs`, `OverlayWindow.cs` |
| FR-003 | Drag-source compatibility matrix | Not started: the matrix needs manual testing (AC-017) | — |
| FR-004 | File intake from CF_HDROP | Done | `OverlayWindow.OnDragEnter` |
| FR-005 | Extension plus signature identification | Done | `FileClassifier.cs` |
| FR-006 | Only compatible actions shown | Done (hidden, not shown disabled) | `ActionCatalog.cs` |
| FR-007 | Hover and drop, More, Back, edge placement, Escape | Done; More is a second page, not a second ring | `OverlayWindow.cs`, `WheelView.cs` |
| FR-008 | Action registry | Done | `BuiltInActions.cs`, `ActionDescriptor.cs` |
| FR-009 | Argument lists, no shell | Done | `ProcessRunner.cs`, adapters |
| FR-010 | Source preservation | Done | `JobCoordinator.cs` |
| FR-011 | Output naming without overwrite | Done | `OutputNaming.cs` |
| FR-012 | Output validation | Done (non-empty and signature match) | `JobCoordinator.FinalizeFile` |
| FR-013 | Plain error, next step, code | Done | `OrbError.cs`, `ResultCard.cs` |
| FR-014 | Progress and cancel | Done (FFmpeg reports progress; others are indeterminate) | `Job.cs`, `FfmpegAdapter.cs` |
| FR-015 | Offline | Done: no network code | — |
| FR-016 | Engine detection | Done | `EngineLocator.cs`, Settings > Engines |
| FR-017 | Settings persistence | Done, with reset by deleting the file; export and import not yet | `SettingsStore.cs` |
| FR-018 | Batch queue | Partial: parallel limit, per-file status, cancel; no pause, reorder or error policy | `JobCoordinator.cs` |
| FR-019 | Job history | Not started (P1); the jobs panel lists the current session only | — |
| FR-020 | Context menu, Send to, drop window, browse | Done (classic verb; Windows 11 top-level menu needs D-8) | `ShellIntegration.cs`, `ActionListWindow.cs` |
| FR-021 | Metadata tools with preview | Partial: Strip metadata, no preview | `image-strip` action |
| FR-022 | Copy path, show in folder, terminal, rename | Done, plus Open with | `ShellActions.cs` |
| FR-023 | Keyboard alternative | Done | `ActionListWindow.cs`, Win+Shift+O |
| FR-024 | Engine isolation | Done: Job Object memory, time and priority limits | `JobObject.cs` |
| FR-025 | No silent networking | Done | — |
| FR-026 | Drop-effect safety (tap trigger) | Done | `InputMonitor.cs` |
| FR-027 | Multi-file rules | Done | `ActionCatalog.cs`, `JobCoordinator.Submit` |
| FR-028 | Presets and options | Done: preset ring on hover, action list entries, prompts | `OverlayWindow.cs`, `ActionRunner.cs` |
| FR-029 | Atomic output | Done | `JobCoordinator.cs` |
| FR-030 | Fallback folder | Done | `JobCoordinator.ChooseDestination` |
| FR-031 | Jobs panel and notifications | Done (tray balloon notifications) | `JobsWindow.cs`, `ResultCard.cs` |
| FR-032 | Onboarding | Done | `OnboardingWindow.cs` |
| FR-033 | Engine hash manifest | Done | `EngineLocator.cs`, `packaging/New-EngineManifest.ps1` |
| FR-034 | Concurrency | Done | `JobCoordinator.Pump` |
| FR-035 | Wheel customization | Partial: hide actions; no reorder or pin | Settings > Wheel |
| FR-036 | Error code catalog | Done | `OrbError.cs` |

## Known gaps

- **Engines are tested end to end** (`tests/OrbitWheel.Tests.Integration`, 57 tests) with ImageMagick 7.1.2-38, FFmpeg LGPL N-130073 (2026-12-16), QPDF 12.4.3, Pandoc 3.15 and LibreOffice 26.8.3. These cover AC-006 to AC-009 and AC-014 on generated sample files, not on a corpus of real-world files.
- **Added after PRD v2.0:** presentations (PPTX, PPT, ODP to PDF, PPTX, ODP), HEIC/HEIF photos as input, PDF to PNG or JPG pages (Windows' renderer in a limited child process; AES-256 PDFs that open without a password are decrypted by QPDF first), and PDF to Word (LibreOffice's PDF import: each line becomes a text box).
- **Create wheel (added after PRD v2.0):** a fourth wheel that makes something new. Video: GIF, animated WebP sticker, boomerang, contact sheet, soundtrack waveform. Photos: black and white, vintage, Polaroid, Background (editor), color palette, icon set (.ico, favicon, app icons). Two or more photos: collage, Ken Burns slideshow. Audio: waveform picture and video. All 15 run in the integration tests.
- **Look and feel (added after PRD v2.0):** the wheel is colored by file type (each color checked for 4.5:1 contrast with white text), the file's Explorer thumbnail fills the hub, sectors fly out on open and on every wheel change, a moon orbits the rim, dots show which wheel is open, and a burst plays where the file was dropped on success. Optional sounds. All of it follows Settings > Wheel and Windows' animation setting. The animations are verified only as still frames (`--snapshot-wheel`), not in motion.
- **Glass wheel (added after PRD v2.0):** the screen under the wheel is read once before it shows, then blurred (downscale and box blur), color-boosted and tinted. The tint is the lightest that keeps the quiet text at 4.5:1 over every blurred pixel (`GlassMath.TintOpacity`, unit-tested), between 40% and 94%. Follows Windows' transparency and high-contrast settings. It's a still image of the background, so something moving behind the wheel (a video) doesn't move in the glass.
- **Editors (added after PRD v2.0):** Crop (File tools, one picture) and Background (Create) open a small editor after the drop. Crop runs in ImageMagick on the upright picture. Background runs in two limited child processes: ImageMagick makes an upright PNG (so HEIC and EXIF rotation are handled by the engine), then "OrbitWheel.exe --compose-background" draws the result with the same code as the editor's preview. Settings travel as validated text ("x,y,w,h" and "bg=…;pad=…"), so a tampered value is refused before anything runs. The editors were checked as offscreen renders (`--snapshot-editor`) and through the real engines; dragging the crop frame by hand has not been tested by us.
- **LibreOffice speed:** a profile is created the first time each parallel slot is used (about 20 s); after that a conversion takes about 8 s, which is mostly LibreOffice starting up. The PRD's document target needs a long-running LibreOffice process to meet.
- **Real-drag behavior is unproven (M0 gate).** The hooks, overlay and drop handling are built as specified, but behavior across drag sources must be checked by hand.
- Not built yet: video and audio Trim, "Remove location data only", localization resources (NFR-008), Arm64 packaging, an installer, and code signing.
- **Window theme (added after PRD v2.0):** every window, the tray menu and the job details share the wheel's look (`Themes/Orbit.xaml`, `OrbitStyle.cs`): light or dark following Windows, the wheel's accent (the Create gradient; editors and result cards use the color of the wheel they came from), rounded controls, slim scroll bars, a matching title bar, and a text-colored keyboard focus ring. In high contrast the theme is left out and Windows' colors apply. Checked as offscreen renders in both modes (`--snapshot-window`), not on a live desktop.
