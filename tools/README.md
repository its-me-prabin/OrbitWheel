# Bundled engines

Put each engine in its own folder here, or run `packaging\Get-Engines.ps1` to download them all from their official sources. The Publish script copies them into the release and hashes them.

```
tools/
  imagemagick/magick.exe              (+ its DLLs)
  ffmpeg/bin/ffmpeg.exe               LGPL build; H.264 encoding uses Windows Media Foundation (h264_mf)
  libreoffice/program/soffice.com     Office pack (D-6), or rely on an installed LibreOffice
  pandoc/pandoc.exe
  qpdf/bin/qpdf.exe                   (+ its DLLs)
  policy/policy.xml                   ImageMagick security policy (committed)
  samples/example.heic                optional: libheif's example photo, used by the HEIC integration tests
  manifest.json                       written by packaging/New-EngineManifest.ps1
```

## Integrity check (FR-033)

When `manifest.json` exists, each bundled engine is hashed and compared before it runs. An engine that is missing from the manifest, or whose hash doesn't match, is disabled with error ORB-2004. Without a manifest (development builds), bundled engines run and Settings shows them as "unverified".

Regenerate the manifest after changing any engine:

```powershell
.\packaging\New-EngineManifest.ps1
```

## License review before shipping

Record each engine's version, build flags, license and source offer in `licenses/THIRD-PARTY-NOTICES.md` (D-5). For FFmpeg, ship a build without `--enable-gpl` or `--enable-nonfree`.
