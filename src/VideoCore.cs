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
                double end = TrimEnd > TrimStart + 0.05 ? TrimEnd : Duration;
                if (Duration > 0 && end > Duration) end = Duration;
                return Math.Max(0, end - TrimStart);
            }
        }
        public void Normalize()
        {
            Path = Path ?? "";
            if (double.IsNaN(Duration) || Duration < 0) Duration = 0;
            if (double.IsNaN(TrimStart) || TrimStart < 0) TrimStart = 0;
            if (double.IsNaN(TrimEnd) || TrimEnd < 0) TrimEnd = 0;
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
        [DataMember] public double Start = 1;
        [DataMember] public double Duration = 6;
        public double End { get { return Start + Duration; } }
        public void Normalize()
        {
            Name = Name ?? ""; Title = Title ?? ""; PhotoPath = PhotoPath ?? "";
            if (double.IsNaN(Start) || Start < 0) Start = 0;
            if (double.IsNaN(Duration) || Duration <= 0) Duration = 6;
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
           person returning gets 4.5s (blueprint return rule). */
        public static double DefaultDuration(List<SpeakerEntry> existing, string name)
        {
            if (existing != null && !string.IsNullOrEmpty(name))
                foreach (var s in existing)
                    if (s != null && s.Name == name) return 4.5;
            return 6;
        }
        public static void SortByTime(List<SpeakerEntry> list)
        {
            if (list == null) return;
            list.Sort((a, b) => a.Start.CompareTo(b.Start));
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
            var named = new List<SpeakerEntry>();
            foreach (var s in list)
                if (s != null && (s.Name ?? "").Trim().Length > 0) named.Add(s);
            SortByTime(named);
            foreach (var s in named)
                if (s.Duration > 10)
                    return "সতর্কবার্তা: \"" + s.Name.Trim() + "\"-এর নাম "
                        + BengaliDate.Digits(s.Duration.ToString("0.#"))
                        + " সেকেন্ড থাকছে — নাম ১০ সেকেন্ডের বেশি থাকা ঠিক নয়, "
                        + "সাধারণত ৬ সেকেন্ডই যথেষ্ট।";
            if (mainDuration > 0)
                foreach (var s in named)
                    if (s.Start >= mainDuration)
                        return "সতর্কবার্তা: \"" + s.Name.Trim()
                            + "\"-এর নাম ভিডিও শেষ হওয়ার পরে বসানো হয়েছে — "
                            + "এই নাম কখনোই দেখা যাবে না। শুরুর সময় কমান।";
            for (int i = 1; i < named.Count; i++) {
                double gap = named[i].Start - named[i - 1].End;
                if (gap < 0.3)
                    return "সতর্কবার্তা: \"" + named[i - 1].Name.Trim() + "\" আর \""
                        + named[i].Name.Trim() + "\"-এর নাম একসঙ্গে উঠছে। আগের নাম "
                        + "যাওয়ার অন্তত ০.৩ সেকেন্ড পর পরের নাম বসান (শুরু সময় বদলান)।";
            }
            return null;
        }
        public static SpeakerEntry FromLegacy(string name, string title,
            string photoPath, double start, double duration)
        {
            var s = new SpeakerEntry {
                Name = name ?? "", Title = title ?? "",
                PhotoPath = photoPath ?? "",
                Start = start < 0 || double.IsNaN(start) ? 1 : start,
                Duration = duration <= 0 || double.IsNaN(duration) ? 6 : duration };
            s.Normalize();
            return s;
        }
    }

    [DataContract]
    public class VideoOptionsData
    {
        [DataMember] public bool Fill = true;        // fill frame (crop) vs fit (bars)
        [DataMember] public double Volume = 1.0;     // 0..1.5
        [DataMember] public bool Loudnorm = true;
        [DataMember] public bool Fade = true;
        [DataMember] public bool Animation = true;
        [DataMember] public bool LogoOn = true;
        [DataMember] public int LogoPos = 0;         // 0 right, 1 left
        [DataMember] public int LogoSize = 1;        // 0 small, 1 medium, 2 large
        [DataMember] public int Quality = 0;         // 0 fast (recommended, weak PC), 1 normal, 2 high
        [DataMember] public double TitleDur = 3;     // intro card (blueprint 3s)
        [DataMember] public double OutroDur = 3.5;   // outro card (blueprint 3.5s)
        [DataMember] public double LowerStart = 1;   // legacy single-speaker
        [DataMember] public double LowerDur = 6;     // legacy single-speaker
        // v0.7.0 timing options (missing in old projects = defaults below)
        [DataMember] public bool TickerOn = false;       // default OFF
        [DataMember] public bool LogoShine = false;      // default OFF (30s cycle)
        [DataMember] public bool PersistentStrap = false;// headline whole video, opt-in
        [DataMember] public int IntroSetting = 0;   // 0 design default, 1 on, 2 off
        [DataMember] public int OutroSetting = 0;   // 0 design default, 1 on, 2 off
        [DataMember] public double HeadlineDur = 5.5;
        [DataMember] public double LocatorDur = 4.5;
        public void Normalize()
        {
            if (double.IsNaN(Volume)) Volume = 1.0;
            Volume = Math.Max(0, Math.Min(1.5, Volume));
            if (LogoPos < 0 || LogoPos > 1) LogoPos = 0;
            if (LogoSize < 0 || LogoSize > 2) LogoSize = 1;
            if (Quality < 0 || Quality > 2) Quality = 0;
            if (double.IsNaN(TitleDur) || TitleDur < 0) TitleDur = 3;
            if (double.IsNaN(OutroDur) || OutroDur < 0) OutroDur = 3.5;
            if (double.IsNaN(LowerStart) || LowerStart < 0) LowerStart = 1;
            if (double.IsNaN(LowerDur) || LowerDur <= 0) LowerDur = 6;
            if (IntroSetting < 0 || IntroSetting > 2) IntroSetting = 0;
            if (OutroSetting < 0 || OutroSetting > 2) OutroSetting = 0;
            // 0 = member missing in an old/partial file -> blueprint default
            if (double.IsNaN(HeadlineDur) || HeadlineDur <= 0) HeadlineDur = 5.5;
            if (double.IsNaN(LocatorDur) || LocatorDur <= 0) LocatorDur = 4.5;
        }
        public bool EffectiveIntro(VideoSpec spec)
        {
            if (TitleDur <= 0.1) return false;
            return IntroSetting == 1 || (IntroSetting == 0 && spec != null && spec.TitleOutro);
        }
        public bool EffectiveOutro(VideoSpec spec)
        {
            if (OutroDur <= 0.1) return false;
            return OutroSetting == 1 || (OutroSetting == 0 && spec != null && spec.TitleOutro);
        }
    }

    /* Blueprint element x timing table (defaults; durations adjustable
       in options where noted). Windows are [start, end] seconds on the
       main footage timeline; end < 0 means whole video. */
    public static class VideoTiming
    {
        public const double HeadlineStart = 0.5;   // + HeadlineDur 5.5 = gone by 6s
        public const double QuoteStart = 0.5;
        public const double LocatorStart = 0;      // + LocatorDur 4.5
        public const double SpeakerIn = 0.5, SpeakerOut = 0.5;
        public const double LogoBuild = 0.8;
        public const double LogoCycle = 30;        // shine/flip at most every 30s

        /* Quote panel: words x 0.45s, at least 4s, at most 12s. */
        public static double QuoteDuration(string quoteText)
        {
            int words = 0;
            if (!string.IsNullOrEmpty(quoteText))
                words = quoteText.Split(new[] { ' ', '\n', '\r', '\t' },
                    StringSplitOptions.RemoveEmptyEntries).Length;
            return Math.Max(4, Math.Min(12, words * 0.45));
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
                case "logo": case "backdrop":
                    start = 0; end = -1; break;              // whole video
                case "ticker": case "tickerbar":
                    start = 0; end = -1; break;              // only when enabled
                case "chip": case "badge":
                    start = LocatorStart; end = LocatorStart + opt.LocatorDur; break;
                case "panel": case "header": case "footer":
                case "titletext": case "shade": {
                    if (opt.PersistentStrap) { start = 0; end = -1; break; }
                    bool quote = IsQuoteDesign(designId)
                        && (kind == "panel" || kind == "footer");
                    if (quote) {
                        start = QuoteStart;
                        end = QuoteStart + (quoteSeconds > 0 ? quoteSeconds : 6);
                    } else {
                        start = HeadlineStart;
                        end = HeadlineStart + opt.HeadlineDur;
                    }
                    break;
                }
                default:
                    start = 0; end = -1; break;
            }
        }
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
                    || p == "titletext" || p == "shade") names.Add("হেডলাইন/প্যানেল");
                else if (p == "chip") names.Add("তারিখ/স্থান");
                else if (p == "ticker") names.Add("টিকার");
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
                "panel","chip","logo"),
            new VideoSpec("video-vertical", 1080,1920, 0,0,1080,1920, false,
                "header","footer","logo"),
            new VideoSpec("video-wide", 1920,1080, 0,0,1920,1080, true,
                "chip","logo"),
            new VideoSpec("video-wide-news", 1920,1080, 0,0,1920,1080, false,
                "panel","tickerbar","ticker","chip","logo"),
            new VideoSpec("video-square-news", 1080,1080, 0,0,1080,1080, false,
                "panel","chip","logo"),
            new VideoSpec("video-reels-news", 1080,1920, 0,0,1080,1920, false,
                "header","chip","logo"),
            new VideoSpec("video-speech", 1080,1080, 0,0,1080,1080, false,
                "panel","chip","logo"),
            new VideoSpec("video-press", 1920,1080, 0,430,1920,460, false,
                "backdrop","panel","tickerbar","ticker","logo"),
            new VideoSpec("video-song", 1920,1080, 0,0,1920,1080, false,
                "shade","titletext","logo"),
            new VideoSpec("video-intro", 1080,1080, 0,0,1080,1080, true,
                "chip","logo"),
            new VideoSpec("video-portrait", 1080,1350, 0,0,1080,1350, false,
                "panel","chip","logo"),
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
        { get { double t = 0; foreach (var c in Clips) t += c.EffectiveDuration; return t; } }
        /* Export-blocking problems in Bengali (M-24): unknown
           duration, impossible trim, speaker after the end. Empty
           list = safe to export. */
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
                if (c.Duration <= 0)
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
            string speakerWarning = SpeakerTiming.Validate(
                Speakers, MainDuration);
            if (speakerWarning != null
                && speakerWarning.Contains("কখনোই দেখা যাবে না"))
                errors.Add(speakerWarning);
            return errors;
        }
        public double TotalDuration
        {
            get {
                var spec = VideoDesigns.Spec(DesignId);
                double t = MainDuration;
                if (Opt.EffectiveIntro(spec)) t += Math.Max(0, Opt.TitleDur);
                if (Opt.EffectiveOutro(spec)) t += Math.Max(0, Opt.OutroDur);
                return t;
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
           STATIC for the whole video. Optional shine+flip (toggle,
           default off) runs at most once per 30s cycle: shine sweep
           27.5-28.6s, smooth flip 28.4-29.3s (scale-x = |cos(pi*u)|).
           The exact logo artwork is only transformed, never redrawn. */
        public static string LogoScaleFilter(bool animation, bool shineFlip)
        {
            if (!animation) return "scale=iw:ih";
            string build = "if(lt(t\\,0.8)\\,0.6+0.4*" + Ease(Clamp01("t/0.8")) + "\\,1)";
            string flip = "1";
            if (shineFlip)
                flip = "if(between(mod(t\\,30)\\,28.4\\,29.3)"
                     + "\\,max(0.08\\,abs(cos(PI*(mod(t\\,30)-28.4)/0.9)))\\,1)";
            return "scale=w='max(8\\,iw*" + build + "*" + flip + ")':h='ih*" + build
                 + "':eval=frame";
        }
        /* Shine layer: white diagonal band clipped to the logo disc,
           sweeping once per 30s cycle (27.5-28.6s). */
        public static string LogoShineFilter(int w, int h)
        {
            string cx = N(w / 2.0), cy = N(h / 2.0), r = N(Math.Min(w, h) / 2.0);
            string sweep = "((mod(T\\,30)-27.5)/1.1)*(" + (w + h) + ")";
            string alpha = "if(lt(pow(X-" + cx + "\\,2)+pow(Y-" + cy + "\\,2)\\,pow(" + r
                + "\\,2))\\,165*exp(-pow((X+Y-" + sweep + ")/30\\,2))\\,0)";
            return "color=c=white:s=" + w + "x" + h + ":r=15,format=rgba,"
                 + "geq=r=255:g=255:b=255:a='" + alpha + "'";
        }
        public static string LogoShineEnable()
        { return "between(mod(t\\,30)\\,27.5\\,28.6)"; }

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
            // Animation OFF: no movement, but the timing window stays —
            // the name/headline still leaves on schedule (blueprint rule).
            if (!o.Animation || l.Kind == "backdrop")
                return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X + ":" + l.Y
                     + enable + ":shortest=1[" + outLabel + "]";
            if (speaker) {
                // slide in from the left 0.5s, hold, slide out 0.5s
                string off = "(pow(1-" + UIn(l, VideoTiming.SpeakerIn) + "\\,3)"
                    + "+pow(1-" + UOut(l, VideoTiming.SpeakerOut) + "\\,3))*"
                    + (l.W + 100);
                return "[" + layerLabel + "]" + FadeAlpha(l, 0.5, 0.5)
                     + "[" + layerLabel + "s];"
                     + "[" + inLabel + "][" + layerLabel + "s]overlay=x='"
                     + l.X + "-" + off + "':y=" + l.Y + enable
                     + ":shortest=1[" + outLabel + "]";
            }
            switch (l.Kind) {
                case "panel": case "footer": case "strip": {
                    int rise = Math.Min(l.H, 140);
                    string y = l.Y + "+" + rise + "*pow(1-" + UIn(l, 0.5)
                        + "\\,3)+" + rise + "*pow(1-" + UOut(l, 0.5) + "\\,3)";
                    return "[" + layerLabel + "]" + FadeAlpha(l, 0.5, 0.5)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "'" + enable + ":shortest=1[" + outLabel + "]";
                }
                case "header": {
                    int drop = Math.Min(l.H, 120);
                    string y = l.Y + "-" + drop + "*pow(1-" + UIn(l, 0.5)
                        + "\\,3)-" + drop + "*pow(1-" + UOut(l, 0.5) + "\\,3)";
                    return "[" + layerLabel + "]" + FadeAlpha(l, 0.5, 0.5)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "'" + enable + ":shortest=1[" + outLabel + "]";
                }
                case "chip": case "badge": {
                    // pop in with slight overshoot, shrink/fade out
                    string u = UIn(l, 0.5), uo = UOut(l, 0.5);
                    string f = "((0.6+0.4*" + Ease(u) + "+0.08*sin(PI*" + u
                        + "))*(0.6+0.4*" + Ease(uo) + "))";
                    return "[" + layerLabel + "]" + FadeAlpha(l, 0.5, 0.5)
                         + ",scale=w='max(2\\,iw*" + f + ")':h='max(2\\,ih*" + f
                         + ")':eval=frame[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=x='" + cx
                         + "-overlay_w/2':y='" + cy + "-overlay_h/2'" + enable
                         + ":shortest=1[" + outLabel + "]";
                }
                case "tickerbar": {
                    // bar fades in with its ticker text (M-34)
                    return "[" + layerLabel + "]format=rgba,"
                         + "fade=t=in:st=0:d=0.5:alpha=1[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay="
                         + l.X + ":" + l.Y + ":shortest=1[" + outLabel + "]";
                }
                case "ticker": {
                    // Starts ON screen (text beginning visible at t=0),
                    // scrolls left inside the viewport right of the
                    // place label — never over it (M-03). Speed scales
                    // with text length so one loop takes ~8-30s.
                    var spec = VideoDesigns.Spec(plan.DesignId);
                    int viewW = Math.Max(200, spec.W - l.X);
                    double speed = Math.Max(80, Math.Min(220,
                        (l.W + viewW) / 24.0));
                    string cropX = "mod(t*" + N(speed) + "\\,"
                        + (l.W + viewW) + ")";
                    return "[" + layerLabel + "]format=rgba,"
                         + "fade=t=in:st=0:d=0.5:alpha=1,"
                         + "pad=iw+" + viewW + ":ih:0:0:color=black@0,"
                         + "crop=w=" + viewW + ":h=ih:x='" + cropX + "'"
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=x="
                         + l.X + ":y=" + l.Y
                         + ":shortest=1[" + outLabel + "]";
                }
                case "titletext": {
                    string y = l.Y + "+60*pow(1-" + UIn(l, 0.9)
                        + "\\,3)+60*pow(1-" + UOut(l, 0.5) + "\\,3)";
                    return "[" + layerLabel + "]" + FadeAlpha(l, 0.9, 0.5)
                         + "[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "'" + enable + ":shortest=1[" + outLabel + "]";
                }
                default: { // shade and anything else: fade in/out on window
                    if (l.End > 0 || l.Start > 0)
                        return "[" + layerLabel + "]" + FadeAlpha(l, 0.5, 0.5)
                             + "[" + layerLabel + "s];"
                             + "[" + inLabel + "][" + layerLabel + "s]overlay="
                             + l.X + ":" + l.Y + enable + ":shortest=1[" + outLabel + "]";
                    return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X + ":"
                         + l.Y + ":shortest=1[" + outLabel + "]";
                }
            }
        }

        /* Full export argument string. Inputs: clips, layer PNGs,
           title/outro layers, silence sources for audio-less segments. */
        public static string BuildExport(VideoExportPlan plan)
        {
            var spec = VideoDesigns.Spec(plan.DesignId);
            var o = plan.Opt;
            o.Normalize();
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
            // layer inputs are per-layer (speaker0, speaker1, ... unique)
            var layerInputs = new List<int>();
            foreach (var l in plan.Layers) {
                sb.Append("-loop 1 -framerate 30 -i ").Append(Q(l.Path)).Append(' ');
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
            bool intro = o.EffectiveIntro(spec), outro = o.EffectiveOutro(spec);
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
                string fit = o.Fill
                    ? "scale=" + spec.FootW + ":" + spec.FootH
                      + ":force_original_aspect_ratio=increase,crop=" + spec.FootW + ":" + spec.FootH
                    : "scale=" + spec.FootW + ":" + spec.FootH
                      + ":force_original_aspect_ratio=decrease,pad=" + spec.FootW + ":" + spec.FootH
                      + ":(ow-iw)/2:(oh-ih)/2:color=0x072C1E";
                f.Add("[" + clipInput[i] + ":v]" + rot + fit
                    + ",fps=30,setsar=1,format=yuv420p,setpts=PTS-STARTPTS[v" + i + "]");
                // pad/trim every segment to its exact effective length
                // so short audio can never desync later clips (M-25)
                string aFit = ",apad,atrim=0:" + N(Math.Max(0.1, c.EffectiveDuration))
                    + ",asetpts=PTS-STARTPTS";
                if (c.HasAudio)
                    f.Add("[" + clipInput[i] + ":a]aresample=48000,"
                        + "aformat=sample_fmts=fltp:channel_layouts=stereo,asetpts=PTS-STARTPTS,"
                        + "volume=" + (c.Mute ? "0" : "1") + aFit + "[a" + i + "]");
                else
                    f.Add("[" + silenceInput["clip" + i] + ":a]asetpts=PTS-STARTPTS"
                        + aFit + "[a" + i + "]");
            }
            var concatIn = new StringBuilder();
            for (int i = 0; i < plan.Clips.Count; i++)
                concatIn.Append("[v").Append(i).Append("][a").Append(i).Append(']');
            f.Add(concatIn + "concat=n=" + plan.Clips.Count + ":v=1:a=1[catv][cata]");

            double mainDur = Math.Max(0.1, plan.MainDuration);
            f.Add("color=c=0x072C1E:s=" + spec.W + "x" + spec.H + ":r=30:d=" + N(mainDur) + "[bg]");
            f.Add("[bg][catv]overlay=" + spec.FootX + ":" + spec.FootY + ":shortest=1[base0]");
            string cur = "base0"; int step = 0;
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
            // logo bug: static whole video after build-in; optional
            // shine/flip at most once per 30s (toggle, default off)
            LayerFile logo = null;
            foreach (var l in plan.Layers) if (l.Kind == "logo") logo = l;
            if (o.LogoOn && logo != null) {
                int cx = logo.X + logo.W / 2, cy = logo.Y + logo.H / 2;
                string logoChain = o.Animation
                    ? "format=rgba,fade=t=in:st=0:d=0.5:alpha=1,"
                      + LogoScaleFilter(true, o.LogoShine)
                    : LogoScaleFilter(false, false);
                f.Add("[" + layerInput["logo"] + ":v]" + logoChain + "[logos]");
                string next = "base" + (++step);
                f.Add("[" + cur + "][logos]overlay=x='" + cx + "-overlay_w/2':y='" + cy
                    + "-overlay_h/2':shortest=1[" + next + "]");
                cur = next;
                if (o.Animation && o.LogoShine) {
                    f.Add(LogoShineFilter(logo.W, logo.H) + "[shine]");
                    next = "base" + (++step);
                    f.Add("[" + cur + "][shine]overlay=" + logo.X + ":" + logo.Y
                        + ":enable='" + LogoShineEnable() + "':shortest=1[" + next + "]");
                    cur = next;
                }
            }
            f.Add("[" + cur + "]format=yuv420p[mainv]");

            string finalV = "mainv", finalA = "cata";
            if (intro || outro) {
                var segV = new List<string>(); var segA = new List<string>();
                if (intro) {
                    f.Add(CardSegment(plan, layerInput, "title", "titlelogo",
                        o.TitleDur, spec, "tv"));
                    f.Add("[" + silenceInput["title"] + ":a]asetpts=PTS-STARTPTS[ta]");
                    segV.Add("[tv]"); segA.Add("[ta]");
                }
                segV.Add("[mainv]"); segA.Add("[cata]");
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
                double fd = Math.Min(0.6, total / 4);
                vChain += "fade=t=in:st=0:d=" + N(fd)
                        + ",fade=t=out:st=" + N(Math.Max(0, total - fd)) + ":d=" + N(fd) + ",";
            }
            f.Add(vChain + "format=yuv420p[vout]");
            // volume AFTER loudnorm, else loudnorm normalizes the
            // user's volume away and the slider does nothing (M-25)
            string aChain = "[" + finalA + "]aresample=48000";
            if (o.Loudnorm) aChain += ",loudnorm=I=-14:TP=-1.5:LRA=11,aresample=48000";
            aChain += ",volume=" + N(Math.Max(0, Math.Min(1.5, o.Volume)));
            if (o.Fade) {
                double fd = Math.Min(0.6, total / 4);
                aChain += ",afade=t=in:st=0:d=" + N(fd)
                        + ",afade=t=out:st=" + N(Math.Max(0, total - fd)) + ":d=" + N(fd);
            }
            f.Add(aChain + "[aout]");

            sb.Append("-filter_complex \"").Append(string.Join(";", f.ToArray())).Append("\" ");
            sb.Append("-map \"[vout]\" -map \"[aout]\" ");
            string preset = o.Quality == 0 ? "veryfast" : "medium";
            string crf = o.Quality == 0 ? "26" : o.Quality == 2 ? "18" : "21";
            sb.Append("-c:v libx264 -preset ").Append(preset).Append(" -crf ").Append(crf)
              .Append(" -profile:v high -r 30 -c:a aac -b:a ")
              .Append(o.Quality == 0 ? "128k" : "160k")
              .Append(" -ar 48000 -movflags +faststart -t ").Append(N(total)).Append(' ');
            sb.Append(Q(plan.OutputPath));
            return sb.ToString();
        }

        /* Intro/outro card segment: bg + text fade/rise in and fade out
           + logo build-up (scale ease + one flip + shine sweep). */
        static string CardSegment(VideoExportPlan plan, Dictionary<string, int> layerInput,
            string textKind, string logoKind, double dur, VideoSpec spec, string outLabel)
        {
            var parts = new List<string>();
            parts.Add("color=c=0x072C1E:s=" + spec.W + "x" + spec.H + ":r=30:d=" + N(dur)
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
                    string flip = "if(lt(t\\,0.9)\\,max(0.08\\,abs(cos(PI*t/0.9)))\\,1)";
                    parts.Add("[" + layerInput[logoKind] + ":v]format=rgba,"
                        + "fade=t=out:st=" + N(fadeOutSt) + ":d=0.5:alpha=1,"
                        + "scale=w='max(8\\,iw*"
                        + build + "*" + flip + ")':h='ih*" + build + "':eval=frame["
                        + outLabel + "l]");
                    parts.Add("[" + cur + "][" + outLabel + "l]overlay=x='" + cx
                        + "-overlay_w/2':y='" + cy + "-overlay_h/2':shortest=1["
                        + outLabel + "2]");
                    cur = outLabel + "2";
                    // one shine sweep across the built logo (1.0-1.9s)
                    string sweep = "((T-1.0)/0.9)*(" + (logo.W + logo.H) + ")";
                    string alpha = "if(lt(pow(X-" + N(logo.W / 2.0) + "\\,2)+pow(Y-"
                        + N(logo.H / 2.0) + "\\,2)\\,pow(" + N(Math.Min(logo.W, logo.H) / 2.0)
                        + "\\,2))\\,170*exp(-pow((X+Y-" + sweep + ")/34\\,2))\\,0)";
                    parts.Add("color=c=white:s=" + logo.W + "x" + logo.H
                        + ":r=15,format=rgba,geq=r=255:g=255:b=255:a='" + alpha
                        + "'[" + outLabel + "sh]");
                    parts.Add("[" + cur + "][" + outLabel + "sh]overlay=" + logo.X + ":"
                        + logo.Y + ":enable='between(t\\,1.0\\,1.9)':shortest=1["
                        + outLabel + "3]");
                    cur = outLabel + "3";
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
            r.HasAudio = ffmpegStderr.Contains("Audio:");
            int i = ffmpegStderr.IndexOf("Duration:");
            if (i >= 0) {
                string part = ffmpegStderr.Substring(i + 9,
                    Math.Min(12, ffmpegStderr.Length - i - 9)).Trim();
                TimeSpan ts;
                if (TimeSpan.TryParse(part, out ts)) r.Duration = ts.TotalSeconds;
            }
            int i2 = ffmpegStderr.IndexOf("Video:");
            if (i2 >= 0) {
                string tail = ffmpegStderr.Substring(i2);
                var m = System.Text.RegularExpressions.Regex.Match(tail, @"(\d{2,5})x(\d{2,5})");
                if (m.Success) {
                    int.TryParse(m.Groups[1].Value, out r.Width);
                    int.TryParse(m.Groups[2].Value, out r.Height);
                }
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
