using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text;

namespace BanshkhaliJamaatStudio
{
    /* v0.7.0 video timing system (Blueprint Phase 2): every element has
       its own lifetime — logo bug whole video, headline strap 5-6s,
       speaker name ~6s per turn (multi-speaker list), quote panel by
       word count, locator 4-5s, ticker + logo flip/shine OFF by
       default, intro 3s / outro 3.5s optional per design, exit
       animations for all elements, timing kept even when animation is
       off. Live design removed. Pure logic — testable headlessly. */

    [DataContract]
    public class ClipItem
    {
        [DataMember] public string Path = "";
        [DataMember] public double Duration = 0;   // probed seconds
        [DataMember] public bool HasAudio = false;
        [DataMember] public double TrimStart = 0;
        [DataMember] public double TrimEnd = 0;    // 0 = to end
        [DataMember] public bool Mute = false;
        [DataMember] public int Rotate = 0;        // 0, 90, 180, 270
        [DataMember] public bool RotateTouched = false; // user set it: probe must not overwrite (M-27)
        public double EffectiveDuration
        {
            get {
                // defensive even before Normalize(): a hand-edited
                // project must never yield NaN/Infinity (M25)
                double dur = FiniteOr(Duration, 0), ts = FiniteOr(TrimStart, 0),
                       te = FiniteOr(TrimEnd, 0);
                double end = te > ts + 0.05 ? te : dur;
                if (dur > 0 && end > dur) end = dur;
                return Math.Max(0, end - ts);
            }
        }
        internal static bool IsFinite(double v)
        { return !double.IsNaN(v) && !double.IsInfinity(v); }
        internal static double FiniteOr(double v, double fallback)
        { return IsFinite(v) ? v : fallback; }
        /* Finite clamp: NaN/Infinity -> fallback, else into [min,max]. */
        internal static double ClampFinite(double v, double fallback,
            double min, double max)
        {
            if (!IsFinite(v)) return fallback;
            return Math.Max(min, Math.Min(max, v));
        }
        public void Normalize()
        {
            Path = Path ?? "";
            // caps are generous sanity bounds (24h) so a corrupt or
            // future-version value cannot emit absurd -t/-ss arguments
            Duration = ClampFinite(Duration, 0, 0, 86400);
            TrimStart = ClampFinite(TrimStart, 0, 0, 86400);
            TrimEnd = ClampFinite(TrimEnd, 0, 0, 86400);
            if (Rotate != 90 && Rotate != 180 && Rotate != 270) Rotate = 0;
        }
        public ClipItem Clone()
        {
            return new ClipItem { Path = Path ?? "", Duration = Duration, HasAudio = HasAudio,
                TrimStart = TrimStart, TrimEnd = TrimEnd, Mute = Mute, Rotate = Rotate,
                RotateTouched = RotateTouched };
        }
    }

    /* One speaker lower-third cue (v0.7.0 multi-speaker). Start/Duration
       are seconds on the main footage timeline (intro card excluded).
       Name/photo blank by default — user-entered or auto-filled from
       the saved পদবি list, never prefilled from online. */
    [DataContract]
    public class SpeakerEntry
    {
        [DataMember] public string Name = "";
        [DataMember] public string Title = "";
        [DataMember] public string PhotoPath = "";
        [DataMember] public double Start = 5.8;
        [DataMember] public double Duration = 6;
        public double End { get { return Start + Duration; } }
        public void Normalize()
        {
            Name = Name ?? ""; Title = Title ?? ""; PhotoPath = PhotoPath ?? "";
            Start = ClipItem.ClampFinite(Start, 0, 0, 86400);
            Duration = ClipItem.IsFinite(Duration) && Duration > 0
                ? Math.Min(Duration, 3600) : 6;
        }
        public SpeakerEntry Clone()
        {
            return new SpeakerEntry { Name = Name ?? "", Title = Title ?? "",
                PhotoPath = PhotoPath ?? "", Start = Start, Duration = Duration };
        }
    }

    public static class SpeakerTiming
    {
        /* First appearance 6s (0.5 in + 5 hold + 0.5 out); the same
           person returning within 90s gets 4.5s, after a >90s gap
           the full 6s again (blueprint return rule, audit M15). */
        public static double DefaultDuration(List<SpeakerEntry> existing, string name)
        { return DefaultDuration(existing, name, -1); }
        public static double DefaultDuration(List<SpeakerEntry> existing,
            string name, double atTime)
        {
            if (existing != null && !string.IsNullOrEmpty(name)) {
                double lastEnd = -1;
                foreach (var s in existing)
                    if (s != null && s.Name == name
                        && ClipItem.IsFinite(s.End))
                        lastEnd = Math.Max(lastEnd, s.End);
                if (lastEnd >= 0)
                    return atTime >= 0 && atTime - lastEnd > 90 ? 6 : 4.5;
            }
            return 6;
        }
        public static void SortByTime(List<SpeakerEntry> list)
        {
            if (list == null) return;
            // null-safe (M25): nulls first; NaN Start sorts before
            // numbers via Double.CompareTo and never throws
            list.Sort((a, b) => {
                if (a == null) return b == null ? 0 : -1;
                if (b == null) return 1;
                int c = a.Start.CompareTo(b.Start);
                return c != 0 ? c : a.End.CompareTo(b.End);
            });
        }
        /* Shared message texts: the live UI warning (Validate below)
           and the export-blocking errors (VideoExportPlan.Validate)
           must say exactly the same thing (C6). */
        internal static string NonFiniteMessage(SpeakerEntry s)
        {
            return "সতর্কবার্তা: \"" + (s.Name ?? "").Trim()
                + "\"-এর নামের সময়ের মান ঠিক নেই (ভুল/অসীম সংখ্যা) — "
                + "শুরু ও দৈর্ঘ্যের সময় আবার বসান।";
        }
        internal static string StartAfterEndMessage(SpeakerEntry s)
        {
            return "সতর্কবার্তা: \"" + s.Name.Trim()
                + "\"-এর নাম ভিডিও শেষ হওয়ার পরে বসানো হয়েছে — "
                + "এই নাম কখনোই দেখা যাবে না। শুরুর সময় কমান।";
        }
        internal static string EndAfterEndMessage(SpeakerEntry s)
        {
            return "সতর্কবার্তা: \"" + s.Name.Trim()
                + "\"-এর নাম ভিডিও শেষ হওয়ার পরেও থেকে যাচ্ছে — "
                + "নামের শেষ অংশ দেখা যাবে না। শুরুর সময় বা দৈর্ঘ্য কমান।";
        }
        internal static string OverlapMessage(SpeakerEntry a, SpeakerEntry b)
        {
            return "সতর্কবার্তা: \"" + a.Name.Trim() + "\" আর \""
                + b.Name.Trim() + "\"-এর নাম একসঙ্গে উঠছে। আগের নাম "
                + "যাওয়ার অন্তত ০.৩ সেকেন্ড পর পরের নাম বসান (শুরু সময় বদলান)।";
        }
        /* Named speakers only, sorted by start — the set that renders. */
        internal static List<SpeakerEntry> NamedSorted(List<SpeakerEntry> list)
        {
            var named = new List<SpeakerEntry>();
            if (list != null)
                foreach (var s in list)
                    if (s != null && (s.Name ?? "").Trim().Length > 0) named.Add(s);
            SortByTime(named);
            return named;
        }
        /* Bengali warning for overlapping cues / too-long name, or null.
           Previous name must be gone at least 0.3s before the next. */
        public static string Validate(List<SpeakerEntry> list)
        { return Validate(list, 0); }
        /* mainDuration > 0 also warns when a name starts after the
           footage has ended and would never appear (M-31). */
        public static string Validate(List<SpeakerEntry> list,
            double mainDuration)
        {
            if (list == null) return null;
            var named = NamedSorted(list);
            foreach (var s in named)
                if (!ClipItem.IsFinite(s.Start) || !ClipItem.IsFinite(s.Duration))
                    return NonFiniteMessage(s);
            foreach (var s in named)
                if (s.Duration > 10)
                    return "সতর্কবার্তা: \"" + s.Name.Trim() + "\"-এর নাম "
                        + BengaliDate.Digits(s.Duration.ToString("0.#"))
                        + " সেকেন্ড থাকছে — নাম ১০ সেকেন্ডের বেশি থাকা ঠিক নয়, "
                        + "সাধারণত ৬ সেকেন্ডই যথেষ্ট।";
            if (mainDuration > 0 && ClipItem.IsFinite(mainDuration))
                foreach (var s in named) {
                    if (s.Start >= mainDuration)
                        return StartAfterEndMessage(s);
                    if (s.End > mainDuration + 0.01)
                        return EndAfterEndMessage(s);
                }
            for (int i = 1; i < named.Count; i++) {
                double gap = named[i].Start - named[i - 1].End;
                if (gap < 0.3)
                    return OverlapMessage(named[i - 1], named[i]);
            }
            return null;
        }
        public static SpeakerEntry FromLegacy(string name, string title,
            string photoPath, double start, double duration)
        {
            var s = new SpeakerEntry {
                Name = name ?? "", Title = title ?? "",
                PhotoPath = photoPath ?? "",
                Start = start < 0 || !ClipItem.IsFinite(start) ? 5.8 : start,
                Duration = duration <= 0 || !ClipItem.IsFinite(duration)
                    ? 6 : duration };
            s.Normalize();
            return s;
        }
    }

