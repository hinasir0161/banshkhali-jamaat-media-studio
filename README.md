# Banshkhali Jamaat Media Studio

Portable Windows PC software (C# WinForms, .NET Framework 4.8, x86) for
ready-made photo/video/notice designs in a professional editorial
style (deep green / paper / muted gold identity), for three organisations:
বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী পৌরসভা / বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী /
যুব বিভাগ, বাঁশখালী পৌরসভা.

Version 0.9.5 (bright Media-Wing video design/animation + thumbnails):
vivid green panel gradient + diagonal streaks + bright frame border +
saturated gold on all video designs and thumbnails (square/portrait/
reels/landscape), logo bug ~11% fixed LEFT by default (chip beside
it), panel stays whole video by default (exit-after-6s option kept,
speaker name still 6s), bright footage grade toggle + level
(saturation/brightness/contrast/warmth, default medium, preview +
export), staggered easeOutCubic element animation (panel slide-up
0.6s, headline text rise 0.45s after 0.35s, chip pop 90->100% no
bounce, name rise / 16:9 slide-in, logo build 0.5s), mouse-wheel
over dropdown/numeric/volume/date controls no longer changes the
value (page scrolls; click/keyboard only). Old projects migrate
once to logo-left/panel-stay/grade-on, then user choices stick.
Harness 309/309.
Previous: 0.9.4 (Audit-fix Phase 5 — preview fidelity + test coverage):
no-clip preview is the static identity (intro title card / wide
programme strap now actually reachable), gallery thumbnails render
directly at thumb size via Renderer.RenderScaled (no full-size A4
bitmap on a weak PC), WMP overlay shows scrolling ticker text and
layer slide/fade/pop animation mirroring export, rotated/framed
clips preview via framing-accurate frame fallback instead of lying
WMP, playback auto-advances across clips like export concat,
timing label truthful (tickerbar/badge, no-clip state), probe
anchored to Stream lines, ellipsize binary search, dead fields
removed (vertical date) / added (wide outro). Harness 293/293.
Previous: 0.9.3 design diversity:
the 20 news/programme cards are no longer one template with a swapped
kicker — each category has its own composition inside the green/paper/
gold identity (rally full-bleed overlay, statement text-first with
portrait column, press strap, meeting/seminar agenda rows, training
side-label rail, iftar arched photo, sports diagonal accent, blood
red rail, scholarship gold frame, janaza mourning ribbon, …).
Programme cards carry structured তারিখ/সময়/স্থান rows (new সময় field,
blank by default so old projects gain no sample text); kicker never
repeats the headline; org/date printed once; gold-dark on paper
contrast fixed 3.51:1 -> 5.2:1. Greetings card rebuilt without
clip-art (arch line-work + geometric ornament, org once, no footer
over art); congratulations/invitation/committee/quote/notice canvas
balance fixed (rows spread, signature follows body, leader dots);
thumbnail no-photo placeholder can no longer collide with the
headline (placeholder raised + headline panel); video-intro static
preview shows its title card and video-wide preview shows the
programme strap (export layers unchanged). Old projects open.

Version 0.9.2 (Audit-fix Phase 3 — video professionalism):
press briefing rebuilt full-frame (no fake backdrop), broadcast-proportioned
inset speaker bar with shadow, smaller logo bug by default, intro/outro
shortened to 2.2s/2.5s with no squash flip, staggered defaults (chip 0-3.5s,
headline 0.4-5.4s, first speaker 5.8s — no pile-up), quote panels readable
(min 6s), vertical header/footer exit together, song title centred over a
lower gradient with date chip, framing choices (centre/top/bottom crop,
blurred-background fill, fit bars) matched in preview, click-free clip joins
and speech-safe fades, CRF23/160k default quality, slower ticker without
org/page repetition. Phases 1+2 safety/speed kept; old projects open.

Version 0.9.0 (Blueprint Phase 4 — remaining Major/Minor glitches from
the code-review audit fixed; designs/timing unchanged): preview overlay
above WMP while playing + fill/fit/rotation/mute/volume/trim reflected,
frame-fallback single-flight with separate frame image, clip-list refresh
no longer reloads preview, deleted-clip audio stops, fresh designs start
clean, date can be cleared and legacy free-text dates preserved, deleted
default পদবি stay deleted (tombstones) with rename-in-place, Settings
edits survive rebuilds, narrow-window/DPI layout guards, debounced
background preview render with error/truncation badge, EXIF photo
orientation + zoom-out + drag follows mouse, recursive control disposal
+ cache caps, auto-fit never draws past the footer and warns on
truncation (grapheme-safe ellipsize), blank fields stay blank, kicker
fields on all video designs, press notice uses selected org, chip/footer
geometry logo-safe, export validation (unknown duration/impossible trim/
speaker after end), per-segment audio apad/atrim + volume after loudnorm,
-noautorotate with displaymatrix probe, probe/frame timeouts with kill and
manual-rotation protection, quick Ctrl+S re-save, Bengali-digit numeric
boxes, WMP seek/end handling, ticker starts on-screen inside its viewport
with length-scaled speed, update https-only + zip-slip-safe extraction +
download timeout + once-a-day startup check + backup cleanup, notice PDF
150dpi with title metadata + preview zoom, placeholder-text export warning,
recent prune/remove, version single-sourced from assembly.
Version 0.8.0 (Blueprint Phase 3 — UI/UX overhaul, designs/timing
unchanged): home template gallery (category tabs সব/সংবাদ/কর্মসূচি/
কার্ড/থাম্বনেইল/ভিডিও/বিজ্ঞপ্তি, search, recent projects on top, org
switcher on top, active menu highlighted) with real preview
thumbnails rendered from the actual renderer with demo placeholder
content, generated lazily one-by-one in background and cached in
memory + data/thumbs (stamp-keyed by org/page-name/logo/version);
maker 3-column layout (left grouped fields ছবি/লেখা/নাম-পদবি/তারিখ
with hints/counters, centre sticky live preview — click a preview
zone to focus its field, right export panel with size/format for
card/notice); video timeline strip (locked logo-bug bar, headline
block, draggable/resizable speaker blocks, clip blocks with
drag-reorder + click-seek, audio bar, playhead) with big Export
top-right + live %/ETA in the header; deep-green/paper/muted-gold
theme; DPI-aware manifest + config (PerMonitorV2) + AutoScaleMode.Dpi;
unsaved-changes prompt on leaving the maker/closing, Ctrl+S save
project, Ctrl+E export, single-instance mutex with Bengali warning
(released before update restart), debounced typing preview.
Version 0.7.0 (Blueprint Phase 2 — video timing system): element
lifetimes per blueprint table (logo bug static whole video after
build-in, optional shine/flip at most every 30s default off; headline
strap 0.5-6s; quote panel by word count; locator chip 0-4.5s; ticker
default off; intro 3s/outro 3.5s optional on every video design;
exit animations for all elements; timing kept with animation off;
persistent strap opt-in only). Multi-speaker lower thirds: list editor
(name + পদবি dropdown auto-fill from saved titles, blank clears
name/photo, start+duration, capture from preview playhead, overlap/
>10s Bengali warnings, sort by time, return speaker 4.5s default);
name is its own timed layer in every design, never baked into panels;
panel designs run footage full-frame behind the timed panel. Live
design removed (11 video designs); old live projects open in the 16:9
package with a Bengali notice, old single name/title maps to the first
speaker entry. Preview shows timing label + element set per playhead
(pause/seek shows the design composite at that moment).
Version 0.6.0 (safety fixes, no design/timing change): update swap with
staging+verify+full backup+rollback (failed update can never brick the
app, refused during export); export locks navigation/design/org and
blocks a second export, cloned images + thread-safe fonts, cancel
targets the right ffmpeg; Settings title list bound to its organisation;
atomic save + .bak backup + corrupt-file recovery with Bengali message
for titles/settings/projects/recent; logo change no longer crashes;
output=input overwrite blocked; global exception handler with Bengali
message + error-log.txt; selecting a পদবি with blank name/photo clears
the previous person immediately (exact-text typing applies too); dead
code removed.
Version 0.5.1 (professional design system): all 52 makers redesigned —
full-bleed graded photo + gradient scrim, editorial left alignment on a
64px grid (centre only ceremonial), kicker + gold rule, restrained
deep-green #0A3D2A / paper #F7F4EC / muted-gold #C6A15B palette, red
only live/urgent, fine rules instead of pills, hairline footers, exact
logo small on white disc with fine gold ring. Notices expanded from 1
to 8 categories (সভা নোটিশ, জরুরি বিজ্ঞপ্তি, প্রেস বিজ্ঞপ্তি, শোক
বিজ্ঞপ্তি, কর্মসূচি বিজ্ঞপ্তি, জানাজা ও দোয়া বিজ্ঞপ্তি, অফিস আদেশ,
আমন্ত্রণপত্র) on a shared letterhead system. Auto-fit, limits, hints,
date picker, titles, animation, multi-clip, preview and ETA unchanged.
Old projects (incl. single-notice) still open.
Version 0.4.0 (video overhaul): 12 video designs (square panel, reels,
16:9 package with animated title card/lower-third/outro, 16:9 news +
ticker, square/reels news, speech/quote, live frame, press briefing +
ticker, song title, intro/outro, portrait 4:5), multi-clip editor
(add/remove/reorder, per-clip trim/mute/rotate, fill/fit, volume,
loudnorm, fade), in-app preview player (Windows Media Player control
with FFmpeg frame-preview fallback), live export progress % + ETA +
cancel, quality options, disk-space warning, and smooth element
animation with news-style logo animation throughout (build-in, shine
sweep and flip every 9 seconds; title/outro logo build-up).
Version 0.3.0 (professional finishing): universal auto-fit text
(font shrinks/wraps/ellipsizes inside its box; panel blocks measured
footer-safe and vertically centred), per-field character limits with
counters + Bengali hints/examples, calendar date picker (default today,
Bengali display, ISO stored in projects; old free-text chip projects
still open), date+place chip with pin icon, footer logo+Facebook icon,
committee serial numbers + পদবি pills (max 12), invitation icons +
auto-height rows, camera placeholder + no-photo export warning.
Version 0.2.0 (square-first): organisation switcher, settings (per-org
logo, Facebook Page name/link, save folder, default size), পদবি dropdown
(full title lists seeded from online committees, সদস্য last; names/photos
user-entered), 30 square designs 1080x1080 grouped সংবাদ (10 news) /
কর্মসূচি (10 activity) / কার্ড (7) / থাম্বনেইল (square+portrait+reels),
landscape only where mandatory (thumbnail 1280x720, title card 1920x1080).
Old v0.1.x landscape projects open mapped to square with a notice.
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
