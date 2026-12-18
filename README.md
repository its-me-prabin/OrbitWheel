# Orbit Wheel

![Orbit Wheel: the glass Create wheel with Background highlighted, next to the Background editor](docs/images/orbit-wheel.png)

Orbit Wheel is an offline Windows tray app for converting and editing files. Start dragging a file, tap **Shift**, and release it on a wheel of actions such as Convert to WebP, Compress, Merge PDFs, or Copy path. The work runs on your PC, and the result is saved next to the original. The original file is never changed.

## Download

Get the latest zip from the [Releases page](https://github.com/its-me-prabin/OrbitWheel/releases/latest). It runs on Windows 10 22H2 or Windows 11 (64-bit) with nothing else to install.

| File | Pick it if |
| --- | --- |
| `OrbitWheel-<version>-win-x64.zip` | You want images, video, audio, PDF and Markdown. Office files also work if LibreOffice is installed. |
| `OrbitWheel-<version>-win-x64-full.zip` | You also want Office documents (DOCX, XLSX, PPTX…) without installing anything. Larger: it includes LibreOffice. |

1. Extract the zip, for example to `Documents\OrbitWheel`.
2. Run `OrbitWheel.exe` in the extracted folder. The app isn't code-signed, so the first time Windows SmartScreen may show "Windows protected your PC": click **More info**, then **Run anyway**.
3. It starts in the tray (by the clock) and opens a short guide. Start dragging a file, tap **Shift**, and release it on an action.

To uninstall, turn off "Start when I sign in" and the right-click entry in Settings if you enabled them, quit from the tray icon, and delete the folder.

## Build from source

Requirements: Windows 10 22H2 or Windows 11 (x64) and the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build OrbitWheel.sln
dotnet test  OrbitWheel.sln
dotnet run --project src\OrbitWheel.App        # starts in the tray; first run opens the guide
```

To build a self-contained release that runs on a PC without .NET:

```powershell
.\packaging\Publish.ps1                          # writes artifacts\OrbitWheel-win-x64
.\packaging\Publish.ps1 -Version 1.0.0 -Exclude libreoffice -Zip artifacts\OrbitWheel.zip
```

### Publishing a release

Pushing a version tag builds both zips on GitHub and attaches them to a new release (`.github/workflows/release.yml`). The build downloads the engines from their official sources, so nothing large is stored in the repository.

```powershell
git tag v1.0.1
git push origin v1.0.1
```

## Engines

The wheel only shows actions whose engine is available. ZIP is built in. To download the other five from their official sources into `tools\` (portable copies, no admin rights, about 2.5 GB, 1.5 GB of it LibreOffice):

```powershell
.\packaging\Get-Engines.ps1                     # skips engines already present; -Force to refresh
dotnet test tests\OrbitWheel.Tests.Integration  # 61 real conversions, Create actions and editors through every engine
```

To check how the wheel looks without a drag, render it to a picture (nothing appears on screen):

```powershell
OrbitWheel.exe --snapshot-wheel wheel.png Create -1 1 "C:\path\photo.jpg"   # wheel, hovered sector (-1 none), opening 0-1, files
OrbitWheel.exe --snapshot-window background "C:\path\photo.jpg" editor.png  # or: crop, settings, settings-wheel, actions, jobs, info
# set ORBIT_SNAPSHOT_THEME=light or dark to render either mode
```

Debug builds use the repository's `tools\` folder directly. Where each engine is looked for:

| Engine | Used for | Put it in | Or install it to |
| --- | --- | --- | --- |
| ImageMagick 7 | Image conversion, resize, compress, rotate, strip metadata | `tools\imagemagick\magick.exe` | `C:\Program Files\ImageMagick-*` |
| FFmpeg (LGPL build) | Audio and video | `tools\ffmpeg\bin\ffmpeg.exe` | on `PATH` |
| LibreOffice | DOCX, ODT, XLSX, ODS, CSV, PDF from office files | `tools\libreoffice\program\soffice.com` | `C:\Program Files\LibreOffice` |
| Pandoc | Markdown in and out | `tools\pandoc\pandoc.exe` | `%LOCALAPPDATA%\Pandoc` |
| QPDF | Merge, split, rotate, extract PDF pages | `tools\qpdf\bin\qpdf.exe` | `C:\Program Files\qpdf*` |
| Windows PDF renderer | PDF pages to PNG or JPG | built into Windows; runs as `OrbitWheel.exe --render-pdf` in a limited child process | — |

You can also set any engine's path under **Settings > Engines**. See [tools/README.md](tools/README.md) for the bundling and hash-manifest rules.

## How to use it

| Entry point | How |
| --- | --- |
| Wheel | Drag a file, tap Shift (Convert wheel). Tap again for File tools, then Create, then Actions. Release on a sector. Release on the hub, or press Escape, to cancel. |
| Options | Hover over an action with options (such as Resize or Compress) for half a second. Its presets open as a ring. |
| Right-click | Orbit Wheel actions (on Windows 11, under Show more options) |
| Send to | Send to > Orbit Wheel |
| Drop window | Click the tray icon, then drop files or choose them |
| Keyboard | Win+Shift+O with files selected in File Explorer; type to filter, Enter to run |

Command line: `OrbitWheel.exe [--open files… | --drop | --settings | --tray | --unregister]`.

Supported files: images (PNG, JPG, WebP, GIF, BMP, TIFF, and HEIC/HEIF as input), video (MP4, M4V, MOV, MKV, WebM, AVI), audio (MP3, WAV, FLAC, AAC, M4A, OGG, Opus), documents (DOCX, DOC, ODT, RTF, TXT, HTML, Markdown), spreadsheets (XLSX, XLS, ODS, CSV), presentations (PPTX, PPT, ODP), PDF (to PNG or JPG pages, or to Word), and ZIP. Any file can be zipped. HEIC can be read but not written, so same-format tools such as Rotate save HEIC photos as JPG.

The build targets `net10.0-windows10.0.19041.0` (for Windows' PDF renderer), so the Debug app is at `src\OrbitWheel.App\bin\Debug\net10.0-windows10.0.19041.0\OrbitWheel.exe`.

## Solution layout

| Project | Contents |
| --- | --- |
| `src/OrbitWheel.Core` | File classification by extension and signature, action registry and catalog, output naming rules, error codes, settings model, log redaction |
| `src/OrbitWheel.Infrastructure` | Settings store with migration backup, bounded local log, Job Object process runner, engine locator with SHA-256 manifest check, local stats |
| `src/OrbitWheel.Engines` | Adapter contract and adapters for ImageMagick, FFmpeg, LibreOffice, Pandoc, QPDF and ZIP; job coordinator with queueing, parallel limit, atomic output and validation |
| `src/OrbitWheel.Windows` | Low-level input hooks (drag and trigger detection), monitor and DPI helpers, Explorer integration, Explorer selection, single instance |
| `src/OrbitWheel.App` | WPF tray app: wheel overlay, result card, action list and drop window, jobs panel, settings, onboarding |
| `tests/OrbitWheel.Tests.Unit` | xUnit tests for classification, naming, catalog, adapter arguments, ZIP safety, coordinator and redaction |
| `tests/OrbitWheel.Tests.Integration` | Real conversions through each engine, cancel cleanup, signature rejection; tests for a missing engine pass without running |
| `tools/` | Engine folders (not committed) and the ImageMagick security policy |
| `packaging/` | Publish, engine manifest and icon scripts |

## Privacy and safety

- No network code. Files are never uploaded, and there is no update check or telemetry.
- Engines run as child processes inside a Windows Job Object, with a memory cap (default 2 GB), a time limit (default 10 minutes) and below-normal priority. Cancel kills the whole process tree.
- Engines are started with argument lists, never through a shell.
- A file whose contents don't match its extension never reaches an engine (ORB-1003).
- Output is written to a hidden temp file, validated, then renamed. Existing files are never overwritten.
- The glass wheel reads the screen pixels under the wheel (about 400 × 400) just before it appears, to blur them. The copy stays in memory, is shrunk and blurred at once, is never saved or logged, and is dropped when the wheel closes. Turn off Glass in Settings > Wheel and nothing is read.
- Logs live in `%LOCALAPPDATA%\OrbitWheel\logs`, with paths redacted, a 10 MB daily cap and 14-day retention.

## Uninstall

Run `OrbitWheel.exe --unregister` to remove the context-menu, Send to and start-at-sign-in entries, then delete the folder. Settings are kept in `%APPDATA%\OrbitWheel`, and logs and stats in `%LOCALAPPDATA%\OrbitWheel`.

## License

Orbit Wheel is released under the [MIT License](LICENSE). The bundled engines (ImageMagick, FFmpeg, QPDF, Pandoc, LibreOffice) are separate programs under their own licenses; see [licenses/THIRD-PARTY-NOTICES.md](licenses/THIRD-PARTY-NOTICES.md).
