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
        /* Centred wrapped text; returns y after block. */
        static float TextC(Graphics g, float cx, float y, string text, string weight,
            float size, Color color, float maxW, float lh = 1.28f)
        {
            var f = Fonts.Get(weight, size);
            using (var brush = new SolidBrush(color)) {
                foreach (string line in Wrap(g, text, f, maxW)) {
                    float w = Measure(g, line, f);
                    g.DrawString(line, f, brush, cx - w / 2, y, StringFormat.GenericTypographic);
                    y += size * lh;
                }
            }
            return y;
        }
        static float TextL(Graphics g, float x, float y, string text, string weight,
            float size, Color color, float maxW, float lh = 1.5f)
        {
            var f = Fonts.Get(weight, size);
            using (var brush = new SolidBrush(color)) {
                foreach (string line in Wrap(g, text, f, maxW)) {
                    g.DrawString(line, f, brush, x, y, StringFormat.GenericTypographic);
                    y += size * lh;
                }
            }
            return y;
        }
        static void Rect(Graphics g, Color c, float x, float y, float w, float h)
        { using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h); }
        static void GoldRule(Graphics g, float cx, float y, Color c)
        { using (var p = new Pen(c, 5)) g.DrawLine(p, cx - 90, y, cx + 90, y); }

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
                    var sil = bw ? Color.FromArgb(90, 90, 90) : Color.FromArgb(70, 110, 88);
                    float cx = box.X + box.Width / 2, cy = box.Y + box.Height * 0.40f;
                    float r = Math.Min(box.Width, box.Height) * 0.17f;
                    using (var b = new SolidBrush(sil)) {
                        g.FillEllipse(b, cx - r, cy - r, r * 2, r * 2);
                        g.FillPie(b, cx - r * 1.9f, cy + r * 0.55f, r * 3.8f, r * 2.85f, 180, 180);
                    }
                    float fs = Math.Max(20, Math.Min(box.Width, box.Height) * 0.075f);
                    var f = Fonts.Get("bold", fs);
                    float lw = Measure(g, label, f);
                    var labRect = new RectangleF(cx - lw / 2 - 16,
                        box.Bottom - Math.Min(box.Width, box.Height) * 0.16f - 8,
                        lw + 32, fs + 22);
                    using (var p = Rounded(labRect, 12))
                    using (var b = new SolidBrush(Color.FromArgb(225, 255, 255, 255)))
                        g.FillPath(b, p);
                    using (var b = new SolidBrush(bw ? Color.FromArgb(40, 40, 40) : Color.FromArgb(25, 70, 45)))
                        g.DrawString(label, f, b, cx - lw / 2, labRect.Y + 8, StringFormat.GenericTypographic);
                }
            }
            g.Restore(state);
        }

        static void FooterStrip(Graphics g, DesignInput d, int w, int h, float height = 46)
        {
            Rect(g, Footer, 0, h - height, w, height);
            string text = d.OrgName + "   ।   " + d.FooterPage;
            float size = height * 0.52f;
            while (size > 16 && Measure(g, text, Fonts.Get("semi", size)) > w - 60) size -= 2;
            TextC(g, w / 2f, h - height + height * 0.20f, text, "semi", size, Color.White, w - 40);
        }

        public static readonly Color MW = Color.FromArgb(4, 30, 17);
        public static readonly Color MW2 = Color.FromArgb(7, 46, 26);
        const int S = 1080;

        static void Chip(Graphics g, string text, Color fill, float x = 28, float y = 84, float size = 34)
        {
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return;
            var f = Fonts.Get("bold", size);
            float cw = Measure(g, text, f);
            using (var p = Rounded(new RectangleF(x, y, cw + 48, size + 34), 16))
            using (var b = new SolidBrush(fill)) g.FillPath(b, p);
            using (var b = new SolidBrush(Color.White))
                g.DrawString(text, f, b, x + 24, y + 12, StringFormat.GenericTypographic);
        }
        static void Bug(Graphics g, DesignInput d, float cx = S - 94, float cy = 94, float dia = 142)
        { DrawLogo(g, d.Logo, cx, cy, dia, ring: Color.White); }
        static void PanelFooter(Graphics g, DesignInput d, int w, int h, bool dark = true)
        {
            using (var p = new Pen(dark ? Color.White : Green, 2))
                g.DrawLine(p, w / 2f - 330, h - 86, w / 2f + 330, h - 86);
            string text = d.OrgName + "  ।  " + d.FooterPage;
            float size = 29;
            while (size > 20 && Measure(g, text, Fonts.Get("semi", size)) > w - 70) size -= 2;
            TextC(g, w / 2f, h - 68, text, "semi", size,
                dark ? Color.FromArgb(205, 228, 215) : Green, w - 40);
        }
        static string TitleLine(DesignInput d)
        { return d.Get("title", "আমীর") + ", " + d.OrgName; }

        // ---- 7 square cards (approved samples, Media Wing system) ----
        public static Bitmap ProgrammeCard(DesignInput d)
        {
            var bmp = Canvas(S, S, MW);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 590), "কর্মসূচির ছবি এখানে বসবে");
                Chip(g, d.Get("chip", "তারিখ এখানে বসবে"), Red);
                Bug(g, d);
                Rect(g, MW, 0, 590, S, S - 590); Rect(g, Gold, 0, 590, S, 6);
                float y = 632;
                y = TextC(g, S / 2f, y, d.Get("title1", "কর্মসূচির শিরোনাম"), "xbold", 62, Color.White, 980);
                y = TextC(g, S / 2f, y + 2, d.Get("title2", "এখানে বসবে"), "black", 78, Yellow, 980);
                y += 16;
                TextC(g, S / 2f, y, "সময়: " + d.Get("datetime", "সময় এখানে বসবে") +
                    "   ।   স্থান: " + d.Get("place", "স্থানের নাম এখানে বসবে"),
                    "bold", 36, Color.FromArgb(220, 238, 228), 1000);
                PanelFooter(g, d, S, S);
            }
            return bmp;
        }

        public static Bitmap QuoteCard(DesignInput d)
        {
            var bmp = Canvas(S, S, MW);
            using (var g = G(bmp)) {
                PhotoBox(g, d, new RectangleF(0, 0, S, 648), "ছবি এখানে বসবে");
                Chip(g, d.Get("chip", "বাঁশখালী, তারিখ এখানে বসবে"), Red);
                Bug(g, d);
                Rect(g, MW, 0, 648, S, S - 648); Rect(g, Gold, 0, 648, S, 6);
                float y = 688;
                y = TextC(g, S / 2f, y, d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে,"), "xbold", 52, Color.White, 980);
                y = TextC(g, S / 2f, y + 2, d.Get("quote2", "দ্বিতীয় লাইন এখানে বসবে”"), "xbold", 52, Color.White, 980);
                y += 20;
                y = TextC(g, S / 2f, y, d.Get("name", "নাম এখানে বসবে"), "black", 50, Gold, 980);
                TextC(g, S / 2f, y + 2, TitleLine(d), "semi", 33, Color.White, 1010);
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
                float y = 556;
                y = TextC(g, S / 2f, y, "শোক বার্তা", "black", 88, Ink, 980);
                using (var p = new Pen(Ink, 4)) g.DrawLine(p, S / 2f - 120, y + 14, S / 2f + 120, y + 14);
                y += 48;
                y = TextC(g, S / 2f, y, d.Get("deceased", "নাম এখানে বসবে") + "-এর ইন্তেকালে গভীর শোক প্রকাশ",
                    "xbold", 44, Ink, 1000);
                y += 14;
                y = TextC(g, S / 2f, y, d.Get("dua",
                    "আল্লাহ তায়ালা মরহুমকে জান্নাতুল ফেরদাউস নসিব করুন। আমীন।"), "med", 34, Grey, 1000);
                y += 22;
                y = TextC(g, S / 2f, y, d.Get("name", "নাম এখানে বসবে"), "black", 44, Green, 980);
                TextC(g, S / 2f, y + 2, d.Get("title", "আমীর") + ", " + Orgs.Branch[d.Org],
                    "semi", 32, Ink, 980);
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
                float y = 600;
                y = TextC(g, S / 2f, y, d.Get("headline", "অভিনন্দন"), "black", 104, Yellow, 980);
                y = TextC(g, S / 2f, y + 8, d.Get("sub", "নতুন দায়িত্ব পাওয়ায় আন্তরিক শুভেচ্ছা"),
                    "xbold", 44, Color.White, 1000);
                y += 24;
                y = TextC(g, S / 2f, y, d.Get("name", "নাম এখানে বসবে"), "black", 54, Color.White, 980);
                TextC(g, S / 2f, y + 4, d.Get("title", "পদবি এখানে বসবে"), "semi", 36,
                    Color.FromArgb(220, 238, 228), 980);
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
                float y = 252;
                y = TextC(g, S / 2f, y, d.Get("occasion", "পবিত্র ঈদুল ফিতর উপলক্ষে"), "semi", 44,
                    Color.FromArgb(255, 232, 180), 900);
                y = TextC(g, S / 2f, y + 18, d.Get("headline", "ঈদ মোবারক"), "serifblack", 150,
                    Color.FromArgb(255, 205, 90), 960);
                using (var p = new Pen(Gold, 5)) g.DrawLine(p, S / 2f - 150, y + 22, S / 2f + 150, y + 22);
                float cx = 745; y = 640;
                y = TextC(g, cx, y, d.Get("name", "নাম এখানে বসবে"), "black", 52, Color.White, 560);
                y = TextC(g, cx, y + 8, d.Get("title", "আমীর") + ", " + Orgs.MainLine[d.Org],
                    "semi", 34, Color.FromArgb(255, 232, 180), 580);
                TextC(g, cx, y, Orgs.Branch[d.Org], "semi", 34, Color.FromArgb(255, 232, 180), 580);
            }
            return bmp;
        }

        static void HeaderBand(Graphics g, DesignInput d, Color band)
        {
            Rect(g, band, 0, 0, S, 250); Rect(g, Gold, 0, 250, S, 6);
            DrawLogo(g, d.Logo, 148, 125, 194);
            TextC(g, 640, 50, Orgs.MainLine[d.Org], "black", 57, Color.White, 780);
            TextC(g, 640, 130, Orgs.Branch[d.Org], "black", 53, Yellow, 780);
        }

        public static Bitmap InvitationPoster(DesignInput d)
        {
            var bmp = Canvas(S, S, Color.White);
            using (var g = G(bmp)) {
                HeaderBand(g, d, Green);
                float y = 292;
                y = TextC(g, S / 2f, y, d.Get("headline", "আমন্ত্রণ"), "black", 88, Red, 980);
                y = TextC(g, S / 2f, y + 6, d.Get("programme", "কর্মসূচির নাম এখানে বসবে"),
                    "xbold", 56, Ink, 1000);
                using (var p = new Pen(Gold, 5)) g.DrawLine(p, S / 2f - 100, y + 18, S / 2f + 100, y + 18);
                y += 56;
                var rows = new[] {
                    new[] { "প্রধান অতিথি", d.Get("chief", "নাম এখানে বসবে") },
                    new[] { "সভাপতি", d.Get("chair", "নাম এখানে বসবে") },
                    new[] { "তারিখ ও সময়", d.Get("datetime", "তারিখ, সময় এখানে বসবে") },
                    new[] { "স্থান", d.Get("place", "স্থানের নাম এখানে বসবে") } };
                foreach (var row in rows) {
                    using (var p = Rounded(new RectangleF(90, y, 270, 64), 12))
                    using (var b = new SolidBrush(Green)) g.FillPath(b, p);
                    TextC(g, 225, y + 9, row[0], "bold", 36, Color.White, 260);
                    var f = Fonts.Get("semi", 38);
                    using (var b = new SolidBrush(Ink))
                        g.DrawString(row[1], f, b, 392, y + 9, StringFormat.GenericTypographic);
                    y += 88;
                }
                y += 2;
                TextC(g, S / 2f, y, d.Get("note", "উপস্থিতির অনুরোধসহ আমন্ত্রণ জানানো হলো (নমুনা লেখা)"),
                    "semi", 33, Grey, 1000);
                FooterStrip(g, d, S, S, 56);
            }
            return bmp;
        }

        public static Bitmap CommitteeCard(DesignInput d)
        {
            var bmp = Canvas(S, S, Color.White);
            using (var g = G(bmp)) {
                HeaderBand(g, d, MW);
                float y = 292;
                y = TextC(g, S / 2f, y, d.Get("headline", "কমিটি ঘোষণা"), "black", 76, Green, 980);
                y = TextC(g, S / 2f, y + 4, d.Get("session", "সেশন এখানে বসবে (নমুনা)"), "bold", 38, Red, 980);
                y += 30;
                string rowsText = d.Get("rows",
                    "নাম এখানে বসবে — আমীর\nনাম এখানে বসবে — নায়েবে আমীর\n" +
                    "নাম এখানে বসবে — সেক্রেটারি\nনাম এখানে বসবে — যুগ্ম সেক্রেটারি\n" +
                    "নাম এখানে বসবে — সাংগঠনিক সম্পাদক\nনাম এখানে বসবে — প্রচার সম্পাদক");
                var lines = rowsText.Replace("\r", "").Split('\n');
                float rowH = lines.Length > 6 ? Math.Min(80, 520f / lines.Length) : 80;
                float fs = rowH >= 80 ? 40 : Math.Max(26, rowH * 0.5f);
                for (int i = 0; i < lines.Length; i++) {
                    string line = lines[i].Trim();
                    if (line.Length == 0) continue;
                    string name = line, title = "";
                    int sep = line.IndexOf('—');
                    if (sep < 0) sep = line.IndexOf('-');
                    if (sep > 0) { name = line.Substring(0, sep).Trim(); title = line.Substring(sep + 1).Trim(); }
                    if (i % 2 == 0)
                        using (var p = Rounded(new RectangleF(80, y - 6, S - 160, rowH - 12), 12))
                        using (var b = new SolidBrush(Color.FromArgb(236, 244, 239))) g.FillPath(b, p);
                    var fn = Fonts.Get("bold", fs);
                    using (var b = new SolidBrush(Ink))
                        g.DrawString(name, fn, b, 120, y + 4, StringFormat.GenericTypographic);
                    if (title.Length > 0) {
                        var ft = Fonts.Get("bold", fs - 2);
                        using (var b = new SolidBrush(Green))
                            g.DrawString(title, ft, b, S - 120 - Measure(g, title, ft), y + 5,
                                StringFormat.GenericTypographic);
                    }
                    y += rowH;
                }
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
                Chip(g, d.Get("chip", "বাঁশখালী, তারিখ এখানে বসবে"), sp.ChipFill);
                Bug(g, d);
                Rect(g, sp.Panel, 0, sp.PhotoH, S, S - sp.PhotoH);
                Rect(g, sp.Accent, 0, sp.PhotoH, S, 6);
                float y = sp.PhotoH + 34;
                string kicker = d.Get("kicker", "");
                if (kicker.Trim().Length > 0) {
                    var f = Fonts.Get("bold", 34);
                    float kw = Measure(g, kicker, f);
                    using (var p = Rounded(new RectangleF(S / 2f - kw / 2 - 26, y, kw + 52, 62), 14))
                    using (var b = new SolidBrush(sp.KickerFill)) g.FillPath(b, p);
                    using (var b = new SolidBrush(Color.White))
                        g.DrawString(kicker, f, b, S / 2f - kw / 2, y + 10, StringFormat.GenericTypographic);
                    y += 84;
                }
                string h1 = d.Get("h1", ""), h2 = d.Get("h2", ""), h3 = d.Get("h3", "");
                if (h1.Trim().Length > 0) y = TextC(g, S / 2f, y, h1, sp.W1, sp.S1, sp.C1, 990) + 4;
                if (h2.Trim().Length > 0) y = TextC(g, S / 2f, y, h2, sp.W2, sp.S2, sp.C2, 990) + 4;
                if (h3.Trim().Length > 0) y = TextC(g, S / 2f, y, h3, sp.W3, sp.S3, sp.C3, 990) + 4;
                string sub = d.Get("sub", "");
                if (sub.Trim().Length > 0) {
                    y += 12;
                    y = TextC(g, S / 2f, y, sub, "semi", 35, Color.FromArgb(220, 238, 228), 1000);
                }
                string name = d.Get("name", "");
                if (name.Trim().Length > 0) {
                    y += 10;
                    TextC(g, S / 2f, y, name + "  ।  " + d.Get("title", ""), "bold", 36, Gold, 1000);
                }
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
                if (d.Photo != null) PhotoBox(g, d, new RectangleF(0, 0, w, photoH), "");
                else PhotoBox(g, d, new RectangleF(0, 0, w, photoH), "বড় ছবি এখানে বসবে");
                DrawLogo(g, d.Logo, w - 100, 100, 156, ring: Color.White);
                Chip(g, d.Get("chip", "বাঁশখালী"), Red, 28, 36, 40);
                Rect(g, MW, 0, photoH, w, h - photoH);
                Rect(g, Red, 0, photoH, w, 8);
                float y = photoH + 40;
                y = TextC(g, w / 2f, y, d.Get("t1", "সড়ক নির্মাণকাজ"), "black", s1, Color.White, w - 80) + 6;
                y = TextC(g, w / 2f, y, d.Get("t2", "পরিদর্শনে"), "black", s2, Yellow, w - 80) + 6;
                string t3 = d.Get("t3", "সংসদ সদস্য");
                if (s3 > 0 && t3.Trim().Length > 0)
                    TextC(g, w / 2f, y, t3, "black", s3, Color.White, w - 80);
                Rect(g, Footer, 0, h - 84, w, 84);
                float size = 42;
                while (size > 24 && Measure(g, d.OrgName, Fonts.Get("bold", size)) > w - 80) size -= 2;
                TextC(g, w / 2f, h - 70, d.OrgName, "bold", size, Color.White, w - 40);
            }
            return bmp;
        }

        /* ---- Video design frames. Overlay versions have transparent
           footage area for FFmpeg compositing; preview versions show a
           placeholder / still photo in the footage area. ---- */
        public static void FootageArea(string type, out int outW, out int outH,
            out int fx, out int fy, out int fw, out int fh)
        {
            if (type == "video-vertical") { outW = 1080; outH = 1920; fx = 0; fy = 430; fw = 1080; fh = 1080; }
            else { outW = 1080; outH = 1080; fx = 0; fy = 0; fw = 1080; fh = (int)(1080 * 0.62); }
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
                string chip = d.Get("chip", "স্থান, তারিখ এখানে বসবে");
                if (chip.Trim().Length > 0) {
                    var f = Fonts.Get("bold", 34);
                    float cw = Measure(g, chip, f);
                    using (var p = Rounded(new RectangleF(24, 24, cw + 44, 68), 16))
                    using (var b = new SolidBrush(Red)) g.FillPath(b, p);
                    using (var b = new SolidBrush(Color.White))
                        g.DrawString(chip, f, b, 46, 36, StringFormat.GenericTypographic);
                }
                DrawLogo(g, d.Logo, S - 92, 92, 140, ring: Color.White);
                Rect(g, Green, 0, footH, S, S - footH);
                Rect(g, Gold, 0, footH, S, 6);
                float y = footH + 44;
                y = TextC(g, S / 2f, y, d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে,"), "xbold", 50, Color.White, 960);
                y = TextC(g, S / 2f, y + 2, d.Get("quote2", "দ্বিতীয় লাইন এখানে বসবে”"), "xbold", 50, Color.White, 960);
                y = TextC(g, S / 2f, y + 22, d.Get("name", "নাম এখানে বসবে"), "black", 48, Gold, 960);
                TextC(g, S / 2f, y + 2, TitleLine(d), "semi", 32, Color.White, 1000);
                using (var p = new Pen(Color.White, 2)) g.DrawLine(p, S / 2f - 320, S - 84, S / 2f + 320, S - 84);
                TextC(g, S / 2f, S - 66, d.OrgName, "semi", 30, Color.FromArgb(210, 230, 218), 1000);
            }
            return bmp;
        }

        public static Bitmap VideoVertical(DesignInput d, bool overlayOnly)
        {
            const int VW = 1080, VH = 1920;
            var bmp = overlayOnly ? Canvas(VW, VH, Color.Transparent) : Canvas(VW, VH, Green);
            using (var g = G(bmp)) {
                Rect(g, Green2, 0, 0, VW, 430);
                DrawLogo(g, d.Logo, VW / 2f, 148, 258);
                TextC(g, VW / 2f, 292, d.Get("headline", "ভিডিওর শিরোনাম এখানে বসবে"),
                    "black", 58, Yellow, 980);
                if (!overlayOnly) {
                    if (d.Photo != null) PhotoBox(g, d, new RectangleF(0, 430, VW, 1080), "");
                    else FootagePlaceholder(g, new RectangleF(0, 430, VW, 1080));
                }
                Rect(g, Green, 0, 1510, VW, VH - 1510);
                Rect(g, Gold, 0, 1510, VW, 6);
                float y = 1560;
                y = TextC(g, VW / 2f, y, d.Get("quote1", "“বক্তব্যের মূল উক্তি এখানে বসবে”"), "xbold", 52, Color.White, 960);
                y = TextC(g, VW / 2f, y + 18, d.Get("name", "নাম এখানে বসবে"), "black", 50, Gold, 960);
                TextC(g, VW / 2f, y + 2, TitleLine(d), "semi", 34, Color.White, 1000);
                Rect(g, Green2, 0, VH - 110, VW, 110);
                TextC(g, VW / 2f, VH - 82, d.Get("date", "তারিখ এখানে বসবে") + "  ।  " + d.OrgName,
                    "semi", 34, Color.FromArgb(210, 230, 218), 1020);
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
                float cx = 950, y = 210;
                y = TextC(g, cx, y, d.Get("t1", "ভিডিওর"), "black", 84, Color.White, 560);
                y = TextC(g, cx, y, d.Get("t2", "শিরোনাম"), "black", 96, Yellow, 560);
                y = TextC(g, cx, y, d.Get("t3", "এখানে বসবে"), "black", 72, Color.White, 560);
                using (var p = Rounded(new RectangleF(cx - 190, y + 26, 380, 70), 14))
                using (var b = new SolidBrush(Red)) g.FillPath(b, p);
                TextC(g, cx, y + 38, d.Get("badge", Orgs.Branch[d.Org]), "bold", 40, Color.White, 360);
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
                y = TextC(g, TW / 2f, y, Orgs.MainLine[d.Org], "black", 104, Color.White, 1700);
                y = TextC(g, TW / 2f, y + 8, Orgs.Branch[d.Org], "black", 84, Yellow, 1700);
                using (var p = new Pen(Gold, 6)) g.DrawLine(p, TW / 2f - 220, y + 34, TW / 2f + 220, y + 34);
                TextC(g, TW / 2f, y + 72, d.Get("programme", "কর্মসূচির নাম এখানে বসবে"),
                    "semi", 48, Color.FromArgb(215, 235, 224), 1600);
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
                float y = 130;
                y = TextC(g, 1450, y, Orgs.MainLine[d.Org], "black", 118, Color.White, 1750);
                y = TextC(g, 1450, y + 10, Orgs.Branch[d.Org], "black", 96, Yellow, 1750);
                TextC(g, 1450, y + 16, d.FooterPage, "semi", 46, Color.FromArgb(215, 235, 224), 1750);
                Rect(g, Gold, 0, 560, AW, 18);
                y = 660;
                var fSemi = Fonts.Get("semi", 52);
                using (var b = new SolidBrush(Ink)) {
                    g.DrawString("স্মারক নং: " + d.Get("memo", "...................."), fSemi, b, 200, y,
                        StringFormat.GenericTypographic);
                    string rt = "তারিখ: " + d.Get("date", "....................");
                    g.DrawString(rt, fSemi, b, AW - 200 - Measure(g, rt, fSemi), y,
                        StringFormat.GenericTypographic);
                }
                y += 190;
                y = TextC(g, AW / 2f, y, d.Get("headline", "বিজ্ঞপ্তি"), "black", 120, Green, 1200);
                using (var p = new Pen(Red, 8)) g.DrawLine(p, AW / 2f - 260, y + 26, AW / 2f + 260, y + 26);
                y += 110;
                string subj = "বিষয়: " + d.Get("subject", "বিজ্ঞপ্তির বিষয় এখানে বসবে");
                float ss = 64;
                while (ss > 34 && Measure(g, subj, Fonts.Get("bold", ss)) > AW - 400) ss -= 2;
                using (var b = new SolidBrush(Ink))
                    g.DrawString(subj, Fonts.Get("bold", ss), b, 200, y, StringFormat.GenericTypographic);
                y += 170;
                y = TextL(g, 200, y, d.Get("body1",
                    "এখানে বিজ্ঞপ্তির মূল লেখা বসবে। সফটওয়্যারে এই জায়গায় আপনি নিজের লেখা লিখবেন, " +
                    "লেখা অনুযায়ী লাইন আপনাআপনি সাজিয়ে যাবে।"), "reg", 58,
                    Color.FromArgb(30, 30, 30), AW - 400, 1.55f);
                string body2 = d.Get("body2", "");
                if (body2.Trim().Length > 0)
                    y = TextL(g, 200, y + 90, body2, "reg", 58, Color.FromArgb(30, 30, 30), AW - 400, 1.55f);
                float sy = Math.Max(y + 160, 2660);
                float sx = AW - 900;
                using (var p = new Pen(Ink, 4)) g.DrawLine(p, sx, sy + 260, sx + 700, sy + 260);
                TextC(g, sx + 350, sy + 286, d.Get("signname", "নাম এখানে বসবে"), "bold", 56, Ink, 700);
                TextC(g, sx + 350, sy + 366, d.Get("signtitle", "আমীর"), "semi", 52, Ink, 700);
                TextC(g, sx + 350, sy + 436, d.OrgName, "semi", 46, Grey, 760);
                Rect(g, Footer, 0, AH - 170, AW, 170);
                TextC(g, AW / 2f, AH - 122, d.OrgName + "   ।   " + d.FooterPage,
                    "semi", 50, Color.White, AW - 200);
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
                case "video-square": return VideoSquare(d, false);
                case "video-vertical": return VideoVertical(d, false);
                case "thumbnail": return Thumbnail(d);
                case "thumbnail-square": return ThumbnailSized(d, 1080, 1080, 600, 84, 76, 0);
                case "thumbnail-portrait": return ThumbnailSized(d, 1080, 1350, 780, 88, 96, 88);
                case "thumbnail-reels": return ThumbnailSized(d, 1080, 1920, 1150, 92, 104, 92);
                case "titlecard": return TitleCard(d);
                case "notice": return NoticeA4(d);
                default: return GenericSquare(Catalog.MapOldId(type), d);
            }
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
