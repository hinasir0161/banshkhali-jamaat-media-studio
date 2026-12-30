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
