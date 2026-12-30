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

        static Mutex _instanceMutex;
        /* Released just before the update restart launches the new
           exe, so the fresh copy never trips the guard. */
        internal static void ReleaseSingleInstance()
        {
            try {
                if (_instanceMutex != null) {
                    _instanceMutex.ReleaseMutex();
                    _instanceMutex.Dispose();
                    _instanceMutex = null;
                }
            } catch { }
        }
        /* If launching the updated exe fails after the mutex was
           released, take it back so this copy stays the only one. */
        internal static void ReacquireSingleInstance()
        {
            try {
                if (_instanceMutex == null) {
                    _instanceMutex = new Mutex(false,
                        SingleInstance.MutexName);
                    _instanceMutex.WaitOne(0);
                }
            } catch { }
        }

        [STAThread]
        static void Main()
        {
            // single instance (v0.8.0): a second launch warns in
            // Bengali instead of opening a duplicate window. The short
            // wait covers the update-restart race.
            bool acquired = false;
            try {
                _instanceMutex = new Mutex(false, SingleInstance.MutexName);
                acquired = _instanceMutex.WaitOne(SingleInstance.WaitMs);
            } catch { acquired = true; } // never block on guard failure
            if (!SingleInstance.MayRun(acquired)) {
                MessageBox.Show(
                    "সফটওয়্যারটি ইতিমধ্যে খোলা আছে।\n"
                    + "আগের জানালাটি ব্যবহার করুন — দুটি কপি একসঙ্গে চললে "
                    + "সেভ করা তথ্য গণ্ডগোল হতে পারে।",
                    "ইতিমধ্যে খোলা আছে", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            /* Audit C2/M18: an update interrupted mid-swap left a
               journal — roll back from its backup before anything
               (ffmpeg, settings) is used, and tell the user. */
            string journalMessage = null;
            try { journalMessage = UpdateCore.CheckUpdateJournal(BaseDir); }
            catch (Exception ex) {
                ErrorLog.Append(BaseDir, "CheckUpdateJournal", ex);
            }
            if (!string.IsNullOrEmpty(journalMessage))
                MessageBox.Show(journalMessage, "আপডেট",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Application.AddMessageFilter(new WheelGuardFilter());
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

    /* v0.9.5: intercept WM_MOUSEWHEEL over value controls
       (dropdown/numeric/volume/date) and redirect it to the
       scrollable ancestor, so scrolling the page never silently
       changes an option or the volume. Open dropdowns scroll. */
    class WheelGuardFilter : IMessageFilter
    {
        const int WM_MOUSEWHEEL = 0x020A;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr hWnd, int msg,
            IntPtr wParam, IntPtr lParam);
        public bool PreFilterMessage(ref Message m)
        {
            if (m.Msg != WM_MOUSEWHEEL) return false;
            try {
                Control c = Control.FromHandle(m.HWnd);
                Control hit = c;
                while (hit != null
                    && !WheelGuard.ShouldBlock(hit.GetType().Name,
                        hit is ComboBox && ((ComboBox)hit).DroppedDown))
                    hit = hit.Parent;
                if (hit == null) return false;
                if (hit is ComboBox && ((ComboBox)hit).DroppedDown)
                    return false;
                // redirect to nearest scrollable ancestor (page scroll)
                Control p = hit.Parent;
                while (p != null && !(p is ScrollableControl
                        && ((ScrollableControl)p).AutoScroll))
                    p = p.Parent;
                if (p != null && p.IsHandleCreated)
                    SendMessage(p.Handle, WM_MOUSEWHEEL, m.WParam, m.LParam);
                return true; // swallow: value must not change
            } catch { return false; }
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
        /* Maker sets this while it changes the org combo itself, so
           the handler does not rebuild a second time (v0.9.0 M-10). */
        bool _suppressOrgHandler;
        Image _defaultLogo;
        readonly Dictionary<int, Image> _orgLogos = new Dictionary<int, Image>();
        /* Cached logo source file + its write ticks per org, so a
           logo file replaced on disk is reloaded instead of serving
           the stale bitmap forever (v0.9.0 M-21/m-21). */
        readonly Dictionary<int, string> _orgLogoPaths =
            new Dictionary<int, string>();
        readonly Dictionary<int, long> _orgLogoTicks =
            new Dictionary<int, long>();
        bool _startupUpdateChecking;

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
        /* Set only by the update-restart path: FormClosing then
           exits silently (no ConfirmLeave prompt that could be
           cancelled into two running instances — audit C2). */
        bool _restartingAfterUpdate;
        readonly System.Collections.Generic.List<Control> _exportLockedControls =
            new System.Collections.Generic.List<Control>();
        System.Collections.Generic.Dictionary<string, TextBox> _settingsBoxes;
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
            Width = 1280; Height = 800;
            MinimumSize = new Size(1024, 640);
            Font = new Font("Segoe UI", 10f);
            BackColor = Renderer.Paper;
            AutoScaleMode = AutoScaleMode.Dpi;
            KeyPreview = true;
            KeyDown += (sender, e) => {
                if (!e.Control || _type == null) return;
                if (_updateBusy || UpdateGuard.IsRunning) {
                    e.SuppressKeyPress = true;
                    MessageBox.Show("আপডেট চলছে — আপডেট শেষ না হওয়া পর্যন্ত"
                        + " অন্য কাজ করা যাবে না।");
                    return;
                }
                if (e.KeyCode == Keys.S) {
                    e.SuppressKeyPress = true;
                    SaveProject();
                } else if (e.KeyCode == Keys.E) {
                    e.SuppressKeyPress = true;
                    if (_type.Module == "video") ExportVideo();
                    else if (_type.Module == "notice") ExportNoticePdf();
                    else ExportImage(".png");
                }
            };
            _settings = IniFile.Load(SettingsPath);
            _titles = TitleStore.LoadOrSeed(TitlesPath);
            int.TryParse(IniFile.Get(_settings, "DefaultOrg", "0"), out _org);
            if (_org < 0 || _org > 2) _org = 0;
            _defaultLogo = LoadEmbeddedLogo();
            BuildShell();
            ShowHome();
            StartStartupHousekeeping();
            FormClosing += (sender, e) => {
                if (_restartingAfterUpdate) return; // update restart
                if (_updateBusy || UpdateGuard.IsRunning) {
                    e.Cancel = true;
                    MessageBox.Show("আপডেট চলছে। মাঝপথে বন্ধ করলে"
                        + " সফটওয়্যার নষ্ট হতে পারে — আপডেট শেষ হলে"
                        + " সফটওয়্যার নিজে থেকেই আবার চালু হবে।");
                    return;
                }
                if (ExportGuard.IsRunning) {
                    e.Cancel = true;
                    MessageBox.Show("ভিডিও এক্সপোর্ট চলছে। আগে এক্সপোর্ট শেষ হতে দিন "
                        + "অথবা \"বাতিল\" চাপুন, তারপর সফটওয়্যার বন্ধ করুন।");
                    return;
                }
                if (!ConfirmLeave()) e.Cancel = true;
            };
            string recovery = JsonStore.TakeRecoveryMessage();
            if (!string.IsNullOrEmpty(recovery))
                MessageBox.Show(recovery, "তথ্য ফিরিয়ে আনা হয়েছে");
        }

        /* Navigation/design/org switch is locked while an export OR
           an update runs (v0.6.0 C-02, audit C2) — shared state and
           the install folder can never be corrupted mid-swap. Every
           navigation entry point (home, maker, settings, org
           switch) must consult this / UpdateGuard.IsRunning. */
        bool BlockedByExport()
        {
            if (_updateBusy || UpdateGuard.IsRunning) {
                MessageBox.Show("আপডেট চলছে — আপডেট শেষ না হওয়া পর্যন্ত"
                    + " অন্য কাজ করা যাবে না।");
                return true;
            }
            if (!ExportGuard.IsRunning) return false;
            MessageBox.Show("ভিডিও এক্সপোর্ট চলছে। এক্সপোর্ট শেষ হলে বা বাতিল করলে "
                + "আবার অন্য কাজ করা যাবে।");
            return true;
        }
        /* Hard UI lock for the whole update (check/download/swap):
           nav (incl. org combo) and every content control disabled,
           so export/navigation cannot even be started. Settings
           drives this via SetUpdateBusy; export cannot be running
           at the same time, so the shared lock list is safe. */
        void SetUpdateLock(bool locked)
        {
            if (_nav != null) _nav.Enabled = !locked;
            if (locked) {
                _exportLockedControls.Clear();
                if (_content != null)
                    LockControlsRecursive(_content, null);
            } else {
                // an export that somehow started owns the lock now;
                // its finish path unlocks (never unlock under it)
                if (ExportGuard.IsRunning) return;
                foreach (var c in _exportLockedControls)
                    try { c.Enabled = true; } catch { }
                _exportLockedControls.Clear();
            }
        }
        void SetExportLock(bool locked, Control keepEnabled)
        {
            // never unlock the UI under a running update (audit C2)
            if (!locked && (_updateBusy || UpdateGuard.IsRunning))
                return;
            if (_nav != null) _nav.Enabled = !locked;
            if (locked) {
                _exportLockedControls.Clear();
                LockControlsRecursive(_content, keepEnabled);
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
        void LockControlsRecursive(Control parent, Control keepEnabled)
        {
            foreach (Control c in parent.Controls) {
                if (c == keepEnabled) continue;
                if (c is Label) continue; // status text stays readable
                if (c.HasChildren) LockControlsRecursive(c, keepEnabled);
                else if (c.Enabled) {
                    c.Enabled = false;
                    _exportLockedControls.Add(c);
                }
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

        /* Startup housekeeping (v0.9.0 m-18): prune old update
           backups and, at most once per 24h, check for a newer
           version in the background. Never blocks startup, never
           prompts during an export, silent when offline. */
        void StartStartupHousekeeping()
        {
            bool checkDue = true;
            DateTime last;
            if (DateTime.TryParse(
                    IniFile.Get(_settings, "LastUpdateCheck", ""),
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind,
                    out last)) {
                TimeSpan age = DateTime.UtcNow - last.ToUniversalTime();
                // audit M17: a future-dated stamp (clock skew) must
                // not suppress checks forever
                if (age >= TimeSpan.Zero && age < TimeSpan.FromHours(24))
                    checkDue = false;
            }
            // audit M17: the stamp is written only after a successful
            // fetch (below, on the UI thread) — being offline at
            // launch no longer suppresses checks for 24h
            _startupUpdateChecking = checkDue;
            var thread = new Thread(() => {
                try { UpdateCore.CleanupOldBackups(_baseDir); }
                catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "CleanupOldBackups", ex);
                }
                if (!checkDue) return;
                try {
                    string url = IniFile.Get(_settings,
                        "UpdateManifestUrl", AppInfo.DefaultManifestUrl);
                    var manifest = UpdateCore.FetchManifest(url);
                    bool newer = UpdateCore.CompareVersions(
                        manifest.version, AppInfo.Version) > 0;
                    UiInvoke(() => {
                        _startupUpdateChecking = false;
                        _settings["LastUpdateCheck"] =
                            DateTime.UtcNow.ToString("o",
                                System.Globalization.CultureInfo.InvariantCulture);
                        try { IniFile.Save(SettingsPath, _settings); }
                        catch { }
                        if (!newer || IsDisposed || _updateBusy
                                || UpdateGuard.IsRunning) return;
                        if (ExportGuard.IsRunning) {
                            // never prompt mid-export; clear the stamp
                            // so the next launch checks again
                            _settings["LastUpdateCheck"] = "";
                            try {
                                IniFile.Save(SettingsPath, _settings);
                            } catch { }
                            return;
                        }
                        var answer = MessageBox.Show(
                            "নতুন সংস্করণ v" + manifest.version
                            + " পাওয়া গেছে।\n" + manifest.notes
                            + "\n\nSettings-এ গিয়ে এখনই আপডেট করবেন?",
                            "আপডেট", MessageBoxButtons.YesNo);
                        if (answer == DialogResult.Yes) ShowSettings();
                    });
                } catch (Exception ex) {
                    // offline / bad manifest: stay silent, app works
                    ErrorLog.Append(_baseDir, "StartupUpdateCheck", ex);
                    UiInvoke(() => { _startupUpdateChecking = false; });
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        /* Recursive teardown for content controls (v0.9.0 M-16/M-18):
           ClearContent used to drop controls without disposing them,
           leaking GDI handles/fonts/bitmaps on every navigation.
           Shared images are spared: the maker photo, cached org
           logos, the embedded default logo, and gallery thumbnails
           (owned by the thumb cache, Tag "thumb"). Inherited fonts
           (the form's or a parent's) are not disposed either. */
        void DisposeControlRecursive(Control c)
        {
            if (c == null) return;
            var children = new List<Control>();
            foreach (Control child in c.Controls) children.Add(child);
            Font ownFont = c.Font;
            bool fontIsOwn = ownFont != null
                && !object.ReferenceEquals(ownFont, Font)
                && (c.Parent == null
                    || !object.ReferenceEquals(ownFont, c.Parent.Font));
            var pic = c as PictureBox;
            Image picImage = pic != null ? pic.Image : null;
            bool spareImage = picImage == null
                || object.ReferenceEquals(picImage, _photo)
                || object.ReferenceEquals(picImage, _defaultLogo)
                || (c.Tag as string) == "thumb";
            if (!spareImage)
                foreach (var logo in _orgLogos.Values)
                    if (object.ReferenceEquals(picImage, logo)) {
                        spareImage = true; break;
                    }
            var menu = c.ContextMenuStrip;
            foreach (var child in children) DisposeControlRecursive(child);
            try { if (menu != null) menu.Dispose(); } catch { }
            try { c.Dispose(); } catch { }
            if (!spareImage) try { picImage.Dispose(); } catch { }
            if (fontIsOwn) try { ownFont.Dispose(); } catch { }
        }

        Image LoadEmbeddedLogo()
        {
            try {
                var asm = Assembly.GetExecutingAssembly();
                using (var s = asm.GetManifestResourceStream("logo.png")) {
                    if (s == null) {
                        // missing embedded logo must not fail silently
                        // (v0.9.0 M-37): log it, designs show no logo
                        ErrorLog.Append(_baseDir, "LoadEmbeddedLogo",
                            new FileNotFoundException(
                                "Embedded resource logo.png not found"));
                        return null;
                    }
                    using (var ms = new MemoryStream()) {
                        s.CopyTo(ms); ms.Position = 0;
                        using (var img = Image.FromStream(ms))
                            return new Bitmap(img); // standalone, no stream lifetime
                    }
                }
            } catch (Exception ex) {
                ErrorLog.Append(_baseDir, "LoadEmbeddedLogo", ex);
                return null;
            }
        }
        void DropCachedOrgLogo(int org)
        {
            Image old;
            if (_orgLogos.TryGetValue(org, out old)) {
                _orgLogos.Remove(org);
                try { old.Dispose(); } catch { }
            }
            _orgLogoPaths.Remove(org);
            _orgLogoTicks.Remove(org);
        }
        Image OrgLogo(int org)
        {
            string custom = IniFile.Get(_settings, "Logo" + org, "");
            if (custom.Length > 0) {
                string p = Path.IsPathRooted(custom) ? custom : Path.Combine(_baseDir, custom);
                if (File.Exists(p)) {
                    long ticks = 0;
                    try { ticks = File.GetLastWriteTimeUtc(p).Ticks; }
                    catch { }
                    Image img;
                    string cachedPath; long cachedTicks;
                    if (_orgLogos.TryGetValue(org, out img)
                        && _orgLogoPaths.TryGetValue(org, out cachedPath)
                        && string.Equals(cachedPath, p,
                            StringComparison.OrdinalIgnoreCase)
                        && _orgLogoTicks.TryGetValue(org, out cachedTicks)
                        && cachedTicks == ticks)
                        return img;
                    try {
                        img = LoadImageUnlocked(p);
                        DropCachedOrgLogo(org);
                        _orgLogos[org] = img;
                        _orgLogoPaths[org] = p;
                        _orgLogoTicks[org] = ticks;
                        return img;
                    } catch {
                        // unreadable new file: keep the last good logo
                        Image cached;
                        if (_orgLogos.TryGetValue(org, out cached))
                            return cached;
                    }
                }
            }
            // no (usable) custom logo: drop any stale cache entry
            DropCachedOrgLogo(org);
            return _defaultLogo;
        }
        /* Load an image without locking its file (stream copy), so it
           can be replaced/deleted while shown (v0.6.0 C-05). */
        internal static Image LoadImageUnlocked(string path)
        {
            using (var fs = File.OpenRead(path))
            using (var ms = new MemoryStream()) {
                fs.CopyTo(ms); ms.Position = 0;
                using (var img = Image.FromStream(ms)) {
                    // phone photos carry EXIF orientation; without this
                    // portrait shots render sideways (v0.9.0 M-17)
                    try { Renderer.ApplyExifOrientation(img); }
                    catch { }
                    return new Bitmap(img);
                }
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

        Button NavButton(string key, string text, EventHandler onClick)
        {
            var b = new Button {
                Text = text, Dock = DockStyle.Top, Height = 42,
                FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 10.5f), ForeColor = Color.White,
                BackColor = Renderer.Green, Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            b.Click += onClick;
            _navButtons[key] = b;
            return b;
        }

        void BuildShell()
        {
            _nav = new Panel { Dock = DockStyle.Left, Width = 216, BackColor = Renderer.Green };
            var title = new Label {
                Text = "বাঁশখালী জামায়াত\nমিডিয়া স্টুডিও", Dock = DockStyle.Top, Height = 74,
                ForeColor = Color.White, Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter
            };
            _orgLabel = new Label {
                Dock = DockStyle.Top, Height = 24, ForeColor = Renderer.Gold,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "সংগঠন বেছে নিন"
            };
            _orgCombo = new ComboBox {
                Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Height = 30
            };
            _orgCombo.Items.AddRange(Orgs.Names);
            _orgCombo.SelectedIndex = _org;
            _orgCombo.SelectedIndexChanged += (s, e) => {
                if (_suppressOrgHandler) return; // M-10: Maker-driven
                if (ExportGuard.IsRunning || _updateBusy
                        || UpdateGuard.IsRunning) {
                    // nav is disabled during export; defence in depth
                    // (suppress so the revert does not re-enter here)
                    _suppressOrgHandler = true;
                    try { _orgCombo.SelectedIndex = _org; }
                    finally { _suppressOrgHandler = false; }
                    return;
                }
                _org = _orgCombo.SelectedIndex;
                _settings["DefaultOrg"] = _org.ToString(); SaveSettings();
                if (_type != null) { BuildMaker(_type, keepFields: true); }
                else if (!_onSettings) { ShowHome(); }
                else if (_onSettings) {
                    // rebuild so the title list always matches the org (C-03),
                    // keeping unsaved settings edits
                    HarvestSettingsBoxes();
                    ShowSettings();
                }
            };
            var version = new Label {
                Text = "v" + AppInfo.Version, Dock = DockStyle.Bottom, Height = 26,
                ForeColor = Color.FromArgb(190, 220, 200), TextAlign = ContentAlignment.MiddleCenter
            };
            _nav.Controls.Add(version);
            // plain text labels: emoji render as boxes on PCs without
            // a colour-emoji font (v0.9.0 m-05)
            _nav.Controls.Add(NavButton("settings", "Settings", (s, e) => ShowSettings()));
            _nav.Controls.Add(NavButton("notice", "A4 বিজ্ঞপ্তি", (s, e) => BuildMaker(Catalog.ById("notice-meeting"))));
            _nav.Controls.Add(NavButton("video", "ভিডিও", (s, e) => BuildMaker(Catalog.ById("video-square"))));
            _nav.Controls.Add(NavButton("card", "ফটোকার্ড", (s, e) => BuildMaker(Catalog.ById("programme"))));
            _nav.Controls.Add(NavButton("home", "হোম", (s, e) => ShowHome()));
            _nav.Controls.Add(_orgCombo);
            _nav.Controls.Add(_orgLabel);
            _nav.Controls.Add(title);
            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true,
                BackColor = Renderer.Paper };
            Controls.Add(_content);
            Controls.Add(_nav);
        }

        void ClearContent()
        {
            StopPreview();
            _thumbGeneration++; // cancel stale gallery renders
            if (_debounceTimer != null) _debounceTimer.Stop();
            _fieldHost = null; _centreHost = null;
            _exportHost = null; _headerHost = null; _timeline = null;
            _headerExportBtn = null; _headerCancelBtn = null; _headerEtaLabel = null;
            _headerProgress = null;
            _content.AutoScroll = true;
            _onSettings = false;
            _settingsBoxes = null;
            _titleBox = null; _nameBox = null;
            _titleList = null; _titlePhotoLabel = null;
            _type = null;
            _boxes.Clear(); _titleCombos.Clear(); _datePickers.Clear();
            // dispose, don't just detach (M-16/M-18): snapshot first
            // because disposing a control removes it from the parent
            var old = new List<Control>();
            foreach (Control c in _content.Controls) old.Add(c);
            foreach (var c in old) DisposeControlRecursive(c);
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
            Host.Controls.Add(b);
            return b;
        }

    }
}