    [DataContract]
    public class VideoOptionsData
    {
        [DataMember] public bool Fill = true;        // legacy: fill frame (crop) vs fit (bars)
        /* Framing (audit phase 3): 0 centre-crop fill, 1 blurred-bg
           fill (whole picture, no subject loss), 2 fit with bars,
           3 crop keeping top (heads), 4 crop keeping bottom.
           -1 = member missing in an old project -> derive from Fill. */
        [DataMember] public int Framing = -1;
        [DataMember] public double Volume = 1.0;     // 0..1.5
        [DataMember] public bool Loudnorm = true;
        [DataMember] public bool Fade = true;
        [DataMember] public bool Animation = true;
        [DataMember] public bool LogoOn = true;
        [DataMember] public int LogoPos = 1;         // 0 right, 1 left (v0.9.5 default LEFT, user-fixed)
        [DataMember] public int LogoSize = 0;        // small bug is the broadcast default (audit)        // 0 small, 1 medium, 2 large
        [DataMember] public int Quality = 0;         // 0 fast (recommended, weak PC), 1 normal, 2 high
        [DataMember] public double TitleDur = 2.2;   // intro card (shortened, audit)
        [DataMember] public double OutroDur = 2.5;   // outro card (shortened, audit)
        [DataMember] public double LowerStart = 5.8;   // legacy single-speaker
        [DataMember] public double LowerDur = 6;     // legacy single-speaker
        // v0.7.0 timing options (missing in old projects = defaults below)
        [DataMember] public bool TickerOn = false;       // default OFF
        [DataMember] public bool LogoShine = false;      // default OFF; now flip-only (geq shine removed), 30s cycle
        [DataMember] public bool PersistentStrap = true; // v0.9.5: panel stays whole video DEFAULT (Media Wing), option to exit
        [DataMember] public bool BrightGrade = true;    // v0.9.5 bright footage grade, default ON
        [DataMember] public int BrightLevel = 1;       // 0 light, 1 medium, 2 strong
        [DataMember] public bool BrightMigrated = false;// one-time v0.9.5 migration flags
        [DataMember] public bool LogoLeftMigrated = false;
        [DataMember] public bool PanelStayMigrated = false;
        [DataMember] public int IntroSetting = 0;   // 0 design default, 1 on, 2 off
        [DataMember] public int OutroSetting = 0;   // 0 design default, 1 on, 2 off
        [DataMember] public double HeadlineDur = 5.0;
        [DataMember] public double LocatorDur = 3.5;
        public void Normalize()
        {
            // every double finite-clamped (M25): Infinity previously
            // survived TitleDur/HeadlineDur and reached ffmpeg as -t inf
            Volume = ClipItem.ClampFinite(Volume, 1.0, 0, 1.5);
            // v0.9.5 one-time migrations for old projects (missing
            // members deserialize as false/0): logo fixed LEFT,
            // panel stays whole video, bright grade on. After this
            // the user's own choices are preserved.
            if (!LogoLeftMigrated) { LogoPos = 1; LogoLeftMigrated = true; }
            if (!PanelStayMigrated) { PersistentStrap = true; PanelStayMigrated = true; }
            if (!BrightMigrated) { BrightGrade = true; BrightLevel = 1; BrightMigrated = true; }
            if (BrightLevel < 0 || BrightLevel > 2) BrightLevel = 1;
            if (LogoPos < 0 || LogoPos > 1) LogoPos = 1;
            if (LogoSize < 0 || LogoSize > 2) LogoSize = 0;
            if (Framing < 0 || Framing > 4) Framing = Fill ? 0 : 2;
            Fill = Framing != 2;
            if (Quality < 0 || Quality > 2) Quality = 0;
            TitleDur = ClipItem.IsFinite(TitleDur) && TitleDur >= 0
                ? Math.Min(TitleDur, 120) : 2.2;
            OutroDur = ClipItem.IsFinite(OutroDur) && OutroDur >= 0
                ? Math.Min(OutroDur, 120) : 2.5;
            LowerStart = ClipItem.IsFinite(LowerStart) && LowerStart > 0
                ? Math.Min(LowerStart, 86400) : 5.8; // missing member = staggered default
            LowerDur = ClipItem.IsFinite(LowerDur) && LowerDur > 0
                ? Math.Min(LowerDur, 3600) : 6;
            if (IntroSetting < 0 || IntroSetting > 2) IntroSetting = 0;
            if (OutroSetting < 0 || OutroSetting > 2) OutroSetting = 0;
            // 0 = member missing in an old/partial file -> blueprint default
            HeadlineDur = ClipItem.IsFinite(HeadlineDur) && HeadlineDur > 0
                ? Math.Min(HeadlineDur, 600) : 5.0;
            LocatorDur = ClipItem.IsFinite(LocatorDur) && LocatorDur > 0
                ? Math.Min(LocatorDur, 600) : 3.5;
        }
        /* True when any timing/volume value is NaN/Infinity — export
           blocks on this instead of silently normalising (C6/M25). */
        public bool HasNonFinite()
        {
            return !ClipItem.IsFinite(Volume) || !ClipItem.IsFinite(TitleDur)
                || !ClipItem.IsFinite(OutroDur) || !ClipItem.IsFinite(LowerStart)
                || !ClipItem.IsFinite(LowerDur) || !ClipItem.IsFinite(HeadlineDur)
                || !ClipItem.IsFinite(LocatorDur);
        }
        public bool EffectiveIntro(VideoSpec spec)
        {
            if (!ClipItem.IsFinite(TitleDur) || TitleDur <= 0.1) return false;
            return IntroSetting == 1 || (IntroSetting == 0 && spec != null && spec.TitleOutro);
        }
        public bool EffectiveOutro(VideoSpec spec)
        {
            if (!ClipItem.IsFinite(OutroDur) || OutroDur <= 0.1) return false;
            return OutroSetting == 1 || (OutroSetting == 0 && spec != null && spec.TitleOutro);
        }
    }

    /* Blueprint element x timing table (defaults; durations adjustable
       in options where noted). Windows are [start, end] seconds on the
       main footage timeline; end < 0 means whole video. */
    public static class VideoTiming
    {
        public const double HeadlineStart = 0.4;   // + HeadlineDur 5 = gone by 5.4s, before default speaker 5.8s
        public const double QuoteStart = 0.4;
        public const double LocatorStart = 0.2;    // chip pop 0.2-0.5s (spec), + LocatorDur
        public const double SpeakerIn = 0.5, SpeakerOut = 0.5;
        public const double LogoBuild = 0.8;
        public const double LogoCycle = 30;        // shine/flip at most every 30s

