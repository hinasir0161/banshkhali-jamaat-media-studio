using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Text;

namespace BanshkhaliJamaatStudio
{
    /* v0.4.0 video overhaul core: clip list, design specs, animated
       FFmpeg filtergraph building (multi-clip concat, element animation,
       news-style logo flip+shine), export progress/ETA parsing, probing.
       Pure logic — testable headlessly. */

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
                TrimStart = TrimStart, TrimEnd = TrimEnd, Mute = Mute, Rotate = Rotate };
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
        [DataMember] public int Quality = 1;         // 0 small, 1 normal, 2 high
        [DataMember] public double TitleDur = 3;
        [DataMember] public double OutroDur = 2;
        [DataMember] public double LowerStart = 1;
        [DataMember] public double LowerDur = 6;
        public void Normalize()
        {
            if (double.IsNaN(Volume)) Volume = 1.0;
            Volume = Math.Max(0, Math.Min(1.5, Volume));
            if (LogoPos < 0 || LogoPos > 1) LogoPos = 0;
            if (LogoSize < 0 || LogoSize > 2) LogoSize = 1;
            if (Quality < 0 || Quality > 2) Quality = 1;
            if (double.IsNaN(TitleDur) || TitleDur < 0) TitleDur = 3;
            if (double.IsNaN(OutroDur) || OutroDur < 0) OutroDur = 2;
            if (double.IsNaN(LowerStart) || LowerStart < 0) LowerStart = 1;
            if (double.IsNaN(LowerDur) || LowerDur <= 0) LowerDur = 6;
        }
    }

    public class VideoSpec
    {
        public string Id; public int W, H, FootX, FootY, FootW, FootH;
        public string[] Layers;      // animated layer kinds in draw order
        public bool TitleOutro;      // title card + outro segments
        public VideoSpec(string id, int w, int h, int fx, int fy, int fw, int fh,
            bool titleOutro, params string[] layers)
        { Id = id; W = w; H = h; FootX = fx; FootY = fy; FootW = fw; FootH = fh;
          TitleOutro = titleOutro; Layers = layers; }
    }

    public static class VideoDesigns
    {
        public static readonly VideoSpec[] Specs = {
            new VideoSpec("video-square", 1080,1080, 0,0,1080,660, false,
                "panel","chip","logo"),
            new VideoSpec("video-vertical", 1080,1920, 0,454,1080,1166, false,
                "header","footer","logo"),
            new VideoSpec("video-wide", 1920,1080, 0,0,1920,1080, true,
                "chip","lower","lowerline","logo"),
            new VideoSpec("video-wide-news", 1920,1080, 0,0,1920,870, false,
                "panel","ticker","chip","logo"),
            new VideoSpec("video-square-news", 1080,1080, 0,0,1080,600, false,
                "panel","chip","logo"),
            new VideoSpec("video-reels-news", 1080,1920, 0,468,1080,1172, false,
                "header","footer","chip","logo"),
            new VideoSpec("video-speech", 1080,1080, 0,0,1080,470, false,
                "panel","chip","logo"),
            new VideoSpec("video-live", 1920,1080, 0,0,1920,1080, false,
                "strip","badge","logo"),
            new VideoSpec("video-press", 1920,1080, 0,430,1920,460, false,
                "backdrop","panel","ticker","logo"),
            new VideoSpec("video-song", 1920,1080, 0,0,1920,1080, false,
                "shade","titletext","logo"),
            new VideoSpec("video-intro", 1080,1080, 0,0,1080,1080, true,
                "chip","logo"),
            new VideoSpec("video-portrait", 1080,1350, 0,0,1080,820, false,
                "panel","chip","logo"),
        };
        public static VideoSpec Spec(string id)
        {
            foreach (var s in Specs) if (s.Id == id) return s;
            return Specs[0];
        }
        public static bool IsVideo(string id)
        { foreach (var s in Specs) if (s.Id == id) return true; return false; }
    }

    /* One rendered design layer PNG with its placement (cropped bitmap). */
    public class LayerFile
    {
        public string Kind, Path; public int X, Y, W, H;
        public LayerFile(string kind, string path, int x, int y, int w, int h)
        { Kind = kind; Path = path; X = x; Y = y; W = w; H = h; }
    }

    public class VideoExportPlan
    {
        public string DesignId;
        public List<ClipItem> Clips = new List<ClipItem>();
        public List<LayerFile> Layers = new List<LayerFile>();
        public VideoOptionsData Opt = new VideoOptionsData();
        public string OutputPath;
        public double MainDuration
        { get { double t = 0; foreach (var c in Clips) t += c.EffectiveDuration; return t; } }
        public double TotalDuration
        {
            get {
                var spec = VideoDesigns.Spec(DesignId);
                double t = MainDuration;
                if (spec.TitleOutro) t += Math.Max(0, Opt.TitleDur) + Math.Max(0, Opt.OutroDur);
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

        /* Logo animation expressions (news/Media Wing style):
           - build-in scale 0.6->1 ease-out over first 0.8s
           - every 9s cycle: shine sweep 7.2-8.3s, smooth flip 8.1-9.0s
             (scale-x = |cos(pi*u)|, min width guard)
           Returns scale filter + overlay position expressions. */
        public static string LogoScaleFilter(bool animation)
        {
            if (!animation) return "scale=iw:ih";
            string build = "if(lt(t\\,0.8)\\,0.6+0.4*" + Ease(Clamp01("t/0.8")) + "\\,1)";
            string flip = "if(lt(mod(t\\,9)\\,8.1)\\,1\\,max(0.08\\,abs(cos(PI*(mod(t\\,9)-8.1)/0.9))))";
            return "scale=w='max(8\\,iw*" + build + "*" + flip + ")':h='ih*" + build
                 + "':eval=frame";
        }
        /* Shine layer: white diagonal band clipped to logo disc, sweeping
           across during 7.2-8.3s of each 9s cycle (geq, small canvas). */
        public static string LogoShineFilter(int w, int h)
        {
            string cx = N(w / 2.0), cy = N(h / 2.0), r = N(Math.Min(w, h) / 2.0);
            string sweep = "((mod(T\\,9)-7.2)/1.1)*(" + (w + h) + ")";
            string alpha = "if(lt(pow(X-" + cx + "\\,2)+pow(Y-" + cy + "\\,2)\\,pow(" + r
                + "\\,2))\\,165*exp(-pow((X+Y-" + sweep + ")/30\\,2))\\,0)";
            return "color=c=white:s=" + w + "x" + h + ":r=30,format=rgba,"
                 + "geq=r=255:g=255:b=255:a='" + alpha + "'";
        }
        public static string LogoShineEnable()
        { return "between(mod(t\\,9)\\,7.2\\,8.3)"; }

        static string LayerOverlay(LayerFile l, VideoExportPlan plan, string inLabel,
            string layerLabel, string outLabel)
        {
            var o = plan.Opt;
            int cx = l.X + l.W / 2, cy = l.Y + l.H / 2;
            if (!o.Animation || l.Kind == "backdrop" || l.Kind == "shade")
                return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X + ":" + l.Y
                     + ":shortest=1[" + outLabel + "]";
            switch (l.Kind) {
                case "panel": case "footer": case "strip": {
                    int rise = Math.Min(l.H, 140);
                    string y = l.Y + "+" + rise + "*pow(1-" + Clamp01("t/0.7") + "\\,3)";
                    return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X
                         + ":y='" + y + "':shortest=1[" + outLabel + "]";
                }
                case "header": {
                    int drop = Math.Min(l.H, 120);
                    string y = l.Y + "-" + drop + "*pow(1-" + Clamp01("t/0.7") + "\\,3)";
                    return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X
                         + ":y='" + y + "':shortest=1[" + outLabel + "]";
                }
                case "chip": case "badge": {
                    // pop: scale 0.6 -> 1 with slight overshoot, centred
                    string u = Clamp01("t/0.5");
                    string f = "(0.6+0.4*" + Ease(u) + "+0.08*sin(PI*" + u + "))";
                    return "[" + layerLabel + "]scale=w='iw*" + f + "':h='ih*" + f
                         + "':eval=frame[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=x='" + cx
                         + "-overlay_w/2':y='" + cy + "-overlay_h/2':shortest=1[" + outLabel + "]";
                }
                case "lower": {
                    double ls = Math.Max(0, o.LowerStart);
                    double le = ls + Math.Max(1, o.LowerDur);
                    string uIn = Clamp01("(t-" + N(ls) + ")/0.6");
                    string uOut = Clamp01("(" + N(le) + "-t)/0.5");
                    string off = "(pow(1-" + uIn + "\\,3)+pow(1-" + uOut + "\\,3))*" + (l.W + 100);
                    return "[" + inLabel + "][" + layerLabel + "]overlay=x='" + l.X + "-" + off
                         + "':y=" + l.Y + ":enable='between(t\\," + N(ls) + "\\," + N(le)
                         + ")':shortest=1[" + outLabel + "]";
                }
                case "lowerline": {
                    double ls = Math.Max(0, o.LowerStart);
                    double le = ls + Math.Max(1, o.LowerDur);
                    string u = Clamp01("(t-" + N(ls) + ")/0.6");
                    return "[" + layerLabel + "]scale=w='max(2\\,iw*" + Ease(u)
                         + ")':h=ih:eval=frame[" + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X + ":" + l.Y
                         + ":enable='between(t\\," + N(ls) + "\\," + N(le)
                         + ")':shortest=1[" + outLabel + "]";
                }
                case "ticker": {
                    var spec = VideoDesigns.Spec(plan.DesignId);
                    return "[" + inLabel + "][" + layerLabel + "]overlay=x='"
                         + spec.W + "-mod(t*150\\," + (spec.W + l.W) + ")':y=" + l.Y
                         + ":shortest=1[" + outLabel + "]";
                }
                case "titletext": {
                    string y = l.Y + "+60*pow(1-" + Clamp01("t/0.9") + "\\,3)";
                    return "[" + layerLabel + "]format=rgba,fade=t=in:st=0:d=0.9:alpha=1["
                         + layerLabel + "s];"
                         + "[" + inLabel + "][" + layerLabel + "s]overlay=" + l.X
                         + ":y='" + y + "':shortest=1[" + outLabel + "]";
                }
                default:
                    return "[" + inLabel + "][" + layerLabel + "]overlay=" + l.X + ":" + l.Y
                         + ":shortest=1[" + outLabel + "]";
            }
        }

        /* Full export argument string. Inputs: clips, layer PNGs,
           title/outro layers, silence sources for audio-less segments. */
        public static string BuildExport(VideoExportPlan plan)
        {
            var spec = VideoDesigns.Spec(plan.DesignId);
            var o = plan.Opt;
            var sb = new StringBuilder();
            sb.Append("-y -nostats -progress pipe:1 ");
            int inputIdx = 0;
            var clipInput = new List<int>();
            foreach (var c in plan.Clips) {
                if (c.TrimStart > 0.01) sb.Append("-ss ").Append(N(c.TrimStart)).Append(' ');
                double eff = c.EffectiveDuration;
                if (eff > 0.05) sb.Append("-t ").Append(N(eff)).Append(' ');
                sb.Append("-i ").Append(Q(c.Path)).Append(' ');
                clipInput.Add(inputIdx++);
            }
            var layerInput = new Dictionary<string, int>();
            foreach (var l in plan.Layers) {
                sb.Append("-loop 1 -framerate 30 -i ").Append(Q(l.Path)).Append(' ');
                layerInput[l.Kind] = inputIdx++;
            }
            // silence sources: one per audio-less clip + title + outro
            var silenceInput = new Dictionary<string, int>();
            for (int i = 0; i < plan.Clips.Count; i++)
                if (!plan.Clips[i].HasAudio) {
                    sb.Append("-f lavfi -t ").Append(N(Math.Max(0.1, plan.Clips[i].EffectiveDuration)))
                      .Append(" -i anullsrc=channel_layout=stereo:sample_rate=48000 ");
                    silenceInput["clip" + i] = inputIdx++;
                }
            bool titleOutro = spec.TitleOutro && (o.TitleDur > 0.1 || o.OutroDur > 0.1);
            if (titleOutro && o.TitleDur > 0.1) {
                sb.Append("-f lavfi -t ").Append(N(o.TitleDur))
                  .Append(" -i anullsrc=channel_layout=stereo:sample_rate=48000 ");
                silenceInput["title"] = inputIdx++;
            }
            if (titleOutro && o.OutroDur > 0.1) {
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
                if (c.HasAudio)
                    f.Add("[" + clipInput[i] + ":a]aresample=48000,"
                        + "aformat=sample_fmts=fltp:channel_layouts=stereo,asetpts=PTS-STARTPTS,"
                        + "volume=" + (c.Mute ? "0" : "1") + "[a" + i + "]");
                else
                    f.Add("[" + silenceInput["clip" + i] + ":a]asetpts=PTS-STARTPTS[a" + i + "]");
            }
            var concatIn = new StringBuilder();
            for (int i = 0; i < plan.Clips.Count; i++)
                concatIn.Append("[v").Append(i).Append("][a").Append(i).Append(']');
            f.Add(concatIn + "concat=n=" + plan.Clips.Count + ":v=1:a=1[catv][cata]");

            double mainDur = Math.Max(0.1, plan.MainDuration);
            f.Add("color=c=0x072C1E:s=" + spec.W + "x" + spec.H + ":r=30:d=" + N(mainDur) + "[bg]");
            f.Add("[bg][catv]overlay=" + spec.FootX + ":" + spec.FootY + ":shortest=1[base0]");
            string cur = "base0"; int step = 0;
            foreach (var l in plan.Layers) {
                if (l.Kind == "logo" || l.Kind == "title" || l.Kind == "titlelogo"
                    || l.Kind == "outro" || l.Kind == "outrologo") continue;
                string next = "base" + (++step);
                f.Add(LayerOverlay(l, plan, cur, layerInput[l.Kind] + ":v", next));
                cur = next;
            }
            // animated logo bug (flip + shine) throughout main segment
            LayerFile logo = null;
            foreach (var l in plan.Layers) if (l.Kind == "logo") logo = l;
            if (o.LogoOn && logo != null) {
                int cx = logo.X + logo.W / 2, cy = logo.Y + logo.H / 2;
                f.Add("[" + layerInput["logo"] + ":v]" + LogoScaleFilter(o.Animation) + "[logos]");
                string next = "base" + (++step);
                f.Add("[" + cur + "][logos]overlay=x='" + cx + "-overlay_w/2':y='" + cy
                    + "-overlay_h/2':shortest=1[" + next + "]");
                cur = next;
                if (o.Animation) {
                    f.Add(LogoShineFilter(logo.W, logo.H) + "[shine]");
                    next = "base" + (++step);
                    f.Add("[" + cur + "][shine]overlay=" + logo.X + ":" + logo.Y
                        + ":enable='" + LogoShineEnable() + "':shortest=1[" + next + "]");
                    cur = next;
                }
            }
            f.Add("[" + cur + "]format=yuv420p[mainv]");

            string finalV = "mainv", finalA = "cata";
            if (titleOutro) {
                var segV = new List<string>(); var segA = new List<string>();
                if (o.TitleDur > 0.1) {
                    f.Add(CardSegment(plan, layerInput, "title", "titlelogo",
                        o.TitleDur, spec, "tv"));
                    f.Add("[" + silenceInput["title"] + ":a]asetpts=PTS-STARTPTS[ta]");
                    segV.Add("[tv]"); segA.Add("[ta]");
                }
                segV.Add("[mainv]"); segA.Add("[cata]");
                if (o.OutroDur > 0.1) {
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
            string aChain = "[" + finalA + "]volume=" + N(Math.Max(0, Math.Min(1.5, o.Volume)));
            if (o.Loudnorm) aChain += ",loudnorm=I=-14:TP=-1.5:LRA=11,aresample=48000";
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

        /* Title/outro card segment: bg + text layer fade/rise + logo
           build-up (scale ease + one flip + shine sweep). */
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
            if (text != null && layerInput.ContainsKey(textKind)) {
                if (plan.Opt.Animation) {
                    parts.Add("[" + layerInput[textKind] + ":v]format=rgba,"
                        + "fade=t=in:st=0.15:d=0.7:alpha=1[" + outLabel + "t]");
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
                    parts.Add("[" + layerInput[logoKind] + ":v]scale=w='max(8\\,iw*"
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
                        + ":r=30,format=rgba,geq=r=255:g=255:b=255:a='" + alpha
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
        { public double Duration; public bool HasAudio; public int Width, Height, Rotation; }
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
            int v = ffmpegStderr.IndexOf("Video:");
            if (v >= 0) {
                string tail = ffmpegStderr.Substring(v);
                var m = System.Text.RegularExpressions.Regex.Match(tail, @"(\d{2,5})x(\d{2,5})");
                if (m.Success) {
                    int.TryParse(m.Groups[1].Value, out r.Width);
                    int.TryParse(m.Groups[2].Value, out r.Height);
                }
            }
            var rot = System.Text.RegularExpressions.Regex.Match(ffmpegStderr,
                @"rotate\s*:\s*(-?\d+)");
            if (rot.Success) int.TryParse(rot.Groups[1].Value, out r.Rotation);
            return r;
        }

        // ---------- export progress / ETA ----------
        public class ProgressState
        {
            public double OutTimeSec = 0, Speed = 0; public bool Done = false;
            public double Percent(double total)
            { return total <= 0 ? 0 : Math.Min(100, OutTimeSec / total * 100); }
            public double EtaSec(double total)
            {
                if (Done) return 0;
                if (Speed <= 0.01 || total <= OutTimeSec) return -1;
                return (total - OutTimeSec) / Speed;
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
                    st.Speed = sp; return true;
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
            return BengaliDate.Digits((s / 60).ToString()) + ":"
                 + BengaliDate.Digits((s % 60).ToString("00"));
        }
    }
}
