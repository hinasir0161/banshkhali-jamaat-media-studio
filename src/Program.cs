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
        static string BaseDir
        { get { return AppDomain.CurrentDomain.BaseDirectory; } }

        /* Global safety net (v0.6.0 C-07): any unexpected error shows a
           Bengali message and is written to error-log.txt instead of
           crashing silently with unsaved work lost. */
        static void ReportFatal(string context, Exception ex, bool exiting)
        {
            ErrorLog.Append(BaseDir, context, ex);
            try {
                MessageBox.Show(
                    "একটি সমস্যা হয়েছে। সফটওয়্যারটি বন্ধ হয়ে যেতে পারে।\n"
                    + "বিস্তারিত error-log.txt ফাইলে লেখা হয়েছে — "
                    + "সমস্যা আবার হলে ওই ফাইলটি পাঠাবেন।\n\n"
                    + (ex == null ? "" : ex.Message),
                    "সমস্যা হয়েছে", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            } catch { }
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(
                UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, e) =>
                ReportFatal("UI thread", e.Exception, false);
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
                ReportFatal("Unhandled", e.ExceptionObject as Exception, true);
            try {
                Application.Run(new MainForm());
            } catch (Exception ex) {
                ReportFatal("Main", ex, true);
            }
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
        readonly Dictionary<string, DateTimePicker> _datePickers =
            new Dictionary<string, DateTimePicker>();
        bool _titleTouched;
        PictureBox _preview;
        Image _photo;
        string _photoPath = "";
        double _zoom = 1, _offX = 0, _offY = 0;
        bool _dragging; Point _dragStart; double _dragOffX, _dragOffY;
        string _videoPath = "";
        // v0.4.0 video editor state
        readonly List<ClipItem> _clips = new List<ClipItem>();
        VideoOptionsData _videoOpt = new VideoOptionsData();
        ListBox _clipList;
        TextBox _trimStart, _trimEnd, _titleDurBox, _outroDurBox;
        Label _totalDurLabel, _etaLabel, _previewTimeLabel;
        CheckBox _muteCheck, _loudnormCheck, _fadeCheck, _animCheck, _logoCheck;
        // v0.7.0 multi-speaker + timing state
        readonly List<SpeakerEntry> _speakers = new List<SpeakerEntry>();
        bool _speakersFromProject;
        ListBox _speakerList;
        TextBox _speakerName, _speakerStart, _speakerDur, _headlineDurBox;
        ComboBox _speakerTitle;
        Label _speakerWarn, _timingLabel;
        CheckBox _tickerCheck, _shineCheck, _strapCheck, _introCheck, _outroCheck;
        string _previewSignature = "";
        ComboBox _fillCombo, _qualityCombo, _logoPosCombo, _logoSizeCombo, _rotateCombo;
        TrackBar _volumeBar, _seekBar;
        ProgressBar _progress;
        Button _exportBtn, _cancelBtn, _playBtn, _openFolderBtn;
        ExportSession _exportSession;
        bool _onSettings;
        bool _updateBusy;
        readonly System.Collections.Generic.List<Control> _exportLockedControls =
            new System.Collections.Generic.List<Control>();
        System.Collections.Generic.Dictionary<string, TextBox> _settingsBoxes;
        ComboBox _settingsSizeCombo;
        string _lastExportPath = "";
        // preview player (WMP ActiveX with frame-preview fallback)
        Panel _previewPanel;
        Control _wmpHost;
        object _wmpOcx;
        bool _wmpOk, _previewPlaying, _seekDragging;
        System.Windows.Forms.Timer _previewTimer;
        double _previewPos = 0;
        int _previewClipIndex = -1;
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
            FormClosing += (sender, e) => {
                if (ExportGuard.IsRunning) {
                    e.Cancel = true;
                    MessageBox.Show("ভিডিও এক্সপোর্ট চলছে। আগে এক্সপোর্ট শেষ হতে দিন "
                        + "অথবা \"বাতিল\" চাপুন, তারপর সফটওয়্যার বন্ধ করুন।");
                }
            };
            string recovery = JsonStore.TakeRecoveryMessage();
            if (!string.IsNullOrEmpty(recovery))
                MessageBox.Show(recovery, "তথ্য ফিরিয়ে আনা হয়েছে");
        }

        /* Navigation/design/org switch is locked while an export runs
           (v0.6.0 C-02) — shared state can never be corrupted. */
        bool BlockedByExport()
        {
            if (!ExportGuard.IsRunning) return false;
            MessageBox.Show("ভিডিও এক্সপোর্ট চলছে। এক্সপোর্ট শেষ হলে বা বাতিল করলে "
                + "আবার অন্য কাজ করা যাবে।");
            return true;
        }
        void SetExportLock(bool locked, Control keepEnabled)
        {
            if (_nav != null) _nav.Enabled = !locked;
            if (locked) {
                _exportLockedControls.Clear();
                foreach (Control c in _content.Controls) {
                    if (c == keepEnabled || !c.Enabled) continue;
                    c.Enabled = false;
                    _exportLockedControls.Add(c);
                }
                if (_previewTimer != null) _previewTimer.Stop();
                if (_wmpOk && _wmpOcx != null) {
                    try {
                        CallMethod(GetProp(_wmpOcx, "controls"), "pause");
                        _previewPlaying = false;
                        if (_playBtn != null) _playBtn.Text = "▶ চালান";
                    } catch { }
                }
            } else {
                foreach (var c in _exportLockedControls)
                    try { c.Enabled = true; } catch { }
                _exportLockedControls.Clear();
                if (_previewTimer != null && _previewPanel != null)
                    _previewTimer.Start();
            }
        }
        /* BeginInvoke that never throws if the form is closing. */
        void UiInvoke(Action action)
        {
            try {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(action);
            } catch { }
        }

        Image LoadEmbeddedLogo()
        {
            try {
                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("logo.png"))
                using (var ms = new MemoryStream()) {
                    s.CopyTo(ms); ms.Position = 0;
                    using (var img = Image.FromStream(ms))
                        return new Bitmap(img); // standalone, no stream lifetime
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
                    try {
                        img = LoadImageUnlocked(p);
                        _orgLogos[org] = img; return img;
                    } catch { }
                }
            }
            return _defaultLogo;
        }
        /* Load an image without locking its file (stream copy), so it
           can be replaced/deleted while shown (v0.6.0 C-05). */
        internal static Image LoadImageUnlocked(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var ms = new MemoryStream()) {
                fs.CopyTo(ms); ms.Position = 0;
                using (var img = Image.FromStream(ms))
                    return new Bitmap(img);
            }
        }
        string PageName(int org)
        { return IniFile.Get(_settings, "PageName" + org, ""); }
        bool SaveSettings()
        {
            try { IniFile.Save(SettingsPath, _settings); return true; }
            catch (Exception ex) {
                ErrorLog.Append(_baseDir, "SaveSettings", ex);
                MessageBox.Show("Settings সেভ করা যায়নি: " + ex.Message
                    + "\nফোল্ডারে লেখার অনুমতি আছে কিনা দেখুন।");
                return false;
            }
        }
        bool SaveTitles()
        {
            try { JsonStore.Save(TitlesPath, _titles); return true; }
            catch (Exception ex) {
                ErrorLog.Append(_baseDir, "SaveTitles", ex);
                MessageBox.Show("পদবির তালিকা সেভ করা যায়নি: " + ex.Message
                    + "\nফোল্ডারে লেখার অনুমতি আছে কিনা দেখুন।");
                return false;
            }
        }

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
                Dock = DockStyle.Top, Height = 30, ForeColor = Renderer.Gold,
                Font = new Font("Segoe UI", 9.5f), TextAlign = ContentAlignment.MiddleCenter
            };
            _orgCombo = new ComboBox {
                Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Height = 30
            };
            _orgCombo.Items.AddRange(Orgs.Names);
            _orgCombo.SelectedIndex = _org;
            _orgCombo.SelectedIndexChanged += (s, e) => {
                if (ExportGuard.IsRunning) {
                    // nav is disabled during export; defence in depth
                    _orgCombo.SelectedIndex = _org;
                    return;
                }
                _org = _orgCombo.SelectedIndex;
                _settings["DefaultOrg"] = _org.ToString(); SaveSettings();
                _orgLabel.Text = Orgs.Names[_org];
                if (_type != null) { BuildMaker(_type, keepFields: true); }
                else if (_onSettings) {
                    // rebuild so the title list always matches the org (C-03),
                    // keeping unsaved settings edits
                    HarvestSettingsBoxes();
                    ShowSettings();
                }
            };
            _orgLabel.Text = Orgs.Names[_org];
            var version = new Label {
                Text = "v" + AppInfo.Version, Dock = DockStyle.Bottom, Height = 26,
                ForeColor = Color.FromArgb(190, 220, 200), TextAlign = ContentAlignment.MiddleCenter
            };
            _nav.Controls.Add(version);
            _nav.Controls.Add(NavButton("⚙  Settings", (s, e) => ShowSettings()));
            _nav.Controls.Add(NavButton("📄  A4 বিজ্ঞপ্তি", (s, e) => BuildMaker(Catalog.ById("notice-meeting"))));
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
            StopPreview();
            _onSettings = false;
            _settingsBoxes = null; _settingsSizeCombo = null;
            _type = null;
            _boxes.Clear(); _titleCombos.Clear(); _datePickers.Clear();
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
            if (BlockedByExport()) return;
            ClearContent();
            Heading("হোম — " + Orgs.Names[_org], 18);
            var info = new Label {
                Text = "কেন্দ্রীয় অফিসিয়াল স্টাইলে ৩০টি বর্গ ডিজাইন (সংবাদ, কর্মসূচি, কার্ড, থাম্বনেইল), ভিডিও ও বিজ্ঞপ্তি বানান। " +
                       "বাম দিক থেকে সংগঠন বেছে নিন, তারপর ডিজাইন বেছে নিন।",
                Location = new Point(24, 58), Width = 860, Height = 40
            };
            _content.Controls.Add(info);
            int y = 112;
            foreach (string group in Catalog.Groups) {
                var h = new Label {
                    Text = group,
                    Location = new Point(24, y), AutoSize = true,
                    Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Renderer.Green2
                };
                _content.Controls.Add(h); y += 34;
                int x = 24;
                foreach (var t in Catalog.Types) {
                    if (t.Group != group) continue;
                    var captured = t;
                    var b = new Button {
                        Text = t.Name, Location = new Point(x, y), Width = 196, Height = 56,
                        FlatStyle = FlatStyle.Flat, BackColor = Color.White,
                        ForeColor = Renderer.Green, Cursor = Cursors.Hand,
                        Font = new Font("Segoe UI", 10.5f)
                    };
                    b.FlatAppearance.BorderColor = Renderer.Gold;
                    b.Click += (s2, e) => BuildMaker(captured);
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
                    Text = (r.Label ?? "") + "   (" + (r.When ?? "") + ")",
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