        /* Quote panel: words x 0.55s, at least 6s (readable twice,
           audit), at most 14s. */
        public static double QuoteDuration(string quoteText)
        {
            int words = 0;
            if (!string.IsNullOrEmpty(quoteText))
                words = quoteText.Split(new[] { ' ', '\n', '\r', '\t' },
                    StringSplitOptions.RemoveEmptyEntries).Length;
            return Math.Max(6, Math.Min(14, words * 0.55));
        }
        static bool IsQuoteDesign(string designId)
        {
            return designId == "video-square" || designId == "video-speech"
                || designId == "video-vertical";
        }
        /* Window for a base layer kind. Speaker layers carry their own
           window from the SpeakerEntry. */
        public static void WindowFor(string designId, string kind,
            VideoOptionsData opt, double quoteSeconds,
            out double start, out double end)
        {
            if (opt == null) opt = new VideoOptionsData();
            start = 0; end = -1;
            switch (kind) {
                case "logo": case "backdrop": case "frame":
                    start = 0; end = -1; break;              // whole video
                case "ticker": case "tickerbar":
                    start = 0; end = -1; break;              // only when enabled
                case "chip": case "badge":
                    start = LocatorStart; end = LocatorStart + opt.LocatorDur; break;
                case "panel": case "header": case "footer":
                case "paneltext": case "headertext": case "footertext":
                case "titletext": case "shade": {
                    bool textLayer = kind.EndsWith("text") && kind != "titletext";
                    if (opt.PersistentStrap && kind != "titletext"
                        && kind != "shade") {
                        start = textLayer ? 0.35 : 0; end = -1; break;
                    }
                    bool quote = IsQuoteDesign(designId)
                        && (kind == "panel" || kind == "footer"
                            || kind == "header"); // vertical header+footer exit together
                    if (quote) {
                        start = QuoteStart + (textLayer ? 0.35 : 0);
                        end = QuoteStart + (quoteSeconds > 0 ? quoteSeconds : 6);
                    } else if (designId == "video-song") {
                        // chip first, title after it leaves (no pile-up)
                        start = 1.2; end = 5.4; // gone before default speaker 5.8
                    } else {
                        start = HeadlineStart + (textLayer ? 0.35 : 0);
                        end = HeadlineStart + opt.HeadlineDur;
                    }
                    break;
                }
                default:
                    start = 0; end = -1; break;
            }
        }
        /* Phase 5 preview fidelity: no clip yet = static identity
           preview (-1), never a fake t=2 timed frame. This is what
           makes the intro/wide title-card preview reachable. */
        public static double PreviewTimeFor(bool hasClip, double mainT)
        { return hasClip ? Math.Max(0, mainT) : -1; }
        /* Ticker scroll maths shared by export graph + preview:
           speed clamp and offset mirror LayerOverlay exactly. */
        public static double TickerSpeed(int stripWidth)
        { return Math.Max(70, Math.Min(120, Math.Max(2, stripWidth) / 18.0)); }
        public static double TickerOffset(double t, int stripWidth)
        {
            int tw = Math.Max(2, stripWidth);
            if (t < 0) t = 0;
            double x = (t * TickerSpeed(tw)) % tw;
            return x < 0 ? x + tw : x;
        }
        /* Layer animation approximation for the WMP overlay, mirroring
           LayerOverlay easings: returns dx/dy px + alpha 0..1 + scale.
           Animation off / backdrop = identity (timing still applies). */
        public static void LayerAnim(string kind, double t, double start,
            double end, bool animation, int layerW, int layerH,
            out double dx, out double dy, out double alpha, out double scale)
        {
            dx = 0; dy = 0; alpha = 1; scale = 1;
            if (!animation || kind == "backdrop" || t < 0) return;
            // v0.9.5 spec timings: panel slide 0.6s, text rise 0.45s,
            // chip pop 0.3s, speaker rise 0.35s; exit 0.4s. easeOutCubic.
            double inDur = kind == "panel" || kind == "footer"
                || kind == "header" || kind == "strip" ? 0.6
                : kind == "chip" || kind == "badge" ? 0.3
                : kind != null && kind.StartsWith("speaker") ? 0.35 : 0.45;
            double uIn = Clamp01D((t - start) / inDur);
            double uOut = end > 0 ? Clamp01D((end - t) / 0.4) : 1;
            alpha = Math.Min(uIn, uOut);
            double eIn = Math.Pow(1 - uIn, 3), eOut = Math.Pow(1 - uOut, 3);
            if (kind != null && (kind.StartsWith("speaker") || kind == "lower"))
                dy = 28 * (eIn + eOut);
            else if (kind == "panel" || kind == "footer" || kind == "strip")
                dy = layerH * eIn + Math.Min(layerH, 140) * eOut;
            else if (kind == "header")
                dy = -layerH * eIn - Math.Min(layerH, 120) * eOut;
            else if (kind == "paneltext" || kind == "headertext"
                || kind == "footertext" || kind == "titletext")
                dy = 36 * (eIn + eOut);
            else if (kind == "chip" || kind == "badge")
                scale = (0.9 + 0.1 * (1 - eIn)) * (0.9 + 0.1 * (1 - eOut));
            else if (kind == "ticker" || kind == "tickerbar")
                alpha = Clamp01D(t / 0.5);
        }
        static double Clamp01D(double v)
        { return v < 0 ? 0 : v > 1 ? 1 : v; }
        public static bool VisibleAt(double start, double end, double t)
        {
            if (t < 0) return true; // static design preview: show all
            return t >= start && (end < 0 || t < end);
        }
        /* Which timed elements are on screen at main-timeline time t —
           drives the preview timing label + refresh signature. */
        public static string VisibleSignature(string designId,
            VideoOptionsData opt, List<SpeakerEntry> speakers,
            double quoteSeconds, double t)
        {
            var spec = VideoDesigns.Spec(designId);
            var parts = new List<string>();
            foreach (string kind in spec.Layers) {
                if ((kind == "ticker" || kind == "tickerbar")
                    && (opt == null || !opt.TickerOn)) continue;
                if (kind == "logo" && opt != null && !opt.LogoOn) continue;
                double s, e;
                WindowFor(designId, kind, opt, quoteSeconds, out s, out e);
                if (VisibleAt(s, e, t)) parts.Add(kind);
            }
            if (speakers != null)
                for (int i = 0; i < speakers.Count; i++) {
                    var sp = speakers[i];
                    if (sp != null && (sp.Name ?? "").Trim().Length > 0
                        && VisibleAt(sp.Start, sp.End, t))
                        parts.Add("speaker" + i);
                }
            // Phase 5: during in/out transitions the overlay must
            // refresh per ~100ms bucket, not only at boundaries.
            if (opt != null && opt.Animation && t >= 0) {
                bool transitioning = false;
                foreach (string kind in spec.Layers) {
                    double s, e;
                    WindowFor(designId, kind, opt, quoteSeconds, out s, out e);
                    if ((t >= s && t < s + 0.5) || (e > 0 && t > e - 0.5 && t < e))
                        transitioning = true;
                }
                if (speakers != null) foreach (var sp in speakers)
                    if (sp != null && ((t >= sp.Start && t < sp.Start + 0.5)
                        || (t > sp.End - 0.5 && t < sp.End)))
                        transitioning = true;
                if (transitioning)
                    parts.Add("anim" + (int)Math.Floor(t * 10));
                if (opt.TickerOn) parts.Add("tick" + (int)Math.Floor(t * 4));
            }
            return string.Join(",", parts.ToArray());
        }
        public static string VisibleLabel(string designId,
            VideoOptionsData opt, List<SpeakerEntry> speakers,
            double quoteSeconds, double t)
        {
            string sig = VisibleSignature(designId, opt, speakers, quoteSeconds, t);
            var names = new List<string>();
            foreach (string p in sig.Split(new[] { ',' },
                    StringSplitOptions.RemoveEmptyEntries)) {
                if (p == "panel" || p == "header" || p == "footer"
                    || p == "paneltext" || p == "headertext" || p == "footertext"
                    || p == "titletext" || p == "shade") names.Add("হেডলাইন/প্যানেল");
                else if (p == "chip") names.Add("তারিখ/স্থান");
                else if (p == "ticker" || p == "tickerbar") names.Add("টিকার");
                else if (p == "badge") names.Add("তারিখ/স্থান");
                else if (p == "backdrop") names.Add("পটভূমি");
                else if (p == "logo") names.Add("লোগো");
                else if (p.StartsWith("speaker")) {
                    int idx;
                    if (int.TryParse(p.Substring(7), out idx)
                        && speakers != null && idx < speakers.Count)
                        names.Add("বক্তার নাম: " + speakers[idx].Name.Trim());
                }
            }
            // de-duplicate, keep order
            var seen = new List<string>();
            foreach (string n in names) if (!seen.Contains(n)) seen.Add(n);
            return seen.Count == 0 ? "শুধু ফুটেজ"
                : "এখন দেখাচ্ছে: " + string.Join(" + ", seen.ToArray());
        }
    }

    public class VideoSpec
    {
        public string Id; public int W, H, FootX, FootY, FootW, FootH;
        public string[] Layers;      // base layer kinds in draw order
        public bool TitleOutro;      // intro/outro on by default
        public VideoSpec(string id, int w, int h, int fx, int fy, int fw, int fh,
            bool titleOutro, params string[] layers)
        { Id = id; W = w; H = h; FootX = fx; FootY = fy; FootW = fw; FootH = fh;
          TitleOutro = titleOutro; Layers = layers; }
    }

