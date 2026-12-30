using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;

namespace BanshkhaliJamaatStudio
{
    /* Design renderer — v0.5.0 professional editorial system (approved pro
       samples): full-bleed graded photo + scrim, left alignment on 64px grid
       (centre only ceremonial), kicker + gold rule, restrained deep-green /
       paper / muted-gold palette, red only live/urgent, hairline footers.
       All text drawn as whole lines for Bengali shaping. */

    public class DesignInput
    {
        public int Org = 0;
        public string PageName = "";
        public string PageLink = "";        // v0.9.0 M-21 footer fallback
        public bool Fill = true;            // photo: fill/crop vs fit whole
        public int Rotate;                  // photo rotation 0/90/180/270
        public bool LogoOn = true;          // press backdrop logos gate
        public string TruncationWarning = ""; // set when text cut/dropped
        public Dictionary<string, string> F = new Dictionary<string, string>();
        public Image Photo;                 // may be null -> placeholder
        public double Zoom = 1.0, OffX = 0, OffY = 0;
        public Image Logo;                  // exact logo, aspect preserved
        public int LogoPos = 0, LogoSize = 0; // video bug position/size options
        // v0.7.0 video timing: speaker cues, options, preview playhead
        // (seconds on main footage timeline; -1 = static design preview)
        public List<SpeakerEntry> Speakers;
        public VideoOptionsData VideoOpt;
        public double PreviewTime = -1;
        /* v0.9.0 M-21: fallback ONLY when the key is absent; a field the
           user explicitly blanked stays blank (no placeholder revival). */
        public string Get(string k, string fallback)
        { string v; return F.TryGetValue(k, out v) ? (v ?? "") : fallback; }
        public bool Has(string k) { return F.ContainsKey(k); }
        public string OrgName { get { return Orgs.Names[Org]; } }
        public string FooterPage
        {
            get {
                if (PageName != null && PageName.Trim().Length > 0)
                    return PageName.Trim();
                string link = (PageLink ?? "").Trim();
                if (link.Length > 0) {
                    foreach (string pre in new[] { "https://www.", "http://www.",
                            "https://", "http://", "www." })
                        if (link.StartsWith(pre, StringComparison.OrdinalIgnoreCase)) {
                            link = link.Substring(pre.Length); break;
                        }
                    return link.TrimEnd('/');
                }
                return "ফেসবুক পেজের নাম এখানে বসবে";
            }
        }
    }

    public static class Fonts
    {
        /* Thread-safe (v0.6.0 C-02): export renders layers on a
           background thread while the UI thread previews. */
        static readonly object Sync = new object();
        static PrivateFontCollection _pfc;
        static readonly List<byte[]> _keep = new List<byte[]>();
        static readonly Dictionary<string, FontFamily> _fam = new Dictionary<string, FontFamily>();
        static readonly Dictionary<string, Font> _cache = new Dictionary<string, Font>();

        static void Ensure() // caller holds Sync
        {
            if (_pfc != null) return;
            _pfc = new PrivateFontCollection();
            var asm = Assembly.GetExecutingAssembly();
            foreach (string name in asm.GetManifestResourceNames()) {
                if (!name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)) continue;
                using (var s = asm.GetManifestResourceStream(name)) {
                    if (s == null) continue;
                    var bytes = new byte[s.Length];
                    int read = 0;
                    while (read < bytes.Length) {
                        int n = s.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    if (read < bytes.Length) continue;
                    _keep.Add(bytes);
                    var ptr = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(bytes.Length);
                    System.Runtime.InteropServices.Marshal.Copy(bytes, 0, ptr, bytes.Length);
                    _pfc.AddMemoryFont(ptr, bytes.Length);
                }
            }
            foreach (var f in _pfc.Families) _fam[f.Name] = f;
        }
        /* weight: black|xbold|bold|semi|med|reg|serifblack — each embedded
           file is its own family name in GDI+ ("Noto Sans Bengali Black"…) */
        public static Font Get(string weight, float size)
        {
            lock (Sync) return GetLocked(weight, size);
        }
        static Font GetLocked(string weight, float size)
        {
            Ensure();
            string key = weight + "@" + size;
            Font cached;
            if (_cache.TryGetValue(key, out cached)) return cached;
            string[] candidates;
            switch (weight) {
                case "black": candidates = new[] { "Noto Sans Bengali Black", "Noto Sans Bengali" }; break;
                case "xbold": candidates = new[] { "Noto Sans Bengali ExtraBold", "Noto Sans Bengali" }; break;
                case "semi": candidates = new[] { "Noto Sans Bengali SemiBold", "Noto Sans Bengali" }; break;
                case "med": candidates = new[] { "Noto Sans Bengali Medium", "Noto Sans Bengali" }; break;
                case "serifblack": candidates = new[] { "Noto Serif Bengali Black", "Noto Serif Bengali", "Noto Sans Bengali" }; break;
                default: candidates = new[] { "Noto Sans Bengali" }; break;
            }
            FontFamily fam = null;
            foreach (string c in candidates) if (_fam.TryGetValue(c, out fam)) break;
            if (fam == null && _pfc.Families.Length > 0) fam = _pfc.Families[0];
            var style = (weight == "bold" || weight == "xbold" || weight == "black" || weight == "serifblack")
                ? FontStyle.Bold : FontStyle.Regular;
            Font font;
            if (fam == null) // no embedded font loaded: system fallback
                font = new Font(FontFamily.GenericSansSerif, size, style,
                    GraphicsUnit.Pixel);
            else try { font = new Font(fam, size, style, GraphicsUnit.Pixel); }
            catch { font = new Font(fam, size, FontStyle.Regular, GraphicsUnit.Pixel); }
            if (_cache.Count >= 256) _cache.Clear(); // cap; never dispose (may be in use)
            _cache[key] = font;
            return font;
        }
    }

    public static class Renderer
    {
        public static readonly Color Green = Color.FromArgb(10, 61, 42);      // #0A3D2A
        public static readonly Color Green2 = Color.FromArgb(7, 44, 30);      // #072C1E
        public static readonly Color Footer = Color.FromArgb(10, 61, 42);
        public static readonly Color Red = Color.FromArgb(178, 34, 34);       // live/urgent only
        public static readonly Color Gold = Color.FromArgb(198, 161, 91);     // #C6A15B muted
        public static readonly Color GoldDark = Color.FromArgb(130, 96, 40); // #826028, 5.2:1 on paper (was 3.51:1)
        public static readonly Color Ink = Color.FromArgb(18, 32, 26);
        public static readonly Color Grey = Color.FromArgb(96, 108, 100);
        public static readonly Color Paper = Color.FromArgb(247, 244, 236);   // #F7F4EC
        public static readonly Color Cream = Color.FromArgb(247, 244, 236);
        public static readonly Color HairLight = Color.FromArgb(205, 200, 186);
        public static readonly Color HairDark = Color.FromArgb(70, 95, 82);
        public static readonly Color SubInk = Color.FromArgb(70, 84, 76);
        public static readonly Color SubLight = Color.FromArgb(200, 214, 203);

        /* Phase 5 scaled-render API: thread-static scale so gallery
           thumbnails render directly at thumb size (Graphics
           transform scales every coordinate/font/pen) instead of
           rendering full-size (A4 = 2480x3508) then downscaling.
           Export paths never set it (scale 1). */
        [ThreadStatic] static double _renderScale;
        static double RenderScale
        { get { return _renderScale > 0 ? _renderScale : 1.0; } }
        public static Bitmap RenderScaled(string type, DesignInput d,
            int maxW, int maxH)
        {
            // design canvas size from catalog/spec without rendering
            int cw, ch;
            CanvasSizeOf(type, out cw, out ch);
            double scale = Math.Min((double)maxW / cw, (double)maxH / ch);
            if (scale >= 1) return Render(type, d);
            double prev = _renderScale;
            _renderScale = scale;
            try { return Render(type, d); }
            finally { _renderScale = prev; }
        }
        public static void CanvasSizeOf(string type, out int w, out int h)
        {
            string id = Catalog.MapOldId(type);
            if (VideoDesigns.IsVideo(id)) {
                var spec = VideoDesigns.Spec(id); w = spec.W; h = spec.H; return;
            }
            switch (id) {
                case "thumbnail": w = 1280; h = 720; return;
                case "thumbnail-portrait": w = 1080; h = 1350; return;
                case "thumbnail-reels": w = 1080; h = 1920; return;
                case "titlecard": w = 1920; h = 1080; return;
                case "notice-meeting": case "notice-urgent":
                case "notice-press": case "notice-condolence":
                case "notice-programme": case "notice-janaza":
                case "notice-order": case "notice-invitation":
                    w = 2480; h = 3508; return;
                default: w = 1080; h = 1080; return;
            }
        }
        static Graphics G(Bitmap bmp)
        {
            var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            if (RenderScale != 1.0)
                g.ScaleTransform((float)RenderScale, (float)RenderScale);
            return g;
        }
        static Bitmap Canvas(int w, int h, Color bg)
        {
            int sw = Math.Max(2, (int)Math.Round(w * RenderScale));
            int sh = Math.Max(2, (int)Math.Round(h * RenderScale));
            var bmp = new Bitmap(sw, sh, PixelFormat.Format32bppArgb);
            using (var g = G(bmp)) g.Clear(bg);
            return bmp;
        }
        static float Measure(Graphics g, string text, Font f)
        { return g.MeasureString(text, f, PointF.Empty, StringFormat.GenericTypographic).Width; }

