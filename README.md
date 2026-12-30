# Banshkhali Jamaat Media Studio

Portable Windows PC software (C# WinForms, .NET Framework 4.8, x86) for
ready-made photo/video/notice designs in the central official
Bangladesh Jamaat-e-Islami style, for three organisations:
বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী পৌরসভা / বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী /
যুব বিভাগ, বাঁশখালী পৌরসভা.

Version 0.1.0 (Phase 1): organisation switcher, settings (per-org logo,
Facebook Page name/link, save folder, default size), পদবি dropdown
(titles seeded from online committees; names/photos user-entered),
photocards (programme, quote landscape+square, condolence,
congratulations, greetings, invitation, thumbnail, title card),
video package (square 1:1 + vertical 9:16, FFmpeg MP4 export with
loudnorm), A4 notice (PDF/PNG), project save/reopen, recent projects,
one-click update.

## Build
`./build.sh` (uses Prime Tribune Studio's bundled .NET SDK if present,
otherwise downloads .NET 8 SDK; target net48 x86 via reference assemblies).
Output: `pkg/build/Banshkhali Jamaat Media Studio.exe` (PE32 x86).
Bundle beside the exe: 32-bit `ffmpeg.exe` (same build as Prime Tribune
Studio), licences, Bengali quick-start txt. Fonts (Noto Sans/Serif
Bengali, OFL) and default logo are embedded in the exe.

## Update hosting
Public repo: https://github.com/hinasir0161/banshkhali-jamaat-media-studio
Manifest: https://raw.githubusercontent.com/hinasir0161/banshkhali-jamaat-media-studio/main/update.json
Release ZIPs as GitHub Release assets. `update.json` in this folder is the
template: set version, zipUrl, sha256 (of the ZIP), notes, then upload.
The app verifies SHA-256, backs up the current exe to `backup-v<old>/`,
swaps files (settings/data untouched) and restarts. Offline use is never
blocked by the update check.

## Tests
`tests/harness` — headless core tests (org names, title seeding/persistence,
settings/project/recent roundtrips, manifest/version/SHA-256, FFmpeg args).
Video export filtergraph verified with a real FFmpeg run + ffprobe.
Windows UI/Bengali rendering can only be proven on the user's PC.