    public static class VideoDesigns
    {
        /* 11 designs (live frame removed in v0.7.0 — no live feature).
           Panel/header/footer designs now run footage full-frame behind
           the timed panel, so when the panel exits the clean footage +
           logo bug remain (broadcast behaviour, not a photocard). Press
           briefing keeps its backdrop set + footage window. */
        public static readonly VideoSpec[] Specs = {
            new VideoSpec("video-square", 1080,1080, 0,0,1080,1080, false,
                "panel","paneltext","chip","logo","frame"),
            new VideoSpec("video-vertical", 1080,1920, 0,0,1080,1920, false,
                "header","headertext","footer","footertext","logo","frame"),
            new VideoSpec("video-wide", 1920,1080, 0,0,1920,1080, true,
                "chip","logo","frame"),
            new VideoSpec("video-wide-news", 1920,1080, 0,0,1920,1080, false,
                "panel","paneltext","tickerbar","ticker","chip","logo","frame"),
            new VideoSpec("video-square-news", 1080,1080, 0,0,1080,1080, false,
                "panel","paneltext","chip","logo","frame"),
            new VideoSpec("video-reels-news", 1080,1920, 0,0,1080,1920, false,
                "header","headertext","chip","logo","frame"),
            new VideoSpec("video-speech", 1080,1080, 0,0,1080,1080, false,
                "panel","paneltext","chip","logo","frame"),
            // press rebuilt (audit 3.5/10): full-frame footage, no fake
            // backdrop strip; lower strap + ticker like a real briefing
            new VideoSpec("video-press", 1920,1080, 0,0,1920,1080, false,
                "panel","paneltext","tickerbar","ticker","chip","logo","frame"),
            new VideoSpec("video-song", 1920,1080, 0,0,1920,1080, false,
                "shade","titletext","chip","logo","frame"),
            new VideoSpec("video-intro", 1080,1080, 0,0,1080,1080, true,
                "chip","logo","frame"),
            new VideoSpec("video-portrait", 1080,1350, 0,0,1080,1350, false,
                "panel","paneltext","chip","logo","frame"),
        };
        public static VideoSpec Spec(string id)
        {
            foreach (var s in Specs) if (s.Id == id) return s;
            // removed live design (and anything unknown) -> nearest design
            foreach (var s in Specs) if (s.Id == "video-wide") return s;
            return Specs[0];
        }
        public static bool IsVideo(string id)
        { foreach (var s in Specs) if (s.Id == id) return true; return false; }
        public static bool HasTicker(string id)
        {
            foreach (string k in Spec(id).Layers) if (k == "ticker") return true;
            return false;
        }
    }

    /* One rendered design layer PNG with placement + timing window.
       End < 0 = whole video. */
    public class LayerFile
    {
        public string Kind, Path; public int X, Y, W, H;
        public double Start = 0, End = -1;
        public LayerFile(string kind, string path, int x, int y, int w, int h)
        { Kind = kind; Path = path; X = x; Y = y; W = w; H = h; }
        public LayerFile(string kind, string path, int x, int y, int w, int h,
            double start, double end)
        { Kind = kind; Path = path; X = x; Y = y; W = w; H = h;
          Start = start; End = end; }
    }

    public class VideoExportPlan
    {
        public string DesignId;
        public List<ClipItem> Clips = new List<ClipItem>();
        public List<LayerFile> Layers = new List<LayerFile>();
        public List<SpeakerEntry> Speakers = new List<SpeakerEntry>();
        public VideoOptionsData Opt = new VideoOptionsData();
        public string OutputPath;
        public double MainDuration
        {
            get {
                double t = 0;
                if (Clips != null)
                    foreach (var c in Clips)
                        if (c != null) t += c.EffectiveDuration;
                return ClipItem.FiniteOr(t, 0);
            }
        }
        /* Export-BLOCKING problems in Bengali (M-24 + C6): unknown
           duration, impossible trim, any non-finite clip/option/
           speaker value, overlapping speakers (gap < 0.3s — the
           later bar would silently cover the earlier name), and a
           speaker ending after the footage. These are errors, not
           click-through warnings; only ">10s name" stays a warning
           (SpeakerTiming.Validate). Empty list = safe to export. */
        public List<string> Validate()
        {
            var errors = new List<string>();
            if (Clips == null || Clips.Count == 0) {
                errors.Add("কোনো ভিডিও ক্লিপ যোগ করা হয়নি।");
                return errors;
            }
            for (int i = 0; i < Clips.Count; i++) {
                var c = Clips[i];
                string n = BengaliDate.Digits((i + 1).ToString());
                if (c == null || string.IsNullOrEmpty(c.Path)) {
                    errors.Add(n + " নম্বর ক্লিপটি ঠিক নেই।");
                    continue;
                }
                if (!ClipItem.IsFinite(c.Duration)
                    || !ClipItem.IsFinite(c.TrimStart)
                    || !ClipItem.IsFinite(c.TrimEnd))
                    errors.Add(n + " নম্বর ক্লিপের সময়ের মান ঠিক নেই "
                        + "(ভুল/অসীম সংখ্যা) — ক্লিপটি বাদ দিয়ে আবার যোগ করুন।");
                else if (c.Duration <= 0)
                    errors.Add(n + " নম্বর ক্লিপের দৈর্ঘ্য জানা যায়নি "
                        + "(probe হয়নি বা ফাইলটি পড়া যায়নি) — ক্লিপটি বাদ "
                        + "দিয়ে আবার যোগ করুন।");
                else if (c.TrimStart >= c.Duration)
                    errors.Add(n + " নম্বর ক্লিপের trim শুরুর সময় "
                        + "ক্লিপের দৈর্ঘ্যের চেয়ে বেশি — শুরুর সময় কমান।");
                else if (c.TrimEnd > 0 && c.TrimEnd <= c.TrimStart + 0.05)
                    errors.Add(n + " নম্বর ক্লিপের trim শেষের সময় শুরুর "
                        + "সময়ের পরে হতে হবে (অথবা 0 = শেষ পর্যন্ত)।");
            }
            if (Opt == null || Opt.HasNonFinite())
                errors.Add("ভিডিও অপশনের একটি মান ঠিক নেই (ভুল/অসীম সংখ্যা) — "
                    + "অপশনগুলো আবার সেট করে চেষ্টা করুন।");
            double main = MainDuration;
            var named = SpeakerTiming.NamedSorted(Speakers);
            foreach (var s in named) {
                if (!ClipItem.IsFinite(s.Start)
                    || !ClipItem.IsFinite(s.Duration)) {
                    errors.Add(SpeakerTiming.NonFiniteMessage(s));
                    continue;
                }
                if (main > 0 && s.Start >= main)
                    errors.Add(SpeakerTiming.StartAfterEndMessage(s));
                else if (main > 0 && s.End > main + 0.01)
                    errors.Add(SpeakerTiming.EndAfterEndMessage(s));
            }
            for (int i = 1; i < named.Count; i++) {
                var a = named[i - 1]; var b = named[i];
                if (!ClipItem.IsFinite(a.Start) || !ClipItem.IsFinite(a.Duration)
                    || !ClipItem.IsFinite(b.Start)
                    || !ClipItem.IsFinite(b.Duration)) continue;
                if (b.Start - a.End < 0.3)
                    errors.Add(SpeakerTiming.OverlapMessage(a, b));
            }
            return errors;
        }
        public double TotalDuration
        {
            get {
                var spec = VideoDesigns.Spec(DesignId);
                double t = MainDuration;
                if (Opt != null && Opt.EffectiveIntro(spec))
                    t += Math.Max(0, ClipItem.FiniteOr(Opt.TitleDur, 0));
                if (Opt != null && Opt.EffectiveOutro(spec))
                    t += Math.Max(0, ClipItem.FiniteOr(Opt.OutroDur, 0));
                return ClipItem.FiniteOr(t, MainDuration);
            }
        }
    }

    public static class FfmpegVideo
    {
        static string Q(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }
        static string N(double v)
        { return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }
        // ease-out cubic progress u in [0,1] as ffmpeg expression fragment
        static string Ease(string u) { return "(1-pow(1-" + u + "\\,3))"; }
        static string Clamp01(string x) { return "min(max(" + x + "\\,0)\\,1)"; }

        /* Logo bug: smooth build-in (scale 0.6->1 ease-out, 0.8s) then
           STATIC for the whole video. Optional flip (toggle, default
           off; the old geq shine sweep is REMOVED — per-pixel geq was
           the single most expensive filter in the graph and nearly
           invisible on a white disc) runs at most once per 30s cycle:
           smooth flip 28.4-29.3s (scale-x = |cos(pi*u)|). The exact
           logo artwork is only transformed, never redrawn.
           eval=frame scale is used ONLY while something actually
           moves: flip-on (whole video, opt-in) or the 0.8s build-in
           segment (see LogoChain); a static logo gets no scale. */
        public static string LogoScaleFilter(bool animation, bool flipOn)
        {
            if (!animation) return "format=rgba";
            string build = "if(lt(t\\,0.5)\\,0.7+0.3*" + Ease(Clamp01("t/0.5")) + "\\,1)";
            string flip = "1";
            if (flipOn)
                flip = "if(between(mod(t\\,30)\\,28.4\\,29.3)"
                     + "\\,max(0.08\\,abs(cos(PI*(mod(t\\,30)-28.4)/0.9)))\\,1)";
            return "scale=w='max(8\\,iw*" + build + "*" + flip + ")':h='ih*" + build
                 + "':eval=frame";
        }
        /* Full logo-bug chain producing [logos] from the logo input.
           Animation on + flip off + video longer than the build-in:
           split into an animated head (trim 0-0.8, fade+scale, centred
           on a transparent 0.8s plate because concat needs constant
           dimensions) and a static tail (trim from 0.8, no scale, no
           fade) joined by concat — so after 0.8s the only per-frame
           work is the small overlay blend itself. Verified against
           ffmpeg: seamless at 0.8s, exact frame count. */
        static string LogoChain(string inLabel, LayerFile logo,
            VideoOptionsData o, double mainDur)
        {
            if (!o.Animation)
                return "[" + inLabel + "]format=rgba[logos]";
            if (o.LogoShine || mainDur <= 0.6)
                // flip cycles need per-frame scale; very short video:
                // build-in is most of it anyway
                return "[" + inLabel + "]format=rgba,"
                     + "fade=t=in:st=0:d=0.5:alpha=1,"
                     + LogoScaleFilter(true, o.LogoShine) + "[logos]";
            int w = Math.Max(2, logo.W), h = Math.Max(2, logo.H);
            return "[" + inLabel + "]format=rgba,split[logoa][logob];"
                 + "[logoa]trim=0:0.5,setpts=PTS-STARTPTS,"
                 + "fade=t=in:st=0:d=0.5:alpha=1,"
                 + LogoScaleFilter(true, false) + "[logoanim];"
                 + "color=c=black@0:s=" + w + "x" + h + ":r=30:d=0.5,"
                 + "format=rgba[logoplate];"
                 + "[logoplate][logoanim]overlay=x='(" + w + "-overlay_w)/2'"
                 + ":y='(" + h + "-overlay_h)/2':shortest=1[logohead];"
                 + "[logob]trim=start=0.5,setpts=PTS-STARTPTS+0.5/TB[logotail];"
                 + "[logohead][logotail]concat=n=2:v=1:a=0[logos]";
        }