        static List<string> Wrap(Graphics g, string text, Font f, float maxW)
        {
            var lines = new List<string>();
            foreach (string para in (text ?? "").Replace("\r", "").Split('\n')) {
                string cur = "";
                foreach (string word in para.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) {
                    string t = cur.Length == 0 ? word : cur + " " + word;
                    if (Measure(g, t, f) <= maxW || cur.Length == 0) cur = t;
                    else { lines.Add(cur); cur = word; }
                }
                lines.Add(cur);
            }
            return lines;
        }
        /* ---- v0.3.0 universal auto-fit text engine ----
           Text always fits its box: font shrinks in steps, wraps to at
           most maxLines, final line ellipsized. Never overflows. */
        public class FitResult
        {
            public float Size; public List<string> Lines; public float Height;
            public bool Truncated; // ellipsized: some text not shown
        }
        internal static void WarnTruncated(DesignInput d)
        {
            if (d != null && string.IsNullOrEmpty(d.TruncationWarning))
                d.TruncationWarning =
                    "কিছু লেখা জায়গায় না ধরায় কেটে/বাদ দেওয়া হয়েছে — লেখা ছোট করে দেখুন।";
        }
        static FitResult ComputeFit(Graphics g, string text, string weight,
            float startSize, float minSize, float maxW, int maxLines, float lh)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0)
                return new FitResult { Size = startSize, Lines = new List<string>(), Height = 0 };
            float size = TextFit.ChooseSize(
                sz => {
                    var ls = Wrap(g, text, Fonts.Get(weight, sz), maxW);
                    foreach (string l in ls)
                        if (Measure(g, l, Fonts.Get(weight, sz)) > maxW) return maxLines + 1;
                    return ls.Count;
                }, startSize, minSize, maxLines);
            var f = Fonts.Get(weight, size);
            var lines = Wrap(g, text, f, maxW);
            bool truncated = false;
            if (lines.Count > maxLines) {
                truncated = true;
                var kept = lines.GetRange(0, maxLines);
                string rest = string.Join(" ", lines.GetRange(maxLines - 1,
                    lines.Count - (maxLines - 1)).ToArray());
                kept[maxLines - 1] = TextFit.Ellipsize(rest,
                    t => Measure(g, t, f), maxW);
                lines = kept;
            }
            for (int i = 0; i < lines.Count; i++)
                if (Measure(g, lines[i], f) > maxW) {
                    truncated = true;
                    lines[i] = TextFit.Ellipsize(lines[i], t => Measure(g, t, f), maxW);
                }
            return new FitResult { Size = size, Lines = lines,
                Height = lines.Count * size * lh, Truncated = truncated };
        }
        static float DrawFitC(Graphics g, float cx, float y, string weight,
            Color color, FitResult fit, float lh)
        {
            var f = Fonts.Get(weight, fit.Size);
            using (var brush = new SolidBrush(color))
                foreach (string line in fit.Lines) {
                    float w = Measure(g, line, f);
                    g.DrawString(line, f, brush, cx - w / 2, y, StringFormat.GenericTypographic);
                    y += fit.Size * lh;
                }
            return y;
        }
        /* Centred auto-fit text; returns y after block. */
        static float TextC(Graphics g, float cx, float y, string text, string weight,
            float size, Color color, float maxW, float lh = 1.28f,
            float minSize = 0, int maxLines = 2, DesignInput warn = null)
        {
            if (minSize <= 0) minSize = Math.Max(18, size * 0.55f);
            var fit = ComputeFit(g, text, weight, size, minSize, maxW, maxLines, lh);
            if (fit.Truncated) WarnTruncated(warn);
            return DrawFitC(g, cx, y, weight, color, fit, lh);
        }
        static float TextL(Graphics g, float x, float y, string text, string weight,
            float size, Color color, float maxW, float lh = 1.5f,
            float minSize = 0, int maxLines = 40, DesignInput warn = null)
        {
            if (minSize <= 0) minSize = Math.Max(18, size * 0.7f);
            var fit = ComputeFit(g, text, weight, size, minSize, maxW, maxLines, lh);
            if (fit.Truncated) WarnTruncated(warn);
            var f = Fonts.Get(weight, fit.Size);
            using (var brush = new SolidBrush(color))
                foreach (string line in fit.Lines) {
                    g.DrawString(line, f, brush, x, y, StringFormat.GenericTypographic);
                    y += fit.Size * lh;
                }
            return y;
        }

        /* Panel text block: measured as a whole, shrunk until it fits
           between top and bottom (footer-safe), vertically centred. */
        class Txt
        {
            public string Text, Weight; public float Size, Min, MaxW, Lh = 1.28f, Gap;
            public Color Color; public int MaxLines = 2;
            public Txt(string text, string weight, float size, Color color, float maxW,
                float gap = 0, int maxLines = 2, float min = 0)
            {
                Text = text; Weight = weight; Size = size; Color = color; MaxW = maxW;
                Gap = gap; MaxLines = maxLines;
                Min = min > 0 ? min : Math.Max(18, size * 0.55f);
            }
        }
        static void DrawBlock(Graphics g, float cx, float top, float bottom,
            List<Txt> items, DesignInput warn = null)
        { DrawBlockCore(g, cx, top, bottom, items, false, true, warn); }
        /* Editorial left-aligned block on the 64px grid; top-aligned. */
        static float DrawBlockL(Graphics g, float x, float top, float bottom,
            List<Txt> items, DesignInput warn = null)
        { return DrawBlockCore(g, x, top, bottom, items, true, false, warn); }
        /* v0.9.0 M-20: gaps shrink before/with font shrink; the block
           NEVER draws past bottom — last lines are ellipsized/dropped
           and TruncationWarning is set instead. */
        static float DrawBlockCore(Graphics g, float cx, float top, float bottom,
            List<Txt> items, bool left, bool centreVert, DesignInput warn = null)
        {
            var active = new List<Txt>();
            foreach (var it in items)
                if (!string.IsNullOrEmpty(it.Text) && it.Text.Trim().Length > 0) active.Add(it);
            if (active.Count == 0) return top;
            float avail = bottom - top;
            if (avail <= 0) { WarnTruncated(warn); return top; }
            List<FitResult> fits = null; float total = 0;
            for (int guard = 0; guard < 90; guard++) {
                fits = new List<FitResult>(); total = 0;
                foreach (var it in active) {
                    var fit = ComputeFit(g, it.Text, it.Weight, it.Size, Math.Min(it.Min, it.Size),
                        it.MaxW, it.MaxLines, it.Lh);
                    fits.Add(fit); total += it.Gap + fit.Height;
                }
                if (total <= avail) break;
                // 1) shrink gaps first (down to a 4px floor)
                bool gapShrunk = false;
                foreach (var it in active)
                    if (it.Gap > 4) { it.Gap = Math.Max(4, it.Gap - 6); gapShrunk = true; }
                if (gapShrunk) continue;
                // 2) shrink fonts to their minimums, then emergency floor
                bool shrunk = false;
                foreach (var it in active)
                    if (it.Size > it.Min + 1) { it.Size = Math.Max(it.Min, it.Size - 3); shrunk = true; }
                if (!shrunk)
                    foreach (var it in active)
                        if (it.Size > 20) { it.Size = Math.Max(20, it.Size - 3); shrunk = true; }
                if (shrunk) continue;
                // 3) gaps to zero
                bool gapZeroed = false;
                foreach (var it in active)
                    if (it.Gap > 0) { it.Gap = 0; gapZeroed = true; }
                if (!gapZeroed) break;
            }
            // still too tall: ellipsize/drop from the end, never overflow
            while (total > avail && active.Count > 0) {
                WarnTruncated(warn);
                int last = active.Count - 1;
                var fit = fits[last];
                if (fit.Lines.Count > 1) {
                    total -= fit.Size * active[last].Lh;
                    fit.Lines.RemoveAt(fit.Lines.Count - 1);
                    string tail = fit.Lines[fit.Lines.Count - 1];
                    if (!tail.EndsWith("…")) {
                        var f = Fonts.Get(active[last].Weight, fit.Size);
                        fit.Lines[fit.Lines.Count - 1] = TextFit.Ellipsize(
                            tail + "…", t => Measure(g, t, f), active[last].MaxW);
                    }
                    fit.Height = fit.Lines.Count * fit.Size * active[last].Lh;
                } else if (active.Count > 1) {
                    total -= active[last].Gap + fit.Height;
                    active.RemoveAt(last); fits.RemoveAt(last);
                } else {
                    // single line taller than the box: shrink below the
                    // emergency floor to fit, or drop it entirely
                    float need = avail / Math.Max(1f, active[0].Lh);
                    if (need >= 10 && fit.Size > need) {
                        var nf = ComputeFit(g, active[0].Text, active[0].Weight,
                            need, need, active[0].MaxW, 1, active[0].Lh);
                        fits[0] = nf; total = active[0].Gap + nf.Height;
                        if (total > avail) { active.Clear(); fits.Clear(); total = 0; }
                    } else { active.Clear(); fits.Clear(); total = 0; }
                }
            }
            foreach (var fit in fits)
                if (fit.Truncated) WarnTruncated(warn);
            float y = top + (centreVert ? Math.Max(0, (avail - total) / 2) : 0);
            for (int i = 0; i < active.Count; i++) {
                y += active[i].Gap;
                if (y > bottom) { WarnTruncated(warn); break; }
                if (left) {
                    var f = Fonts.Get(active[i].Weight, fits[i].Size);
                    using (var brush = new SolidBrush(active[i].Color))
                        foreach (string line in fits[i].Lines) {
                            if (y + fits[i].Size * active[i].Lh > bottom + 0.5f) {
                                WarnTruncated(warn); break;
                            }
                            g.DrawString(line, f, brush, cx, y,
                                StringFormat.GenericTypographic);
                            y += fits[i].Size * active[i].Lh;
                        }
                } else {
                    // centred: draw line-by-line with the same bottom guard
                    var f = Fonts.Get(active[i].Weight, fits[i].Size);
                    using (var brush = new SolidBrush(active[i].Color))
                        foreach (string line in fits[i].Lines) {
                            if (y + fits[i].Size * active[i].Lh > bottom + 0.5f) {
                                WarnTruncated(warn); break;
                            }
                            float w = Measure(g, line, f);
                            g.DrawString(line, f, brush, cx - w / 2, y,
                                StringFormat.GenericTypographic);
                            y += fits[i].Size * active[i].Lh;
                        }
                }
            }
            return Math.Min(y, bottom);
        }
        static void Rect(Graphics g, Color c, float x, float y, float w, float h)
        { using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h); }
        static void GoldRule(Graphics g, float cx, float y, Color c)
        {
            using (var p = new Pen(c, 5)) {
                g.DrawLine(p, cx - 110, y, cx - 18, y);
                g.DrawLine(p, cx + 18, y, cx + 110, y);
            }
            using (var b = new SolidBrush(c))
                g.FillPolygon(b, new[] { new PointF(cx, y - 9), new PointF(cx + 9, y),
                    new PointF(cx, y + 9), new PointF(cx - 9, y) });
        }
        /* Location pin icon (white on chip). */
        static void PinIcon(Graphics g, float cx, float cy, float r, Color c)
        {
            using (var b = new SolidBrush(c)) {
                g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                g.FillPolygon(b, new[] { new PointF(cx - r * 0.72f, cy + r * 0.55f),
                    new PointF(cx + r * 0.72f, cy + r * 0.55f),
                    new PointF(cx, cy + r * 1.9f) });
            }
        }
        /* Facebook "f" badge. */
        static void FbIcon(Graphics g, float cx, float cy, float r, Color bg, Color fg)
        {
            using (var b = new SolidBrush(bg)) g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
            var f = Fonts.Get("black", r * 1.5f);
            float w = Measure(g, "f", f);
            using (var b = new SolidBrush(fg))
                g.DrawString("f", f, b, cx - w / 2, cy - r * 0.92f, StringFormat.GenericTypographic);
        }

        static GraphicsPath Rounded(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, rad * 2, rad * 2, 180, 90);
            p.AddArc(r.Right - rad * 2, r.Y, rad * 2, rad * 2, 270, 90);
            p.AddArc(r.Right - rad * 2, r.Bottom - rad * 2, rad * 2, rad * 2, 0, 90);
            p.AddArc(r.X, r.Bottom - rad * 2, rad * 2, rad * 2, 90, 90);
            p.CloseFigure();
            return p;
        }

        /* m-21: a custom logo with transparent corners sits directly on
           the design — no white disc behind it. Opaque logos keep it. */
        static bool HasTransparentCorners(Image logo)
        {
            var bmp = logo as Bitmap;
            if (bmp == null || bmp.Width < 2 || bmp.Height < 2) return false;
            try {
                int clear = 0;
                if (bmp.GetPixel(0, 0).A < 128) clear++;
                if (bmp.GetPixel(bmp.Width - 1, 0).A < 128) clear++;
                if (bmp.GetPixel(0, bmp.Height - 1).A < 128) clear++;
                if (bmp.GetPixel(bmp.Width - 1, bmp.Height - 1).A < 128) clear++;
                return clear >= 3;
            } catch { return false; }
        }
        public static void DrawLogo(Graphics g, Image logo, float cx, float cy, float diameter,
            bool whiteDisc = true, Color? ring = null)
        {
            if (whiteDisc && !HasTransparentCorners(logo)) {
                using (var b = new SolidBrush(Color.White))
                    g.FillEllipse(b, cx - diameter / 2, cy - diameter / 2, diameter, diameter);
            }
            if (ring.HasValue) {
                float rw = Math.Max(2, diameter / 36f);
                using (var p = new Pen(ring.Value, rw))
                    g.DrawEllipse(p, cx - diameter / 2 + rw / 2, cy - diameter / 2 + rw / 2,
                        diameter - rw, diameter - rw);
            }
            if (logo == null) return;
            float scale = Math.Min(diameter / logo.Width, diameter / logo.Height);
            float w = logo.Width * scale, h = logo.Height * scale;
            g.DrawImage(logo, cx - w / 2, cy - h / 2, w, h);
        }

        /* M-17: apply EXIF orientation (0x0112) in place and return the
           image. Call on a standalone copy (never a stream-backed one).
           The tag is removed so it is not applied twice. */
        /* NOTE: new Bitmap(img) drops EXIF property items, so call this
           on the stream-loaded image BEFORE copying it, e.g.
           using (var img = Image.FromStream(ms)) {
               ApplyExifOrientation(img); return new Bitmap(img); } */
        public static Image ApplyExifOrientation(Image img)
        {
            if (img == null) return null;
            ApplyOrientationValue(img, ExifOrientationOf(img));
            try { img.RemovePropertyItem(0x0112); } catch { }
            return img;
        }
        static int ExifOrientationOf(Image img)
        {
            try {
                const int TagOrientation = 0x0112;
                if (Array.IndexOf(img.PropertyIdList, TagOrientation) < 0) return 1;
                var prop = img.GetPropertyItem(TagOrientation);
                return prop != null && prop.Value != null && prop.Value.Length >= 2
                    ? BitConverter.ToUInt16(prop.Value, 0) : 1;
            } catch { return 1; }
        }
        static void ApplyOrientationValue(Image img, int v)
        {
            RotateFlipType rf;
            switch (v) {
                case 2: rf = RotateFlipType.RotateNoneFlipX; break;
                case 3: rf = RotateFlipType.Rotate180FlipNone; break;
                case 4: rf = RotateFlipType.RotateNoneFlipY; break;
                case 5: rf = RotateFlipType.Rotate90FlipX; break;
                case 6: rf = RotateFlipType.Rotate90FlipNone; break;
                case 7: rf = RotateFlipType.Rotate270FlipX; break;
                case 8: rf = RotateFlipType.Rotate270FlipNone; break;
                default: return;
            }
            try { img.RotateFlip(rf); } catch { }
        }

        /* Photo into box: fill (cover-crop) or fit (whole photo on a
           filled background), user zoom (0.5.. , zoom-out allowed),
           offset and rotation; placeholder if none. */
        static void PhotoBox(Graphics g, DesignInput d, RectangleF box, string label,
            bool bw = false, bool circle = false, float scrimH = 0, Color? scrimColor = null,
            int scrimAlpha = 210, double placeholderFrac = 0.42)
        {
            var state = g.Save();
            using (var path = new GraphicsPath()) {
                if (circle) path.AddEllipse(box); else path.AddRectangle(box);
                g.SetClip(path);
                if (d.Photo != null) {
                    int rot = ((d.Rotate % 360) + 360) % 360;
                    bool swapped = rot == 90 || rot == 270;
                    float pw0 = swapped ? d.Photo.Height : d.Photo.Width;
                    float ph0 = swapped ? d.Photo.Width : d.Photo.Height;
                    double zoom = Math.Max(0.5, d.Zoom); // zoom-out allowed
                    float baseScale = d.Fill
                        ? Math.Max(box.Width / pw0, box.Height / ph0)
                        : Math.Min(box.Width / pw0, box.Height / ph0);
                    float scale = baseScale * (float)zoom;
                    float w = pw0 * scale, h = ph0 * scale;
                    // fit / zoomed-out photo may not cover the box:
                    // fill the background instead of leaving transparency
                    if (w < box.Width - 0.5f || h < box.Height - 0.5f) {
                        using (var grad = new LinearGradientBrush(
                            new PointF(box.X, box.Y), new PointF(box.X, box.Bottom),
                            bw ? Color.FromArgb(226, 226, 224) : Green2,
                            bw ? Color.FromArgb(168, 168, 166) : Color.FromArgb(5, 26, 18)))
                            g.FillRectangle(grad, box);
                    }
                    float maxOffX = Math.Abs(w - box.Width) / 2;
                    float maxOffY = Math.Abs(h - box.Height) / 2;
                    float x = box.X + (box.Width - w) / 2 + (float)d.OffX * maxOffX;
                    float y = box.Y + (box.Height - h) / 2 + (float)d.OffY * maxOffY;
                    float drawW = d.Photo.Width * scale, drawH = d.Photo.Height * scale;
                    var imgState = g.Save();
                    if (rot != 0) {
                        g.TranslateTransform(x + w / 2, y + h / 2);
                        g.RotateTransform(rot);
                        x = -drawW / 2; y = -drawH / 2;
                    }
                    if (bw) {
                        var cm = new ColorMatrix(new[] {
                            new[] { .3f, .3f, .3f, 0, 0 }, new[] { .59f, .59f, .59f, 0, 0 },
                            new[] { .11f, .11f, .11f, 0, 0 }, new[] { 0f, 0, 0, 1, 0 },
                            new[] { 0f, 0, 0, 0, 1 } });
                        using (var ia = new ImageAttributes()) {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(d.Photo,
                                new Rectangle((int)x, (int)y, (int)drawW, (int)drawH),
                                0, 0, d.Photo.Width, d.Photo.Height, GraphicsUnit.Pixel, ia);
                        }
                    } else {
                        g.DrawImage(d.Photo, x, y, drawW, drawH);
                    }
                    g.Restore(imgState);
                    if (!bw) {
                        // gentle grade: deep-green tint, professional photo feel
                        using (var tint = new SolidBrush(Color.FromArgb(20, 10, 61, 42)))
                            g.FillRectangle(tint, box);
                    }
                    if (scrimH > 0) {
                        Color sc = scrimColor.HasValue ? scrimColor.Value
                            : Color.FromArgb(5, 26, 18);
                        using (var grad = new LinearGradientBrush(
                            new PointF(box.X, box.Bottom - scrimH),
                            new PointF(box.X, box.Bottom),
                            Color.FromArgb(0, sc), Color.FromArgb(scrimAlpha, sc)))
                            g.FillRectangle(grad, box.X, box.Bottom - scrimH,
                                box.Width, scrimH);
                    }
                } else {
                    // neutral graded placeholder (no silhouette, no stripes)
                    using (var grad = new LinearGradientBrush(
                        new PointF(box.X, box.Y), new PointF(box.X, box.Bottom),
                        bw ? Color.FromArgb(226, 226, 224) : Color.FromArgb(232, 236, 228),
                        bw ? Color.FromArgb(168, 168, 166) : Color.FromArgb(178, 194, 182)))
                        g.FillRectangle(grad, box);
                    if (scrimH > 0) {
                        Color sc = scrimColor.HasValue ? scrimColor.Value
                            : Color.FromArgb(5, 26, 18);
                        using (var grad2 = new LinearGradientBrush(
                            new PointF(box.X, box.Bottom - scrimH),
                            new PointF(box.X, box.Bottom),
                            Color.FromArgb(0, sc), Color.FromArgb(Math.Min(150, scrimAlpha), sc)))
                            g.FillRectangle(grad2, box.X, box.Bottom - scrimH,
                                box.Width, scrimH);
                    }
                    // professional placeholder: camera icon + instruction
                    var ink2 = bw ? Color.FromArgb(90, 90, 90) : Color.FromArgb(70, 92, 80);
                    float cx = box.X + box.Width / 2, cy = box.Y + box.Height * (float)placeholderFrac;
                    float cw2 = Math.Min(Math.Min(box.Width, box.Height) * 0.30f,
                        box.Height * (float)placeholderFrac * 0.85f);
                    float ch2 = cw2 * 0.72f;
                    using (var pen = new Pen(Color.FromArgb(200, ink2), Math.Max(4, cw2 * 0.045f))) {
                        using (var camPath = Rounded(new RectangleF(cx - cw2 / 2, cy - ch2 / 2, cw2, ch2), 18))
                            g.DrawPath(pen, camPath);
                        g.DrawEllipse(pen, cx - ch2 * 0.30f, cy - ch2 * 0.30f, ch2 * 0.60f, ch2 * 0.60f);
                        g.DrawRectangle(pen, cx - cw2 * 0.16f, cy - ch2 / 2 - ch2 * 0.16f,
                            cw2 * 0.32f, ch2 * 0.16f);
                    }
                    using (var b2 = new SolidBrush(ink2))
                        g.FillEllipse(b2, cx + cw2 * 0.34f, cy - ch2 * 0.36f, 10, 10);
                    // label size follows the (possibly capped) icon so the
                    // two label lines never run under a headline panel
                    float fs = Math.Max(18, Math.Min(
                        Math.Min(box.Width, box.Height) * 0.070f, cw2 * 0.16f));
                    TextC(g, cx, cy + ch2 / 2 + 18, "ছবি বেছে নিন", "bold", fs, ink2,
                        box.Width - 60, 1.2f, fs * 0.7f, 1);
                    float fs2 = Math.Max(16, fs * 0.72f);
                    TextC(g, cx, cy + ch2 / 2 + 18 + fs * 1.25f, label, "semi", fs2,
                        Color.FromArgb(190, ink2), box.Width - 60, 1.2f, fs2 * 0.7f, 1);
                }
            }
            g.Restore(state);
        }

        public static readonly Color MW = Color.FromArgb(7, 44, 30);
        public static readonly Color MW2 = Color.FromArgb(10, 61, 42);
        // v0.9.5 bright Media-Wing palette (video + thumbnails)
        public static readonly Color BrightPanelTop = Color.FromArgb(14, 122, 62);   // #0E7A3E
        public static readonly Color BrightPanelBot = Color.FromArgb(4, 61, 30);     // #043D1E
        public static readonly Color BrightStreak = Color.FromArgb(18, 161, 80);     // #12A150
        public static readonly Color BrightFrame = Color.FromArgb(23, 178, 106);     // #17B26A
        public static readonly Color BrightGold = Color.FromArgb(255, 196, 0);       // #FFC400
        public static readonly Color BrightGold2 = Color.FromArgb(255, 213, 79);     // #FFD54F
        public static readonly Color BrightRed = Color.FromArgb(225, 29, 46);        // #E11D2E
        /* Bright panel: vivid gradient + diagonal streaks + gold top
           rule (approved sample panel_grad). */
        static void BrightPanel(Graphics g, float x, float y, float w, float h)
        {
            using (var grad = new LinearGradientBrush(
                new PointF(x, y), new PointF(x, y + h),
                BrightPanelTop, BrightPanelBot))
                g.FillRectangle(grad, x, y, w, h);
            var state = g.Save();
            g.SetClip(new RectangleF(x, y, w, h));
            using (var b = new SolidBrush(Color.FromArgb(26, BrightStreak)))
                for (int i = -2; i < 7; i++) {
                    float sx = x + i * w / 4f;
                    g.FillPolygon(b, new[] {
                        new PointF(sx, y + h), new PointF(sx + w / 7f, y),
                        new PointF(sx + w / 7f + 90, y), new PointF(sx + 90, y + h) });
                }
            g.Restore(state);
            Rect(g, BrightGold, x, y, w, 7);
        }
        static void BrightFrameBorder(Graphics g, int w, int h, float width = 10)
        {
            using (var pen = new Pen(BrightFrame, width))
                g.DrawRectangle(pen, width / 2, width / 2,
                    w - width, h - width);
        }
        const int S = 1080;

        /* Meta bar over footage/photo: translucent deep-green bar, gold pin,
           plain white text (no red pill). Auto-fit, logo-safe. */
        static void Chip(Graphics g, string text, Color fill, float x = 28, float y = 84,
            float size = 34, float maxRight = 900, bool pin = false,
            DesignInput warn = null)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return;
            float pinW = pin ? size * 0.9f : 0;
            float maxTextW = Math.Max(60, maxRight - x - 44 - pinW);
            var fit = ComputeFit(g, text, "semi", size, 22, maxTextW, 2, 1.22f);
            if (fit.Truncated) WarnTruncated(warn);
            float textW = 0;
            foreach (string l in fit.Lines)
                textW = Math.Max(textW, Measure(g, l, Fonts.Get("semi", fit.Size)));
            float barW = textW + 44 + pinW;
            float barH = fit.Height + 26;
            Color bg = fill == Red || fill == BrightRed
                ? Color.FromArgb(235, BrightRed)
                : Color.FromArgb(220, fill);
            Rect(g, bg, x, y, barW, barH);
            Rect(g, BrightGold, x, y, 4, barH);
            if (pin) PinIcon(g, x + 28, y + barH / 2 - 6, fit.Size * 0.32f, Color.White);
            var f = Fonts.Get("semi", fit.Size);
            float ty = y + 11;
            using (var b = new SolidBrush(Color.White))
                foreach (string line in fit.Lines) {
                    g.DrawString(line, f, b, x + 22 + pinW, ty, StringFormat.GenericTypographic);
                    ty += fit.Size * 1.22f;
                }
        }
        /* M-23/M-35: chip is design-width aware and logo-safe — when the
           logo bug sits left the chip shifts right of it; when it sits
           right the chip's right edge stops before the logo zone. */
        static void DateChip(Graphics g, DesignInput d, Color fill, float x = 28,
            float y = 84, int designW = 1080)
        {
            float maxRight = designW - 28;
            float dd = (designW >= 1600 ? 132f : 124f)
                * (d.LogoSize == 0 ? 0.82f : d.LogoSize == 2 ? 1.3f : 1f);
            if (y < 30 + dd + 8) { // chip shares the logo's top band
                if (d.LogoPos == 1) x = Math.Max(x, 30 + dd + 16);
                else maxRight = Math.Min(maxRight, designW - (30 + dd + 16));
            }
            string date = BengaliDate.Display(d.Get("date", ""));
            string place = d.Get("place", "").Trim();
            if (date.Length == 0 && place.Length == 0) {
                string legacy = d.Get("chip", "").Trim();
                if (legacy.Length > 0)
                    Chip(g, legacy, fill, x, y, 34, maxRight, pin: true, warn: d);
                return;
            }
            string text = date.Length > 0 && place.Length > 0
                ? date + "   ।   " + place : (date + place);
            Chip(g, text, fill, x, y, 34, maxRight, pin: place.Length > 0, warn: d);
        }
        static void Bug(Graphics g, DesignInput d, float cx = 110, float cy = 82, float dia = 92)
        { DrawLogo(g, d.Logo, cx, cy, dia, ring: Gold); }
        static string TitleLine(DesignInput d)
        {
            string t = d.Get("title", "আমীর").Trim();
            return t.Length > 0 ? t + ", " + d.OrgName : d.OrgName;
        }
        /* ---- v0.5.0 professional helpers ---- */
        const float Margin = 64;
        static float Kicker(Graphics g, float x, float y, string text, Color color,
            float size = 27, DesignInput warn = null)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return y;
            var fit = ComputeFit(g, text.Trim(), "semi", size, size * 0.75f, 700, 1, 1.2f);
            if (fit.Truncated) WarnTruncated(warn);
            using (var b = new SolidBrush(color))
                g.FillRectangle(b, x, y + fit.Size * 0.52f, 38, 3);
            var f = Fonts.Get("semi", fit.Size);
            using (var b = new SolidBrush(color))
                g.DrawString(fit.Lines[0], f, b, x + 52, y, StringFormat.GenericTypographic);
            return y + fit.Size * 1.7f;
        }
        static void FooterHair(Graphics g, DesignInput d, int w, int h, bool dark,
            float margin = Margin)
        {
            float y = h - 58;
            using (var p = new Pen(dark ? HairDark : HairLight, 1))
                g.DrawLine(p, margin, y - 16, w - margin, y - 16);
            var col = dark ? Color.FromArgb(210, 220, 212) : Grey;
            float size = 24;
            while (size > 17 && Measure(g, d.OrgName, Fonts.Get("semi", size))
                + Measure(g, d.FooterPage, Fonts.Get("reg", size - 1)) > w - 2 * margin - 40)
                size -= 1.5f;
            var fo = Fonts.Get("semi", size);
            // reserved zones: org and page can never overlap (M-35)
            float inner = w - 2 * margin;
            string org = TextFit.Ellipsize(d.OrgName, t => Measure(g, t, fo),
                Math.Max(80, inner * 0.58f));
            using (var b = new SolidBrush(col))
                g.DrawString(org, fo, b, margin, y, StringFormat.GenericTypographic);
            var fp = Fonts.Get("reg", size - 1);
            string page = TextFit.Ellipsize(d.FooterPage, t => Measure(g, t, fp),
                Math.Max(80, inner - Measure(g, org, fo) - 40));
            using (var b = new SolidBrush(col))
                g.DrawString(page, fp, b, w - margin - Measure(g, page, fp), y,
                    StringFormat.GenericTypographic);
        }
        /* Footer when the header band already names the org: page line
           only, centred — org/page never printed twice (audit). */
        static void FooterPageOnly(Graphics g, DesignInput d, int w, int h)
        {
            float y = h - 58;
            using (var p = new Pen(HairLight, 1))
                g.DrawLine(p, Margin, y - 16, w - Margin, y - 16);
            TextC(g, w / 2f, y, d.FooterPage, "reg", 24, Grey,
                w - 2 * Margin, 1.2f, 17, 1);
        }
        static string MetaLine(DesignInput d)
        {
            string place = d.Get("place", "").Trim();
            string date = BengaliDate.Display(d.Get("date", ""));
            if (place.Length > 0 && date.Length > 0) return place + "  ·  " + date;
            return place + date;
        }
        static void MetaOnPhoto(Graphics g, DesignInput d, float x, float y)
        {
            string meta = MetaLine(d);
            if (meta.Length == 0 || d.Photo == null) return;
            var fit = ComputeFit(g, meta, "semi", 26, 20, 820, 1, 1.2f);
            if (fit.Truncated) WarnTruncated(d);
            var f = Fonts.Get("semi", fit.Size);
            using (var b = new SolidBrush(Color.FromArgb(235, 238, 232)))
                g.DrawString(fit.Lines[0], f, b, x, y, StringFormat.GenericTypographic);
        }


        // ---- 7 square cards (approved samples, Media Wing system) ----
        public static Bitmap ProgrammeCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Paper);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 470), "কর্মসূচির ছবি এখানে বসবে",
                    scrimH: 200);
                Bug(g, d);
                // no meta-on-photo: তারিখ/সময়/স্থান rows below carry it once
                float y = Kicker(g, Margin, 516, "কর্মসূচি", GoldDark, warn: d);
                y = DrawBlockL(g, Margin, y + 4, 760, new List<Txt> {
                    new Txt(d.Get("title1", "কর্মসূচির শিরোনাম"), "xbold", 58, Ink, 952,
                        maxLines: 2, min: 38),
                    new Txt(d.Get("title2", "এখানে বসবে"), "xbold", 58, Ink, 952,
                        gap: 2, maxLines: 2, min: 38),
                }, warn: d);
                string dateText = BengaliDate.Display(d.Get("date", ""));
                var rows = new List<string[]>();
                if (dateText.Length > 0) rows.Add(new[] { "তারিখ", dateText });
                string time = d.Get("time", d.Get("datetime", "")).Trim();
                if (time.Length > 0) rows.Add(new[] { "সময়", time });
                string place = d.Get("place", "").Trim();
                if (place.Length > 0) rows.Add(new[] { "স্থান", place });
                y += 30;
                // rows spread to the footer zone: no dead void below
                float rowStep = rows.Count > 0
                    ? Math.Max(54, Math.Min(92, (S - 150 - y) / rows.Count)) : 54;
                foreach (var row in rows) {
                    if (y > S - 150) { WarnTruncated(d); break; }
                    TextL(g, Margin, y, row[0], "semi", 27, GoldDark, 200, 1.2f, 21, 1);
                    var fit = ComputeFit(g, row[1], "med", 31, 24, 700, 1, 1.2f);
                    if (fit.Truncated) WarnTruncated(d);
                    var f = Fonts.Get("med", fit.Size);
                    using (var b = new SolidBrush(Ink))
                        g.DrawString(fit.Lines[0], f, b, Margin + 230, y - 3,
                            StringFormat.GenericTypographic);
                    y += rowStep;
                    using (var pen = new Pen(Color.FromArgb(222, 217, 202), 1))
                        g.DrawLine(pen, Margin, y - 8, S - Margin, y - 8);
                }
                FooterHair(g, d, S, S, false);
            }
            return bmp;
        }

        public static Bitmap QuoteCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Green);
            using (var g = G(bmp)) {
                using (var pen = new Pen(Color.FromArgb(46, 96, 72), 2))
                    g.DrawRectangle(pen, 36, 36, S - 72, S - 72);
                TextL(g, 70, 44, "\u201c", "serifblack", 170, Color.FromArgb(24, 84, 58),
                    220, 1.0f, 130, 1);
                DrawLogo(g, d.Logo, S - Margin - 46, 110, 92, ring: Gold);
                float y = Kicker(g, Margin, 252, "বক্তব্য", Gold, warn: d);
                string q = (d.Get("quote1", "") + " " + d.Get("quote2", "")).Trim();
                if (q.Length == 0 && !d.Has("quote1") && !d.Has("quote2"))
                    q = "মানুষের সেবাই আমাদের রাজনীতির মূল কথা, ক্ষমতা নয়।";
                // quote block optically centred in its zone; name block
                // anchored low so short quotes leave no dead lower third
                DrawBlockCore(g, Margin, y + 10, 760, new List<Txt> {
                    new Txt(q, "serifblack", 64, Color.White, 912, maxLines: 4, min: 38),
                }, true, true, warn: d);
                Rect(g, Gold, Margin, S - 252, 120, 3);
                string qTitle = d.Get("title", "আমীর").Trim();
                DrawBlockL(g, Margin, S - 228, S - 96, new List<Txt> {
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "bold", 38, Gold, 952,
                        maxLines: 1, min: 26),
                    new Txt(qTitle.Length > 0
                        ? qTitle + ", " + Orgs.Branch[d.Org] : Orgs.Branch[d.Org],
                        "reg", 29, SubLight, 952, gap: 8, maxLines: 2, min: 22),
                }, warn: d);
                FooterHair(g, d, S, S, true);
            }
            return bmp;
        }

        static void Ribbon(Graphics g, float rx, float ry)
        {
            using (var b1 = new SolidBrush(Color.FromArgb(12, 12, 12)))
            using (var b2 = new SolidBrush(Color.FromArgb(40, 40, 40))) {
                g.FillPolygon(b1, new[] { new PointF(rx + 60, ry + 30), new PointF(rx + 30, ry + 154),
                    new PointF(rx + 57, ry + 136), new PointF(rx + 60, ry + 104) });
                g.FillPolygon(b2, new[] { new PointF(rx + 60, ry + 30), new PointF(rx + 90, ry + 154),
                    new PointF(rx + 63, ry + 136), new PointF(rx + 60, ry + 104) });
                g.FillEllipse(b1, rx + 41, ry + 8, 38, 40);
            }
            using (var b = new SolidBrush(Color.FromArgb(64, 64, 64)))
                g.FillEllipse(b, rx + 50, ry + 17, 20, 22);
        }

        public static Bitmap CondolenceCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Color.FromArgb(250, 250, 248));
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 520), "ছবি এখানে বসবে (সাদা-কালো)",
                    bw: true, scrimH: 180, scrimColor: Color.Black, scrimAlpha: 190);
                Rect(g, Color.FromArgb(22, 22, 22), 0, 0, S, 10);
                DrawLogo(g, d.Logo, Margin + 46, 92, 92);
                Ribbon(g, S - 190, 40);
                float y = Kicker(g, Margin, 566, "শোক বার্তা", Color.FromArgb(90, 90, 90), warn: d);
                string deceased = d.Get("deceased", "নাম এখানে বসবে").Trim();
                y = DrawBlockL(g, Margin, y + 6, 880, new List<Txt> {
                    new Txt(deceased.Length > 0
                        ? deceased + "-এর ইন্তেকালে গভীর শোক প্রকাশ"
                        : "গভীর শোক প্রকাশ",
                        "xbold", 54, Color.FromArgb(22, 22, 22), 952, maxLines: 3, min: 36),
                    new Txt(d.Get("dua", "মরহুমের রূহের মাগফিরাত ও শোকসন্তপ্ত পরিবারের প্রতি সমবেদনা জানাই।"),
                        "reg", 30, Color.FromArgb(80, 80, 80), 952, gap: 18, maxLines: 3, min: 23),
                }, warn: d);
                var signParts = new List<string>();
                string signName = d.Get("name", "নাম এখানে বসবে").Trim();
                string signTitle = d.Get("title", "আমীর").Trim();
                if (signName.Length > 0) signParts.Add(signName);
                if (signTitle.Length > 0) signParts.Add(signTitle);
                // org appears once, in the footer
                string sign = "— " + string.Join(", ", signParts.ToArray());
                TextL(g, Margin, Math.Min(y + 30, S - 190), sign, "semi", 28, Green,
                    952, 1.3f, 21, 2, warn: d);
                FooterHair(g, d, S, S, false);
            }
            return bmp;
        }

        public static Bitmap CongratulationsCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Paper);
            using (var g = G(bmp)) {
                Rect(g, Green, 0, 0, S, 14); Rect(g, Gold, 0, 14, S, 4);
                using (var pen = new Pen(Color.FromArgb(150, Gold), 2))
                    g.DrawRectangle(pen, 36, 52, S - 72, S - 124);
                StarOrnament(g, 110, 126, 34, Color.FromArgb(110, Gold));
                StarOrnament(g, S - 110, 126, 34, Color.FromArgb(110, Gold));
                DrawLogo(g, d.Logo, S / 2f, 196, 168, ring: Gold);
                float y = TextC(g, S / 2f, 330, d.Get("headline", "অভিনন্দন"),
                    "serifblack", 110, Green, 880, 1.25f, 60, 1, warn: d);
                Rect(g, Gold, S / 2f - 60, y + 16, 120, 3);
                string congTitle = d.Get("title", "পদবি এখানে বসবে").Trim();
                string congSub = d.Get("sub", "").Trim();
                // m-12: catalog sub default repeats the sentiment already
                // in the title line — don't print it twice
                if (congSub == "নতুন দায়িত্ব পাওয়ায় আন্তরিক শুভেচ্ছা") congSub = "";
                DrawBlock(g, S / 2f, y + 56, S - 150, new List<Txt> {
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "xbold", 60, Ink, 880,
                        maxLines: 2, min: 36),
                    new Txt(congTitle.Length > 0
                        ? congTitle + " হিসেবে নির্বাচিত হওয়ায় আন্তরিক শুভেচ্ছা ও অভিনন্দন।"
                        : "আন্তরিক শুভেচ্ছা ও অভিনন্দন।",
                        "reg", 31, SubInk, 832, gap: 14, maxLines: 3, min: 23),
                    new Txt(congSub, "reg", 29, Grey, 832,
                        gap: 10, maxLines: 2, min: 22),
                }, warn: d);
                StarOrnament(g, S / 2f, S - 210, 36, Color.FromArgb(110, Gold));
                FooterHair(g, d, S, S, false);
            }
            return bmp;
        }

        /* v0.9.3 greetings rebuild (audit 3.5/10 clip-art): no mosque
           silhouette, minarets, stars or crescent. Elegant ceremonial
           card — deep-green field, fine double frame, subtle geometric
           eight-point star line-work in the corners, a mihrab-arch
           outline behind the headline, optional round portrait, org
           named once, page line only at the foot. */
        static void StarOrnament(Graphics g, float cx, float cy, float r,
            Color color)
        {
            using (var pen = new Pen(color, 2)) {
                for (int k = 0; k < 2; k++) {
                    float rot = k * 45f;
                    var pts = new PointF[4];
                    for (int i = 0; i < 4; i++) {
                        double a = (rot + i * 90) * Math.PI / 180.0;
                        pts[i] = new PointF(cx + (float)(r * Math.Cos(a)),
                            cy + (float)(r * Math.Sin(a)));
                    }
                    g.DrawPolygon(pen, pts);
                }
                g.DrawEllipse(pen, cx - r * 0.34f, cy - r * 0.34f,
                    r * 0.68f, r * 0.68f);
            }
        }
        public static Bitmap GreetingsCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Green2);
            using (var g = G(bmp)) {
                using (var grad = new LinearGradientBrush(new Rectangle(0, 0, S, S),
                    Color.FromArgb(13, 66, 45), Green2, LinearGradientMode.Vertical))
                    g.FillRectangle(grad, 0, 0, S, S);
                using (var pen = new Pen(Color.FromArgb(170, Gold), 2))
                    g.DrawRectangle(pen, 36, 36, S - 72, S - 72);
                using (var pen = new Pen(Color.FromArgb(80, Gold), 1))
                    g.DrawRectangle(pen, 50, 50, S - 100, S - 100);
                var orn = Color.FromArgb(90, Gold);
                StarOrnament(g, 118, 118, 44, orn);
                StarOrnament(g, S - 118, 118, 44, orn);
                StarOrnament(g, 118, S - 118, 44, orn);
                StarOrnament(g, S - 118, S - 118, 44, orn);
                // mihrab arch outline behind the headline (line art)
                var arch = new GraphicsPath();
                float ax = 240, aw = S - 480, ay = 150, ah = 560;
                arch.AddArc(ax, ay, aw, aw, 180, 180);
                arch.AddLine(ax + aw, ay + aw / 2, ax + aw, ay + ah);
                arch.AddLine(ax + aw, ay + ah, ax, ay + ah);
                arch.AddLine(ax, ay + ah, ax, ay + aw / 2);
                arch.CloseFigure();
                using (var pen = new Pen(Color.FromArgb(120, Gold), 2))
                    g.DrawPath(pen, arch);
                DrawLogo(g, d.Logo, S / 2f, 238, 118, ring: Gold);
                float y = d.Photo != null ? 322 : 340;
                y = TextC(g, S / 2f, y, d.Get("occasion", "পবিত্র ঈদুল ফিতর উপলক্ষে"),
                    "semi", 40, Color.FromArgb(226, 214, 188), 820, 1.28f, 28, 2, warn: d);
                y = TextC(g, S / 2f, y + 18, d.Get("headline", "ঈদ মোবারক"),
                    "serifblack", 140, Gold, 880, 1.25f, 70, 1, warn: d);
                GoldRule(g, S / 2f, Math.Min(y + 34, 700), Gold);
                if (d.Photo != null) {
                    PhotoBox(g, d, new RectangleF(S / 2f - 88, 678, 176, 176), "",
                        circle: true);
                    using (var pen = new Pen(Gold, 3))
                        g.DrawEllipse(pen, S / 2f - 88, 678, 176, 176);
                }
                float nameY = d.Photo != null ? 868 : 756;
                DrawBlock(g, S / 2f, nameY, S - 116, new List<Txt> {
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "bold", 42, Color.White, 880,
                        maxLines: 1, min: 28),
                    new Txt(TitleLine(d), "reg", 30,
                        Color.FromArgb(226, 214, 188), 920, gap: 8, maxLines: 2, min: 22),
                }, warn: d);
                // page line only — org already named in the title line
                TextC(g, S / 2f, S - 96, d.FooterPage, "reg", 25,
                    Color.FromArgb(190, 205, 194), 880, 1.2f, 18, 1);
            }
            return bmp;
        }

        static void HeaderBand(Graphics g, DesignInput d, Color band)
        {
            // letterhead-style header on paper: logo left, org serif, double rule
            DrawLogo(g, d.Logo, Margin + 52, 104, 104, ring: Gold);
            TextL(g, Margin + 132, 62, Orgs.MainLine[d.Org], "serifblack", 46, Ink,
                780, 1.2f, 30, 1);
            TextL(g, Margin + 132, 122, Orgs.Branch[d.Org] + "  ·  " + d.FooterPage,
                "reg", 27, Grey, 780, 1.2f, 20, 1);
            Rect(g, Green, Margin, 186, S - 2 * Margin, 5);
            Rect(g, Gold, Margin, 195, S - 2 * Margin, 2);
        }

        public static Bitmap InvitationPoster(DesignInput d)
        {
            var bmp = Canvas(S, S, Paper);
            using (var g = G(bmp)) {
                HeaderBand(g, d, Green);
                float y = TextC(g, S / 2f, 252, d.Get("headline", "আমন্ত্রণ"),
                    "serifblack", 84, Green, 952, 1.25f, 50, 1, warn: d);
                y = TextC(g, S / 2f, y + 10, d.Get("programme", d.Get("headline", "কর্মসূচির নাম এখানে বসবে")),
                    "xbold", 50, Ink, 952, 1.3f, 34, 2, warn: d);
                Rect(g, Gold, S / 2f - 60, y + 22, 120, 3);
                y += 76;
                string dateText = BengaliDate.Display(d.Get("date", ""));
                string timeText = d.Get("time", d.Get("datetime", "")).Trim();
                string when = dateText.Length > 0 && timeText.Length > 0
                    ? dateText + ", " + timeText : dateText + timeText;
                var rows = new List<string[]>();
                string chief = d.Get("chief", "নাম এখানে বসবে").Trim();
                string chair = d.Get("chair", "নাম এখানে বসবে").Trim();
                string invPlace = d.Get("place", "স্থানের নাম এখানে বসবে").Trim();
                if (chief.Length > 0) rows.Add(new[] { "প্রধান অতিথি", chief });
                if (chair.Length > 0) rows.Add(new[] { "সভাপতি", chair });
                if (when.Length > 0) rows.Add(new[] { "তারিখ ও সময়", when });
                else if (!d.Has("date") && !d.Has("time"))
                    rows.Add(new[] { "তারিখ ও সময়", "তারিখ, সময় এখানে বসবে" });
                if (invPlace.Length > 0) rows.Add(new[] { "স্থান", invPlace });
                float invStep = rows.Count > 0
                    ? Math.Max(66, Math.Min(104, (S - 300 - y) / rows.Count)) : 66;
                foreach (var row in rows) {
                    if (y > S - 230) { WarnTruncated(d); break; }
                    TextL(g, Margin, y, row[0], "semi", 28, GoldDark, 260, 1.2f, 21, 1);
                    var fit = ComputeFit(g, row[1], "med", 34, 24, 640, 2, 1.25f);
                    if (fit.Truncated) WarnTruncated(d);
                    var f = Fonts.Get("med", fit.Size);
                    float vy = y - 4;
                    using (var b = new SolidBrush(Ink))
                        foreach (string line in fit.Lines) {
                            g.DrawString(line, f, b, Margin + 300, vy,
                                StringFormat.GenericTypographic);
                            vy += fit.Size * 1.25f;
                        }
                    y = Math.Max(y + invStep, vy + 18);
                    using (var pen = new Pen(Color.FromArgb(222, 217, 202), 1))
                        g.DrawLine(pen, Margin, y - 12, S - Margin, y - 12);
                }
                TextC(g, S / 2f, Math.Min(y + 14, S - 190), d.Get("note",
                    "উপস্থিতির অনুরোধসহ আমন্ত্রণ জানানো হলো (নমুনা লেখা)"),
                    "reg", 30, Grey, 952, 1.35f, 22, 2, warn: d);
                FooterPageOnly(g, d, S, S);
            }
            return bmp;
        }

        public static Bitmap CommitteeCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Paper);
            using (var g = G(bmp)) {
                HeaderBand(g, d, Green);
                float y = TextC(g, S / 2f, 240, d.Get("headline", "কমিটি ঘোষণা"),
                    "serifblack", 72, Green, 952, 1.25f, 44, 1, warn: d);
                y = TextC(g, S / 2f, y + 8, d.Get("session", "সেশন এখানে বসবে (নমুনা)"),
                    "semi", 34, GoldDark, 952, 1.25f, 24, 1, warn: d);
                Rect(g, Gold, S / 2f - 60, y + 18, 120, 3);
                y += 58;
                string rowsText = d.Get("rows",
                    "নাম এখানে বসবে — আমীর\nনাম এখানে বসবে — নায়েবে আমীর\n" +
                    "নাম এখানে বসবে — সেক্রেটারি\nনাম এখানে বসবে — যুগ্ম সেক্রেটারি\n" +
                    "নাম এখানে বসবে — সাংগঠনিক সম্পাদক\nনাম এখানে বসবে — প্রচার সম্পাদক");
                var all = new List<string>();
                foreach (string l in rowsText.Replace("\r", "").Split('\n'))
                    if (l.Trim().Length > 0) all.Add(l.Trim());
                bool capped = all.Count > 12;
                if (capped) WarnTruncated(d);
                var lines = capped ? all.GetRange(0, 12) : all;
                float avail = (S - 110) - y - (capped ? 44 : 0);
                float rowH = lines.Count > 0 ? Math.Min(96, avail / lines.Count) : 76;
                float fs = Math.Max(27, Math.Min(40, rowH * 0.5f));
                for (int i = 0; i < lines.Count; i++) {
                    string line = lines[i];
                    string name, title;
                    // m-11: split only on " — " or the LAST " - "
                    if (!TextUtil.SplitCommitteeRow(line, out name, out title)) {
                        name = line; title = "";
                    }
                    float cy = y + rowH / 2;
                    TextL(g, Margin, cy - fs * 0.55f, BengaliDate.Digits((i + 1).ToString()) + ".",
                        "semi", fs - 4, GoldDark, 70, 1.15f, 20, 1);
                    float titleW = 0;
                    if (title.Length > 0) {
                        var tfit = ComputeFit(g, title, "reg", fs - 3, 21, 400, 1, 1.15f);
                        if (tfit.Truncated) WarnTruncated(d);
                        titleW = Measure(g, tfit.Lines[0], Fonts.Get("reg", tfit.Size));
                        var tf = Fonts.Get("reg", tfit.Size);
                        using (var b = new SolidBrush(Grey))
                            g.DrawString(tfit.Lines[0], tf, b, S - Margin - titleW,
                                cy - tfit.Size * 0.58f, StringFormat.GenericTypographic);
                    }
                    float nameMaxW = (S - Margin - titleW - 36) - (Margin + 76);
                    // dotted leader across the gutter (name .... পদবি)
                    if (title.Length > 0) {
                        float nameW = Math.Min(nameMaxW, Measure(g, name,
                            Fonts.Get("bold", fs)));
                        using (var pen = new Pen(Color.FromArgb(190, 184, 166), 2)) {
                            pen.DashStyle = DashStyle.Dot;
                            float lx1 = Margin + 76 + nameW + 18;
                            float lx2 = S - Margin - titleW - 18;
                            if (lx2 > lx1 + 24)
                                g.DrawLine(pen, lx1, cy + fs * 0.28f, lx2, cy + fs * 0.28f);
                        }
                    }
                    var nfit = ComputeFit(g, name, "bold", fs, 23, nameMaxW, 1, 1.15f);
                    if (nfit.Truncated) WarnTruncated(d);
                    var fn = Fonts.Get("bold", nfit.Size);
                    using (var b = new SolidBrush(Ink))
                        g.DrawString(nfit.Lines[0], fn, b, Margin + 76,
                            cy - nfit.Size * 0.58f, StringFormat.GenericTypographic);
                    y += rowH;
                    using (var pen = new Pen(Color.FromArgb(226, 221, 206), 1))
                        g.DrawLine(pen, Margin, y - 4, S - Margin, y - 4);
                }
                if (capped)
                    TextC(g, S / 2f, S - 124, "…আরো নাম আছে (সর্বোচ্চ ১২ জন দেখানো হয়েছে)",
                        "semi", 27, Grey, 900, 1.2f, 21, 1, warn: d);
                FooterPageOnly(g, d, S, S);
            }
            return bmp;
        }

        /* ---- v0.9.3 category layouts: সংবাদ + কর্মসূচি (20 designs).
           Audit phase 4: no longer one function with a swapped kicker.
           Each category owns a distinct composition inside the same
           deep-green / paper / muted-gold identity (DesignLayouts.
           Variant): photo height/position, panel tone, alignment,
           frame/rail/band treatment and information structure vary
           by story type, as professional media wings vary theirs. ---- */
        class CardSpec
        {
            public int PhotoH; public bool Dark, Bw, RedKicker;
            public string PhotoLabel;
            public CardSpec(int ph, bool dark, string label)
            { PhotoH = ph; Dark = dark; PhotoLabel = label; }
        }
        static CardSpec Spec(string id)
        {
            switch (id) {
                case "news": return new CardSpec(600, false, "সংবাদের ছবি এখানে বসবে");
                case "news-visit": return new CardSpec(620, true, "পরিদর্শনের ছবি এখানে বসবে");
                case "news-inauguration": return new CardSpec(520, false, "উদ্বোধনের ছবি এখানে বসবে");
                case "news-meeting": return new CardSpec(460, false, "সভার ছবি এখানে বসবে");
                case "news-rally": return new CardSpec(1080, true, "মিছিলের ছবি এখানে বসবে") { RedKicker = true };
                case "news-press": return new CardSpec(600, true, "প্রেস ব্রিফিংয়ের ছবি এখানে বসবে");
                case "news-statement": return new CardSpec(1080, false, "ছবি এখানে বসবে") { RedKicker = true };
                case "news-service": return new CardSpec(560, false, "ত্রাণ বিতরণের ছবি এখানে বসবে");
                case "news-visit-sick": return new CardSpec(520, false, "সাক্ষাতের ছবি এখানে বসবে");
                case "news-janaza": return new CardSpec(520, false, "ছবি এখানে বসবে (সাদা-কালো)") { Bw = true };
                case "seminar": return new CardSpec(460, false, "সেমিনারের ছবি এখানে বসবে");
                case "training": return new CardSpec(1080, true, "প্রশিক্ষণের ছবি এখানে বসবে");
                case "iftar": return new CardSpec(560, true, "ইফতারের ছবি এখানে বসবে");
                case "sports": return new CardSpec(540, false, "খেলার ছবি এখানে বসবে");
                case "cultural": return new CardSpec(500, true, "অনুষ্ঠানের ছবি এখানে বসবে");
                case "tree": return new CardSpec(500, false, "অভিযানের ছবি এখানে বসবে");
                case "blood": return new CardSpec(480, false, "রক্তদানের ছবি এখানে বসবে") { RedKicker = true };
                case "scholarship": return new CardSpec(480, false, "বৃত্তি প্রদানের ছবি এখানে বসবে");
                case "welcome": return new CardSpec(500, true, "সংবর্ধনার ছবি এখানে বসবে");
                case "farewell": return new CardSpec(500, true, "বিদায় অনুষ্ঠানের ছবি এখানে বসবে");
                default: return new CardSpec(600, false, "ছবি এখানে বসবে");
            }
        }

        static string HeadlineJoined(DesignInput d)
        {
            return (d.Get("h1", "") + " " + d.Get("h2", "") + " "
                + d.Get("h3", "")).Trim();
        }
        static string CardKicker(string id, DesignInput d)
        {
            return DesignLayouts.EffectiveKicker(id, d.Get("kicker", ""),
                HeadlineJoined(d));
        }
        /* Headline/sub/name block items with duplication guards:
           name block is dropped when the sub line already names the
           person; পদবি-only shows only after explicit title touch
           (v0.3 rule kept). */
        static List<Txt> CardItems(DesignInput d, Color headC, Color subC,
            Color nameC, float size, float maxW, bool serif = false)
        {
            string w = serif ? "serifblack" : "xbold";
            var items = new List<Txt> {
                new Txt(d.Get("h1", ""), w, size, headC, maxW, maxLines: 2, min: 37),
                new Txt(d.Get("h2", ""), w, size, headC, maxW, gap: 2, maxLines: 2, min: 37),
                new Txt(d.Get("h3", ""), w, size, headC, maxW, gap: 2, maxLines: 2, min: 37),
                new Txt(d.Get("sub", ""), "reg", 30, subC, maxW, gap: 18, maxLines: 3, min: 23),
            };
            string name = d.Get("name", "").Trim();
            string title = d.Get("title", "").Trim();
            string sub = d.Get("sub", "");
            if (name.Length > 0 && sub.IndexOf(name, StringComparison.Ordinal) < 0) {
                items.Add(new Txt(name, "bold", 34, nameC, maxW,
                    gap: 24, maxLines: 1, min: 25));
                if (title.Length > 0)
                    items.Add(new Txt(title, "reg", 28, subC, maxW,
                        gap: 6, maxLines: 2, min: 21));
            } else if (name.Length == 0 && title.Length > 0
                && d.F.ContainsKey("name") && d.F["name"].Trim().Length == 0
                && d.F.ContainsKey("__titleTouched")) {
                items.Add(new Txt(title, "semi", 30, nameC, maxW,
                    gap: 24, maxLines: 2, min: 22));
            }
            return items;
        }
        /* Structured তারিখ/সময়/স্থান rows (programme + meeting cards).
           Only filled rows draw; returns y after the last row. */
        static float InfoRows(Graphics g, DesignInput d, float x, float y,
            float w, bool dark, float labelW = 150)
        {
            var rows = new List<string[]>();
            string date = BengaliDate.Display(d.Get("date", ""));
            string time = d.Get("time", "").Trim();
            string place = d.Get("place", "").Trim();
            if (date.Length > 0) rows.Add(new[] { "তারিখ", date });
            if (time.Length > 0) rows.Add(new[] { "সময়", time });
            if (place.Length > 0) rows.Add(new[] { "স্থান", place });
            Color labelC = dark ? Gold : GoldDark;
            Color valueC = dark ? Color.White : Ink;
            foreach (var row in rows) {
                if (y > S - 150) { WarnTruncated(d); break; }
                TextL(g, x, y, row[0], "semi", 26, labelC, labelW, 1.2f, 20, 1);
                var fit = ComputeFit(g, row[1], "med", 30, 23,
                    w - labelW - 24, 1, 1.2f);
                if (fit.Truncated) WarnTruncated(d);
                var f = Fonts.Get("med", fit.Size);
                using (var b = new SolidBrush(valueC))
                    g.DrawString(fit.Lines[0], f, b, x + labelW, y - 3,
                        StringFormat.GenericTypographic);
                y += 50;
                using (var pen = new Pen(dark ? HairDark
                        : Color.FromArgb(222, 217, 202), 1))
                    g.DrawLine(pen, x, y - 8, x + w, y - 8);
            }
            return y;
        }
        static float KickerC(Graphics g, float cx, float y, string text,
            Color color, DesignInput warn = null)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return y;
            var fit = ComputeFit(g, text.Trim(), "semi", 27, 20, 700, 1, 1.2f);
            if (fit.Truncated) WarnTruncated(warn);
            float tw = Measure(g, fit.Lines[0], Fonts.Get("semi", fit.Size));
            using (var b = new SolidBrush(color)) {
                g.FillRectangle(b, cx - tw / 2 - 52, y + fit.Size * 0.52f, 38, 3);
                g.FillRectangle(b, cx + tw / 2 + 14, y + fit.Size * 0.52f, 38, 3);
                g.DrawString(fit.Lines[0], Fonts.Get("semi", fit.Size), b,
                    cx - tw / 2, y, StringFormat.GenericTypographic);
            }
            return y + fit.Size * 1.7f;
        }

        public static Bitmap GenericSquare(string id, DesignInput d)
        {
            var sp = Spec(id);
            string variant = DesignLayouts.Variant(id);
            bool black = sp.Bw;
            bool programme = DesignLayouts.IsProgramme(id);
            Color bg = sp.Dark ? Green2
                : (black ? Color.FromArgb(250, 250, 248)
                : variant == "red-rail" ? Color.White : Paper);
            var bmp = Canvas(S, S, bg);
            using (var g = G(bmp)) {
                Color headC = sp.Dark ? Color.White
                    : (black ? Color.FromArgb(22, 22, 22) : Ink);
                Color subC = sp.Dark ? SubLight
                    : (black ? Color.FromArgb(80, 80, 80) : SubInk);
                Color kickC = sp.RedKicker ? Red
                    : sp.Dark ? Gold : (black ? Color.FromArgb(90, 90, 90) : GoldDark);
                Color nameC = sp.Dark ? Gold : GoldDark;
                string kicker = CardKicker(id, d);
                bool serif = variant == "soft" || variant == "serif-frame"
                    || variant == "serif-centre" || variant == "mourning";
                bool centre = variant == "ceremonial" || variant == "mourning"
                    || variant == "arch" || variant == "gold-frame"
                    || variant == "centre-dark" || variant == "serif-centre";
                float textBottom = S - 96;

                if (variant == "full-bleed") {
                    // rally: the crowd IS the design — full-bleed photo,
                    // headline over a deep scrim, red kicker strap
                    PhotoBox(g, d, new RectangleF(0, 0, S, S), sp.PhotoLabel,
                        scrimH: 560, scrimAlpha: 242, placeholderFrac: 0.30);
                    Bug(g, d);
                    Rect(g, Red, 0, 0, S, 10);
                    float yy = Kicker(g, Margin, S - 470, kicker,
                        Color.FromArgb(255, 150, 140), 30, warn: d);
                    var items = CardItems(d, Color.White,
                        Color.FromArgb(225, 232, 226), Gold, 64, 952);
                    DrawBlockL(g, Margin, yy + 4, S - 150, items, warn: d);
                    MetaOnPhoto(g, d, Margin, S - 128);
                    FooterHair(g, d, S, S, true);
                    return bmp;
                }
                if (variant == "statement") {
                    // বিবৃতি is a text genre: paper panel left, portrait
                    // column right (photo optional, panel widens without)
                    bool hasPhoto = d.Photo != null;
                    float panelW = hasPhoto ? 640 : S;
                    if (hasPhoto)
                        PhotoBox(g, d, new RectangleF(640, 0, S - 640, S),
                            sp.PhotoLabel, scrimH: 260);
                    Rect(g, Red, 0, 0, 10, S);
                    DrawLogo(g, d.Logo, Margin + 46, 100, 92, ring: Gold);
                    float yy = Kicker(g, Margin, 196, kicker, Red, warn: d);
                    var items = CardItems(d, Ink, SubInk, GoldDark, 54,
                        panelW - 2 * Margin, serif: true);
                    yy = DrawBlockL(g, Margin, yy + 6, S - 240, items, warn: d);
                    if (MetaLine(d).Length > 0)
                        TextL(g, Margin, Math.Min(yy + 30, S - 190), MetaLine(d),
                            "semi", 26, Grey, panelW - 2 * Margin, 1.2f, 20, 1, warn: d);
                    FooterHair(g, d, (int)panelW, S, false);
                    return bmp;
                }
                if (variant == "side-label") {
                    // training: dark, photo right of a vertical label rail
                    Rect(g, Green, 0, 0, 120, S);
                    PhotoBox(g, d, new RectangleF(120, 0, S - 120, 600),
                        sp.PhotoLabel, scrimH: 280, scrimColor: Green2,
                        scrimAlpha: 255);
                    Bug(g, d, 60, 82, 84);
                    var state = g.Save();
                    g.TranslateTransform(58, 880);
                    g.RotateTransform(-90);
                    TextL(g, 0, -20, kicker, "semi", 30, Gold, 560, 1.2f, 22, 1, warn: d);
                    g.Restore(state);
                    // date/place in info rows below, not repeated on photo
                    var items = CardItems(d, Color.White, SubLight, Gold, 56, 832);
                    float yy = DrawBlockL(g, 184, 656, S - 330, items, warn: d);
                    InfoRows(g, d, 184, Math.Max(yy + 20, S - 320), 832, true);
                    FooterHair(g, d, S, S, true, 184);
                    return bmp;
                }

                // ---- photo-top family, differentiated per variant ----
                float photoX = 0, photoW = S, photoY = 0;
                float photoH = sp.PhotoH;
                if (variant == "framed-rail" || variant == "green-band") {
                    // inset framed photo with margin, not full-bleed
                    photoX = Margin; photoW = S - 2 * Margin; photoY = 56;
                    photoH = sp.PhotoH - 56;
                }
                if (variant == "arch") {
                    // arched (mihrab) photo window on evening green
                    var arch = new GraphicsPath();
                    float ax = 190, aw = S - 380, ay = 56, ah = 460;
                    arch.AddArc(ax, ay, aw, aw, 180, 180);
                    arch.AddLine(ax + aw, ay + aw / 2, ax + aw, ay + ah);
                    arch.AddLine(ax + aw, ay + ah, ax, ay + ah);
                    arch.AddLine(ax, ay + ah, ax, ay + aw / 2);
                    arch.CloseFigure();
                    var st = g.Save();
                    g.SetClip(arch);
                    PhotoBox(g, d, new RectangleF(ax, ay, aw, ah),
                        sp.PhotoLabel, scrimH: 200);
                    g.Restore(st);
                    using (var pen = new Pen(Gold, 3)) g.DrawPath(pen, arch);
                    DrawLogo(g, d.Logo, S / 2f, 88, 84, ring: Gold);
                    float yy = KickerC(g, S / 2f, 544, kicker, Gold, warn: d);
                    var items = CardItems(d, Color.White, SubLight, Gold, 54, 880);
                    yy = DrawBlockCore(g, S / 2f, yy + 2, 760, items,
                        false, true, warn: d);
                    InfoRows(g, d, 190, Math.Max(yy + 16, 776), S - 380, true);
                    FooterHair(g, d, S, S, true);
                    return bmp;
                }
                PhotoBox(g, d, new RectangleF(photoX, photoY, photoW, photoH),
                    sp.PhotoLabel, bw: sp.Bw,
                    scrimH: sp.Dark ? 300 : 220,
                    scrimColor: sp.Dark ? Green2
                        : (black ? Color.Black : Color.FromArgb(5, 26, 18)),
                    scrimAlpha: sp.Dark ? 255 : 200);
                float photoBottom = photoY + photoH;
                if (black) Rect(g, Color.FromArgb(22, 22, 22), 0, 0, S, 10);
                if (variant == "dynamic") {
                    // sports: diagonal gold accent cutting the photo foot
                    using (var b = new SolidBrush(Gold))
                        g.FillPolygon(b, new[] {
                            new PointF(0, photoBottom - 6),
                            new PointF(S, photoBottom - 66),
                            new PointF(S, photoBottom - 50),
                            new PointF(0, photoBottom + 10) });
                }
                if (variant == "framed-rail") {
                    Rect(g, Green, 0, 0, 14, S);
                    using (var pen = new Pen(Gold, 2))
                        g.DrawRectangle(pen, photoX, photoY, photoW, photoH);
                }
                if (variant == "red-rail") Rect(g, Red, 0, 0, 14, S);
                if (variant == "serif-frame" || variant == "gold-frame") {
                    using (var pen = new Pen(Color.FromArgb(170, Gold), 2))
                        g.DrawRectangle(pen, 28, 28, S - 56, S - 56);
                }
                if (centre) DrawLogo(g, d.Logo, S / 2f, photoY + 74, 92, ring: Gold);
                else Bug(g, d, photoX + 110, photoY + 82);
                if (variant == "mourning") Ribbon(g, S - 190, 40);
                if (variant == "press-strap") {
                    // broadcast strap across the photo foot
                    Rect(g, Green, 0, photoBottom - 78, S, 78);
                    Rect(g, Gold, 0, photoBottom - 78, 8, 78);
                    TextL(g, Margin, photoBottom - 56, kicker, "bold", 32,
                        Color.White, 560, 1.2f, 22, 1, warn: d);
                    string meta = MetaLine(d);
                    if (meta.Length > 0) {
                        var fit = ComputeFit(g, meta, "semi", 27, 20, 460, 1, 1.2f);
                        float mw = Measure(g, fit.Lines[0], Fonts.Get("semi", fit.Size));
                        using (var b = new SolidBrush(SubLight))
                            g.DrawString(fit.Lines[0], Fonts.Get("semi", fit.Size),
                                b, S - Margin - mw, photoBottom - 52,
                                StringFormat.GenericTypographic);
                    }
                } else if (!programme && variant != "info-strip"
                        && variant != "green-band") {
                    // meta on photo only when it is not repeated in rows
                    MetaOnPhoto(g, d, Margin, photoBottom - 56);
                }

                float top = photoBottom + 40;
                float x = Margin, maxW = 952;
                if (variant == "framed-rail" || variant == "red-rail") {
                    x = Margin + 24; maxW = 928;
                }
                float y;
                if (variant == "press-strap") {
                    y = top - 6;
                } else if (centre) {
                    y = KickerC(g, S / 2f, top, kicker, kickC, warn: d);
                    if (variant == "ceremonial" || variant == "gold-frame") {
                        Rect(g, Gold, S / 2f - 110, y + 2, 220, 2);
                        Rect(g, Gold, S / 2f - 70, y + 9, 140, 2);
                        y += 26;
                    }
                } else {
                    y = Kicker(g, x, top, kicker, kickC, warn: d);
                }
                float headSize = variant == "dynamic" ? 62
                    : variant == "dark-seamless" ? 60 : 56;
                var blockItems = CardItems(d, headC, subC, nameC,
                    headSize, centre ? 880 : maxW, serif);
                bool rowsBelow = programme || variant == "info-strip"
                    || variant == "green-band";
                float blockBottom = rowsBelow ? S - 300 : textBottom;
                if (centre)
                    y = DrawBlockCore(g, S / 2f, y + 4, blockBottom,
                        blockItems, false, true, warn: d);
                else
                    y = DrawBlockL(g, x, y + 4, blockBottom, blockItems, warn: d);

                if (variant == "green-band") {
                    // tree/service band: green info band anchored low,
                    // so short content never leaves a floating void
                    float bandY = S - 268;
                    Rect(g, Green, 0, bandY, S, 172);
                    Rect(g, Gold, 0, bandY, S, 4);
                    InfoRows(g, d, Margin, bandY + 26, 952, true);
                } else if (rowsBelow) {
                    float rowsY = Math.Max(y + 20, S - 290);
                    if (variant == "agenda" || variant == "info-strip") {
                        using (var pen = new Pen(HairLight, 1))
                            g.DrawLine(pen, x, rowsY - 14, x + maxW, rowsY - 14);
                    }
                    InfoRows(g, d, x, rowsY, maxW, sp.Dark);
                }
                FooterHair(g, d, S, S, sp.Dark,
                    variant == "framed-rail" || variant == "red-rail"
                        ? Margin + 24 : Margin);
            }
            return bmp;
        }

        /* ---- thumbnails square / portrait / reels: full-bleed photo,
           scrim, editorial left headline (v0.5.0) ---- */
        public static Bitmap ThumbnailSized(DesignInput d, int w, int h,
            float s1, float s2, float s3)
        {
            var bmp = Canvas(w, h, BrightPanelBot);
            using (var g = G(bmp)) {
                float blockTop = h - (s3 > 0 ? 520 : 430);
                if (h > 1400) blockTop = h - 640;
                PhotoBox(g, d, new RectangleF(0, 0, w, h),
                    d.Photo != null ? "" : "বড় ছবি এখানে বসবে",
                    scrimH: h * 0.52f, scrimAlpha: 238,
                    placeholderFrac: DesignLayouts.PlaceholderCentreFrac(h, blockTop));
                if (d.Photo == null) {
                    // headline panel: placeholder can never collide
                    BrightPanel(g, 0, blockTop - 36, w, h - blockTop + 36);
                } else {
                    Rect(g, BrightGold, 0, blockTop - 36, w, 5);
                }
                DrawLogo(g, d.Logo, Margin + 62, 100, 124, ring: BrightGold);
                float y = Kicker(g, Margin, blockTop, d.Get("chip", "বাঁশখালী"), BrightGold, 30, warn: d);
                var items = new List<Txt> {
                    new Txt(d.Get("t1", "সড়ক নির্মাণকাজ"), "xbold", s1, Color.White,
                        w - 2 * Margin, maxLines: 2, min: 44),
                    new Txt(d.Get("t2", "পরিদর্শনে"), "xbold", s2, BrightGold,
                        w - 2 * Margin, gap: 4, maxLines: 2, min: 44),
                };
                if (s3 > 0)
                    items.Add(new Txt(d.Get("t3", "সংসদ সদস্য"), "xbold", s3, Color.White,
                        w - 2 * Margin, gap: 4, maxLines: 2, min: 44));
                DrawBlockL(g, Margin, y + 6, h - 96, items, warn: d);
                FooterHair(g, d, w, h, true);
                BrightFrameBorder(g, w, h, 10);
            }
            return bmp;
        }

        /* ---- Video design frames. Overlay versions have transparent
           footage area for FFmpeg compositing; preview versions show a
           placeholder / still photo in the footage area. ---- */
        static void FootagePlaceholder(Graphics g, RectangleF box)
        {
            using (var grad = new LinearGradientBrush(
                new PointF(box.X, box.Y), new PointF(box.X, box.Bottom),
                Color.FromArgb(52, 66, 60), Color.FromArgb(16, 26, 22)))
                g.FillRectangle(grad, box);
            float cx = box.X + box.Width / 2, cy = box.Y + box.Height / 2 - 30;
            float r = Math.Min(box.Width, box.Height) * 0.11f;
            using (var p = new Pen(Color.FromArgb(200, 255, 255, 255), 5))
                g.DrawEllipse(p, cx - r, cy - r, r * 2, r * 2);
            using (var b = new SolidBrush(Color.FromArgb(220, 255, 255, 255)))
                g.FillPolygon(b, new[] { new PointF(cx - r / 3, cy - r / 2),
                    new PointF(cx - r / 3, cy + r / 2), new PointF(cx + r * 0.62f, cy) });
            TextC(g, cx, cy + r + 26, "ভিডিও ফুটেজ এখানে চলবে", "bold",
                Math.Max(22, Math.Min(box.Width, box.Height) * 0.045f),
                Color.FromArgb(235, 240, 238), box.Width - 40);
        }

        public static Bitmap Thumbnail(DesignInput d)
        {
            const int TW = 1280, TH = 720;
            var bmp = Canvas(TW, TH, BrightPanelBot);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, TW, TH),
                    d.Photo != null ? "" : "বড় ছবি এখানে বসবে",
                    scrimH: TH * 0.72f, scrimAlpha: 242,
                    placeholderFrac: DesignLayouts.PlaceholderCentreFrac(TH, 300));
                if (d.Photo == null) {
                    BrightPanel(g, 0, 264, TW, TH - 264);
                } else Rect(g, BrightGold, 0, 264, TW, 5);
                DrawLogo(g, d.Logo, Margin + 62, 92, 124, ring: BrightGold);
                float y = Kicker(g, Margin, 300, d.Get("badge", Orgs.Branch[d.Org]), BrightGold, 28, warn: d);
                DrawBlockL(g, Margin, y + 4, TH - 96, new List<Txt> {
                    new Txt(d.Get("t1", "ভিডিওর"), "xbold", 78, Color.White, 1050,
                        maxLines: 1, min: 44),
                    new Txt(d.Get("t2", "শিরোনাম"), "xbold", 88, BrightGold, 1050,
                        gap: 2, maxLines: 1, min: 46),
                    new Txt(d.Get("t3", "এখানে বসবে"), "xbold", 70, Color.White, 1050,
                        gap: 2, maxLines: 1, min: 42),
                }, warn: d);
                FooterHair(g, d, TW, TH, true);
                BrightFrameBorder(g, TW, TH, 10);
            }
            return bmp;
        }

        public static Bitmap TitleCard(DesignInput d)
        {
            const int TW = 1920, TH = 1080;
            var bmp = Canvas(TW, TH, BrightPanelBot);
            using (var g = G(bmp)) {
                using (var grad = new LinearGradientBrush(new Rectangle(0, 0, TW, TH),
                    BrightPanelTop, BrightPanelBot, LinearGradientMode.Vertical))
                    g.FillRectangle(grad, 0, 0, TW, TH);
                using (var pen = new Pen(Color.FromArgb(180, BrightGold), 2))
                    g.DrawRectangle(pen, 40, 40, TW - 80, TH - 80);
                DrawLogo(g, d.Logo, TW / 2f, 300, 300, ring: BrightGold);
                float y = TextC(g, TW / 2f, 512, Orgs.MainLine[d.Org], "serifblack", 92,
                    Color.White, 1700, 1.25f, 56, 1);
                y = TextC(g, TW / 2f, y + 10, Orgs.Branch[d.Org], "serifblack", 74,
                    BrightGold, 1700, 1.25f, 48, 1);
                Rect(g, BrightGold, TW / 2f - 60, y + 30, 120, 3);
                TextC(g, TW / 2f, y + 58, d.Get("programme", d.Get("headline", "কর্মসূচির নাম এখানে বসবে")),
                    "semi", 46, SubLight, 1600, 1.3f, 30, 2, warn: d);
            }
            return bmp;
        }

        /* ---- v0.5.0 notice letterhead system (8 categories), A4 2480x3508.
           Scaled x2 from approved 1240x1754 samples. ---- */
        public static Bitmap NoticeA4(string kind, DesignInput d)
        {
            const int AW = 2480, AH = 3508;
            bool black = kind == "notice-condolence" || kind == "notice-janaza";
            bool urgent = kind == "notice-urgent";
            var bmp = Canvas(AW, AH, Color.White);
            using (var g = G(bmp)) {
                float m = 220;
                if (urgent) Rect(g, Red, 0, 0, AW, 32);
                DrawLogo(g, d.Logo, m + 120, 248, 240, ring: black ? (Color?)null : Gold);
                float x = m + 300;
                string org = d.OrgName; // M-22: always the selected org
                TextL(g, x, 156, org, "serifblack", 88, Ink, AW - x - m, 1.2f, 52, 1);
                TextL(g, x, 280, "বাঁশখালী, চট্টগ্রাম  ·  " + d.FooterPage, "reg", 52,
                    Grey, AW - x - m, 1.2f, 34, 1);
                Rect(g, black ? Color.FromArgb(22, 22, 22) : Green, m, 448, AW - 2 * m, 12);
                Rect(g, black ? Color.FromArgb(120, 120, 120) : Gold, m, 468, AW - 2 * m, 6);
                string memo = "স্মারক নং: " + d.Get("memo", "....................");
                string dateText = BengaliDate.Display(d.Get("date", ""));
                string rt = "তারিখ: " + (dateText.Length > 0 ? dateText : "....................");
                float ms = 54;
                while (ms > 34 && Measure(g, memo, Fonts.Get("reg", ms))
                    + Measure(g, rt, Fonts.Get("reg", ms)) > AW - 2 * m - 80) ms -= 2;
                var fReg = Fonts.Get("reg", ms);
                using (var b = new SolidBrush(Color.FromArgb(60, 60, 60))) {
                    string rtFit = TextFit.Ellipsize(rt, t => Measure(g, t, fReg),
                        Math.Max(200, (AW - 2 * m) * 0.45f));
                    string memoFit = TextFit.Ellipsize(memo, t => Measure(g, t, fReg),
                        Math.Max(80, AW - 2 * m - 80 - Measure(g, rtFit, fReg)));
                    g.DrawString(memoFit, fReg, b, m, 524, StringFormat.GenericTypographic);
                    g.DrawString(rtFit, fReg, b, AW - m - Measure(g, rtFit, fReg), 524,
                        StringFormat.GenericTypographic);
                }
                float y = 720;
                Color titleC = urgent ? Red
                    : black ? Color.FromArgb(22, 22, 22) : Green;
                y = TextC(g, AW / 2f, y, d.Get("headline", "বিজ্ঞপ্তি"), "serifblack", 116,
                    titleC, 1800, 1.25f, 64, 1, warn: d);
                Rect(g, black ? Color.FromArgb(150, 150, 150) : Gold,
                    AW / 2f - 140, y + 24, 280, 6);
                y += 110;
                string subject = d.Get("subject", "").Trim();
                if (subject.Length > 0) {
                    var sfit = ComputeFit(g, "বিষয়: " + subject, "bold", 66, 42,
                        AW - 2 * m, 2, 1.45f);
                    if (sfit.Truncated) WarnTruncated(d);
                    var sf = Fonts.Get("bold", sfit.Size);
                    using (var b = new SolidBrush(Ink))
                        foreach (string line in sfit.Lines) {
                            g.DrawString(line, sf, b, m, y, StringFormat.GenericTypographic);
                            y += sfit.Size * 1.45f;
                        }
                    y += 52;
                }
                float signTop = AH - 860;
                string body = d.Get("body1",
                    "এখানে বিজ্ঞপ্তির মূল লেখা বসবে। সফটওয়্যারে এই জায়গায় আপনি নিজের লেখা লিখবেন, " +
                    "লেখা অনুযায়ী লাইন আপনাআপনি সাজিয়ে যাবে।");
                string body2 = d.Get("body2", "").Trim();
                if (body2.Length > 0) body = body + "\n\n" + body2;
                float availH = signTop - y;
                float bs = 68;
                FitResult bfit = null;
                while (bs > 40) {
                    bfit = ComputeFit(g, body, "reg", bs, bs, AW - 2 * m, 80, 1.62f);
                    if (bfit.Height <= availH) break;
                    bs -= 3;
                }
                int maxBodyLines = Math.Max(4, (int)(availH / (bs * 1.62f)));
                bfit = ComputeFit(g, body, "reg", bs, bs, AW - 2 * m, maxBodyLines, 1.62f);
                if (bfit.Truncated) WarnTruncated(d);
                var bf = Fonts.Get("reg", bs);
                float by = y;
                using (var b = new SolidBrush(Color.FromArgb(38, 44, 40)))
                    foreach (string line in bfit.Lines) {
                        g.DrawString(line, bf, b, m, by, StringFormat.GenericTypographic);
                        by += bs * 1.62f;
                    }
                // signature follows the body (clamped) instead of being
                // pinned to the page foot leaving a 50% void (audit)
                float signY = Math.Max(AH - 1500, Math.Min(signTop, by + 240));
                float sx = AW - m - 720;
                using (var pen = new Pen(Color.FromArgb(160, 160, 160), 2))
                    g.DrawLine(pen, sx, signY, AW - m, signY);
                DrawBlockL(g, sx, signY + 36, AH - 160, new List<Txt> {
                    new Txt(d.Get("signname", "নাম এখানে বসবে"), "bold", 62, Ink, 720,
                        maxLines: 1, min: 38),
                    new Txt(d.Get("signtitle", "আমীর"), "reg", 56, Grey, 720,
                        gap: 10, maxLines: 2, min: 34),
                    // org named in header + signature title; not again here
                }, warn: d);
                Rect(g, black ? Color.FromArgb(22, 22, 22) : Green2, 0, AH - 108, AW, 108);
                Rect(g, Gold, m, AH - 66, 120, 4);
                var fp = Fonts.Get("reg", 46);
                string page = TextFit.Ellipsize(d.FooterPage, t => Measure(g, t, fp),
                    Math.Max(80, AW - 2 * m - 240));
                using (var b = new SolidBrush(Color.FromArgb(190, 205, 194)))
                    g.DrawString(page, fp, b, AW - m - Measure(g, page, fp), AH - 84,
                        StringFormat.GenericTypographic);
            }
            return bmp;
        }
        public static Bitmap NoticeA4(DesignInput d)
        { return NoticeA4("notice-meeting", d); }

        public static Bitmap Render(string type, DesignInput d)
        {
            if (d != null) d.TruncationWarning = "";
            switch (Catalog.MapOldId(type)) {
                case "programme": return ProgrammeCard(d);
                case "quote": return QuoteCard(d);
                case "condolence": return CondolenceCard(d);
                case "congratulations": return CongratulationsCard(d);
                case "greetings": return GreetingsCard(d);
                case "invitation": return InvitationPoster(d);
                case "committee": return CommitteeCard(d);
                default:
                    if (VideoDesigns.IsVideo(Catalog.MapOldId(type)))
                        return VideoFrame(Catalog.MapOldId(type), d, null);
                    return GenericSquare(Catalog.MapOldId(type), d);
                case "thumbnail": return Thumbnail(d);
                case "thumbnail-square": return ThumbnailSized(d, 1080, 1080, 84, 76, 0);
                case "thumbnail-portrait": return ThumbnailSized(d, 1080, 1350, 88, 96, 88);
                case "thumbnail-reels": return ThumbnailSized(d, 1080, 1920, 92, 104, 92);
                case "titlecard": return TitleCard(d);
                case "notice-meeting": case "notice-urgent": case "notice-press":
                case "notice-condolence": case "notice-programme": case "notice-janaza":
                case "notice-order": case "notice-invitation":
                    return NoticeA4(Catalog.MapOldId(type), d);
            }
        }

        /* ============ v0.4.0 video designs (12), layered for animation ============
           VideoFrame(type, d, null) = full preview frame.
           VideoFrame(type, d, kind) = transparent layer with only that element.
           VideoLayers() crops each layer to its content bbox for FFmpeg. */
        public class VideoLayerBitmap
        { public string Kind; public Bitmap Image; public int X, Y;
          public double Start = 0, End = -1; }

        static bool Want(string kind, string thisKind)
        { return kind == null || kind == thisKind; }

        static VideoOptionsData OptOf(DesignInput d)
        { return d.VideoOpt ?? new VideoOptionsData(); }
        static List<SpeakerEntry> SpeakersOf(DesignInput d)
        {
            if (d.Speakers != null && d.Speakers.Count > 0) return d.Speakers;
            return new List<SpeakerEntry> { SpeakerTiming.FromLegacy(
                d.Get("name", ""), d.Get("title", ""), "", 5.8, 6) };
        }
        static string QuoteTextOf(string type, DesignInput d)
        {
            if (type == "video-vertical") return d.Get("quote1", "");
            return (d.Get("quote1", "") + " " + d.Get("quote2", "")
                + " " + d.Get("quote3", "")).Trim();
        }
        /* Preview visibility at the playhead (layer extraction always
           draws). Ticker/logo respect their toggles. */
        static bool VisibleKind(string type, DesignInput d, string kind,
            string thisKind)
        {
            if (kind != null) return kind == thisKind;
            var opt = OptOf(d);
            if ((thisKind == "ticker" || thisKind == "tickerbar") && !opt.TickerOn)
                return false;
            if (thisKind == "logo" && !opt.LogoOn) return false;
            double st, en;
            VideoTiming.WindowFor(type, thisKind, opt,
                VideoTiming.QuoteDuration(QuoteTextOf(type, d)), out st, out en);
            return VideoTiming.VisibleAt(st, en, d.PreviewTime);
        }

        /* v0.9.5 split layers: panel bg slides up, panel text rises
           staggered after it. Preview (kind null) draws both, each
           gated by its own timing window. */
        static bool WantBg(string type, DesignInput d, string kind, string bgKind)
        { return VisibleKind(type, d, kind, bgKind); }
        static bool WantText(string type, DesignInput d, string kind, string textKind)
        { return VisibleKind(type, d, kind, textKind); }

        /* Speaker lower-third bar geometry per design (white editorial
           bar + gold rule, v0.5 system). Placed over footage, clear of
           the headline/quote panel zone. */
        static void SpeakerBar(string type, out float x, out float y,
            out float w, out float h)
        {
            // broadcast proportions (audit phase 3): inset from the
            // edge (not a flush slab), ~104px tall, clear of panels
            // and of platform caption zones on vertical designs
            x = 48; h = 104;
            switch (type) {
                case "video-wide": y = 884; w = 1040; break;
                case "video-wide-news": y = 612; w = 1040; break;
                case "video-press": y = 612; w = 1040; break;
                case "video-song": y = 884; w = 1040; break;
                case "video-square": y = 572; w = 820; break;
                case "video-square-news": y = 532; w = 820; break;
                case "video-speech": y = 428; w = 820; break;
                case "video-vertical": y = 1560; w = 820; break;
                case "video-reels-news": y = 1460; w = 820; break;
                case "video-portrait": y = 772; w = 820; break;
                default: y = 884; w = 820; break; // video-intro (square)
            }
        }
        /* Speaker-photo cache (C7): the cached master is NEVER drawn
           directly and never handed out — every render gets its own
           clone made under the lock (GDI+ images are not thread-safe
           for concurrent DrawImage), so eviction disposing a master
           can never dispose an image in use. Keyed by
           path+mtime+length so replacing the file at the same path
           is picked up. Masters are downscaled on load to the size
           the disc actually needs (dia ~104, cap 384 longest side)
           instead of caching full-resolution phone photos. */
        static readonly Dictionary<string, Image> _speakerPhotos =
            new Dictionary<string, Image>();
        static readonly List<string> _speakerPhotoOrder = new List<string>();
        const int SpeakerPhotoMaxDim = 384;
        /* Returns a caller-owned clone, or null. Caller must Dispose. */
        static Image SpeakerPhoto(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string key;
            try {
                var fi = new FileInfo(path);
                if (!fi.Exists) return null;
                key = path + "|" + fi.LastWriteTimeUtc.Ticks + "|" + fi.Length;
            } catch { return null; }
            lock (_speakerPhotos) {
                Image img;
                if (_speakerPhotos.TryGetValue(key, out img))
                    return img == null ? null : new Bitmap(img);
                try {
                    using (var fs = File.OpenRead(path))
                    using (var ms = new MemoryStream()) {
                        fs.CopyTo(ms); ms.Position = 0;
                        using (var raw = Image.FromStream(ms)) {
                            // refuse absurd rasters before allocating a
                            // full copy in this 32-bit process
                            if ((long)raw.Width * raw.Height > 64L * 1000 * 1000)
                                return null;
                            // M-17: read EXIF before the copy drops it
                            int ori = ExifOrientationOf(raw);
                            img = new Bitmap(raw);
                            ApplyOrientationValue(img, ori);
                        }
                    }
                    img = DownscaleCap(img, SpeakerPhotoMaxDim);
                } catch { return null; }
                // cap ~40 masters; evicted masters are disposed, but
                // renders hold clones, so nothing in use is disposed
                while (_speakerPhotos.Count >= 40 && _speakerPhotoOrder.Count > 0) {
                    string oldKey = _speakerPhotoOrder[0];
                    _speakerPhotoOrder.RemoveAt(0);
                    Image oldImg;
                    if (_speakerPhotos.TryGetValue(oldKey, out oldImg)) {
                        _speakerPhotos.Remove(oldKey);
                        if (oldImg != null) oldImg.Dispose();
                    }
                }
                _speakerPhotos[key] = img;
                _speakerPhotoOrder.Add(key);
                return new Bitmap(img);
            }
        }
        /* Downscale so the longest side <= maxDim (aspect kept).
           Takes ownership of src; returns src itself if already small. */
        static Image DownscaleCap(Image src, int maxDim)
        {
            int longest = Math.Max(src.Width, src.Height);
            if (longest <= maxDim) return src;
            float k = (float)maxDim / longest;
            int w = Math.Max(1, (int)Math.Round(src.Width * k));
            int h = Math.Max(1, (int)Math.Round(src.Height * k));
            var small = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = G(small))
                g.DrawImage(src, 0, 0, w, h);
            src.Dispose();
            return small;
        }
        /* One speaker name super: name + পদবি/org, optional photo disc.
           Drawn as its own timed layer — never baked into a panel. */
        static void DrawSpeaker(Graphics g, string type, DesignInput d,
            SpeakerEntry sp)
        {
            if (sp == null || (sp.Name ?? "").Trim().Length == 0) return;
            float x, y, w, h;
            SpeakerBar(type, out x, out y, out w, out h);
            Rect(g, Color.FromArgb(90, 0, 0, 0), x + 6, y + 8, w, h); // soft shadow
            Rect(g, Color.FromArgb(246, 255, 255, 255), x, y, w, h);
            Rect(g, BrightGold, x, y, 8, h);
            Rect(g, BrightPanelTop, x, y + h - 4, w, 4);
            float tx = x + 36;
            // caller-owned clone from the cache (C7) — dispose after draw
            using (var photo = SpeakerPhoto(sp.PhotoPath))
            if (photo != null) {
                float dia = h - 20, cx = x + 8 + 16 + dia / 2, cy = y + h / 2;
                var state = g.Save();
                using (var path = new GraphicsPath()) {
                    path.AddEllipse(cx - dia / 2, cy - dia / 2, dia, dia);
                    g.SetClip(path);
                    float scale = Math.Max(dia / photo.Width, dia / photo.Height);
                    float pw = photo.Width * scale, ph = photo.Height * scale;
                    g.DrawImage(photo, cx - pw / 2, cy - ph / 2, pw, ph);
                }
                g.Restore(state);
                using (var pen = new Pen(Gold, 3))
                    g.DrawEllipse(pen, cx - dia / 2, cy - dia / 2, dia, dia);
                tx = cx + dia / 2 + 24;
            }
            string line2 = (sp.Title ?? "").Trim().Length > 0
                ? sp.Title.Trim() + "  ·  " + d.OrgName : d.OrgName;
            DrawBlockL(g, tx, y + 14, y + h - 8, new List<Txt> {
                new Txt(sp.Name.Trim(), "xbold", 44, Ink, x + w - tx - 28,
                    maxLines: 1, min: 30),
                new Txt(line2, "med", 26, Grey, x + w - tx - 28,
                    gap: 6, maxLines: 1, min: 20),
            }, warn: d);
        }
        static void DrawSpeakersPreview(Graphics g, string type,
            DesignInput d, string kind)
        {
            var speakers = SpeakersOf(d);
            if (kind != null) {
                if (!kind.StartsWith("speaker")) return;
                int idx;
                if (int.TryParse(kind.Substring(7), out idx)
                    && idx >= 0 && idx < speakers.Count)
                    DrawSpeaker(g, type, d, speakers[idx]);
                return;
            }
            bool any = false;
            foreach (var sp in speakers)
                if (sp != null && (sp.Name ?? "").Trim().Length > 0
                    && VideoTiming.VisibleAt(sp.Start, sp.End, d.PreviewTime)) {
                    DrawSpeaker(g, type, d, sp); any = true;
                }
            if (!any && d.PreviewTime < 0 && speakers.Count > 0)
                DrawSpeaker(g, type, d, speakers[0]);
        }

        static void LogoBug(Graphics g, DesignInput d, int w, int dia = 124)
        {
            // v0.9.5: ~11% bug, LEFT by default (LogoPos 1), white
            // disc + saturated gold ring, exact logo as-is
            if (w >= 1600) dia = 132;
            float scale = d.LogoSize == 0 ? 0.82f : d.LogoSize == 2 ? 1.3f : 1f;
            float dd = dia * scale;
            float cx = d.LogoPos == 1 ? 30 + dd / 2 : w - 30 - dd / 2;
            DrawLogo(g, d.Logo, cx, 30 + dd / 2, dd, ring: BrightGold);
        }
        static void Footage(Graphics g, DesignInput d, VideoSpec spec)
        {
            var box = new RectangleF(spec.FootX, spec.FootY, spec.FootW, spec.FootH);
            if (d.Photo != null) PhotoBox(g, d, box, "");
            else FootagePlaceholder(g, box);
        }
        public static Bitmap TickerBitmap(DesignInput d, int height, float fontSize)
        {
            string body = d.Get("ticker", "").Trim();
            if (body.Length == 0) body = d.OrgName;
            string text = body + "   ।   "; // no org/page repetition loop
            using (var tmp = new Bitmap(8, 8))
            using (var g = G(tmp)) {
                var f = Fonts.Get("semi", fontSize);
                float tw = Measure(g, text, f);
                int w = Math.Min(6000, Math.Max(600, (int)tw + 40));
                var bmp = Canvas(w, height, Color.Transparent);
                using (var gg = G(bmp))
                using (var b = new SolidBrush(Color.White))
                    gg.DrawString(text, f, b, 10, height / 2f - fontSize * 0.62f,
                        StringFormat.GenericTypographic);
                return bmp;
            }
        }

        /* Paused/overlay ticker: same tiled strip + offset maths as
           export, clipped to the viewport right of the place block. */
        public static void DrawTickerPreview(Graphics g, DesignInput d,
            int canvasW, int barY, int barH)
        {
            using (var strip = TickerBitmap(d, barH, 36)) {
                double t = d.PreviewTime < 0 ? 0 : d.PreviewTime;
                float off = (float)VideoTiming.TickerOffset(t, strip.Width);
                var state = g.Save();
                g.SetClip(new RectangleF(304, barY, canvasW - 304, barH));
                for (float x = 304 - off; x < canvasW; x += strip.Width)
                    g.DrawImage(strip, x, barY);
                g.Restore(state);
            }
        }
        public static Bitmap VideoFrame(string type, DesignInput d, string kind)
        {
            var spec = VideoDesigns.Spec(type);
            int W = spec.W, H = spec.H;
            var bmp = Canvas(W, H, kind == null ? Green2 : Color.Transparent);
            using (var g = G(bmp)) {
                if (kind == null) Footage(g, d, spec);
                switch (type) {
                    case "video-square": {
                        if (WantBg(type, d, kind, "panel"))
                            BrightPanel(g, 0, 700, W, H - 700);
                        if (WantText(type, d, kind, "paneltext")) {
                            float y = Kicker(g, Margin, 724, d.Get("kicker", "বক্তব্য"), BrightGold, warn: d);
                            string q = (d.Get("quote1", "") + " " + d.Get("quote2", "")).Trim();
                            DrawBlockL(g, Margin, y + 2, H - 96, new List<Txt> {
                                new Txt(q, "xbold", 52, Color.White, 952, maxLines: 3, min: 34),
                            }, warn: d);
                            FooterHair(g, d, W, H, true);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 28, 28, W);
                        break;
                    }
                    case "video-vertical": {
                        if (WantBg(type, d, kind, "header"))
                            BrightPanel(g, 0, 0, W, 360);
                        if (WantText(type, d, kind, "headertext")) {
                            // clear of the left logo bug
                            DrawBlockL(g, 180, 76, 344, new List<Txt> {
                                new Txt(d.Get("headline", "ভিডিওর শিরোনাম এখানে বসবে"),
                                    "xbold", 60, Color.White, 836, maxLines: 2, min: 38),
                                new Txt(d.Get("headline2", ""), "xbold", 60, BrightGold,
                                    836, gap: 2, maxLines: 2, min: 38),
                            }, warn: d);
                        }
                        if (WantBg(type, d, kind, "footer"))
                            BrightPanel(g, 0, 1720, W, H - 1720);
                        if (WantText(type, d, kind, "footertext")) {
                            float y = Kicker(g, Margin, 1748, d.Get("kicker", "বক্তব্য"), BrightGold, warn: d);
                            DrawBlockL(g, Margin, y + 2, H - 96, new List<Txt> {
                                new Txt(d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে”"),
                                    "xbold", 48, Color.White, 952, maxLines: 2, min: 32),
                            }, warn: d);
                            FooterHair(g, d, W, H, true);
                        }
                        break;
                    }
                    case "video-wide": {
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 36, 36, W);
                        if (kind == null && d.PreviewTime < 0) {
                            // static preview identity: programme strap
                            // (the timed title card carries it in export)
                            string prog = d.Get("programme",
                                "কর্মসূচির নাম এখানে বসবে").Trim();
                            if (prog.Length > 0) {
                                BrightPanel(g, 0, H - 384, W, 140);
                                float py = Kicker(g, Margin + 28, H - 364,
                                    "কর্মসূচি", BrightGold, 28, warn: d);
                                TextL(g, Margin + 28, py + 2, prog, "xbold", 54,
                                    Color.White, W - 2 * Margin - 56, 1.2f, 34, 1,
                                    warn: d);
                            }
                        }
                        break;
                    }
                    case "video-wide-news": {
                        if (WantBg(type, d, kind, "panel")) {
                            using (var grad = new LinearGradientBrush(
                                new PointF(0, H - 430), new PointF(0, H - 64),
                                Color.FromArgb(0, 4, 61, 30), Color.FromArgb(240, 4, 61, 30)))
                                g.FillRectangle(grad, 0, H - 430, W, 366);
                            Rect(g, BrightGold, 0, H - 336, W, 5);
                        }
                        if (WantText(type, d, kind, "paneltext")) {
                            float y = Kicker(g, Margin, H - 330, d.Get("kicker", "সংবাদ"), BrightGold, 30, warn: d);
                            DrawBlockL(g, Margin, y + 2, H - 84, new List<Txt> {
                                new Txt(d.Get("headline", "বাঁশখালীতে সড়ক নির্মাণকাজ পরিদর্শন"),
                                    "xbold", 62, Color.White, 1560, maxLines: 2, min: 40),
                                new Txt(d.Get("sub", "করলেন সংসদ সদস্য — বিস্তারিত ভিডিওতে"),
                                    "reg", 34, SubLight, 1560, gap: 10, maxLines: 1, min: 24),
                            }, warn: d);
                        }
                        if (VisibleKind(type, d, kind, "tickerbar")) {
                            Rect(g, Color.FromArgb(8, 8, 8), 0, H - 64, W, 64);
                            Rect(g, BrightPanelTop, 0, H - 64, 300, 64);
                            Rect(g, BrightGold, 300, H - 64, 4, 64);
                            TextL(g, 40, H - 50, d.Get("place", "বাঁশখালী"), "bold", 30,
                                Color.White, 240, 1.2f, 21, 1, warn: d);
                            if (kind == null) DrawTickerPreview(g, d, W, H - 64, 64);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 36, 36, W);
                        break;
                    }
                    case "video-square-news": {
                        if (WantBg(type, d, kind, "panel"))
                            BrightPanel(g, 0, 660, W, H - 660);
                        if (WantText(type, d, kind, "paneltext")) {
                            float y = Kicker(g, Margin, 692, d.Get("kicker", "সংবাদ"), BrightGold, warn: d);
                            DrawBlockL(g, Margin, y + 4, H - 96, new List<Txt> {
                                new Txt(d.Get("h1", "সড়ক নির্মাণকাজ পরিদর্শন"), "xbold",
                                    58, Color.White, 952, maxLines: 2, min: 38),
                                new Txt(d.Get("h2", "করলেন সংসদ সদস্য"), "xbold", 58,
                                    Color.White, 952, gap: 2, maxLines: 2, min: 38),
                            }, warn: d);
                            FooterHair(g, d, W, H, true);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 28, 28, W);
                        break;
                    }
                    case "video-reels-news": {
                        if (WantBg(type, d, kind, "header"))
                            BrightPanel(g, 0, 0, W, 428);
                        if (WantText(type, d, kind, "headertext")) {
                            // clear of the left logo bug
                            float y = Kicker(g, 180, 56, d.Get("kicker", "সংবাদ"), BrightGold, 30, warn: d);
                            DrawBlockL(g, 180, y + 8, 414, new List<Txt> {
                                new Txt(d.Get("h1", "সড়ক নির্মাণকাজ"), "xbold", 68,
                                    Color.White, 836, maxLines: 1, min: 42),
                                new Txt(d.Get("h2", "পরিদর্শন করলেন"), "xbold", 68,
                                    Color.White, 836, gap: 2, maxLines: 1, min: 42),
                                new Txt(d.Get("h3", "সংসদ সদস্য"), "xbold", 68,
                                    Color.White, 836, gap: 2, maxLines: 1, min: 42),
                            }, warn: d);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 28, 456, W);
                        break;
                    }
                    case "video-speech": {
                        if (WantBg(type, d, kind, "panel")) {
                            BrightPanel(g, 0, 556, W, H - 556);
                            using (var pen = new Pen(Color.FromArgb(120, BrightGold), 2))
                                g.DrawRectangle(pen, 28, 584, W - 56, H - 584 - 28);
                        }
                        if (WantText(type, d, kind, "paneltext")) {
                            TextL(g, Margin, 586, "“", "serifblack", 120,
                                Color.FromArgb(90, BrightGold), 200, 1.0f, 100, 1);
                            float y = Kicker(g, Margin, 706, d.Get("kicker", "বক্তব্য"), BrightGold, warn: d);
                            string q = (d.Get("quote1", "") + " " + d.Get("quote2", "")
                                + " " + d.Get("quote3", "")).Trim();
                            DrawBlockL(g, Margin, y + 6, H - 96, new List<Txt> {
                                new Txt(q, "serifblack", 56, Color.White, 912,
                                    maxLines: 4, min: 36),
                            }, warn: d);
                            FooterHair(g, d, W, H, true);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 28, 28, W);
                        break;
                    }
                    case "video-press": {
                        // rebuilt: full-frame footage (no fake backdrop),
                        // broadcast lower strap; ticker optional below it
                        if (WantBg(type, d, kind, "panel")) {
                            using (var grad = new LinearGradientBrush(
                                new PointF(0, H - 420), new PointF(0, H - 86),
                                Color.FromArgb(0, 4, 61, 30), Color.FromArgb(240, 4, 61, 30)))
                                g.FillRectangle(grad, 0, H - 420, W, 334);
                            Rect(g, BrightGold, Margin, H - 318, 8, 150);
                        }
                        if (WantText(type, d, kind, "paneltext")) {
                            float y = Kicker(g, Margin + 28, H - 318,
                                d.Get("kicker", "প্রেস ব্রিফিং"), BrightGold, 28, warn: d);
                            DrawBlockL(g, Margin + 28, y + 2, H - 110, new List<Txt> {
                                new Txt(d.Get("headline", "বক্তব্যের মূল কথা এখানে বসবে"),
                                    "xbold", 58, Color.White, 1640, maxLines: 2, min: 38),
                            }, warn: d);
                        }
                        if (VisibleKind(type, d, kind, "tickerbar")) {
                            Rect(g, Color.FromArgb(8, 8, 8), 0, H - 86, W, 86);
                            Rect(g, BrightPanelTop, 0, H - 86, 300, 86);
                            Rect(g, BrightGold, 300, H - 86, 4, 86);
                            TextL(g, 40, H - 62, "সর্বশেষ", "bold", 32, Color.White,
                                240, 1.2f, 22, 1);
                            if (kind == null) DrawTickerPreview(g, d, W, H - 86, 86);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 36, 36, W);
                        break;
                    }
                    case "video-song": {
                        if (VisibleKind(type, d, kind, "shade")) {
                            // lower gradient only — picture does not
                            // visibly brighten when the title leaves
                            using (var grad = new LinearGradientBrush(
                                new PointF(0, 420), new PointF(0, H),
                                Color.FromArgb(0, 5, 26, 18), Color.FromArgb(215, 5, 26, 18)))
                                g.FillRectangle(grad, 0, 420, W, H - 420);
                        }
                        if (VisibleKind(type, d, kind, "titletext")) {
                            float cx = W / 2f;
                            float y = TextC(g, cx, 448, d.Get("kicker", "ইসলামী সংগীত"),
                                "semi", 34, BrightGold, 1200, 1.2f, 24, 1, warn: d);
                            Rect(g, BrightGold, cx - 50, y + 18, 100, 3);
                            y = TextC(g, cx, y + 44, d.Get("headline", "সংগীতের শিরোনাম"),
                                "serifblack", 104, Color.White, 1700, 1.2f, 58, 2, warn: d);
                            y = TextC(g, cx, y + 6, d.Get("headline2", "এখানে বসবে"),
                                "serifblack", 104, BrightGold, 1700, 1.2f, 58, 2, warn: d);
                            TextC(g, cx, y + 36, d.OrgName, "reg", 38,
                                SubLight, 1600, 1.3f, 26, 1);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 36, 36, W);
                        break;
                    }
                    case "video-intro": {
                        if (kind == null && d.PreviewTime < 0) {
                            // static preview = the intro title card itself
                            // (export layers unchanged)
                            using (var grad = new LinearGradientBrush(
                                new Rectangle(0, 0, W, H),
                                BrightPanelTop, BrightPanelBot,
                                LinearGradientMode.Vertical))
                                g.FillRectangle(grad, 0, 0, W, H);
                            using (var textLayer = VideoCardText(type, d, false))
                                g.DrawImage(textLayer, 0, 0);
                            using (var logoLayer = VideoCardLogo(type, d))
                                g.DrawImage(logoLayer, 0, 0);
                            TextC(g, W / 2f, H - 92,
                                "ইনট্রো কার্ড — ভিডিওর শুরুতে দেখাবে", "semi", 27,
                                SubLight, 900, 1.2f, 20, 1);
                        } else if (VisibleKind(type, d, kind, "chip"))
                            DateChip(g, d, BrightRed, 28, 28, W);
                        break;
                    }
                    case "video-portrait": {
                        if (WantBg(type, d, kind, "panel"))
                            BrightPanel(g, 0, 900, W, H - 900);
                        if (WantText(type, d, kind, "paneltext")) {
                            float y = Kicker(g, Margin, 932, d.Get("kicker", "সংবাদ"), BrightGold, warn: d);
                            DrawBlockL(g, Margin, y + 4, H - 96, new List<Txt> {
                                new Txt(d.Get("headline", "হেডলাইন / বক্তব্যের"), "xbold",
                                    58, Color.White, 952, maxLines: 2, min: 38),
                                new Txt(d.Get("headline2", "মূল কথা এখানে বসবে"), "xbold",
                                    58, Color.White, 952, gap: 2, maxLines: 2, min: 38),
                            }, warn: d);
                            FooterHair(g, d, W, H, true);
                        }
                        if (VisibleKind(type, d, kind, "chip")) DateChip(g, d, BrightRed, 28, 28, W);
                        break;
                    }
                }
                // speaker name supers (own timed layers, above panels)
                DrawSpeakersPreview(g, type, d, kind);
                // logo bug: whole video (vertical keeps its header spot)
                if (VisibleKind(type, d, kind, "logo")
                    && !(type == "video-intro" && kind == null
                        && d.PreviewTime < 0)) {
                    LogoBug(g, d, W); // ~11% Media-Wing bug, left default
                }
                // bright frame border (own whole-video layer)
                if (VisibleKind(type, d, kind, "frame")
                    && !(type == "video-intro" && kind == null
                        && d.PreviewTime < 0))
                    BrightFrameBorder(g, W, H, W >= 1600 ? 10 : 10);
            }
            return bmp;
        }

        /* Title / outro card text layer (logo drawn separately so it can
           build up with flip+shine in FFmpeg). */
        static string CardProgrammeText(DesignInput d)
        {
            foreach (string k in new[] { "programme", "headline", "h1" }) {
                string v = d.Get(k, "").Trim();
                if (v.Length > 0) return v;
            }
            return "কর্মসূচির নাম এখানে বসবে";
        }
        public static Bitmap VideoCardText(string type, DesignInput d, bool outro)
        {
            var spec = VideoDesigns.Spec(type);
            int W = spec.W, H = spec.H;
            var bmp = Canvas(W, H, Color.Transparent);
            using (var g = G(bmp)) {
                using (var pen = new Pen(Color.FromArgb(150, BrightGold), 2))
                    g.DrawRectangle(pen, 40, 40, W - 80, H - 80);
                float cx = W / 2f;
                if (W >= 1600) {
                    if (!outro) {
                        float y = TextC(g, cx, 500, Orgs.MainLine[d.Org], "serifblack", 92,
                            Color.White, 1700, 1.25f, 56, 1);
                        y = TextC(g, cx, y + 10, Orgs.Branch[d.Org], "serifblack", 74,
                            BrightGold, 1700, 1.25f, 48, 1);
                        Rect(g, BrightGold, cx - 60, y + 30, 120, 3);
                        TextC(g, cx, y + 58, CardProgrammeText(d),
                            "semi", 46, SubLight, 1600, 1.3f, 30, 2, warn: d);
                    } else {
                        float y = TextC(g, cx, 518, d.Get("outro", "ধন্যবাদ"), "serifblack", 92,
                            Color.White, 1500, 1.25f, 56, 1, warn: d);
                        y = TextC(g, cx, y + 24, d.OrgName, "semi", 46, BrightGold,
                            1600, 1.3f, 31, 1);
                        TextC(g, cx, y + 14, d.FooterPage, "reg", 38,
                            SubLight, 1500, 1.3f, 26, 1);
                    }
                } else {
                    if (!outro) {
                        float y = TextC(g, cx, 630, Orgs.MainLine[d.Org], "serifblack", 64,
                            Color.White, 980, 1.25f, 42, 1);
                        y = TextC(g, cx, y + 8, Orgs.Branch[d.Org], "serifblack", 56,
                            BrightGold, 980, 1.25f, 38, 1);
                        Rect(g, BrightGold, cx - 50, y + 22, 100, 3);
                        TextC(g, cx, y + 44, CardProgrammeText(d),
                            "semi", 38, SubLight, 940, 1.3f, 26, 2, warn: d);
                    } else {
                        float y = TextC(g, cx, 630, d.Get("outro", "ধন্যবাদ"), "serifblack", 72,
                            Color.White, 940, 1.25f, 44, 1, warn: d);
                        y = TextC(g, cx, y + 20, d.OrgName, "semi", 40, BrightGold,
                            980, 1.3f, 27, 1);
                        TextC(g, cx, y + 12, d.FooterPage, "reg", 34,
                            SubLight, 940, 1.3f, 24, 1);
                    }
                }
            }
            return bmp;
        }
        public static Bitmap VideoCardLogo(string type, DesignInput d)
        {
            var spec = VideoDesigns.Spec(type);
            var bmp = Canvas(spec.W, spec.H, Color.Transparent);
            using (var g = G(bmp)) {
                if (spec.W >= 1600) DrawLogo(g, d.Logo, spec.W / 2f, 300, 280, ring: BrightGold);
                else DrawLogo(g, d.Logo, spec.W / 2f, 400, 320, ring: BrightGold);
            }
            return bmp;
        }

        static VideoLayerBitmap CropLayer(string kind, Bitmap full)
        {
            int w = full.Width, h = full.Height;
            var data = full.LockBits(new Rectangle(0, 0, w, h),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int minX = w, minY = h, maxX = -1, maxY = -1;
            unsafe {
                byte* basePtr = (byte*)data.Scan0;
                for (int y = 0; y < h; y++) {
                    byte* row = basePtr + y * data.Stride;
                    for (int x = 0; x < w; x++) {
                        if (row[x * 4 + 3] > 4) {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
            }
            full.UnlockBits(data);
            if (maxX < 0) { // empty layer: 2x2 transparent
                return new VideoLayerBitmap { Kind = kind,
                    Image = Canvas(2, 2, Color.Transparent), X = 0, Y = 0 };
            }
            int cw = maxX - minX + 1, ch = maxY - minY + 1;
            if (cw % 2 == 1) cw = Math.Min(w - minX, cw + 1);
            if (ch % 2 == 1) ch = Math.Min(h - minY, ch + 1);
            var cropped = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            using (var g = G(cropped))
                g.DrawImage(full, new Rectangle(0, 0, cw, ch),
                    new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
            return new VideoLayerBitmap { Kind = kind, Image = cropped, X = minX, Y = minY };
        }

        public static List<VideoLayerBitmap> VideoLayers(string type, DesignInput d)
        {
            if (d != null) d.TruncationWarning = "";
            var spec = VideoDesigns.Spec(type);
            var opt = OptOf(d);
            double quoteSec = VideoTiming.QuoteDuration(QuoteTextOf(type, d));
            var result = new List<VideoLayerBitmap>();
            foreach (string kind in spec.Layers) {
                // ticker OFF by default: no ticker layers unless enabled
                if ((kind == "ticker" || kind == "tickerbar") && !opt.TickerOn)
                    continue;
                double st, en;
                VideoTiming.WindowFor(type, kind, opt, quoteSec, out st, out en);
                if (kind == "ticker") {
                    int stripH = type == "video-press" ? 86 : 64;
                    var tb = TickerBitmap(d, stripH, 36);
                    result.Add(new VideoLayerBitmap { Kind = kind, Image = tb,
                        X = 304, Y = spec.H - stripH, Start = st, End = en });
                    continue;
                }
                using (var full = VideoFrame(type, d, kind)) {
                    var cropped = CropLayer(kind, full);
                    cropped.Start = st; cropped.End = en;
                    result.Add(cropped);
                }
            }
            // one timed layer per named speaker, in list order
            var speakers = SpeakersOf(d);
            for (int i = 0; i < speakers.Count; i++) {
                var sp = speakers[i];
                if (sp == null || (sp.Name ?? "").Trim().Length == 0) continue;
                string kind = "speaker" + i;
                using (var full = VideoFrame(type, d, kind)) {
                    var cropped = CropLayer(kind, full);
                    cropped.Start = sp.Start; cropped.End = sp.End;
                    result.Add(cropped);
                }
            }
            if (opt.EffectiveIntro(spec)) {
                using (var t = VideoCardText(type, d, false))
                    result.Add(CropLayer("title", t));
                using (var tl = VideoCardLogo(type, d))
                    result.Add(CropLayer("titlelogo", tl));
            }
            if (opt.EffectiveOutro(spec)) {
                using (var o = VideoCardText(type, d, true))
                    result.Add(CropLayer("outro", o));
                using (var ol = VideoCardLogo(type, d))
                    result.Add(CropLayer("outrologo", ol));
            }
            return result;
        }

        public static void SaveImage(Bitmap bmp, string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg") {
                var codec = GetEncoder(ImageFormat.Jpeg);
                using (var ep = new EncoderParameters(1)) {
                    ep.Param[0] = new EncoderParameter(Encoder.Quality, 92L);
                    bmp.Save(path, codec, ep);
                }
            } else if (ext == ".png") bmp.Save(path, ImageFormat.Png);
            else throw new InvalidOperationException(
                "ছবি শুধু PNG বা JPG হিসেবে সেভ করা যাবে — ফাইলের নামের শেষে .png বা .jpg দিন।");
        }
        static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            foreach (var c in ImageCodecInfo.GetImageEncoders())
                if (c.FormatID == format.Guid) return c;
            throw new InvalidOperationException(
                "ছবি সংরক্ষণের এনকোডার পাওয়া যায়নি — এই কম্পিউটারে JPEG সেভ করা যাচ্ছে না।");
        }

        /* Minimal PDF with one full-page JPEG image (A4). Image is
           downscaled to ~150 dpi (1240x1754) at JPEG q85 (M-38). */
        public static void SavePdfA4(Bitmap bmp, string path)
        {
            Bitmap scaled = null;
            try {
                Bitmap src = bmp;
                if (bmp.Width > 1240 || bmp.Height > 1754) {
                    float k = Math.Min(1240f / bmp.Width, 1754f / bmp.Height);
                    int sw = Math.Max(1, (int)Math.Round(bmp.Width * k));
                    int sh = Math.Max(1, (int)Math.Round(bmp.Height * k));
                    scaled = new Bitmap(sw, sh, PixelFormat.Format24bppRgb);
                    using (var g = G(scaled)) {
                        g.Clear(Color.White);
                        g.DrawImage(bmp, 0, 0, sw, sh);
                    }
                    src = scaled;
                }
                byte[] jpg;
                using (var ms = new MemoryStream()) {
                    var codec = GetEncoder(ImageFormat.Jpeg);
                    using (var ep = new EncoderParameters(1)) {
                        ep.Param[0] = new EncoderParameter(Encoder.Quality, 85L);
                        src.Save(ms, codec, ep);
                    }
                    jpg = ms.ToArray();
                }
                // /Title as UTF-16BE hex string (Bengali-safe)
                string title = "বাঁশখালী জামায়াতে ইসলামী — বিজ্ঞপ্তি";
                var tb = System.Text.Encoding.BigEndianUnicode.GetBytes(title);
                var hex = new System.Text.StringBuilder("<FEFF");
                foreach (byte b in tb) hex.Append(b.ToString("X2"));
                hex.Append(">");
                using (var fs = File.Create(path)) {
                    var offsets = new long[7];
                    void W(string t) { var b = System.Text.Encoding.ASCII.GetBytes(t); fs.Write(b, 0, b.Length); }
                    W("%PDF-1.4\n");
                    offsets[1] = fs.Position; W("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                    offsets[2] = fs.Position; W("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
                    offsets[3] = fs.Position;
                    W("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595.28 841.89] " +
                      "/Resources << /XObject << /Im1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
                    offsets[4] = fs.Position;
                    W("4 0 obj\n<< /Type /XObject /Subtype /Image /Width " + src.Width +
                      " /Height " + src.Height + " /ColorSpace /DeviceRGB /BitsPerComponent 8 " +
                      "/Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n");
                    fs.Write(jpg, 0, jpg.Length);
                    W("\nendstream\nendobj\n");
                    string content = "q 595.28 0 0 841.89 0 0 cm /Im1 Do Q";
                    offsets[5] = fs.Position;
                    W("5 0 obj\n<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream\nendobj\n");
                    offsets[6] = fs.Position;
                    W("6 0 obj\n<< /Title " + hex + " /Creator (Banshkhali Jamaat Media Studio) >>\nendobj\n");
                    long xref = fs.Position;
                    W("xref\n0 7\n0000000000 65535 f \n");
                    for (int n = 1; n <= 6; n++) W(offsets[n].ToString("0000000000") + " 00000 n \n");
                    W("trailer\n<< /Size 7 /Root 1 0 R /Info 6 0 R >>\nstartxref\n" + xref + "\n%%EOF");
                }
            } finally {
                if (scaled != null) scaled.Dispose();
            }
        }
    }
}
