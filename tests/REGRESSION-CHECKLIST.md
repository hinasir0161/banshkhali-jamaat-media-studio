# Regression checklist — v0.1.0 (2026-12-29)

Automated (headless, this build):
- [x] Build succeeds, 0 warnings/errors; exe PE32 x86 (Intel 80386)
- [x] ffmpeg.exe PE32 x86 (same 32-bit build as Prime Tribune Studio)
- [x] Core harness 26/26 PASS: exact org names, title seeding counts
      (16/9/6), no prefilled names/photos, title edit persistence,
      settings Bengali roundtrip, project roundtrip, recent dedupe,
      manifest parse, version compare, real manifest URL, SHA-256
      verify accept/reject, FFmpeg args (trim/loudnorm/faststart/overlay,
      vertical no-audio small)
- [x] Real FFmpeg export with app-generated filtergraph: 1080x1080
      H.264 + AAC, 4.0s, frame visually checked (panel/chip/logo correct)
- [x] Bug found & fixed during test: infinite color source hung export;
      fixed with overlay shortest=1 + -loop 1 overlay input; retested OK
- [x] ZIP contents verified (exe, config, ffmpeg, licences, Bengali readme)
- [x] Prime Tribune Studio untouched (only read + ffmpeg copied)

Design match: renderer ports approved sample layouts/colours/sizes
(1280x787 cards, square quote, video square/vertical, thumbnail,
title card, A4 notice). Pixel-level GDI+ rendering + Bengali shaping
can only be proven on the user's Windows PC — user test is the gate.

User test steps:
1. Extract ZIP, run exe (SmartScreen: More info > Run anyway)
2. Switch all 3 organisations; check name/footer/title list change
3. Settings: set Page names, save; add name+photo to a পদবি, save
4. Make one quote card with photo (drag/zoom), export PNG, check Bengali
5. Export a short square video + one vertical; play both, check sound
6. Make A4 notice, export PDF, open it
7. Save a project, reopen from Home recent list
8. Settings > আপডেট চেক করুন (expect: latest version or server message)

## v0.2.0 (2026-12-30) — square-first, 30 square designs
- [x] Build 0 warnings/errors; exe PE32 x86; ffmpeg.exe PE32 x86
- [x] Harness 51/51 PASS (titles 24/23/40 + migration, catalog 35 makers,
      groups 10/10/7/5/2/1, 30 square, thumbnails 4 sizes, old-id mapping,
      manifest/SHA/FFmpeg args)
- [x] Generic card spec photo-heights match approved sample renderer
      (20/20, programmatic comparison)
- [x] Real FFmpeg export via app filtergraph: 1080x1080 H.264+AAC 4.0s,
      frame visually checked
