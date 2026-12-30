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
    /* Design renderer — Media Wing square system (v0.2.0), matching the approved
       square samples; landscape only thumbnail + title card. All text drawn as whole lines for Bengali shaping. */

    public class DesignInput
    {
        public int Org = 0;
        public string PageName = "";
        public Dictionary<string, string> F = new Dictionary<string, string>();
        public Image Photo;                 // may be null -> placeholder
        public double Zoom = 1.0, OffX = 0, OffY = 0;
        public Image Logo;                  // exact logo, aspect preserved
        public int LogoPos = 0, LogoSize = 1; // video bug position/size options
        public string Get(string k, string fallback)
        { string v; return F.TryGetValue(k, out v) && v.Trim().Length > 0 ? v : fallback; }
        public string OrgName { get { return Orgs.Names[Org]; } }
        public string FooterPage
        { get { return PageName != null && PageName.Trim().Length > 0 ? PageName : "ফেসবুক পেজের নাম এখানে বসবে"; } }
    }

    public static class Fonts
    {
        static PrivateFontCollection _pfc;
        static readonly List<byte[]> _keep = new List<byte[]>();
        static readonly Dictionary<string, FontFamily> _fam = new Dictionary<string, FontFamily>();
        static readonly Dictionary<string, Font> _cache = new Dictionary<string, Font>();

        static void Ensure()
        {
            if (_pfc != null) return;
            _pfc = new PrivateFontCollection();
            var asm = Assembly.GetExecutingAssembly();
            foreach (string name in asm.GetManifestResourceNames()) {
                if (!name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)) continue;
                using (var s = asm.GetManifestResourceStream(name)) {
                    if (s == null) continue;
                    var bytes = new byte[s.Length];
                    s.Read(bytes, 0, bytes.Length);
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
            try { font = new Font(fam, size, style, GraphicsUnit.Pixel); }
            catch { font = new Font(fam, size, FontStyle.Regular, GraphicsUnit.Pixel); }
            _cache[key] = font;
            return font;
        }
    }

    public static class Renderer
    {
        public static readonly Color Green = Color.FromArgb(11, 75, 41);
        public static readonly Color Green2 = Color.FromArgb(8, 58, 32);
        public static readonly Color Footer = Color.FromArgb(14, 122, 61);
        public static readonly Color Red = Color.FromArgb(200, 16, 46);
        public static readonly Color Gold = Color.FromArgb(201, 168, 76);
        public static readonly Color Yellow = Color.FromArgb(255, 212, 0);
        public static readonly Color Ink = Color.FromArgb(18, 18, 18);
        public static readonly Color Grey = Color.FromArgb(90, 90, 90);
        public static readonly Color Cream = Color.FromArgb(248, 246, 240);

        static Graphics G(Bitmap bmp)
        {
            var g = Graphics.FromImage(bmp);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            return g;
        }
        static Bitmap Canvas(int w, int h, Color bg)
        {
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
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
            if (lines.Count > maxLines) {
                var kept = lines.GetRange(0, maxLines);
                string rest = string.Join(" ", lines.GetRange(maxLines - 1,
                    lines.Count - (maxLines - 1)).ToArray());
                kept[maxLines - 1] = TextFit.Ellipsize(rest,
                    t => Measure(g, t, f), maxW);
                lines = kept;
            }
            for (int i = 0; i < lines.Count; i++)
                if (Measure(g, lines[i], f) > maxW)
                    lines[i] = TextFit.Ellipsize(lines[i], t => Measure(g, t, f), maxW);
            return new FitResult { Size = size, Lines = lines, Height = lines.Count * size * lh };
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
            float minSize = 0, int maxLines = 2)
        {
            if (minSize <= 0) minSize = Math.Max(18, size * 0.55f);
            var fit = ComputeFit(g, text, weight, size, minSize, maxW, maxLines, lh);
            return DrawFitC(g, cx, y, weight, color, fit, lh);
        }
        static float TextL(Graphics g, float x, float y, string text, string weight,
            float size, Color color, float maxW, float lh = 1.5f,
            float minSize = 0, int maxLines = 40)
        {
            if (minSize <= 0) minSize = Math.Max(18, size * 0.7f);
            var fit = ComputeFit(g, text, weight, size, minSize, maxW, maxLines, lh);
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
        static void DrawBlock(Graphics g, float cx, float top, float bottom, List<Txt> items)
        {
            var active = new List<Txt>();
            foreach (var it in items)
                if (!string.IsNullOrEmpty(it.Text) && it.Text.Trim().Length > 0) active.Add(it);
            if (active.Count == 0) return;
            float avail = bottom - top;
            List<FitResult> fits = null; float total = 0;
            for (int guard = 0; guard < 60; guard++) {
                fits = new List<FitResult>(); total = 0;
                foreach (var it in active) {
                    var fit = ComputeFit(g, it.Text, it.Weight, it.Size, Math.Min(it.Min, it.Size),
                        it.MaxW, it.MaxLines, it.Lh);
                    fits.Add(fit); total += it.Gap + fit.Height;
                }
                if (total <= avail) break;
                bool shrunk = false;
                foreach (var it in active)
                    if (it.Size > it.Min + 1) { it.Size = Math.Max(it.Min, it.Size - 3); shrunk = true; }
                if (!shrunk) {
                    // emergency phase (text beyond field limits): shrink
                    // below normal minimums rather than touch the footer
                    foreach (var it in active)
                        if (it.Size > 20) { it.Size = Math.Max(20, it.Size - 3); shrunk = true; }
                    if (!shrunk) break;
                }
            }
            float y = top + Math.Max(0, (avail - total) / 2);
            for (int i = 0; i < active.Count; i++) {
                y += active[i].Gap;
                y = DrawFitC(g, cx, y, active[i].Weight, active[i].Color, fits[i], active[i].Lh);
            }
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

        public static void DrawLogo(Graphics g, Image logo, float cx, float cy, float diameter,
            bool whiteDisc = true, Color? ring = null)
        {
            if (whiteDisc) {
                using (var b = new SolidBrush(Color.White))
                    g.FillEllipse(b, cx - diameter / 2, cy - diameter / 2, diameter, diameter);
            }
            if (ring.HasValue) {
                using (var p = new Pen(ring.Value, 6))
                    g.DrawEllipse(p, cx - diameter / 2 - 4, cy - diameter / 2 - 4, diameter + 8, diameter + 8);
            }
            if (logo == null) return;
            float scale = Math.Min(diameter / logo.Width, diameter / logo.Height);
            float w = logo.Width * scale, h = logo.Height * scale;
            g.DrawImage(logo, cx - w / 2, cy - h / 2, w, h);
        }

        /* Photo into box with cover-crop + user zoom/offset; placeholder if none. */
        static void PhotoBox(Graphics g, DesignInput d, RectangleF box, string label,
            bool bw = false, bool circle = false)
        {
            var state = g.Save();
            using (var path = new GraphicsPath()) {
                if (circle) path.AddEllipse(box); else path.AddRectangle(box);
                g.SetClip(path);
                if (d.Photo != null) {
                    float scale = Math.Max(box.Width / d.Photo.Width, box.Height / d.Photo.Height)
                                  * (float)Math.Max(1.0, d.Zoom);
                    float w = d.Photo.Width * scale, h = d.Photo.Height * scale;
                    float maxOffX = (w - box.Width) / 2, maxOffY = (h - box.Height) / 2;
                    float x = box.X + (box.Width - w) / 2 + (float)d.OffX * maxOffX;
                    float y = box.Y + (box.Height - h) / 2 + (float)d.OffY * maxOffY;
                    if (bw) {
                        var cm = new ColorMatrix(new[] {
                            new[] { .3f, .3f, .3f, 0, 0 }, new[] { .59f, .59f, .59f, 0, 0 },
                            new[] { .11f, .11f, .11f, 0, 0 }, new[] { 0f, 0, 0, 1, 0 },
                            new[] { 0f, 0, 0, 0, 1 } });
                        using (var ia = new ImageAttributes()) {
                            ia.SetColorMatrix(cm);
                            g.DrawImage(d.Photo,
                                new Rectangle((int)x, (int)y, (int)w, (int)h),
                                0, 0, d.Photo.Width, d.Photo.Height, GraphicsUnit.Pixel, ia);
                        }
                    } else g.DrawImage(d.Photo, x, y, w, h);
                } else {
                    using (var grad = new LinearGradientBrush(
                        new PointF(box.X, box.Y), new PointF(box.X, box.Bottom),
                        bw ? Color.FromArgb(210, 210, 210) : Color.FromArgb(198, 220, 205),
                        bw ? Color.FromArgb(140, 140, 140) : Color.FromArgb(120, 165, 138)))
                        g.FillRectangle(grad, box);
                    // professional placeholder: camera icon + instruction
                    var ink2 = bw ? Color.FromArgb(70, 70, 70) : Color.FromArgb(28, 84, 54);
                    float cx = box.X + box.Width / 2, cy = box.Y + box.Height * 0.42f;
                    float cw2 = Math.Min(box.Width, box.Height) * 0.30f;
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
                    float fs = Math.Max(20, Math.Min(box.Width, box.Height) * 0.070f);
                    TextC(g, cx, cy + ch2 / 2 + 18, "ছবি বেছে নিন", "bold", fs, ink2,
                        box.Width - 60, 1.2f, fs * 0.7f, 1);
                    float fs2 = Math.Max(16, fs * 0.72f);
                    TextC(g, cx, cy + ch2 / 2 + 18 + fs * 1.25f, label, "semi", fs2,
                        Color.FromArgb(190, ink2), box.Width - 60, 1.2f, fs2 * 0.7f, 1);
                }
            }
            g.Restore(state);
        }

        static void FooterStrip(Graphics g, DesignInput d, int w, int h, float height = 56)
        {
            Rect(g, Footer, 0, h - height, w, height);
            Rect(g, Gold, 0, h - height, w, 3);
            float cy = h - height / 2f;
            DrawLogo(g, d.Logo, 16 + (height - 14) / 2f, cy, height - 14);
            float size = height * 0.50f;
            string org = d.OrgName, page = d.FooterPage;
            while (size > 17) {
                float need = height + 14 + Measure(g, org, Fonts.Get("bold", size))
                    + 44 + Measure(g, page, Fonts.Get("semi", size)) + 30;
                if (need <= w) break;
                size -= 2;
            }
            var fo = Fonts.Get("bold", size);
            using (var b = new SolidBrush(Color.White))
                g.DrawString(org, fo, b, height + 14, cy - size * 0.62f,
                    StringFormat.GenericTypographic);
            var fp = Fonts.Get("semi", size);
            string pageFit = TextFit.Ellipsize(page, t => Measure(g, t, fp),
                Math.Max(80, w - (height + 14 + Measure(g, org, fo) + 74)));
            float pw = Measure(g, pageFit, fp);
            FbIcon(g, w - 26 - pw - 24, cy, size * 0.52f, Color.White, Footer);
            using (var b = new SolidBrush(Color.White))
                g.DrawString(pageFit, fp, b, w - 26 - pw, cy - size * 0.62f,
                    StringFormat.GenericTypographic);
        }

        public static readonly Color MW = Color.FromArgb(4, 30, 17);
        public static readonly Color MW2 = Color.FromArgb(7, 46, 26);
        const int S = 1080;

        /* Auto-fit chip: shrinks, wraps to 2 lines, never passes maxRight
           (logo-safe) or leaves the canvas. Optional pin icon. */
        static void Chip(Graphics g, string text, Color fill, float x = 28, float y = 84,
            float size = 34, float maxRight = 900, bool pin = false)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return;
            float pinW = pin ? size * 0.95f : 0;
            float maxTextW = maxRight - x - 48 - pinW;
            var fit = ComputeFit(g, text, "bold", size, 23, maxTextW, 2, 1.22f);
            float textW = 0;
            foreach (string l in fit.Lines)
                textW = Math.Max(textW, Measure(g, l, Fonts.Get("bold", fit.Size)));
            float chipW = textW + 48 + pinW;
            float chipH = fit.Height + 30;
            using (var p = Rounded(new RectangleF(x, y, chipW, chipH), 16))
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            if (pin) PinIcon(g, x + 30, y + chipH / 2 - 6, fit.Size * 0.34f, Color.White);
            var f = Fonts.Get("bold", fit.Size);
            float ty = y + 13;
            using (var b = new SolidBrush(Color.White))
                foreach (string line in fit.Lines) {
                    g.DrawString(line, f, b, x + 24 + pinW, ty, StringFormat.GenericTypographic);
                    ty += fit.Size * 1.22f;
                }
        }
        /* Date + place chip: Bengali date from picker, place with pin.
           Falls back to legacy free-text chip from old projects. */
        static void DateChip(Graphics g, DesignInput d, Color fill, float x = 28, float y = 84)
        {
            string date = BengaliDate.Display(d.Get("date", ""));
            string place = d.Get("place", "").Trim();
            if (date.Length == 0 && place.Length == 0) {
                string legacy = d.Get("chip", "").Trim();
                if (legacy.Length > 0) Chip(g, legacy, fill, x, y, 34, 900, pin: true);
                return;
            }
            string text = date.Length > 0 && place.Length > 0
                ? date + "   ।   " + place : (date + place);
            Chip(g, text, fill, x, y, 34, 900, pin: place.Length > 0);
        }
        static void Bug(Graphics g, DesignInput d, float cx = S - 94, float cy = 94, float dia = 142)
        { DrawLogo(g, d.Logo, cx, cy, dia, ring: Color.White); }
        static void PanelFooter(Graphics g, DesignInput d, int w, int h, bool dark = true)
        {
            var lineC = dark ? Color.FromArgb(160, 255, 255, 255) : Green;
            using (var p = new Pen(lineC, 2)) {
                g.DrawLine(p, w / 2f - 330, h - 86, w / 2f - 16, h - 86);
                g.DrawLine(p, w / 2f + 16, h - 86, w / 2f + 330, h - 86);
            }
            using (var b = new SolidBrush(Gold))
                g.FillPolygon(b, new[] { new PointF(w / 2f, h - 95), new PointF(w / 2f + 9, h - 86),
                    new PointF(w / 2f, h - 77), new PointF(w / 2f - 9, h - 86) });
            string org = d.OrgName, page = d.FooterPage;
            float size = 29;
            while (size > 19) {
                float need = Measure(g, org, Fonts.Get("semi", size)) + 30
                    + size * 1.1f + Measure(g, page, Fonts.Get("semi", size));
                if (need <= w - 70) break;
                size -= 2;
            }
            var f = Fonts.Get("semi", size);
            string pageFit = TextFit.Ellipsize(page, t => Measure(g, t, f),
                Math.Max(90, w - 70 - Measure(g, org, f) - 30 - size * 1.1f));
            float total = Measure(g, org, f) + 30 + size * 1.1f + Measure(g, pageFit, f);
            float x = w / 2f - total / 2;
            var col = dark ? Color.FromArgb(205, 228, 215) : Green;
            using (var b = new SolidBrush(col)) {
                g.DrawString(org, f, b, x, h - 68, StringFormat.GenericTypographic);
                x += Measure(g, org, f) + 15;
                g.DrawString("।", f, b, x, h - 68, StringFormat.GenericTypographic);
                x += 15 + size * 0.55f;
            }
            FbIcon(g, x, h - 68 + size * 0.55f, size * 0.52f,
                dark ? Color.White : Green, dark ? MW : Color.White);
            using (var b = new SolidBrush(col))
                g.DrawString(pageFit, f, b, x + size * 0.72f, h - 68,
                    StringFormat.GenericTypographic);
        }
        static string TitleLine(DesignInput d)
        { return d.Get("title", "আমীর") + ", " + d.OrgName; }

        // ---- 7 square cards (approved samples, Media Wing system) ----
        public static Bitmap ProgrammeCard(DesignInput d)
        {
            var bmp = Canvas(S, S, MW);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 590), "কর্মসূচির ছবি এখানে বসবে");
                DateChip(g, d, Red);
                Bug(g, d);
                Rect(g, MW, 0, 590, S, S - 590); Rect(g, Gold, 0, 590, S, 6);
                string when = "";
                string time = d.Get("time", d.Get("datetime", "")).Trim();
                string place = d.Get("place", "").Trim();
                if (time.Length > 0) when = "সময়: " + time;
                if (place.Length > 0) when += (when.Length > 0 ? "   ।   " : "") + "স্থান: " + place;
                DrawBlock(g, S / 2f, 612, S - 104, new List<Txt> {
                    new Txt(d.Get("title1", "কর্মসূচির শিরোনাম"), "xbold", 62, Color.White, 980, maxLines: 2),
                    new Txt(d.Get("title2", "এখানে বসবে"), "black", 78, Yellow, 980, gap: 4, maxLines: 2),
                    new Txt(when, "bold", 36, Color.FromArgb(220, 238, 228), 1000, gap: 22, maxLines: 2, min: 25),
                });
                PanelFooter(g, d, S, S);
            }
            return bmp;
        }

        public static Bitmap QuoteCard(DesignInput d)
        {
            var bmp = Canvas(S, S, MW);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 648), "ছবি এখানে বসবে");
                DateChip(g, d, Red);
                Bug(g, d);
                Rect(g, MW, 0, 648, S, S - 648); Rect(g, Gold, 0, 648, S, 6);
                DrawBlock(g, S / 2f, 666, S - 104, new List<Txt> {
                    new Txt(d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে,"), "xbold", 52, Color.White, 980, maxLines: 2, min: 34),
                    new Txt(d.Get("quote2", "দ্বিতীয় লাইন এখানে বসবে”"), "xbold", 52, Color.White, 980, gap: 2, maxLines: 2, min: 34),
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 50, Gold, 980, gap: 20, maxLines: 1, min: 32),
                    new Txt(TitleLine(d), "semi", 33, Color.White, 1010, gap: 4, maxLines: 2, min: 24),
                });
                PanelFooter(g, d, S, S);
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
            var bmp = Canvas(S, S, Color.White);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 520), "ছবি এখানে বসবে (সাদা-কালো)", bw: true);
                Rect(g, Ink, 0, 0, S, 12);
                Ribbon(g, S - 150, 22);
                float y = TextC(g, S / 2f, 540, "শোক বার্তা", "black", 88, Ink, 980, 1.28f, 60, 1);
                GoldRule(g, S / 2f, y + 16, Ink);
                DrawBlock(g, S / 2f, y + 40, S - 76, new List<Txt> {
                    new Txt(d.Get("deceased", "নাম এখানে বসবে") + "-এর ইন্তেকালে গভীর শোক প্রকাশ",
                        "xbold", 44, Ink, 1000, maxLines: 2, min: 30),
                    new Txt(d.Get("dua", "আল্লাহ তায়ালা মরহুমকে জান্নাতুল ফেরদাউস নসিব করুন। আমীন।"),
                        "med", 34, Grey, 1000, gap: 16, maxLines: 3, min: 25),
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 44, Green, 980,
                        gap: 24, maxLines: 1, min: 30),
                    new Txt(d.Get("title", "আমীর") + ", " + Orgs.Branch[d.Org],
                        "semi", 32, Ink, 980, gap: 4, maxLines: 2, min: 23),
                });
                FooterStrip(g, d, S, S, 56);
            }
            return bmp;
        }

        public static Bitmap CongratulationsCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Green);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 560), "ছবি এখানে বসবে");
                Bug(g, d);
                Rect(g, Green, 0, 560, S, S - 560); Rect(g, Gold, 0, 560, S, 6);
                DrawBlock(g, S / 2f, 582, S - 104, new List<Txt> {
                    new Txt(d.Get("headline", "অভিনন্দন"), "black", 104, Yellow, 980, maxLines: 1, min: 48),
                    new Txt(d.Get("sub", "নতুন দায়িত্ব পাওয়ায় আন্তরিক শুভেচ্ছা"),
                        "xbold", 44, Color.White, 1000, gap: 10, maxLines: 2, min: 29),
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 54, Color.White, 980,
                        gap: 26, maxLines: 1, min: 34),
                    new Txt(d.Get("title", "পদবি এখানে বসবে"), "semi", 36,
                        Color.FromArgb(220, 238, 228), 980, gap: 6, maxLines: 2, min: 25),
                });
                PanelFooter(g, d, S, S);
            }
            return bmp;
        }

        public static Bitmap GreetingsCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Color.FromArgb(10, 52, 34));
            using (var g = G(bmp)) {
                using (var grad = new LinearGradientBrush(new Rectangle(0, 0, S, S),
                    Color.FromArgb(10, 52, 34), Color.FromArgb(3, 24, 14), LinearGradientMode.Vertical))
                    g.FillRectangle(grad, 0, 0, S, S);
                var rnd = new Random(11);
                using (var b = new SolidBrush(Color.FromArgb(160, 255, 232, 170)))
                    for (int i = 0; i < 130; i++) {
                        int r = rnd.Next(2, 5);
                        g.FillEllipse(b, rnd.Next(20, S - 20), rnd.Next(16, 520), r, r);
                    }
                using (var b = new SolidBrush(Color.FromArgb(255, 216, 110)))
                    g.FillEllipse(b, S - 240, 64, 110, 110);
                using (var b = new SolidBrush(Color.FromArgb(9, 50, 33)))
                    g.FillEllipse(b, S - 208, 48, 110, 110);
                foreach (int lx in new[] { 120, 250, 830 }) {
                    using (var p = new Pen(Color.FromArgb(220, 201, 168, 76), 3))
                        g.DrawLine(p, lx, 0, lx, 96);
                    using (var b = new SolidBrush(Color.FromArgb(235, 255, 196, 80)))
                        g.FillPolygon(b, new[] { new PointF(lx - 26, 96), new PointF(lx + 26, 96),
                            new PointF(lx + 16, 150), new PointF(lx - 16, 150) });
                    Rect(g, Gold, lx - 16, 150, 32, 12);
                    using (var b = new SolidBrush(Color.FromArgb(255, 240, 190)))
                        g.FillEllipse(b, lx - 9, 108, 18, 32);
                }
                using (var p = new Pen(Gold, 5))
                using (var path = Rounded(new RectangleF(34, 34, S - 68, S - 68), 36))
                    g.DrawPath(p, path);
                using (var p = new Pen(Color.FromArgb(140, 201, 168, 76), 2))
                using (var path = Rounded(new RectangleF(52, 52, S - 104, S - 104), 28))
                    g.DrawPath(p, path);
                var sil = Color.FromArgb(2, 18, 10);
                float baseY = S - 34;
                Rect(g, sil, 34, baseY - 96, S - 68, 96);
                foreach (var m in new[] { new[] { 400, 300, 120 }, new[] { 730, 210, 88 }, new[] { 120, 190, 80 } }) {
                    Rect(g, sil, m[0], baseY - 96 - m[2] / 2f, m[1], m[2] / 2f);
                    using (var b = new SolidBrush(sil))
                        g.FillPie(b, m[0], baseY - 96 - m[2], m[1], m[2], 180, 180);
                    using (var p = new Pen(Color.FromArgb(255, 205, 90), 5))
                        g.DrawLine(p, m[0] + m[1] / 2f, baseY - 96 - m[2], m[0] + m[1] / 2f, baseY - 96 - m[2] - 26);
                    using (var b = new SolidBrush(Color.FromArgb(255, 205, 90)))
                        g.FillEllipse(b, m[0] + m[1] / 2f - 8, baseY - 96 - m[2] - 44, 16, 18);
                }
                foreach (int mx in new[] { 356, 1006 }) {
                    Rect(g, sil, mx - 15, baseY - 400, 30, 304);
                    using (var b = new SolidBrush(sil))
                        g.FillPolygon(b, new[] { new PointF(mx - 28, baseY - 400),
                            new PointF(mx + 28, baseY - 400), new PointF(mx, baseY - 486) });
                    Rect(g, sil, mx - 24, baseY - 330, 48, 18);
                }
                using (var b = new SolidBrush(Color.FromArgb(165, 255, 205, 90)))
                    for (int wx = 140; wx < 1000; wx += 86) {
                        g.FillPie(b, wx, baseY - 84, 32, 48, 180, 180);
                        g.FillRectangle(b, wx, baseY - 60, 32, 40);
                    }
                PhotoBox(g, d, new RectangleF(96, 560, 340, 340), "ছবি এখানে বসবে", circle: true);
                using (var p = new Pen(Gold, 7)) g.DrawEllipse(p, 96, 560, 340, 340);
                float y = 240;
                y = TextC(g, S / 2f, y, d.Get("occasion", "পবিত্র ঈদুল ফিতর উপলক্ষে"), "semi", 44,
                    Color.FromArgb(255, 232, 180), 900, 1.28f, 30, 2);
                y = TextC(g, S / 2f, y + 14, d.Get("headline", "ঈদ মোবারক"), "serifblack", 150,
                    Color.FromArgb(255, 205, 90), 960, 1.28f, 70, 1);
                GoldRule(g, S / 2f, Math.Min(y + 24, 548), Gold);
                // name panel: fixed box right of portrait, auto-fit inside
                using (var path = Rounded(new RectangleF(470, 612, 552, 268), 20))
                using (var b = new SolidBrush(Color.FromArgb(120, 2, 18, 10))) g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(150, 201, 168, 76), 2))
                using (var path = Rounded(new RectangleF(470, 612, 552, 268), 20)) g.DrawPath(pen, path);
                DrawBlock(g, 746, 630, 862, new List<Txt> {
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 50, Color.White, 510,
                        maxLines: 2, min: 30),
                    new Txt(d.Get("title", "আমীর") + ", " + Orgs.MainLine[d.Org],
                        "semi", 33, Color.FromArgb(255, 232, 180), 520, gap: 10, maxLines: 2, min: 23),
                    new Txt(Orgs.Branch[d.Org], "semi", 33,
                        Color.FromArgb(255, 232, 180), 520, gap: 2, maxLines: 1, min: 23),
                });
            }
            return bmp;
        }

        static void HeaderBand(Graphics g, DesignInput d, Color band)
        {
            Rect(g, band, 0, 0, S, 250); Rect(g, Gold, 0, 250, S, 6);
            DrawLogo(g, d.Logo, 148, 125, 194);
            DrawBlock(g, 640, 34, 232, new List<Txt> {
                new Txt(Orgs.MainLine[d.Org], "black", 57, Color.White, 790, maxLines: 1, min: 34),
                new Txt(Orgs.Branch[d.Org], "black", 53, Yellow, 790, gap: 10, maxLines: 1, min: 32),
            });
        }

        public static Bitmap InvitationPoster(DesignInput d)
        {
            var bmp = Canvas(S, S, Color.White);
            using (var g = G(bmp)) {
                HeaderBand(g, d, Green);
                float y = TextC(g, S / 2f, 282, d.Get("headline", "আমন্ত্রণ"), "black", 88, Red,
                    980, 1.28f, 52, 1);
                y = TextC(g, S / 2f, y + 4, d.Get("programme", "কর্মসূচির নাম এখানে বসবে"),
                    "xbold", 56, Ink, 1000, 1.28f, 36, 2);
                GoldRule(g, S / 2f, y + 20, Gold);
                y += 52;
                string dateText = BengaliDate.Display(d.Get("date", ""));
                string timeText = d.Get("time", d.Get("datetime", "")).Trim();
                string when = dateText.Length > 0 && timeText.Length > 0
                    ? dateText + ", " + timeText : dateText + timeText;
                var rows = new[] {
                    new[] { "প্রধান অতিথি", d.Get("chief", "নাম এখানে বসবে"), "person" },
                    new[] { "সভাপতি", d.Get("chair", "নাম এখানে বসবে"), "person" },
                    new[] { "তারিখ ও সময়", when.Length > 0 ? when : "তারিখ, সময় এখানে বসবে", "cal" },
                    new[] { "স্থান", d.Get("place", "স্থানের নাম এখানে বসবে"), "pin" } };
                // budget all rows + note above footer; shrink rows if needed
                var rowFits = new List<FitResult>();
                float rowsNeed = 0;
                foreach (var row in rows) {
                    var rf = ComputeFit(g, row[1], "semi", 38, 27, 590, 2, 1.25f);
                    rowFits.Add(rf);
                    rowsNeed += Math.Max(66, rf.Height + 26) + 20;
                }
                float rowsAvail = (S - 170) - y;
                float rowScale = rowsNeed > rowsAvail ? rowsAvail / rowsNeed : 1f;
                int rowIdx = 0;
                foreach (var row in rows) {
                    var fit = rowFits[rowIdx++];
                    if (rowScale < 1f)
                        fit = ComputeFit(g, row[1], "semi", 38 * rowScale, 24, 590, 2, 1.25f);
                    float rowH = Math.Max(54, (Math.Max(66, fit.Height + 26)) * rowScale);
                    rowH = Math.Max(rowH, fit.Height + 18);
                    using (var p = Rounded(new RectangleF(80, y, 300, rowH), 12))
                    using (var b = new SolidBrush(Green)) g.FillPath(b, p);
                    // row icon
                    float ix = 116, iy = y + rowH / 2;
                    if (row[2] == "pin") PinIcon(g, ix, iy - 8, 13, Color.White);
                    else if (row[2] == "cal") {
                        using (var pen = new Pen(Color.White, 4)) {
                            g.DrawRectangle(pen, ix - 15, iy - 14, 30, 28);
                            g.DrawLine(pen, ix - 15, iy - 4, ix + 15, iy - 4);
                        }
                    } else {
                        using (var b = new SolidBrush(Color.White)) {
                            g.FillEllipse(b, ix - 10, iy - 20, 20, 20);
                            g.FillPie(b, ix - 17, iy + 2, 34, 26, 180, 180);
                        }
                    }
                    TextC(g, 258, y + rowH / 2 - 24, row[0], "bold", 35, Color.White,
                        220, 1.2f, 26, 1);
                    var f = Fonts.Get("semi", fit.Size);
                    float vy = y + Math.Max(8, (rowH - fit.Height) / 2);
                    using (var b = new SolidBrush(Ink))
                        foreach (string line in fit.Lines) {
                            g.DrawString(line, f, b, 408, vy, StringFormat.GenericTypographic);
                            vy += fit.Size * 1.25f;
                        }
                    y += rowH + 20 * rowScale;
                }
                TextC(g, S / 2f, Math.Min(y + 2, S - 132), d.Get("note",
                    "উপস্থিতির অনুরোধসহ আমন্ত্রণ জানানো হলো (নমুনা লেখা)"),
                    "semi", 33, Grey, 1000, 1.28f, 24, 2);
                FooterStrip(g, d, S, S, 56);
            }
            return bmp;
        }

        public static Bitmap CommitteeCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Color.White);
            using (var g = G(bmp)) {
                HeaderBand(g, d, MW);
                float y = TextC(g, S / 2f, 282, d.Get("headline", "কমিটি ঘোষণা"), "black", 76,
                    Green, 980, 1.28f, 46, 1);
                y = TextC(g, S / 2f, y + 2, d.Get("session", "সেশন এখানে বসবে (নমুনা)"),
                    "bold", 38, Red, 980, 1.28f, 26, 1);
                y += 26;
                string rowsText = d.Get("rows",
                    "নাম এখানে বসবে — আমীর\nনাম এখানে বসবে — নায়েবে আমীর\n" +
                    "নাম এখানে বসবে — সেক্রেটারি\nনাম এখানে বসবে — যুগ্ম সেক্রেটারি\n" +
                    "নাম এখানে বসবে — সাংগঠনিক সম্পাদক\nনাম এখানে বসবে — প্রচার সম্পাদক");
                var all = new List<string>();
                foreach (string l in rowsText.Replace("\r", "").Split('\n'))
                    if (l.Trim().Length > 0) all.Add(l.Trim());
                bool capped = all.Count > 12;
                var lines = capped ? all.GetRange(0, 12) : all;
                float avail = (S - 84) - y - (capped ? 44 : 0);
                float rowH = lines.Count > 0
                    ? Math.Min(82, avail / lines.Count) : 82;
                float fs = Math.Max(28, Math.Min(40, rowH * 0.52f));
                for (int i = 0; i < lines.Count; i++) {
                    string line = lines[i];
                    string name = line, title = "";
                    int sep = line.IndexOf('—');
                    if (sep < 0) sep = line.IndexOf('-');
                    if (sep > 0) { name = line.Substring(0, sep).Trim(); title = line.Substring(sep + 1).Trim(); }
                    if (i % 2 == 0)
                        using (var p = Rounded(new RectangleF(64, y, S - 128, rowH - 10), 12))
                        using (var b = new SolidBrush(Color.FromArgb(236, 244, 239))) g.FillPath(b, p);
                    // serial number disc (Bengali digits)
                    float cy = y + (rowH - 10) / 2;
                    using (var b = new SolidBrush(Green))
                        g.FillEllipse(b, 84, cy - 21, 42, 42);
                    TextC(g, 105, cy - 17, BengaliDate.Digits((i + 1).ToString()),
                        "bold", 26, Color.White, 42, 1.1f, 20, 1);
                    // title pill right, name left — both auto-fit, no collision
                    float pillW = 0;
                    FitResult tfit = null;
                    if (title.Length > 0) {
                        tfit = ComputeFit(g, title, "bold", fs - 4, 22, 380, 1, 1.15f);
                        pillW = Measure(g, tfit.Lines[0], Fonts.Get("bold", tfit.Size)) + 40;
                        using (var p = Rounded(new RectangleF(S - 84 - pillW, cy - (tfit.Size + 22) / 2,
                            pillW, tfit.Size + 22), 16))
                        using (var b = new SolidBrush(Green)) g.FillPath(b, p);
                        TextC(g, S - 84 - pillW / 2, cy - tfit.Size * 0.62f, title,
                            "bold", tfit.Size, Color.White, pillW - 24, 1.15f, 22, 1);
                    }
                    float nameMaxW = (S - 84 - pillW - 24) - 146;
                    var nfit = ComputeFit(g, name, "bold", fs, 24, nameMaxW, 1, 1.15f);
                    var fn = Fonts.Get("bold", nfit.Size);
                    using (var b = new SolidBrush(Ink))
                        g.DrawString(nfit.Lines[0], fn, b, 146, cy - nfit.Size * 0.62f,
                            StringFormat.GenericTypographic);
                    y += rowH;
                }
                if (capped)
                    TextC(g, S / 2f, S - 124, "…আরো নাম আছে (সর্বোচ্চ ১২ জন দেখানো হয়েছে)",
                        "semi", 28, Grey, 900, 1.2f, 22, 1);
                FooterStrip(g, d, S, S, 56);
            }
            return bmp;
        }

        /* ---- generic square card: সংবাদ + কর্মসূচি (20 designs) ---- */
        class CardSpec
        {
            public int PhotoH; public Color Panel, Accent, ChipFill, KickerFill;
            public string PhotoLabel; public bool Bw;
            public Color C1, C2, C3; public float S1, S2, S3;
            public string W1 = "xbold", W2 = "black", W3 = "xbold";
            public CardSpec(int ph, Color panel, string label)
            { PhotoH = ph; Panel = panel; Accent = Gold; ChipFill = Red; KickerFill = Red;
              PhotoLabel = label; C1 = Color.White; C2 = Yellow; C3 = Color.White;
              S1 = 58; S2 = 66; S3 = 58; }
        }
        static readonly Color LightRed = Color.FromArgb(255, 90, 90);
        static CardSpec Spec(string id)
        {
            switch (id) {
                case "news": return new CardSpec(560, MW, "সংবাদের ছবি এখানে বসবে") { S2 = 66 };
                case "news-visit": return new CardSpec(620, MW2, "পরিদর্শনের ছবি এখানে বসবে") { C2 = Gold, S2 = 62 };
                case "news-inauguration": return new CardSpec(540, MW, "উদ্বোধনের ছবি এখানে বসবে")
                    { Accent = Yellow, S1 = 54, S2 = 84 };
                case "news-meeting": return new CardSpec(600, Green, "সভার ছবি এখানে বসবে") { S2 = 66 };
                case "news-rally": return new CardSpec(520, MW, "মিছিলের ছবি এখানে বসবে")
                    { Accent = Red, ChipFill = Ink, C2 = LightRed, S2 = 72 };
                case "news-press": return new CardSpec(640, MW2, "প্রেস ব্রিফিংয়ের ছবি এখানে বসবে")
                    { Accent = Color.White, C2 = Gold, S2 = 60 };
                case "news-statement": return new CardSpec(500, MW, "ছবি এখানে বসবে")
                    { Accent = Red, S1 = 60, C2 = LightRed, S2 = 76 };
                case "news-service": return new CardSpec(590, Green, "ত্রাণ বিতরণের ছবি এখানে বসবে") { S2 = 78 };
                case "news-visit-sick": return new CardSpec(610, MW2, "সাক্ষাতের ছবি এখানে বসবে")
                    { C2 = Gold, S2 = 56 };
                case "news-janaza": return new CardSpec(530, Color.FromArgb(16, 16, 16),
                    "ছবি এখানে বসবে (সাদা-কালো)") { Accent = Color.FromArgb(150, 150, 150),
                    Bw = true, C1 = Color.White, S1 = 64, W1 = "black" };
                case "seminar": return new CardSpec(580, MW, "সেমিনারের ছবি এখানে বসবে") { S2 = 84 };
                case "training": return new CardSpec(600, MW2, "প্রশিক্ষণের ছবি এখানে বসবে")
                    { C1 = Color.White, S1 = 68, W1 = "black" };
                case "iftar": return new CardSpec(550, MW, "ইফতারের ছবি এখানে বসবে")
                    { Accent = Yellow, C1 = Yellow, S1 = 76, W1 = "black", C2 = Color.White, S2 = 58, W2 = "xbold" };
                case "sports": return new CardSpec(570, Green, "খেলার ছবি এখানে বসবে")
                    { ChipFill = Green, S1 = 68, W1 = "black", S2 = 50, W2 = "xbold" };
                case "cultural": return new CardSpec(590, MW, "অনুষ্ঠানের ছবি এখানে বসবে")
                    { C1 = Gold, S1 = 70, W1 = "black" };
                case "tree": return new CardSpec(580, Green, "অভিযানের ছবি এখানে বসবে")
                    { ChipFill = Green, S2 = 80 };
                case "blood": return new CardSpec(560, MW, "রক্তদানের ছবি এখানে বসবে")
                    { Accent = Red, S1 = 66, W1 = "black", C2 = LightRed, S2 = 76 };
                case "scholarship": return new CardSpec(590, MW2, "বৃত্তি প্রদানের ছবি এখানে বসবে")
                    { C2 = Gold, S2 = 76 };
                case "welcome": return new CardSpec(600, Green, "সংবর্ধনার ছবি এখানে বসবে")
                    { Accent = Yellow, C1 = Yellow, S1 = 68, W1 = "black" };
                case "farewell": return new CardSpec(610, MW2, "বিদায় অনুষ্ঠানের ছবি এখানে বসবে")
                    { C1 = Gold, S1 = 74, W1 = "black" };
                default: return new CardSpec(590, MW, "ছবি এখানে বসবে");
            }
        }

        public static Bitmap GenericSquare(string id, DesignInput d)
        {
            var sp = Spec(id);
            var bmp = Canvas(S, S, sp.Panel);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, sp.PhotoH), sp.PhotoLabel, bw: sp.Bw);
                DateChip(g, d, sp.ChipFill);
                Bug(g, d);
                Rect(g, sp.Panel, 0, sp.PhotoH, S, S - sp.PhotoH);
                Rect(g, sp.Accent, 0, sp.PhotoH, S, 6);
                var items = new List<Txt>();
                string kicker = d.Get("kicker", "").Trim();
                // kicker pill drawn as part of block via reserved height:
                float top = sp.PhotoH + 26;
                if (kicker.Length > 0) {
                    var kfit = ComputeFit(g, kicker, "bold", 34, 25, 860, 1, 1.15f);
                    float kw = Measure(g, kfit.Lines[0], Fonts.Get("bold", kfit.Size));
                    using (var p = Rounded(new RectangleF(S / 2f - kw / 2 - 28, top, kw + 56, 60), 14))
                    using (var b = new SolidBrush(sp.KickerFill)) g.FillPath(b, p);
                    TextC(g, S / 2f, top + 11, kicker, "bold", kfit.Size, Color.White,
                        880, 1.15f, 25, 1);
                    top += 78;
                }
                items.Add(new Txt(d.Get("h1", ""), sp.W1, sp.S1, sp.C1, 990, maxLines: 2, min: 36));
                items.Add(new Txt(d.Get("h2", ""), sp.W2, sp.S2, sp.C2, 990, gap: 4, maxLines: 2, min: 38));
                items.Add(new Txt(d.Get("h3", ""), sp.W3, sp.S3, sp.C3, 990, gap: 4, maxLines: 2, min: 36));
                items.Add(new Txt(d.Get("sub", ""), "semi", 35,
                    Color.FromArgb(220, 238, 228), 1000, gap: 16, maxLines: 2, min: 26));
                // name + পদবি: one line if it fits, else name / title stacked;
                // পদবি shows even when name is empty.
                string name = d.Get("name", "").Trim();
                string title = d.Get("title", "").Trim();
                if (name.Length > 0 && title.Length > 0) {
                    string combined = name + "  ।  " + title;
                    var cfit = ComputeFit(g, combined, "bold", 36, 28, 1000, 1, 1.2f);
                    float cw = Measure(g, cfit.Lines[0], Fonts.Get("bold", cfit.Size));
                    if (cw <= 1000 && cfit.Size >= 30) {
                        items.Add(new Txt(combined, "bold", 36, Gold, 1000,
                            gap: 14, maxLines: 1, min: 28));
                    } else {
                        items.Add(new Txt(name, "black", 42, Gold, 1000,
                            gap: 16, maxLines: 1, min: 30));
                        items.Add(new Txt(title, "semi", 32, Color.White, 1000,
                            gap: 3, maxLines: 2, min: 24));
                    }
                } else if (name.Length > 0) {
                    items.Add(new Txt(name, "black", 42, Gold, 1000, gap: 16, maxLines: 1, min: 30));
                } else if (title.Length > 0 && name.Length == 0
                    && d.F.ContainsKey("name") && d.F["name"].Trim().Length == 0
                    && d.F.ContainsKey("__titleTouched")) {
                    items.Add(new Txt(title, "semi", 34, Gold, 1000, gap: 16, maxLines: 2, min: 25));
                }
                DrawBlock(g, S / 2f, top, S - 104, items);
                PanelFooter(g, d, S, S);
            }
            return bmp;
        }

        /* ---- thumbnails square / portrait / reels ---- */
        public static Bitmap ThumbnailSized(DesignInput d, int w, int h, int photoH,
            float s1, float s2, float s3)
        {
            var bmp = Canvas(w, h, MW);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, w, photoH),
                    d.Photo != null ? "" : "বড় ছবি এখানে বসবে");
                DrawLogo(g, d.Logo, w - 100, 100, 156, ring: Color.White);
                Chip(g, d.Get("chip", "বাঁশখালী"), Red, 28, 36, 40, 840, pin: true);
                Rect(g, MW, 0, photoH, w, h - photoH);
                Rect(g, Red, 0, photoH, w, 8);
                var items = new List<Txt> {
                    new Txt(d.Get("t1", "সড়ক নির্মাণকাজ"), "black", s1, Color.White, w - 80,
                        maxLines: 2, min: 44),
                    new Txt(d.Get("t2", "পরিদর্শনে"), "black", s2, Yellow, w - 80,
                        gap: 8, maxLines: 2, min: 44),
                };
                if (s3 > 0)
                    items.Add(new Txt(d.Get("t3", "সংসদ সদস্য"), "black", s3, Color.White,
                        w - 80, gap: 8, maxLines: 2, min: 44));
                DrawBlock(g, w / 2f, photoH + 24, h - 108, items);
                Rect(g, Footer, 0, h - 84, w, 84);
                Rect(g, Gold, 0, h - 84, w, 3);
                DrawLogo(g, d.Logo, 52, h - 42, 62);
                TextC(g, w / 2f + 30, h - 70, d.OrgName, "bold", 42, Color.White,
                    w - 170, 1.2f, 24, 1);
            }
            return bmp;
        }

        /* ---- Video design frames. Overlay versions have transparent
           footage area for FFmpeg compositing; preview versions show a
           placeholder / still photo in the footage area. ---- */
        public static void FootageArea(string type, out int outW, out int outH,
            out int fx, out int fy, out int fw, out int fh)
        {
            var spec = VideoDesigns.Spec(type);
            outW = spec.W; outH = spec.H; fx = spec.FootX; fy = spec.FootY;
            fw = spec.FootW; fh = spec.FootH;
        }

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

        public static Bitmap VideoSquare(DesignInput d, bool overlayOnly)
        {
            const int S = 1080;
            int footH = (int)(S * 0.62);
            var bmp = overlayOnly ? Canvas(S, S, Color.Transparent) : Canvas(S, S, Green);
            using (var g = G(bmp)) {
                if (!overlayOnly) {
                    if (d.Photo != null) PhotoBox(g, d, new RectangleF(0, 0, S, footH), "");
                    else FootagePlaceholder(g, new RectangleF(0, 0, S, footH));
                }
                DateChip(g, d, Red, 24, 24);
                DrawLogo(g, d.Logo, S - 92, 92, 140, ring: Color.White);
                Rect(g, Green, 0, footH, S, S - footH);
                Rect(g, Gold, 0, footH, S, 6);
                DrawBlock(g, S / 2f, footH + 22, S - 102, new List<Txt> {
                    new Txt(d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে,"), "xbold", 50, Color.White, 960, maxLines: 2, min: 33),
                    new Txt(d.Get("quote2", "দ্বিতীয় লাইন এখানে বসবে”"), "xbold", 50, Color.White, 960, gap: 2, maxLines: 2, min: 33),
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 48, Gold, 960, gap: 20, maxLines: 1, min: 31),
                    new Txt(TitleLine(d), "semi", 32, Color.White, 1000, gap: 4, maxLines: 2, min: 23),
                });
                using (var p = new Pen(Color.FromArgb(160, 255, 255, 255), 2)) {
                    g.DrawLine(p, S / 2f - 320, S - 84, S / 2f - 16, S - 84);
                    g.DrawLine(p, S / 2f + 16, S - 84, S / 2f + 320, S - 84);
                }
                using (var b = new SolidBrush(Gold))
                    g.FillPolygon(b, new[] { new PointF(S / 2f, S - 93), new PointF(S / 2f + 9, S - 84),
                        new PointF(S / 2f, S - 75), new PointF(S / 2f - 9, S - 84) });
                TextC(g, S / 2f, S - 66, d.OrgName, "semi", 30,
                    Color.FromArgb(210, 230, 218), 1000, 1.2f, 21, 1);
            }
            return bmp;
        }

        public static Bitmap VideoVertical(DesignInput d, bool overlayOnly)
        {
            const int VW = 1080, VH = 1920;
            var bmp = overlayOnly ? Canvas(VW, VH, Color.Transparent) : Canvas(VW, VH, Green);
            using (var g = G(bmp)) {
                Rect(g, Green2, 0, 0, VW, 430);
                DrawLogo(g, d.Logo, VW / 2f, 140, 244);
                TextC(g, VW / 2f, 282, d.Get("headline", "ভিডিওর শিরোনাম এখানে বসবে"),
                    "black", 58, Yellow, 980, 1.22f, 36, 2);
                if (!overlayOnly) {
                    if (d.Photo != null) PhotoBox(g, d, new RectangleF(0, 430, VW, 1080), "");
                    else FootagePlaceholder(g, new RectangleF(0, 430, VW, 1080));
                }
                Rect(g, Green, 0, 1510, VW, VH - 1510);
                Rect(g, Gold, 0, 1510, VW, 6);
                DrawBlock(g, VW / 2f, 1532, VH - 132, new List<Txt> {
                    new Txt(d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে”"), "xbold", 52, Color.White, 960, maxLines: 2, min: 34),
                    new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 50, Gold, 960, gap: 18, maxLines: 1, min: 32),
                    new Txt(TitleLine(d), "semi", 34, Color.White, 1000, gap: 4, maxLines: 2, min: 24),
                });
                Rect(g, Green2, 0, VH - 110, VW, 110);
                string dateText = BengaliDate.Display(d.Get("date", ""));
                string foot = (dateText.Length > 0 ? dateText + "  ।  " : "") + d.OrgName;
                TextC(g, VW / 2f, VH - 82, foot, "semi", 34,
                    Color.FromArgb(210, 230, 218), 1020, 1.2f, 22, 1);
            }
            return bmp;
        }

        public static Bitmap Thumbnail(DesignInput d)
        {
            const int TW = 1280, TH = 720;
            var bmp = Canvas(TW, TH, Green2);
            using (var g = G(bmp)) {
                if (d.Photo != null) PhotoBox(g, d, new RectangleF(0, 0, 700, TH), "");
                else FootagePlaceholder(g, new RectangleF(0, 0, 700, TH));
                using (var b = new SolidBrush(Green))
                    g.FillPolygon(b, new[] { new PointF(700, 0), new PointF(TW, 0),
                        new PointF(TW, TH), new PointF(560, TH) });
                using (var p = new Pen(Gold, 8)) g.DrawLine(p, 700, 0, 560, TH);
                DrawLogo(g, d.Logo, TW - 96, 96, 150, ring: Color.White);
                float cx = 950;
                DrawBlock(g, cx, 196, 560, new List<Txt> {
                    new Txt(d.Get("t1", "ভিডিওর"), "black", 84, Color.White, 560, maxLines: 2, min: 44),
                    new Txt(d.Get("t2", "শিরোনাম"), "black", 96, Yellow, 560, gap: 4, maxLines: 2, min: 46),
                    new Txt(d.Get("t3", "এখানে বসবে"), "black", 72, Color.White, 560, gap: 4, maxLines: 2, min: 42),
                });
                string badge = d.Get("badge", Orgs.Branch[d.Org]);
                var bfit = ComputeFit(g, badge, "bold", 40, 26, 520, 1, 1.15f);
                float bw = Measure(g, bfit.Lines[0], Fonts.Get("bold", bfit.Size)) + 56;
                using (var p = Rounded(new RectangleF(cx - bw / 2, 584, bw, 72), 14))
                using (var b = new SolidBrush(Red)) g.FillPath(b, p);
                TextC(g, cx, 584 + 36 - bfit.Size * 0.62f, badge, "bold", bfit.Size,
                    Color.White, bw - 32, 1.15f, 26, 1);
            }
            return bmp;
        }

        public static Bitmap TitleCard(DesignInput d)
        {
            const int TW = 1920, TH = 1080;
            var bmp = Canvas(TW, TH, Green2);
            using (var g = G(bmp)) {
                using (var grad = new LinearGradientBrush(new Rectangle(0, 0, TW, TH),
                    Green, Green2, LinearGradientMode.Vertical))
                    g.FillRectangle(grad, 0, 0, TW, TH);
                using (var p = new Pen(Color.FromArgb(10, 255, 255, 255), 22))
                    for (int i = -TH; i < TW; i += 90) g.DrawLine(p, i, TH, i + TH, 0);
                DrawLogo(g, d.Logo, TW / 2f, 330, 420, ring: Gold);
                float y = 600;
                y = TextC(g, TW / 2f, y, Orgs.MainLine[d.Org], "black", 104, Color.White, 1700, 1.28f, 60, 1);
                y = TextC(g, TW / 2f, y + 8, Orgs.Branch[d.Org], "black", 84, Yellow, 1700, 1.28f, 50, 1);
                GoldRule(g, TW / 2f, y + 40, Gold);
                TextC(g, TW / 2f, y + 72, d.Get("programme", "কর্মসূচির নাম এখানে বসবে"),
                    "semi", 48, Color.FromArgb(215, 235, 224), 1600, 1.28f, 32, 2);
            }
            return bmp;
        }

        public static Bitmap NoticeA4(DesignInput d)
        {
            const int AW = 2480, AH = 3508;
            var bmp = Canvas(AW, AH, Color.White);
            using (var g = G(bmp)) {
                Rect(g, Green, 0, 0, AW, 560);
                DrawLogo(g, d.Logo, 330, 280, 420);
                DrawBlock(g, 1450, 104, 540, new List<Txt> {
                    new Txt(Orgs.MainLine[d.Org], "black", 118, Color.White, 1750, maxLines: 1, min: 64),
                    new Txt(Orgs.Branch[d.Org], "black", 96, Yellow, 1750, gap: 12, maxLines: 1, min: 56),
                    new Txt(d.FooterPage, "semi", 46, Color.FromArgb(215, 235, 224), 1750,
                        gap: 18, maxLines: 1, min: 30),
                });
                Rect(g, Gold, 0, 560, AW, 18);
                float y = 660;
                // memo left / date right, shrink so they never collide
                string memo = "স্মারক নং: " + d.Get("memo", "....................");
                string dateText = BengaliDate.Display(d.Get("date", ""));
                string rt = "তারিখ: " + (dateText.Length > 0 ? dateText : "....................");
                float ms = 52;
                while (ms > 30 && Measure(g, memo, Fonts.Get("semi", ms))
                    + Measure(g, rt, Fonts.Get("semi", ms)) > AW - 520) ms -= 2;
                var fSemi = Fonts.Get("semi", ms);
                using (var b = new SolidBrush(Ink)) {
                    string memoFit = TextFit.Ellipsize(memo, t => Measure(g, t, fSemi),
                        AW - 520 - Measure(g, rt, fSemi));
                    g.DrawString(memoFit, fSemi, b, 200, y, StringFormat.GenericTypographic);
                    g.DrawString(rt, fSemi, b, AW - 200 - Measure(g, rt, fSemi), y,
                        StringFormat.GenericTypographic);
                }
                y += 190;
                y = TextC(g, AW / 2f, y, d.Get("headline", "বিজ্ঞপ্তি"), "black", 120, Green,
                    1400, 1.28f, 64, 1);
                GoldRule(g, AW / 2f, y + 30, Red);
                y += 104;
                string subj = "বিষয়: " + d.Get("subject", "বিজ্ঞপ্তির বিষয় এখানে বসবে");
                var sfit = ComputeFit(g, subj, "bold", 64, 38, AW - 400, 2, 1.3f);
                var sf = Fonts.Get("bold", sfit.Size);
                using (var b = new SolidBrush(Ink))
                    foreach (string line in sfit.Lines) {
                        g.DrawString(line, sf, b, 200, y, StringFormat.GenericTypographic);
                        y += sfit.Size * 1.3f;
                    }
                y += 80;
                // body auto-fits above reserved signature block
                float signTop = 2620;
                string body = d.Get("body1",
                    "এখানে বিজ্ঞপ্তির মূল লেখা বসবে। সফটওয়্যারে এই জায়গায় আপনি নিজের লেখা লিখবেন, " +
                    "লেখা অনুযায়ী লাইন আপনাআপনি সাজিয়ে যাবে।");
                string body2 = d.Get("body2", "").Trim();
                if (body2.Length > 0) body = body + "\n\n" + body2;
                float availH = signTop - y;
                float bs = 58;
                FitResult bfit = null;
                while (bs > 40) {
                    bfit = ComputeFit(g, body, "reg", bs, bs, AW - 400, 60, 1.55f);
                    if (bfit.Height <= availH) break;
                    bs -= 3;
                }
                int maxBodyLines = Math.Max(4, (int)(availH / (bs * 1.55f)));
                bfit = ComputeFit(g, body, "reg", bs, bs, AW - 400, maxBodyLines, 1.55f);
                var bf = Fonts.Get("reg", bs);
                float by = y;
                using (var b = new SolidBrush(Color.FromArgb(30, 30, 30)))
                    foreach (string line in bfit.Lines) {
                        g.DrawString(line, bf, b, 200, by, StringFormat.GenericTypographic);
                        by += bs * 1.55f;
                    }
                float sy = signTop;
                float sx = AW - 900;
                using (var p = new Pen(Ink, 4)) g.DrawLine(p, sx, sy + 260, sx + 700, sy + 260);
                DrawBlock(g, sx + 350, sy + 282, AH - 200, new List<Txt> {
                    new Txt(d.Get("signname", "নাম এখানে বসবে"), "bold", 56, Ink, 700, maxLines: 1, min: 34),
                    new Txt(d.Get("signtitle", "আমীর"), "semi", 52, Ink, 700, gap: 8, maxLines: 2, min: 32),
                    new Txt(d.OrgName, "semi", 46, Grey, 760, gap: 6, maxLines: 2, min: 30),
                });
                FooterStrip(g, d, AW, AH, 170);
            }
            return bmp;
        }

        public static Bitmap Render(string type, DesignInput d)
        {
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
                case "thumbnail-square": return ThumbnailSized(d, 1080, 1080, 600, 84, 76, 0);
                case "thumbnail-portrait": return ThumbnailSized(d, 1080, 1350, 780, 88, 96, 88);
                case "thumbnail-reels": return ThumbnailSized(d, 1080, 1920, 1150, 92, 104, 92);
                case "titlecard": return TitleCard(d);
                case "notice": return NoticeA4(d);
            }
        }

        /* ============ v0.4.0 video designs (12), layered for animation ============
           VideoFrame(type, d, null) = full preview frame.
           VideoFrame(type, d, kind) = transparent layer with only that element.
           VideoLayers() crops each layer to its content bbox for FFmpeg. */
        public class VideoLayerBitmap
        { public string Kind; public Bitmap Image; public int X, Y; }

        static bool Want(string kind, string thisKind)
        { return kind == null || kind == thisKind; }

        static void LogoBug(Graphics g, DesignInput d, int w, int dia = 140)
        {
            float scale = d.LogoSize == 0 ? 0.78f : d.LogoSize == 2 ? 1.28f : 1f;
            float dd = dia * scale;
            float cx = d.LogoPos == 1 ? 30 + dd / 2 : w - 30 - dd / 2;
            DrawLogo(g, d.Logo, cx, 30 + dd / 2, dd, ring: Color.White);
        }
        static void Footage(Graphics g, DesignInput d, VideoSpec spec)
        {
            var box = new RectangleF(spec.FootX, spec.FootY, spec.FootW, spec.FootH);
            if (d.Photo != null) PhotoBox(g, d, box, "");
            else FootagePlaceholder(g, box);
        }
        static void NameTitleBlock(Graphics g, DesignInput d, float cx, float top,
            float bottom, float nameSize = 46)
        {
            string name = d.Get("name", "");
            var items = new List<Txt>();
            if (name.Trim().Length > 0)
                items.Add(new Txt(name, "black", nameSize, Color.White, 960,
                    maxLines: 1, min: 30));
            items.Add(new Txt(TitleLine(d), "semi", 34, Color.FromArgb(215, 232, 220),
                1000, gap: name.Trim().Length > 0 ? 6 : 0, maxLines: 2, min: 23));
            DrawBlock(g, cx, top, bottom, items);
        }
        static Bitmap TickerBitmap(DesignInput d, int height, float fontSize)
        {
            string text = d.Get("ticker", "") + "   ।   " + d.OrgName
                        + "   ।   " + d.FooterPage + "   ।   ";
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

        public static Bitmap VideoFrame(string type, DesignInput d, string kind)
        {
            var spec = VideoDesigns.Spec(type);
            int W = spec.W, H = spec.H;
            var bmp = Canvas(W, H, kind == null ? MW : Color.Transparent);
            using (var g = G(bmp)) {
                if (kind == null) Footage(g, d, spec);
                switch (type) {
                    case "video-square": {
                        if (Want(kind, "panel")) {
                            Rect(g, MW, 0, 660, W, H - 660);
                            Rect(g, Gold, 0, 660, W, 6);
                            DrawBlock(g, W / 2f, 690, H - 104, new List<Txt> {
                                new Txt(d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে,"),
                                    "xbold", 52, Color.White, 960, maxLines: 2, min: 34),
                                new Txt(d.Get("quote2", "দ্বিতীয় লাইন এখানে বসবে”"),
                                    "xbold", 52, Color.White, 960, gap: 2, maxLines: 2, min: 34),
                                new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 46,
                                    Yellow, 960, gap: 18, maxLines: 1, min: 30),
                                new Txt(TitleLine(d), "semi", 33,
                                    Color.FromArgb(215, 232, 220), 1000, gap: 4,
                                    maxLines: 2, min: 23),
                            });
                            PanelFooter(g, d, W, H);
                        }
                        if (Want(kind, "chip")) DateChip(g, d, Red, 28, 28);
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                    case "video-vertical": {
                        if (Want(kind, "header")) {
                            Rect(g, MW, 0, 0, W, 454);
                            Rect(g, Gold, 0, 448, W, 6);
                            DrawBlock(g, W / 2f, 268, 440, new List<Txt> {
                                new Txt(d.Get("headline", "ভিডিওর শিরোনাম এখানে বসবে"),
                                    "xbold", 62, Yellow, 980, maxLines: 2, min: 38),
                                new Txt(d.Get("headline2", ""), "xbold", 62, Color.White,
                                    980, gap: 2, maxLines: 2, min: 38),
                            });
                        }
                        if (Want(kind, "footer")) {
                            Rect(g, MW, 0, 1620, W, H - 1620);
                            Rect(g, Gold, 0, 1620, W, 6);
                            DrawBlock(g, W / 2f, 1648, H - 104, new List<Txt> {
                                new Txt(d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে”"),
                                    "xbold", 48, Color.White, 960, maxLines: 2, min: 32),
                                new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 46,
                                    Yellow, 960, gap: 14, maxLines: 1, min: 30),
                                new Txt(TitleLine(d), "semi", 33,
                                    Color.FromArgb(215, 232, 220), 1000, gap: 4,
                                    maxLines: 2, min: 23),
                            });
                            PanelFooter(g, d, W, H);
                        }
                        if (Want(kind, "logo"))
                            DrawLogo(g, d.Logo, W / 2f, 138, 210, ring: Gold);
                        break;
                    }
                    case "video-wide": {
                        if (Want(kind, "chip")) DateChip(g, d, Red, 36, 36);
                        if (Want(kind, "lower")) {
                            float x = 90, y = H - 300;
                            using (var p = Rounded(new RectangleF(x, y, 860, 172), 18))
                            using (var b = new SolidBrush(Color.FromArgb(235, 4, 30, 17)))
                                g.FillPath(b, p);
                            DrawLogo(g, d.Logo, x + 104, y + 86, 128, ring: Color.White);
                            var items = new List<Txt> {
                                new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 54,
                                    Color.White, 640, maxLines: 1, min: 34),
                                new Txt(TitleLine(d), "semi", 38, Yellow, 640,
                                    gap: 8, maxLines: 2, min: 25),
                            };
                            // left-aligned block beside logo
                            float by = y + 30;
                            foreach (var it in items) {
                                var fit = ComputeFit(g, it.Text, it.Weight, it.Size,
                                    it.Min, it.MaxW, it.MaxLines, 1.25f);
                                var ff = Fonts.Get(it.Weight, fit.Size);
                                using (var br = new SolidBrush(it.Color))
                                    foreach (string line in fit.Lines) {
                                        g.DrawString(line, ff, br, x + 196, by,
                                            StringFormat.GenericTypographic);
                                        by += fit.Size * 1.25f;
                                    }
                                by += it.Gap;
                            }
                        }
                        if (Want(kind, "lowerline"))
                            Rect(g, Gold, 90, H - 300, 14, 172);
                        if (Want(kind, "logo")) LogoBug(g, d, W, 150);
                        break;
                    }
                    case "video-wide-news": {
                        if (Want(kind, "panel")) {
                            Rect(g, MW, 0, H - 210, W, 124);
                            Rect(g, Red, 0, H - 210, 220, 124);
                            TextC(g, 110, H - 178, "সংবাদ", "xbold", 54, Color.White,
                                200, 1.2f, 36, 1);
                            var items = new List<Txt> {
                                new Txt(d.Get("headline", "বাঁশখালীতে সড়ক নির্মাণকাজ পরিদর্শন"),
                                    "xbold", 58, Color.White, 1580, maxLines: 1, min: 36),
                                new Txt(d.Get("sub", "করলেন সংসদ সদস্য — বিস্তারিত ভিডিওতে"),
                                    "semi", 38, Yellow, 1580, gap: 6, maxLines: 1, min: 26),
                            };
                            float by = H - 204;
                            foreach (var it in items) {
                                var fit = ComputeFit(g, it.Text, it.Weight, it.Size,
                                    it.Min, it.MaxW, 1, 1.2f);
                                var ff = Fonts.Get(it.Weight, fit.Size);
                                using (var br = new SolidBrush(it.Color))
                                    foreach (string line in fit.Lines) {
                                        g.DrawString(line, ff, br, 256, by,
                                            StringFormat.GenericTypographic);
                                        by += fit.Size * 1.2f;
                                    }
                                by += it.Gap;
                            }
                            Rect(g, Green, 0, H - 86, W, 86);
                        }
                        if (Want(kind, "chip")) DateChip(g, d, Red, 36, 36);
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                    case "video-square-news": {
                        if (Want(kind, "panel")) {
                            Rect(g, MW, 0, 600, W, H - 600);
                            Rect(g, Red, 0, 600, W, 6);
                            string kicker = d.Get("kicker", "সংবাদ");
                            var kfit = ComputeFit(g, kicker, "bold", 40, 27, 420, 1, 1.15f);
                            float kw = Measure(g, kfit.Lines[0],
                                Fonts.Get("bold", kfit.Size)) + 72;
                            using (var p = Rounded(new RectangleF(W / 2f - kw / 2, 636, kw, 66), 33))
                            using (var b = new SolidBrush(Red)) g.FillPath(b, p);
                            TextC(g, W / 2f, 636 + 33 - kfit.Size * 0.62f, kicker,
                                "bold", kfit.Size, Color.White, kw - 30, 1.15f, 27, 1);
                            var items = new List<Txt> {
                                new Txt(d.Get("h1", "সড়ক নির্মাণকাজ পরিদর্শন"), "xbold",
                                    60, Color.White, 980, maxLines: 2, min: 38),
                                new Txt(d.Get("h2", "করলেন সংসদ সদস্য"), "xbold", 60,
                                    Yellow, 980, gap: 2, maxLines: 2, min: 38),
                            };
                            string nm = d.Get("name", "");
                            if (nm.Trim().Length > 0)
                                items.Add(new Txt(nm + "  ।  " + d.Get("title", ""),
                                    "semi", 36, Color.FromArgb(215, 232, 220), 980,
                                    gap: 16, maxLines: 1, min: 25));
                            DrawBlock(g, W / 2f, 722, H - 104, items);
                            PanelFooter(g, d, W, H);
                        }
                        if (Want(kind, "chip")) DateChip(g, d, Red, 28, 28);
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                    case "video-reels-news": {
                        if (Want(kind, "header")) {
                            Rect(g, MW, 0, 0, W, 468);
                            Rect(g, Red, 0, 462, W, 6);
                            string kicker = d.Get("kicker", "সংবাদ");
                            var kfit = ComputeFit(g, kicker, "bold", 46, 30, 460, 1, 1.15f);
                            float kw = Measure(g, kfit.Lines[0],
                                Fonts.Get("bold", kfit.Size)) + 80;
                            using (var p = Rounded(new RectangleF(W / 2f - kw / 2, 52, kw, 74), 37))
                            using (var b = new SolidBrush(Red)) g.FillPath(b, p);
                            TextC(g, W / 2f, 52 + 37 - kfit.Size * 0.62f, kicker,
                                "bold", kfit.Size, Color.White, kw - 30, 1.15f, 30, 1);
                            DrawBlock(g, W / 2f, 150, 452, new List<Txt> {
                                new Txt(d.Get("h1", "সড়ক নির্মাণকাজ"), "xbold", 72,
                                    Color.White, 980, maxLines: 1, min: 44),
                                new Txt(d.Get("h2", "পরিদর্শন করলেন"), "xbold", 72,
                                    Yellow, 980, gap: 2, maxLines: 1, min: 44),
                                new Txt(d.Get("h3", "সংসদ সদস্য"), "xbold", 72,
                                    Color.White, 980, gap: 2, maxLines: 1, min: 44),
                            });
                        }
                        if (Want(kind, "footer")) {
                            Rect(g, MW, 0, 1640, W, H - 1640);
                            Rect(g, Gold, 0, 1640, W, 6);
                            NameTitleBlock(g, d, W / 2f, 1670, H - 104);
                            PanelFooter(g, d, W, H);
                        }
                        if (Want(kind, "chip")) DateChip(g, d, Red, 28, 500);
                        if (Want(kind, "logo")) LogoBug(g, d, W, 130);
                        break;
                    }
                    case "video-speech": {
                        if (Want(kind, "panel")) {
                            Rect(g, MW2, 0, 470, W, H - 470);
                            Rect(g, Gold, 0, 470, W, 6);
                            TextC(g, W / 2f, 492, "“", "serifblack", 104, Gold,
                                200, 1.0f, 70, 1);
                            var items = new List<Txt> {
                                new Txt(d.Get("quote1", "বড় উক্তি এখানে বসবে,"), "serifblack",
                                    64, Color.White, 960, maxLines: 2, min: 40),
                                new Txt(d.Get("quote2", "তিন লাইন পর্যন্ত"), "serifblack",
                                    64, Color.White, 960, gap: 2, maxLines: 2, min: 40),
                                new Txt(d.Get("quote3", "সুন্দরভাবে সাজানো”"), "serifblack",
                                    64, Yellow, 960, gap: 2, maxLines: 2, min: 40),
                                new Txt(d.Get("name", "নাম এখানে বসবে") + "  ।  "
                                    + d.Get("title", ""), "bold", 38, Color.White, 980,
                                    gap: 20, maxLines: 1, min: 26),
                            };
                            DrawBlock(g, W / 2f, 612, H - 104, items);
                            PanelFooter(g, d, W, H);
                        }
                        if (Want(kind, "chip")) DateChip(g, d, Red, 28, 28);
                        if (Want(kind, "logo")) LogoBug(g, d, W, 130);
                        break;
                    }
                    case "video-live": {
                        if (Want(kind, "badge")) {
                            using (var p = Rounded(new RectangleF(40, 40, 300, 88), 16))
                            using (var b = new SolidBrush(Red)) g.FillPath(b, p);
                            using (var b = new SolidBrush(Color.White))
                                g.FillEllipse(b, 72, 68, 32, 32);
                            TextC(g, 212, 58, "LIVE", "black", 54, Color.White,
                                200, 1.1f, 40, 1);
                        }
                        if (Want(kind, "strip")) {
                            Rect(g, Color.FromArgb(238, 4, 30, 17), 0, H - 122, W, 122);
                            Rect(g, Gold, 0, H - 122, W, 6);
                            DrawLogo(g, d.Logo, 82, H - 61, 92, ring: Color.White);
                            string line1 = "সরাসরি সম্প্রচার: "
                                + d.Get("programme", "কর্মসূচির নাম এখানে বসবে");
                            string place = d.Get("place", "");
                            string dt = BengaliDate.Display(d.Get("date", ""));
                            string line2 = d.OrgName + "  ।  " + d.FooterPage
                                + (place.Trim().Length > 0 ? "  ।  " + place : "")
                                + (dt.Length > 0 ? "  ।  " + dt : "");
                            var f1 = ComputeFit(g, line1, "bold", 46, 30, W - 220, 1, 1.2f);
                            using (var br = new SolidBrush(Color.White))
                                g.DrawString(f1.Lines[0], Fonts.Get("bold", f1.Size), br,
                                    156, H - 108, StringFormat.GenericTypographic);
                            var f2 = ComputeFit(g, line2, "semi", 32, 22, W - 220, 1, 1.2f);
                            using (var br = new SolidBrush(Color.FromArgb(205, 228, 215)))
                                g.DrawString(f2.Lines[0], Fonts.Get("semi", f2.Size), br,
                                    156, H - 50, StringFormat.GenericTypographic);
                        }
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                    case "video-press": {
                        if (Want(kind, "backdrop")) {
                            Rect(g, Green, 0, 0, W, 430);
                            for (int r = 0; r < 2; r++)
                                for (int c = 0; c < 5; c++) {
                                    float x = 150 + c * 390, y = 108 + r * 205;
                                    DrawLogo(g, d.Logo, x, y, 92, ring: Color.White);
                                    var fit = ComputeFit(g, "প্রেস ব্রিফিং", "bold", 42,
                                        30, 260, 1, 1.15f);
                                    using (var br = new SolidBrush(
                                        Color.FromArgb(220, 240, 228)))
                                        g.DrawString(fit.Lines[0],
                                            Fonts.Get("bold", fit.Size), br, x + 64,
                                            y - 26, StringFormat.GenericTypographic);
                                }
                        }
                        if (Want(kind, "panel")) {
                            Rect(g, MW, 0, H - 190, W, 104);
                            Rect(g, Gold, 0, H - 190, 320, 104);
                            TextC(g, 160, H - 164, "প্রেস ব্রিফিং", "xbold", 46, MW,
                                300, 1.15f, 32, 1);
                            string head = d.Get("headline", "বক্তব্যের মূল কথা এখানে বসবে");
                            string nm = d.Get("name", "");
                            if (nm.Trim().Length > 0)
                                head = nm + ": " + head;
                            var fit = ComputeFit(g, head, "bold", 52, 32, W - 420, 1, 1.2f);
                            using (var br = new SolidBrush(Color.White))
                                g.DrawString(fit.Lines[0], Fonts.Get("bold", fit.Size),
                                    br, 356, H - 162, StringFormat.GenericTypographic);
                            Rect(g, Green, 0, H - 86, W, 86);
                        }
                        if (Want(kind, "logo")) LogoBug(g, d, W, 130);
                        break;
                    }
                    case "video-song": {
                        if (Want(kind, "shade"))
                            Rect(g, Color.FromArgb(105, 4, 24, 16), 0, 0, W, H);
                        if (Want(kind, "titletext")) {
                            DrawBlock(g, W / 2f, 300, 920, new List<Txt> {
                                new Txt(d.Get("kicker", "ইসলামী সংগীত"), "semi", 48,
                                    Gold, 1200, maxLines: 1, min: 32),
                                new Txt(d.Get("headline", "সংগীতের শিরোনাম"), "serifblack",
                                    118, Color.White, 1700, gap: 26, maxLines: 2, min: 64),
                                new Txt(d.Get("headline2", "এখানে বসবে"), "serifblack",
                                    118, Yellow, 1700, gap: 4, maxLines: 2, min: 64),
                                new Txt("শিল্পী: " + d.Get("name", "নাম এখানে বসবে")
                                    + "  ।  " + d.OrgName, "semi", 42, Color.White,
                                    1500, gap: 44, maxLines: 1, min: 28),
                            });
                        }
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                    case "video-intro": {
                        if (Want(kind, "chip")) DateChip(g, d, Red, 28, 28);
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                    case "video-portrait": {
                        if (Want(kind, "panel")) {
                            Rect(g, MW, 0, 820, W, H - 820);
                            Rect(g, Gold, 0, 820, W, 6);
                            var items = new List<Txt> {
                                new Txt(d.Get("headline", "হেডলাইন / বক্তব্যের"), "xbold",
                                    58, Color.White, 980, maxLines: 2, min: 38),
                                new Txt(d.Get("headline2", "মূল কথা এখানে বসবে"), "xbold",
                                    58, Yellow, 980, gap: 2, maxLines: 2, min: 38),
                                new Txt(d.Get("name", "নাম এখানে বসবে"), "black", 44,
                                    Color.White, 960, gap: 22, maxLines: 1, min: 30),
                                new Txt(TitleLine(d), "semi", 34,
                                    Color.FromArgb(215, 232, 220), 1000, gap: 5,
                                    maxLines: 2, min: 23),
                            };
                            DrawBlock(g, W / 2f, 856, H - 104, items);
                            PanelFooter(g, d, W, H);
                        }
                        if (Want(kind, "chip")) DateChip(g, d, Red, 28, 28);
                        if (Want(kind, "logo")) LogoBug(g, d, W);
                        break;
                    }
                }
            }
            return bmp;
        }

        /* Title / outro card text layer (logo drawn separately so it can
           build up with flip+shine in FFmpeg). */
        public static Bitmap VideoCardText(string type, DesignInput d, bool outro)
        {
            var spec = VideoDesigns.Spec(type);
            int W = spec.W, H = spec.H;
            var bmp = Canvas(W, H, Color.Transparent);
            using (var g = G(bmp)) {
                Rect(g, Gold, 0, 0, W, 14);
                Rect(g, Gold, 0, H - 14, W, 14);
                float cx = W / 2f;
                if (W >= 1600) {
                    if (!outro) {
                        TextC(g, cx, 548, Orgs.MainLine[d.Org], "serifblack", 92,
                            Color.White, 1700, 1.28f, 56, 1);
                        TextC(g, cx, 668, Orgs.Branch[d.Org], "serifblack", 74,
                            Yellow, 1700, 1.28f, 48, 1);
                        GoldRule(g, cx, 792, Gold);
                        TextC(g, cx, 832, d.Get("programme", "কর্মসূচির নাম এখানে বসবে"),
                            "semi", 46, Color.FromArgb(215, 232, 220), 1600, 1.28f, 30, 2);
                    } else {
                        TextC(g, cx, 566, d.Get("outro", "ধন্যবাদ"), "serifblack", 92,
                            Color.White, 1500, 1.28f, 56, 1);
                        TextC(g, cx, 696, d.OrgName, "semi", 48, Yellow,
                            1600, 1.28f, 32, 1);
                        TextC(g, cx, 772, d.FooterPage, "semi", 40,
                            Color.FromArgb(215, 232, 220), 1500, 1.28f, 27, 1);
                    }
                } else {
                    using (var p = new Pen(Color.FromArgb(120, Gold), 3)) {
                        g.DrawEllipse(p, cx - 300, 150, 600, 600);
                        g.DrawEllipse(p, cx - 262, 188, 524, 524);
                    }
                    if (!outro) {
                        TextC(g, cx, 714, Orgs.MainLine[d.Org], "serifblack", 64,
                            Color.White, 980, 1.28f, 42, 1);
                        TextC(g, cx, 798, Orgs.Branch[d.Org], "serifblack", 56,
                            Yellow, 980, 1.28f, 38, 1);
                        TextC(g, cx, 892, d.Get("programme", "কর্মসূচির নাম এখানে বসবে"),
                            "semi", 38, Color.FromArgb(215, 232, 220), 940, 1.28f, 26, 2);
                    } else {
                        TextC(g, cx, 714, d.Get("outro", "ধন্যবাদ"), "serifblack", 72,
                            Color.White, 940, 1.28f, 44, 1);
                        TextC(g, cx, 812, d.OrgName, "semi", 40, Yellow,
                            980, 1.28f, 27, 1);
                        TextC(g, cx, 884, d.FooterPage, "semi", 34,
                            Color.FromArgb(215, 232, 220), 940, 1.28f, 24, 1);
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
                if (spec.W >= 1600) DrawLogo(g, d.Logo, spec.W / 2f, 330, 360, ring: Gold);
                else DrawLogo(g, d.Logo, spec.W / 2f, 450, 420, ring: Gold);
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
            var spec = VideoDesigns.Spec(type);
            var result = new List<VideoLayerBitmap>();
            foreach (string kind in spec.Layers) {
                if (kind == "ticker") {
                    int stripH = 86;
                    var tb = TickerBitmap(d, stripH, 36);
                    result.Add(new VideoLayerBitmap { Kind = kind, Image = tb,
                        X = 0, Y = spec.H - stripH });
                    continue;
                }
                using (var full = VideoFrame(type, d, kind))
                    result.Add(CropLayer(kind, full));
            }
            if (spec.TitleOutro) {
                using (var t = VideoCardText(type, d, false))
                    result.Add(CropLayer("title", t));
                using (var tl = VideoCardLogo(type, d))
                    result.Add(CropLayer("titlelogo", tl));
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
            } else bmp.Save(path, ImageFormat.Png);
        }
        static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            foreach (var c in ImageCodecInfo.GetImageDecoders())
                if (c.FormatID == format.Guid) return c;
            return null;
        }

        /* Minimal PDF with one full-page JPEG image (A4). */
        public static void SavePdfA4(Bitmap bmp, string path)
        {
            byte[] jpg;
            using (var ms = new MemoryStream()) {
                var codec = GetEncoder(ImageFormat.Jpeg);
                using (var ep = new EncoderParameters(1)) {
                    ep.Param[0] = new EncoderParameter(Encoder.Quality, 90L);
                    bmp.Save(ms, codec, ep);
                }
                jpg = ms.ToArray();
            }
            using (var fs = File.Create(path)) {
                var offsets = new long[6];
                void W(string s) { var b = System.Text.Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); }
                W("%PDF-1.4\n");
                offsets[1] = fs.Position; W("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
                offsets[2] = fs.Position; W("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
                offsets[3] = fs.Position;
                W("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595.28 841.89] " +
                  "/Resources << /XObject << /Im1 4 0 R >> >> /Contents 5 0 R >>\nendobj\n");
                offsets[4] = fs.Position;
                W("4 0 obj\n<< /Type /XObject /Subtype /Image /Width " + bmp.Width +
                  " /Height " + bmp.Height + " /ColorSpace /DeviceRGB /BitsPerComponent 8 " +
                  "/Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n");
                fs.Write(jpg, 0, jpg.Length);
                W("\nendstream\nendobj\n");
                string content = "q 595.28 0 0 841.89 0 0 cm /Im1 Do Q";
                offsets[5] = fs.Position;
                W("5 0 obj\n<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream\nendobj\n");
                long xref = fs.Position;
                W("xref\n0 6\n0000000000 65535 f \n");
                for (int i = 1; i <= 5; i++) W(offsets[i].ToString("0000000000") + " 00000 n \n");
                W("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF");
            }
        }
    }
}
