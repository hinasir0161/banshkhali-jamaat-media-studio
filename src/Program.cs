using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace BanshkhaliJamaatStudio
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    public class FieldDef
    {
        public string Key, Label;
        public bool Multiline, IsTitle;
        public FieldDef(string k, string l, bool multi = false, bool title = false)
        { Key = k; Label = l; Multiline = multi; IsTitle = title; }
    }
    public class TypeDef
    {
        public string Id, Name, Module;
        public FieldDef[] Fields;
        public bool HasPhoto = true;
        public TypeDef(string id, string name, string module, params FieldDef[] f)
        { Id = id; Name = name; Module = module; Fields = f; }
    }

    public static class Catalog
    {
        public static readonly TypeDef[] Types = {
            new TypeDef("programme", "কর্মসূচি কার্ড", "card",
                new FieldDef("title1", "শিরোনাম (প্রথম লাইন)"),
                new FieldDef("title2", "শিরোনাম (লাল বড় লাইন)"),
                new FieldDef("datetime", "তারিখ ও সময়"),
                new FieldDef("place", "স্থান")),
            new TypeDef("quote", "বক্তব্য কার্ড", "card",
                new FieldDef("quote1", "উক্তি (প্রথম লাইন)"),
                new FieldDef("quote2", "উক্তি (লাল লাইন)"),
                new FieldDef("name", "নাম"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("quote-square", "বক্তব্য কার্ড (বর্গ)", "card",
                new FieldDef("quote1", "উক্তি (প্রথম লাইন)"),
                new FieldDef("quote2", "উক্তি (লাল লাইন)"),
                new FieldDef("name", "নাম"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("condolence", "শোক বার্তা", "card",
                new FieldDef("deceased", "মরহুমের নাম"),
                new FieldDef("dua", "দোয়ার লাইন", multi: true),
                new FieldDef("name", "শোক প্রকাশকারীর নাম"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("congratulations", "অভিনন্দন কার্ড", "card",
                new FieldDef("headline", "শিরোনাম"),
                new FieldDef("sub", "শুভেচ্ছা লাইন"),
                new FieldDef("name", "নাম"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("greetings", "শুভেচ্ছা কার্ড", "card",
                new FieldDef("occasion", "উপলক্ষ"),
                new FieldDef("headline", "বড় শিরোনাম"),
                new FieldDef("name", "নাম"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("invitation", "আমন্ত্রণ পোস্টার", "card",
                new FieldDef("headline", "শিরোনাম"),
                new FieldDef("programme", "কর্মসূচির নাম"),
                new FieldDef("chief", "প্রধান অতিথি"),
                new FieldDef("chair", "সভাপতি"),
                new FieldDef("datetime", "তারিখ ও সময়"),
                new FieldDef("place", "স্থান"),
                new FieldDef("note", "নিচের লাইন")) { HasPhoto = false },
            new TypeDef("video-square", "ভিডিও বর্গ (১:১)", "video",
                new FieldDef("quote1", "উক্তি (প্রথম লাইন)"),
                new FieldDef("quote2", "উক্তি (দ্বিতীয় লাইন)"),
                new FieldDef("name", "নাম"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("chip", "স্থান, তারিখ (লাল চিপ)")),
            new TypeDef("video-vertical", "ভিডিও রিলস (৯:১৬)", "video",
                new FieldDef("headline", "শিরোনাম"),
                new FieldDef("quote1", "উক্তি"),
                new FieldDef("name", "নাম"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ")),
            new TypeDef("thumbnail", "ভিডিও থাম্বনেইল", "card",
                new FieldDef("t1", "শিরোনাম লাইন ১"),
                new FieldDef("t2", "শিরোনাম লাইন ২ (হলুদ)"),
                new FieldDef("t3", "শিরোনাম লাইন ৩"),
                new FieldDef("badge", "লাল ব্যাজের লেখা")),
            new TypeDef("titlecard", "টাইটেল কার্ড", "card",
                new FieldDef("programme", "কর্মসূচির নাম")) { HasPhoto = false },
            new TypeDef("notice", "A4 বিজ্ঞপ্তি", "notice",
                new FieldDef("memo", "স্মারক নং"),
                new FieldDef("date", "তারিখ"),
                new FieldDef("headline", "শিরোনাম"),
                new FieldDef("subject", "বিষয়"),
                new FieldDef("body1", "মূল লেখা (প্রথম অনুচ্ছেদ)", multi: true),
                new FieldDef("body2", "দ্বিতীয় অনুচ্ছেদ", multi: true),
                new FieldDef("signname", "স্বাক্ষরকারীর নাম"),
                new FieldDef("signtitle", "স্বাক্ষরকারীর পদবি", title: true)) { HasPhoto = false },
        };
        public static TypeDef ById(string id)
        {
            foreach (var t in Types) if (t.Id == id) return t;
            return Types[0];
        }
    }

    public partial class MainForm : Form
    {
        readonly string _baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string SettingsPath { get { return Path.Combine(_baseDir, "settings.ini"); } }
        string TitlesPath { get { return Path.Combine(_baseDir, "data", "titles.json"); } }
        string RecentPath { get { return Path.Combine(_baseDir, "data", "recent.json"); } }
        Dictionary<string, string> _settings;
        TitleStoreData _titles;
        int _org;
        Image _defaultLogo;
        readonly Dictionary<int, Image> _orgLogos = new Dictionary<int, Image>();

        Panel _nav, _content;
        ComboBox _orgCombo;
        Label _orgLabel;

        // maker state
        TypeDef _type;
        readonly Dictionary<string, TextBox> _boxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, ComboBox> _titleCombos = new Dictionary<string, ComboBox>();
        PictureBox _preview;
        Image _photo;
        string _photoPath = "";
        double _zoom = 1, _offX = 0, _offY = 0;
        bool _dragging; Point _dragStart; double _dragOffX, _dragOffY;
        string _videoPath = "";
        double _videoDuration = 0; bool _videoHasAudio = false;
        TextBox _trimStart, _trimEnd;
        Label _videoInfo;
        CheckBox _smallUpload;
        ProgressBar _progress;
        Button _exportBtn, _cancelBtn;
        Process _ffmpegProc;
        string _projectPath = "";

        public MainForm()
        {
            Text = "Banshkhali Jamaat Media Studio v" + AppInfo.Version;
            Width = 1180; Height = 760;
            MinimumSize = new Size(980, 640);
            Font = new Font("Segoe UI", 10f);
            BackColor = Color.FromArgb(244, 246, 244);
            _settings = IniFile.Load(SettingsPath);
            _titles = TitleStore.LoadOrSeed(TitlesPath);
            int.TryParse(IniFile.Get(_settings, "DefaultOrg", "0"), out _org);
            if (_org < 0 || _org > 2) _org = 0;
            _defaultLogo = LoadEmbeddedLogo();
            BuildShell();
            ShowHome();
        }

        Image LoadEmbeddedLogo()
        {
            try {
                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("logo.png"))
                using (var ms = new MemoryStream()) {
                    s.CopyTo(ms); ms.Position = 0;
                    return Image.FromStream(ms);
                }
            } catch { return null; }
        }
        Image OrgLogo(int org)
        {
            Image img;
            if (_orgLogos.TryGetValue(org, out img)) return img;
            string custom = IniFile.Get(_settings, "Logo" + org, "");
            if (custom.Length > 0) {
                string p = Path.IsPathRooted(custom) ? custom : Path.Combine(_baseDir, custom);
                if (File.Exists(p)) {
                    try { img = Image.FromFile(p); _orgLogos[org] = img; return img; } catch { }
                }
            }
            return _defaultLogo;
        }
        string PageName(int org)
        { return IniFile.Get(_settings, "PageName" + org, ""); }
        void SaveSettings() { IniFile.Save(SettingsPath, _settings); }
        void SaveTitles() { JsonStore.Save(TitlesPath, _titles); }

        Button NavButton(string text, EventHandler onClick)
        {
            var b = new Button {
                Text = text, Dock = DockStyle.Top, Height = 42,
                FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10.5f), ForeColor = Color.White,
                BackColor = Renderer.Green, Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += onClick;
            return b;
        }

        void BuildShell()
        {
            _nav = new Panel { Dock = DockStyle.Left, Width = 230, BackColor = Renderer.Green };
            var title = new Label {
                Text = "বাঁশখালী জামায়াত\nমিডিয়া স্টুডিও", Dock = DockStyle.Top, Height = 74,
                ForeColor = Color.White, Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };
            _orgLabel = new Label {
                Dock = DockStyle.Top, Height = 30, ForeColor = Renderer.Yellow,
                Font = new Font("Segoe UI", 9.5f), TextAlign = ContentAlignment.MiddleCenter
            };
            _orgCombo = new ComboBox {
                Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Height = 30
            };
            _orgCombo.Items.AddRange(Orgs.Names);
            _orgCombo.SelectedIndex = _org;
            _orgCombo.SelectedIndexChanged += (s, e) => {
                _org = _orgCombo.SelectedIndex;
                _settings["DefaultOrg"] = _org.ToString(); SaveSettings();
                _orgLabel.Text = Orgs.Names[_org];
                if (_type != null) { BuildMaker(_type, keepFields: true); }
            };
            _orgLabel.Text = Orgs.Names[_org];
            var version = new Label {
                Text = "v" + AppInfo.Version, Dock = DockStyle.Bottom, Height = 26,
                ForeColor = Color.FromArgb(190, 220, 200), TextAlign = ContentAlignment.MiddleCenter
            };
            _nav.Controls.Add(version);
            _nav.Controls.Add(NavButton("⚙  Settings", (s, e) => ShowSettings()));
            _nav.Controls.Add(NavButton("📄  A4 বিজ্ঞপ্তি", (s, e) => BuildMaker(Catalog.ById("notice"))));
            _nav.Controls.Add(NavButton("🎬  ভিডিও", (s, e) => BuildMaker(Catalog.ById("video-square"))));
            _nav.Controls.Add(NavButton("🖼  ফটোকার্ড", (s, e) => BuildMaker(Catalog.ById("programme"))));
            _nav.Controls.Add(NavButton("🏠  হোম", (s, e) => ShowHome()));
            _nav.Controls.Add(_orgCombo);
            _nav.Controls.Add(_orgLabel);
            _nav.Controls.Add(title);
            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
            Controls.Add(_content);
            Controls.Add(_nav);
        }

        void ClearContent()
        {
            _type = null;
            _boxes.Clear(); _titleCombos.Clear();
            _content.Controls.Clear();
        }
        Label Heading(string text, int y)
        {
            var l = new Label {
                Text = text, Location = new Point(24, y), AutoSize = true,
                Font = new Font("Segoe UI", 16f, FontStyle.Bold), ForeColor = Renderer.Green
            };
            _content.Controls.Add(l);
            return l;
        }
        Button ActionButton(string text, int x, int y, int w, EventHandler onClick, bool primary = false)
        {
            var b = new Button {
                Text = text, Location = new Point(x, y), Width = w, Height = 38,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                BackColor = primary ? Renderer.Green : Color.White,
                ForeColor = primary ? Color.White : Renderer.Green,
                Font = new Font("Segoe UI", 10.5f, primary ? FontStyle.Bold : FontStyle.Regular)
            };
            b.FlatAppearance.BorderColor = Renderer.Green;
            b.Click += onClick;
            _content.Controls.Add(b);
            return b;
        }

        void ShowHome()
        {
            ClearContent();
            Heading("হোম — " + Orgs.Names[_org], 18);
            var info = new Label {
                Text = "কেন্দ্রীয় অফিসিয়াল স্টাইলে ফটোকার্ড, ভিডিও ও বিজ্ঞপ্তি বানান। " +
                       "বাম দিক থেকে সংগঠন বেছে নিন, তারপর ডিজাইন বেছে নিন।",
                Location = new Point(24, 58), Width = 860, Height = 40
            };
            _content.Controls.Add(info);
            int y = 112;
            foreach (string module in new[] { "card", "video", "notice" }) {
                var h = new Label {
                    Text = module == "card" ? "ফটোকার্ড" : module == "video" ? "ভিডিও" : "বিজ্ঞপ্তি",
                    Location = new Point(24, y), AutoSize = true,
                    Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Renderer.Green2
                };
                _content.Controls.Add(h); y += 34;
                int x = 24;
                foreach (var t in Catalog.Types) {
                    if (t.Module != module) continue;
                    var captured = t;
                    var b = new Button {
                        Text = t.Name, Location = new Point(x, y), Width = 196, Height = 56,
                        FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                        ForeColor = Renderer.Green, Cursor = Cursors.Hand,
                        Font = new Font("Segoe UI", 10.5f)
                    };
                    b.FlatAppearance.BorderColor = Renderer.Gold;
                    b.Click += (s, e) => BuildMaker(captured);
                    _content.Controls.Add(b);
                    x += 208;
                    if (x > 860) { x = 24; y += 66; }
                }
                y += 78;
            }
            var rh = new Label {
                Text = "সাম্প্রতিক প্রজেক্ট", Location = new Point(24, y), AutoSize = true,
                Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Renderer.Green2
            };
            _content.Controls.Add(rh); y += 34;
            var recents = RecentStore.List(RecentPath);
            if (recents.Count == 0) {
                _content.Controls.Add(new Label {
                    Text = "এখনো কোনো প্রজেক্ট সেভ করা হয়নি।", Location = new Point(24, y), AutoSize = true
                });
            }
            foreach (var r in recents) {
                var captured = r;
                var b = new Button {
                    Text = r.Label + "   (" + r.When + ")",
                    Location = new Point(24, y), Width = 640, Height = 34,
                    FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                    TextAlign = ContentAlignment.MiddleLeft, Cursor = Cursors.Hand
                };
                b.FlatAppearance.BorderColor = Color.LightGray;
                b.Click += (s, e) => OpenProject(captured.Path);
                _content.Controls.Add(b);
                y += 42;
            }
        }
    }
}