        /* Alpha fade in/out for a timed layer (exit animation). */
        static string FadeAlpha(LayerFile l, double inDur, double outDur)
        {
            string s = "format=rgba,fade=t=in:st=" + N(l.Start)
                + ":d=" + N(inDur) + ":alpha=1";
            if (l.End > 0)
                s += ",fade=t=out:st=" + N(Math.Max(l.Start, l.End - outDur))
                    + ":d=" + N(outDur) + ":alpha=1";
            return s;
        }
        static string Enable(LayerFile l)
        {
            return l.End > 0
                ? ":enable='between(t\\," + N(l.Start) + "\\," + N(l.End) + ")'"
                : "";
        }
        /* In/out progress expressions for slide animations. */
        static string UIn(LayerFile l, double dur)
        { return Clamp01("(t-" + N(l.Start) + ")/" + N(dur)); }
        static string UOut(LayerFile l, double dur)
        {
            return l.End > 0
                ? Clamp01("(" + N(l.End) + "-t)/" + N(dur)) : "1";
        }

        static string LayerOverlay(LayerFile l, VideoExportPlan plan, string inLabel,
            string layerLabel, string outLabel)
        {
            var o = plan.Opt;
            int cx = l.X + l.W / 2, cy = l.Y + l.H / 2;
            string enable = Enable(l);
            bool speaker = l.Kind.StartsWith("speaker") || l.Kind == "lower";
            /* Speed (audit): a timed layer's input is looped for its
               WINDOW only (-t End-Start in BuildExport) and shifted
               onto the main timeline here, so fade/scale/decode run
               only inside the window instead of the whole video.
               Fade/slide expressions use absolute t, which the shift
               preserves. shortest=1 must NOT be set on timed layers
               (the finite layer would cut the whole video at End);
               overlay's default eof repeat + enable window passes the
               main frame through outside the window. Verified against
               ffmpeg: exact frame count, layer only inside window.
               Whole-video layers keep shortest=1 (input -t mainDur). */
            bool timed = l.End > 0;
            string shift = timed && l.Start > 0.01
                ? "setpts=PTS+" + N(Math.Min(l.Start,
                    Math.Max(0.1, plan.MainDuration))) + "/TB," : "";
            string shortest = timed ? "" : ":shortest=1";
            // Animation OFF: no movement, but the timing window stays —
            // the name/headline still leaves on schedule (blueprint rule).
            if (!o.Animation || l.Kind == "backdrop") {
                if (shift.Length == 0)
                    return "[" + inLabel + "][" + layerLabel + "]overlay="
                         + l.X + ":" + l.Y + enable + shortest
                         + "[" + outLabel + "]";
                return "[" + layerLabel + "]" + shift + "format=rgba["
                     + layerLabel + "s];"
                     + "[" + inLabel + "][" + layerLabel + "s]overlay="
                     + l.X + ":" + l.Y + enable + shortest
                     + "[" + outLabel + "]";
            }
            if (speaker) {
                // v0.9.5 spec: 16:9 lower-third slides in from left
                // 0.5s easeOutCubic; square/reels name rises 28px +
                // fades 0.35s. Exit fade+settle 0.4s. No bounce.
                bool wide = plan.DesignId != null
                    && plan.DesignId.StartsWith("video-wide")
                    || plan.DesignId == "video-press"
                    || plan.DesignId == "video-song";
                if (wide) {
                    string off = "(pow(1-" + UIn(l, 0.5) + "\\,3))*"
                        + (l.W + 100);
                    return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.5, 0.4)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=x='"
                         + l.X + "-" + off + "':y=" + l.Y + enable + shortest + "[" + outLabel + "]";
                }
                string rise = "28*(pow(1-" + UIn(l, 0.35) + "\\,3)"
                    + "+pow(1-" + UOut(l, 0.4) + "\\,3))";
                return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.35, 0.4)
                     + "[" + layerLabel + "s];"
                     + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                     + ":y='" + l.Y + "+" + rise + "'" + enable + shortest + "[" + outLabel + "]";
            }
            switch (l.Kind) {
                case "panel": case "footer": case "strip": {
                    // full slide-up 0.6s easeOutCubic (spec), exit settle
                    string y = l.Y + "+" + l.H + "*pow(1-" + UIn(l, 0.6)
                        + "\\,3)+" + Math.Min(l.H, 140) + "*pow(1-" + UOut(l, 0.4) + "\\,3)";
                    return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.45, 0.4)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "'" + enable + shortest + "[" + outLabel + "]";
                }
                case "header": {
                    string y = l.Y + "-" + l.H + "*pow(1-" + UIn(l, 0.6)
                        + "\\,3)-" + Math.Min(l.H, 120) + "*pow(1-" + UOut(l, 0.4) + "\\,3)";
                    return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.45, 0.4)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "'" + enable + shortest + "[" + outLabel + "]";
                }
                case "chip": case "badge": {
                    // pop 90%->100% 0.3s, NO overshoot/bounce (spec)
                    string u = UIn(l, 0.3), uo = UOut(l, 0.4);
                    string f = "((0.9+0.1*" + Ease(u) + ")*(0.9+0.1*" + Ease(uo) + "))";
                    return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.3, 0.4)
                         + ",scale=w='max(2\\,iw*" + f + ")':h='max(2\\,ih*" + f
                         + ")':eval=frame[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=x='" + cx
                         + "-overlay_w/2':y='" + cy + "-overlay_h/2'" + enable
                         + shortest + "[" + outLabel + "]";
                }
                case "tickerbar": {
                    // bar fades in with its ticker text (M-34)
                    return "[" + layerLabel + "]format=rgba,"
                         + "fade=t=in:st=0:d=0.5:alpha=1[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay="
                         + l.X + ":" + l.Y + ":shortest=1[" + outLabel + "]";
                }
                case "ticker": {
                    /* Seamless loop, NO blank period (audit critical):
                       the old pad=iw+viewW + crop mod(W+viewW) spent
                       viewW/speed seconds scrolling through blank
                       padding. Now the text strip is tiled side by
                       side (n copies, n*W >= W+viewW) and the crop
                       offset is mod(t*speed, W): content is periodic
                       with period W, the crop window [x, x+viewW]
                       always lies inside real text, x=0 at t=0 starts
                       on-screen, and the wrap is invisible because
                       offset W shows exactly what offset 0 shows.
                       Verified with blackdetect: no blank segment. */
                    var spec = VideoDesigns.Spec(plan.DesignId);
                    int viewW = Math.Max(200, spec.W - l.X);
                    int tw = Math.Max(2, l.W);
                    int copies = viewW / tw + 2; // n*tw >= tw+viewW
                    double speed = VideoTiming.TickerSpeed(tw); // shared with preview
                    string cropX = "mod(t*" + N(speed) + "\\," + tw + ")";
                    var splitOut = new StringBuilder();
                    var stackIn = new StringBuilder();
                    for (int i = 0; i < copies; i++) {
                        splitOut.Append("[tk").Append(i).Append(']');
                        stackIn.Append("[tk").Append(i).Append(']');
                    }
                    return "[" + layerLabel + "]format=rgba,split=" + copies
                         + splitOut + ";"
                         + stackIn + "hstack=inputs=" + copies
                         + ",crop=w=" + viewW + ":h=ih:x='" + cropX + "'"
                         + ",fade=t=in:st=0:d=0.5:alpha=1"
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=x="
                         + l.X + ":y=" + l.Y
                         + ":shortest=1[" + outLabel + "]";
                }
                case "paneltext": case "headertext": case "footertext":
                case "titletext": {
                    // headline stagger: rise 36px + fade 0.45s, starts
                    // 0.35s after panel (window offset), exit 0.4s
                    string y = l.Y + "+36*pow(1-" + UIn(l, 0.45)
                        + "\\,3)+36*pow(1-" + UOut(l, 0.4) + "\\,3)";
                    return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.45, 0.4)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "'" + enable + shortest + "[" + outLabel + "]";
                }
                default: { // shade and anything else: fade in/out on window
                    if (l.End > 0 || l.Start > 0)
                        return "[" + layerLabel + "]" + shift + FadeAlpha(l, 0.5, 0.5)
                             + "[" + layerLabel + "s];"
                             + "[" + inLabel + "][" + layerLabel + "s]overlay="
                             + l.X + ":" + l.Y + enable + shortest
                             + "[" + outLabel + "]";
                    return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X + ":"
                         + l.Y + ":shortest=1[" + outLabel + "]";
                }
            }
        }

        /* v0.9.5 bright grade (Media Wing bright footage): medium =
           saturation +35%, brightness +~10%, contrast +8%, slight
           warmth. Returns "" when off. Shared by export + preview. */
        public static string BrightGradeFilter(VideoOptionsData o)
        {
            if (o == null || !o.BrightGrade) return "";
            switch (o.BrightLevel) {
                case 0: return "eq=brightness=0.025:saturation=1.18:contrast=1.04,"
                    + "colorbalance=rs=0.02:gs=0.01:bs=-0.02";
                case 2: return "eq=brightness=0.07:saturation=1.50:contrast=1.12,"
                    + "colorbalance=rs=0.05:gs=0.02:bs=-0.05";
                default: return "eq=brightness=0.05:saturation=1.35:contrast=1.08,"
                    + "colorbalance=rs=0.03:gs=0.01:bs=-0.03";
            }
        }

        /* Full export argument string. Inputs: clips, layer PNGs,
           title/outro layers, silence sources for audio-less segments. */
        public static string BuildExport(VideoExportPlan plan)
        {
            var spec = VideoDesigns.Spec(plan.DesignId);
            if (plan.Opt == null) plan.Opt = new VideoOptionsData();
            var o = plan.Opt;
            o.Normalize();
            // belt-and-braces if a caller skipped Validate(): the
            // graph must still never contain NaN/Infinity arguments
            foreach (var c in plan.Clips) if (c != null) c.Normalize();
            if (plan.Speakers != null)
                foreach (var sp in plan.Speakers)
                    if (sp != null) sp.Normalize();
            foreach (var l in plan.Layers) {
                if (!ClipItem.IsFinite(l.Start) || l.Start < 0) l.Start = 0;
                if (!ClipItem.IsFinite(l.End)) l.End = -1;
            }
            double mainDur0 = Math.Max(0.1, plan.MainDuration);
            bool intro0 = o.EffectiveIntro(spec), outro0 = o.EffectiveOutro(spec);
            var sb = new StringBuilder();
            sb.Append("-y -nostats -progress pipe:1 ");
            int inputIdx = 0;
            var clipInput = new List<int>();
            foreach (var c in plan.Clips) {
                // rotation is applied explicitly via transpose below;
                // ffmpeg must not autorotate as well (M-26 double-rotate)
                sb.Append("-noautorotate ");
                if (c.TrimStart > 0.01) sb.Append("-ss ").Append(N(c.TrimStart)).Append(' ');
                double eff = c.EffectiveDuration;
                if (eff > 0.05) sb.Append("-t ").Append(N(eff)).Append(' ');
                sb.Append("-i ").Append(Q(c.Path)).Append(' ');
                clipInput.Add(inputIdx++);
            }
            /* Layer inputs are per-layer (speaker0, speaker1, ...
               unique) and BOUNDED: a timed layer loops only for its
               window (LayerOverlay shifts it into place with setpts),
               a whole-video layer for the main duration, card layers
               for their card. Previously every layer PNG was decoded
               and fade/scale-processed for the whole video. */
            var layerInputs = new List<int>();
            foreach (var l in plan.Layers) {
                double dur;
                if (l.Kind == "title" || l.Kind == "titlelogo")
                    dur = Math.Max(0.1, o.TitleDur);
                else if (l.Kind == "outro" || l.Kind == "outrologo")
                    dur = Math.Max(0.1, o.OutroDur);
                else if (l.End > 0)
                    dur = Math.Max(0.1, Math.Min(l.End - l.Start,
                        Math.Max(0.1, mainDur0 - Math.Min(l.Start, mainDur0))));
                else
                    dur = mainDur0;
                sb.Append("-loop 1 -framerate 30 -t ").Append(N(dur))
                  .Append(" -i ").Append(Q(l.Path)).Append(' ');
                layerInputs.Add(inputIdx++);
            }
            var layerInput = new Dictionary<string, int>();
            for (int i = 0; i < plan.Layers.Count; i++)
                if (!layerInput.ContainsKey(plan.Layers[i].Kind))
                    layerInput[plan.Layers[i].Kind] = layerInputs[i];
            // silence sources: one per audio-less clip + intro + outro
            var silenceInput = new Dictionary<string, int>();
            for (int i = 0; i < plan.Clips.Count; i++)
                if (!plan.Clips[i].HasAudio) {
                    sb.Append("-f lavfi -t ").Append(N(Math.Max(0.1, plan.Clips[i].EffectiveDuration)))
                      .Append(" -i anullsrc=channel_layout=stereo:sample_rate=48000 ");
                    silenceInput["clip" + i] = inputIdx++;
                }
            bool intro = intro0, outro = outro0;
            if (intro) {
                sb.Append("-f lavfi -t ").Append(N(o.TitleDur))
                  .Append(" -i anullsrc=channel_layout=stereo:sample_rate=48000 ");
                silenceInput["title"] = inputIdx++;
            }
            if (outro) {
                sb.Append("-f lavfi -t ").Append(N(o.OutroDur))
                  .Append(" -i anullsrc=channel_layout=stereo:sample_rate=48000 ");
                silenceInput["outro"] = inputIdx++;
            }

            var f = new List<string>();
            // per-clip normalisation
            for (int i = 0; i < plan.Clips.Count; i++) {
                var c = plan.Clips[i];
                string rot = c.Rotate == 90 ? "transpose=1," : c.Rotate == 270 ? "transpose=2,"
                    : c.Rotate == 180 ? "hflip,vflip," : "";
                string fit;
                if (o.Framing == 1) {
                    // blurred-background fill: whole picture kept, the
                    // bars are a blurred/darkened copy of the footage
                    // itself (broadcast reframe, no subject loss)
                    f.Add("[" + clipInput[i] + ":v]" + rot + "split[fb" + i + "][ff" + i + "]");
                    f.Add("[fb" + i + "]scale=" + spec.FootW + ":" + spec.FootH
                        + ":force_original_aspect_ratio=increase,crop="
                        + spec.FootW + ":" + spec.FootH
                        + ",gblur=sigma=28,eq=brightness=-0.12:saturation=0.85[bg" + i + "]");
                    f.Add("[ff" + i + "]scale=" + spec.FootW + ":" + spec.FootH
                        + ":force_original_aspect_ratio=decrease[fg" + i + "]");
                    fit = null;
                    string gradeB = BrightGradeFilter(o);
                    f.Add("[bg" + i + "][fg" + i + "]overlay=(W-w)/2:(H-h)/2"
                        + (gradeB.Length > 0 ? "," + gradeB : "")
                        + ",fps=30,setsar=1,format=yuv420p,setpts=PTS-STARTPTS[v" + i + "]");
                } else {
                    string cropY = o.Framing == 3 ? ":0"
                        : o.Framing == 4 ? ":(ih-oh)" : "";
                    fit = o.Framing != 2
                        ? "scale=" + spec.FootW + ":" + spec.FootH
                          + ":force_original_aspect_ratio=increase,crop="
                          + spec.FootW + ":" + spec.FootH + ":((iw-ow)/2)" + cropY
                        : "scale=" + spec.FootW + ":" + spec.FootH
                          + ":force_original_aspect_ratio=decrease,pad=" + spec.FootW + ":" + spec.FootH
                          + ":(ow-iw)/2:(oh-ih)/2:color=0x043D1E";
                    string grade = BrightGradeFilter(o);
                    f.Add("[" + clipInput[i] + ":v]" + rot + fit
                        + (grade.Length > 0 ? "," + grade : "")
                        + ",fps=30,setsar=1,format=yuv420p,setpts=PTS-STARTPTS[v" + i + "]");
                }
                // pad/trim every segment to its exact effective length
                // so short audio can never desync later clips (M-25)
                string aFit = ",apad,atrim=0:" + N(Math.Max(0.1, c.EffectiveDuration))
                    + ",asetpts=PTS-STARTPTS";
                if (c.HasAudio) {
                    // 60ms micro-fades at clip joins only: no click /
                    // level jump, no speech eaten at the very start/end
                    double cd = Math.Max(0.1, c.EffectiveDuration);
                    string joinFade = "";
                    if (plan.Clips.Count > 1 && cd > 0.4) {
                        if (i > 0) joinFade += ",afade=t=in:st=0:d=0.06";
                        if (i < plan.Clips.Count - 1)
                            joinFade += ",afade=t=out:st=" + N(cd - 0.06) + ":d=0.06";
                    }
                    f.Add("[" + clipInput[i] + ":a]aresample=48000,"
                        + "aformat=sample_fmts=fltp:channel_layouts=stereo,asetpts=PTS-STARTPTS,"
                        + "volume=" + (c.Mute ? "0" : "1") + joinFade + aFit + "[a" + i + "]");
                }
                else
                    f.Add("[" + silenceInput["clip" + i] + ":a]asetpts=PTS-STARTPTS"
                        + aFit + "[a" + i + "]");
            }
            var concatIn = new StringBuilder();
            for (int i = 0; i < plan.Clips.Count; i++)
                concatIn.Append("[v").Append(i).Append("][a").Append(i).Append(']');
            f.Add(concatIn + "concat=n=" + plan.Clips.Count + ":v=1:a=1[catv][cata]");

            double mainDur = mainDur0;
            string cur; int step = 0;
            if (spec.FootX == 0 && spec.FootY == 0
                && spec.FootW == spec.W && spec.FootH == spec.H) {
                // footage covers the whole canvas (10/11 designs): the
                // green bg + full-frame overlay under it was invisible
                // work on every frame — skip it (design unchanged)
                cur = "catv";
            } else {
                // press design: footage window over the backdrop set
                f.Add("color=c=0x043D1E:s=" + spec.W + "x" + spec.H
                    + ":r=30:d=" + N(mainDur) + "[bg]");
                f.Add("[bg][catv]overlay=" + spec.FootX + ":" + spec.FootY
                    + ":shortest=1[base0]");
                cur = "base0";
            }
            for (int i = 0; i < plan.Layers.Count; i++) {
                var l = plan.Layers[i];
                if (l.Kind == "logo" || l.Kind == "title" || l.Kind == "titlelogo"
                    || l.Kind == "outro" || l.Kind == "outrologo") continue;
                // ticker is OFF by default — never render it unless enabled
                if ((l.Kind == "ticker" || l.Kind == "tickerbar") && !o.TickerOn)
                    continue;
                string next = "base" + (++step);
                f.Add(LayerOverlay(l, plan, cur, layerInputs[i] + ":v", next));
                cur = next;
            }
            // logo bug: build-in then static; optional flip at most
            // once per 30s (toggle, default off; geq shine removed)
            LayerFile logo = null;
            foreach (var l in plan.Layers) if (l.Kind == "logo") logo = l;
            if (o.LogoOn && logo != null) {
                int cx = logo.X + logo.W / 2, cy = logo.Y + logo.H / 2;
                f.Add(LogoChain(layerInput["logo"] + ":v", logo, o, mainDur));
                string next = "base" + (++step);
                f.Add("[" + cur + "][logos]overlay=x='" + cx + "-overlay_w/2':y='" + cy
                    + "-overlay_h/2':shortest=1[" + next + "]");
                cur = next;
            }
            f.Add("[" + cur + "]format=yuv420p[mainv]");

            /* Loudness (audit M2 + video critical): loudnorm runs on
               the MAIN segment only, BEFORE the silent intro/outro
               cards are concatenated — previously 6.5s of card silence
               dragged the measurement down (~2 LU quieter speech in
               package designs). Single-pass loudnorm is dynamic and
               cannot guarantee exactly -14 LUFS, but excluding card
               silence removes the design-dependent error. Volume
               stays AFTER loudnorm (else the slider is normalised
               away, M-25) and a limiter after volume caps peaks at
               0.841 (-1.5 dBFS) so volume up to 1.5x can no longer
               break the true-peak ceiling; level=0 stops alimiter's
               auto-level from re-normalising, latency=1 compensates
               its lookahead delay. Silent clips inside the main
               timeline still count toward the measurement. */
            string mainA = "[cata]aresample=48000";
            if (o.Loudnorm)
                mainA += ",loudnorm=I=-14:TP=-1.5:LRA=11,aresample=48000";
            mainA += ",volume=" + N(Math.Max(0, Math.Min(1.5, o.Volume)))
                   + ",alimiter=limit=0.841:attack=5:release=50:level=0:latency=1";
            f.Add(mainA + "[maina]");

            string finalV = "mainv", finalA = "maina";
            if (intro || outro) {
                var segV = new List<string>(); var segA = new List<string>();
                if (intro) {
                    f.Add(CardSegment(plan, layerInput, "title", "titlelogo",
                        o.TitleDur, spec, "tv"));
                    f.Add("[" + silenceInput["title"] + ":a]asetpts=PTS-STARTPTS[ta]");
                    segV.Add("[tv]"); segA.Add("[ta]");
                }
                segV.Add("[mainv]"); segA.Add("[maina]");
                if (outro) {
                    f.Add(CardSegment(plan, layerInput, "outro", "outrologo",
                        o.OutroDur, spec, "ov"));
                    f.Add("[" + silenceInput["outro"] + ":a]asetpts=PTS-STARTPTS[oa]");
                    segV.Add("[ov]"); segA.Add("[oa]");
                }
                var cc = new StringBuilder();
                for (int i = 0; i < segV.Count; i++) cc.Append(segV[i]).Append(segA[i]);
                f.Add(cc + "concat=n=" + segV.Count + ":v=1:a=1[allv][alla]");
                finalV = "allv"; finalA = "alla";
            }
            double total = Math.Max(0.1, plan.TotalDuration);
            string vChain = "[" + finalV + "]";
            if (o.Fade) {
                double fd = Math.Min(0.35, total / 4);
                vChain += "fade=t=in:st=0:d=" + N(fd)
                        + ",fade=t=out:st=" + N(Math.Max(0, total - fd)) + ":d=" + N(fd) + ",";
            }
            f.Add(vChain + "format=yuv420p[vout]");
            string aChain = "[" + finalA + "]aresample=48000";
            if (o.Fade) {
                // audio fade lives on the silent cards when present;
                // without cards only an 80ms de-click, so the first /
                // last words of speech are never faded away (audit)
                double fdIn = intro ? Math.Min(0.35, o.TitleDur)
                    : Math.Min(0.08, total / 4);
                double fdOut = outro ? Math.Min(0.35, o.OutroDur)
                    : Math.Min(0.08, total / 4);
                aChain += ",afade=t=in:st=0:d=" + N(fdIn)
                        + ",afade=t=out:st=" + N(Math.Max(0, total - fdOut))
                        + ":d=" + N(fdOut);
            }
            f.Add(aChain + "[aout]");

            sb.Append("-filter_complex \"").Append(string.Join(";", f.ToArray())).Append("\" ");
            sb.Append("-map \"[vout]\" -map \"[aout]\" ");
            /* Quality: Q0 weak-PC default — superfast/CRF23 (audit:
               CRF26 mosquitoed text/gradients on real footage)
               (was veryfast; audit measured 0.32-1.04x realtime on a
               far faster VM). maxrate/bufsize bound worst-case disk
               on noisy footage (unbounded CRF hit 29.5 Mbps in the
               audit); bt709 tags stop players guessing the matrix. */
            string preset = o.Quality == 0 ? "superfast"
                : o.Quality == 2 ? "medium" : "veryfast";
            string crf = o.Quality == 0 ? "23" : o.Quality == 2 ? "17" : "20";
            string maxrate = o.Quality == 0 ? "8M"
                : o.Quality == 2 ? "20M" : "12M";
            string bufsize = o.Quality == 0 ? "16M"
                : o.Quality == 2 ? "40M" : "24M";
            sb.Append("-c:v libx264 -preset ").Append(preset).Append(" -crf ").Append(crf)
              .Append(" -maxrate ").Append(maxrate).Append(" -bufsize ").Append(bufsize)
              .Append(" -profile:v high -r 30")
              .Append(" -color_primaries bt709 -color_trc bt709 -colorspace bt709")
              .Append(" -c:a aac -b:a ")
              .Append("160k")
              .Append(" -ar 48000 -movflags +faststart -t ").Append(N(total)).Append(' ');
            sb.Append(Q(plan.OutputPath));
            return sb.ToString();
        }

        /* Intro/outro card segment: bg + text fade/rise in and fade out
           + logo build-up (scale ease + one flip; geq shine removed).
           Card layer inputs are bounded to the card duration, so the
           eval=frame logo scale runs for ~3s, not the whole video. */
        static string CardSegment(VideoExportPlan plan, Dictionary<string, int> layerInput,
            string textKind, string logoKind, double dur, VideoSpec spec, string outLabel)
        {
            var parts = new List<string>();
            parts.Add("color=c=0x043D1E:s=" + spec.W + "x" + spec.H + ":r=30:d=" + N(dur)
                + "[" + outLabel + "bg]");
            string cur = outLabel + "bg";
            LayerFile text = null, logo = null;
            foreach (var l in plan.Layers) {
                if (l.Kind == textKind) text = l;
                if (l.Kind == logoKind) logo = l;
            }
            double fadeOutSt = Math.Max(0, dur - 0.5);
            if (text != null && layerInput.ContainsKey(textKind)) {
                if (plan.Opt.Animation) {
                    parts.Add("[" + layerInput[textKind] + ":v]format=rgba,"
                        + "fade=t=in:st=0.15:d=0.7:alpha=1,"
                        + "fade=t=out:st=" + N(fadeOutSt) + ":d=0.5:alpha=1["
                        + outLabel + "t]");
                    parts.Add("[" + cur + "][" + outLabel + "t]overlay=" + text.X
                        + ":y='" + text.Y + "+50*pow(1-" + Clamp01("(t-0.15)/0.7")
                        + "\\,3)':shortest=1[" + outLabel + "1]");
                } else {
                    parts.Add("[" + cur + "][" + layerInput[textKind] + ":v]overlay="
                        + text.X + ":" + text.Y + ":shortest=1[" + outLabel + "1]");
                }
                cur = outLabel + "1";
            }
            if (logo != null && layerInput.ContainsKey(logoKind) && plan.Opt.LogoOn) {
                int cx = logo.X + logo.W / 2, cy = logo.Y + logo.H / 2;
                if (plan.Opt.Animation) {
                    string u = Clamp01("t/0.9");
                    string build = "(0.5+0.5*" + Ease(u) + "+0.06*sin(PI*" + u + "))";
                    // no squash "flip" on cards (audit AI-tell):
                    // a calm ease-out build only
                    parts.Add("[" + layerInput[logoKind] + ":v]format=rgba,"
                        + "fade=t=in:st=0:d=0.4:alpha=1,"
                        + "fade=t=out:st=" + N(fadeOutSt) + ":d=0.5:alpha=1,"
                        + "scale=w='max(8\\,iw*"
                        + build + ")':h='ih*" + build + "':eval=frame["
                        + outLabel + "l]");
                    parts.Add("[" + cur + "][" + outLabel + "l]overlay=x='" + cx
                        + "-overlay_w/2':y='" + cy + "-overlay_h/2':shortest=1["
                        + outLabel + "2]");
                    cur = outLabel + "2";
                } else {
                    parts.Add("[" + cur + "][" + layerInput[logoKind] + ":v]overlay="
                        + logo.X + ":" + logo.Y + ":shortest=1[" + outLabel + "2]");
                    cur = outLabel + "2";
                }
            }
            parts.Add("[" + cur + "]format=yuv420p,fps=30,setsar=1[" + outLabel + "]");
            return string.Join(";", parts.ToArray());
        }

        // ---------- probe parsing ----------
        public class ProbeResult
        {
            public double Duration; public bool HasAudio;
            public int Width, Height, Rotation;
            /* Correction to apply, 0/90/180/270 (M-26). */
            public int NormalizedRotation
            { get { return ((Rotation % 360) + 360) % 360; } }
        }
        public static ProbeResult ParseProbe(string ffmpegStderr)
        {
            var r = new ProbeResult();
            if (string.IsNullOrEmpty(ffmpegStderr)) return r;
            // Phase 5 (M4): anchor to real Stream/Duration lines so
            // metadata text containing "Audio:"/"1920x1080" cannot
            // fake a stream or dimensions.
            foreach (string rawLine in ffmpegStderr.Split('\n')) {
                string line = rawLine.Trim();
                if (line.StartsWith("Stream #") || line.StartsWith("Stream:")) {
                    if (line.Contains(": Audio:")) r.HasAudio = true;
                    if (r.Width == 0 && line.Contains(": Video:")) {
                        var m = System.Text.RegularExpressions.Regex.Match(
                            line, @",\s*(\d{2,5})x(\d{2,5})(?:[\s,\[]|$)");
                        if (m.Success) {
                            int.TryParse(m.Groups[1].Value, out r.Width);
                            int.TryParse(m.Groups[2].Value, out r.Height);
                        }
                    }
                }
            }
            var dur = System.Text.RegularExpressions.Regex.Match(ffmpegStderr,
                @"Duration:\s*(\d+):(\d{2}):(\d{2}(?:\.\d+)?)");
            if (dur.Success) {
                double hh, mm2, ss;
                if (double.TryParse(dur.Groups[1].Value, out hh)
                    && double.TryParse(dur.Groups[2].Value, out mm2)
                    && double.TryParse(dur.Groups[3].Value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out ss))
                    r.Duration = hh * 3600 + mm2 * 60 + ss;
            }
            var rot = System.Text.RegularExpressions.Regex.Match(ffmpegStderr,
                @"rotate\s*:\s*(-?\d+)");
            if (rot.Success) int.TryParse(rot.Groups[1].Value, out r.Rotation);
            else {
                // modern phone files carry displaymatrix side data
                var dm = System.Text.RegularExpressions.Regex.Match(
                    ffmpegStderr, @"rotation of (-?\d+(?:\.\d+)?) degrees");
                double deg;
                if (dm.Success && double.TryParse(dm.Groups[1].Value,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out deg))
                    // displaymatrix angle is counter-clockwise; the
                    // correction we apply is clockwise
                    r.Rotation = (int)Math.Round(-deg);
            }
            return r;
        }

        // ---------- export progress / ETA ----------
        public class ProgressState
        {
            public double OutTimeSec = 0, Speed = 0; public bool Done = false;
            double _smoothSpeed = 0;
            public double SmoothSpeed { get { return _smoothSpeed; } }
            public void NoteSpeed(double speed)
            {
                if (speed <= 0) return;
                Speed = speed;
                // EMA so ETA doesn't flip wildly (m-15)
                _smoothSpeed = _smoothSpeed <= 0 ? speed
                    : _smoothSpeed * 0.7 + speed * 0.3;
            }
            public double Percent(double total)
            {
                if (total <= 0) return 0;
                double p = OutTimeSec / total * 100;
                // never sit at 100 before ffmpeg says done
                return Done ? 100 : Math.Min(99.5, p);
            }
            public double EtaSec(double total)
            {
                if (Done) return 0;
                double sp = _smoothSpeed > 0.01 ? _smoothSpeed : Speed;
                if (sp <= 0.01) return -1;
                if (total <= OutTimeSec) return 1; // finishing up
                return (total - OutTimeSec) / sp;
            }
        }
        public static bool ParseProgressLine(string line, ProgressState st)
        {
            if (string.IsNullOrEmpty(line)) return false;
            line = line.Trim();
            if (line.StartsWith("out_time_ms=")) {
                long us;
                if (long.TryParse(line.Substring(12), out us)) {
                    st.OutTimeSec = us / 1000000.0; return true;
                }
            } else if (line.StartsWith("out_time=")) {
                TimeSpan ts;
                if (TimeSpan.TryParse(line.Substring(9), out ts)) {
                    st.OutTimeSec = ts.TotalSeconds; return true;
                }
            } else if (line.StartsWith("speed=")) {
                string v = line.Substring(6).Trim().TrimEnd('x');
                double sp;
                if (double.TryParse(v, System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out sp)) {
                    st.NoteSpeed(sp); return true;
                }
            } else if (line == "progress=end") { st.Done = true; return true; }
            return false;
        }
        public static string FormatEta(double etaSec)
        {
            if (etaSec < 0) return "আনুমানিক বাকি সময়: হিসাব হচ্ছে…";
            long s = (long)Math.Ceiling(etaSec);
            if (s < 60) return "আনুমানিক বাকি সময়: " + BengaliDate.Digits(s.ToString()) + " সেকেন্ড";
            if (s >= 3600) {
                long h = s / 3600, mm = (s % 3600) / 60;
                return "আনুমানিক বাকি সময়: " + BengaliDate.Digits(h.ToString())
                    + " ঘণ্টা " + BengaliDate.Digits(mm.ToString()) + " মিনিট";
            }
            long m = s / 60, r = s % 60;
            return "আনুমানিক বাকি সময়: " + BengaliDate.Digits(m.ToString()) + " মিনিট "
                 + BengaliDate.Digits(r.ToString()) + " সেকেন্ড";
        }
        public static string FormatClock(double sec)
        {
            if (sec < 0) sec = 0;
            long s = (long)Math.Round(sec);
            if (s >= 3600) // h:mm:ss over one hour (m-14)
                return BengaliDate.Digits((s / 3600).ToString()) + ":"
                     + BengaliDate.Digits(((s % 3600) / 60).ToString("00"))
                     + ":" + BengaliDate.Digits((s % 60).ToString("00"));
            return BengaliDate.Digits((s / 60).ToString()) + ":"
                 + BengaliDate.Digits((s % 60).ToString("00"));
        }
    }
}