- [ ] Windows UI/GDI+ Bengali + pixel match vs samples — user PC test gate
      (no libgdiplus here, C# renderer cannot run headlessly on Linux)

## v0.3.0 (2026-12-30) — professional finishing (audit + date picker)
- [x] Build 0 warnings/errors; exe PE32 x86; ffmpeg.exe PE32 x86
- [x] Harness 68/68 PASS (all v0.2.0 checks + Bengali date format/ISO/
      legacy passthrough, TextFit choose-size/ellipsize, field limits
      34/40/40/22/1200 + hints on every field, 26 date-picker fields,
      old chip project loads, project date roundtrip)
- [x] Stress-after mirror of new rules, same 12 audit cases:
      41/41 bounds checks PASS (chip right <=900 logo-safe, every panel
      block above footer, committee name/pill no collision at 12 rows,
      invitation rows inside canvas); sheet visually checked
      (files/audit-stress-after-sheet.jpg)
- [x] Real FFmpeg export via app filtergraph: 1080x1080 H.264+AAC 4.0s,
      frame visually checked (tests/output-v030/)
- [ ] Windows UI (date picker, counters/hints) + GDI+ Bengali rendering
      final proof — user PC test gate (no libgdiplus on Linux)

## v0.4.0 (2026-12-30) — video overhaul
- [x] Harness 92/92 (catalog 45, video 12, concat/trim/mute/rotate args,
      logo flip+shine expressions, ticker scroll, ETA parse, probe parse,
      legacy + clips project roundtrip)
- [x] Real exports: square multi-clip join+trim+silent clip (12s),
      16:9 package title+lower-third+outro (13s), 16:9 news ticker (8s);
      frames checked (panel rise, chip, logo shine/flip, lower-third
      slide, ticker movement) — files/video-animation-proof.jpg
- [x] Long video (240s): live -progress out_time/speed, ETA computable,
      cancel kills process, partial removed by app logic
- [ ] User PC: preview player (WMP or frame fallback), UI layout,
      GDI+ Bengali in video layers, export on low-config PC

## v0.5.0 (2026-12-30) — professional design system + 8 notices
- [x] Harness 95/95 (catalog 52, groups 10/10/7/5/12/8, 8 notice
      letterhead fields, old notice id maps/opens, all v0.4.0 checks)
- [x] Build 0 warnings/0 errors; exe PE32 x86
- [x] Python mirror stress (new layouts): long headline/name/পদবি/meta
      blocks stay above footer; notice long body auto-shrinks above
      signature; notice PDF written (tests/output-v050/)
- [x] Real FFmpeg export via app filtergraph: 16:9 package multi-clip
      (title + white editorial lower-third + meta bar + logo flip/shine
      + outro) 18.0s 1920x1080 H.264+AAC, frames visually checked
- [ ] User PC: GDI+ Bengali rendering of new layouts, preview player,
      notice PDF print check on low-config PC

## v0.7.0 (2026-12-30) — Blueprint Phase 2: video timing system
- [x] Harness 164/164 (all v0.6.0 checks + live removed/mapped, ticker+
      shine+strap default off, element windows headline 0.5-6 / quote
      word-count / locator 0-4.5 / logo whole, intro3/outro3.5 optional
      per design, logo 30s cycle only when enabled, speaker overlap/
      gap/>10s Bengali warnings, sort, return 4.5s, two speaker windows
      in filtergraph, animation-off keeps timing, preview visibility
      per playhead, old live+name project mapping, speakers roundtrip,
      corrupt speaker coalesce)
- [x] Build 0 warnings/0 errors; exe PE32 x86; ffmpeg.exe PE32 x86
- [x] Real exports via app filtergraph: multi-speaker 16:9 36.5s
      (intro 3s, speakers 1-7s + 14-20s, outro 3.5s) frames before/
      during/between/after proving name absent outside windows;
      square news 28s panel 0.5-6s gone after, speaker2 20-26s without
      panel — files/video-timing-proof.jpg visually checked
- [ ] User PC: Windows UI speaker editor, GDI+ Bengali speaker bars,
      WMP preview timing approximation, export on low-config PC

## v0.8.0 (2026-12-30) — Blueprint Phase 3: UI/UX overhaul
- [x] Build 0 warnings/0 errors; exe PE32 x86; ffmpeg.exe PE32 x86
- [x] Harness 197/197 (all 164 v0.7.0 checks + 33 UI-logic: gallery
      category counts/search, size labels, thumbnail cache hit/miss/
      org/stamp invalidation, field groups, preview-click field zones,
      timeline block x/width/min-width/roundtrip/drag+resize clamps/
      total, single-instance decision, version 0.8.0)
- [x] Real video export smoke via app filtergraph (tests/output-v080/):
      1920x1080 H.264+AAC 36.5s, frames checked (logo bug, footage);
      card PNG 1080x1080 dimension checked (mirror sample — C# GDI+
      renderer is Windows-only, no libgdiplus on Linux)
- [x] Gallery proof sheet files/ui-gallery-proof.jpg (mirror samples
      in the new gallery card layout; in-app thumbnails render from
      Renderer.Render with demo placeholder content, lazily + cached)
- [x] ZIP contents verified (exe, config with DpiAwareness, ffmpeg,
      licences, Bengali readme v0.8.0); update.json SHA-256 real
- [ ] User PC: WinForms layout at 100%/125%/150% scaling, gallery
      thumbnail generation speed on low-config PC, timeline drag,
      WMP preview inset after resize, single-instance warning,
      unsaved-changes prompt, Ctrl+S/Ctrl+E

## v0.9.0 (2026-12-30) — Blueprint Phase 4: remaining glitches
- [x] Audit vs code-review.md: Major already-fixed M-01/M-02/M-28/M-36,
      Minor already-fixed m-01/m-20; all other Major/Minor fixed or
      completed in this phase (see release report table)
- [x] Build 0 warnings/0 errors; exe PE32 x86; ffmpeg.exe PE32 x86
- [x] Harness 233/233 (197 previous, updated expectations for legacy-id
      + quality default + ticker crop, +36 new: NumText Bengali/comma,
      grapheme count/ellipsize, placeholder, committee split, title
      tombstone/rename/force-add, known-id, kicker fields, export
      validation, apad/atrim, volume-after-loudnorm, noautorotate,
      displaymatrix probe, clock hours, progress smoothing, version
      suffix, https manifest, signed-URL cache-bust skip, zip-slip,
      recent prune/remove, backup cleanup, thumb cache cap)
- [x] Real FFmpeg export via app filtergraph (tests/output-v090/):
      video-wide-news ticker ON, 2 clips (8s short-audio + 6s silent)
      1920x1080 H.264+AAC exactly 14.0s, frames checked (panel/chip/
      speaker/logo/ticker on-screen inside viewport at 2s)
- [x] Card smoke PNG 1080x1080 dimension checked (mirror sample —
      C# GDI+ renderer is Windows-only, no libgdiplus on Linux)
- [ ] User PC (Phase 5): WMP overlay compositing, EXIF photo, rotated
      phone clip direction, preview seek/end, DPI scaling, notice PDF

## v0.9.1 audit-fix phase 1+2
- [x] Harness 251/251 PASS (adversarial: manifest traversal/non-hex sha rejected, install whitelist, force-add/rename wrong-person impossible, deleted speakers stay deleted, overlap/end-beyond block export, ticker tiled/no geq, loudnorm+limiter+superfast+bt709)
- [x] Build 0 warnings, exe+ffmpeg PE32 x86
- [x] Real export video-wide-news ticker+flip 14.0s 1920x1080 bt709, wall 21.6s on VM (0.65x realtime; audit v0.9.0 wide 0.48x), loudness -14.56 LUFS, ticker non-blank frame t=12s

- [x] v0.9.2 audit phase 3: harness 261/261 PASS, build 0 warnings, exe+ffmpeg PE32 x86, real exports all 11 video designs + press ticker + vertical blur-fill (16s main, wide/intro 20.7s with 2.2+2.5 cards), proof files/video-pro-proof.jpg. Loudness wide -15.6 LUFS integrated incl. silent clip+cards (main-segment loudnorm+limiter kept).

## v0.9.3 audit-fix phase 4 (design diversity)
- [x] Harness 272/272 PASS (20 distinct layouts, programme তারিখ/সময়/স্থান fields with blank time default, kicker dedupe, gold-dark contrast >=4.5, thumbnail placeholder clear, old programme project opens)
- [x] Build 0 warnings/errors, exe+ffmpeg PE32 x86
- [x] Real FFmpeg export video-wide 1920x1080 H.264+AAC 14.7s (tests/output-v093/, intro+main frames)
- [x] All-51 design proof sheet + stress sheet (PIL mirror, files/design-diversity-proof.jpg) visually inspected; mirror-found overlaps fixed in C# (greetings photo name squeeze, iftar rows, thumbnail/rally placeholder, wide strap vs speaker, song org, intro duplicate bug)

## v0.9.4 audit-fix phase 5 (preview fidelity + test coverage)
- [x] Harness 293/293 PASS (+21: preview-time static -1, ticker speed/offset wrap, layer-anim speaker/panel/chip/off, label tickerbar, signature anim+ticker buckets, ETA hours, probe metadata-fake rejected + real streams/100h, ellipsize binary-search measure count + tiny width, committee bare em-dash, NumText exponent rejected, PathGuard ADS/trailing-dot, vertical dead date removed + wide outro field)
- [x] Build 0 warnings/errors, exe PE32 x86
- [x] Real FFmpeg export video-wide-news ticker ON 1920x1080 H.264+AAC 8.0s (tests/output-v094/, frames t=2 headline+ticker, t=6.5 headline gone ticker continues; proof files/preview-fidelity-proof.jpg)
- [x] Card smoke PNG 1080x1080 dimension checked (mirror — GDI+ Windows-only)
- [ ] User PC only: WMP overlay alpha compositing, GDI+ Bengali shaping/bold face, DPI layout, win32 ffmpeg behaviour, locked-file update swap, real phone EXIF/rotation, Pentium speed, RenderScaled thumb visual quality

## v0.9.5 bright video design/animation + thumbnails + wheel guard
- [x] Harness 309/309 PASS (+16: bright defaults logo-left/grade-on/panel-stay, old-project one-time migration + post-migration choices preserved, grade filter medium/off, export graph grade + panel slide 0.6 easeOutCubic + no chip bounce, paneltext stagger 0.35, frame layer all designs, wheel guard block/allow, speaker 6s)
- [x] Build 0 warnings/errors, exe PE32 x86
- [x] Real FFmpeg exports via app graph (tests/output-v095/): square-news, wide (intro/outro), reels-news; animation frames 0.3/0.6/1.2/7s + bright thumbnails 4 sizes; proof files/bright-video-proof.jpg (PIL mirror layers, app filtergraph exact)
- [ ] User PC only: GDI+ Bengali rendering, WMP overlay, wheel-guard feel, Pentium export speed with grade
