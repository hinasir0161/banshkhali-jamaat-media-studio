using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace BanshkhaliJamaatStudio
{
    public partial class MainForm
    {
        // title-editor live controls + state (v0.9.0 M-12/M-13)
        ListBox _titleList;
        TextBox _titleBox, _nameBox;
        Label _titlePhotoLabel;
        string _pendingPhoto = "";
        bool _photoPickedForCurrent;
        int _titleEditorOrg = -1;
        // stashed title-editor state across a Settings rebuild,
        // kept per org so switching away and back restores it
        readonly bool[] _titleStashValid = new bool[3];
        readonly int[] _titleStashIndex = { -1, -1, -1 };
        readonly string[] _titleStashTitle = { "", "", "" };
        readonly string[] _titleStashName = { "", "", "" };
        readonly string[] _titleStashPhoto = { "", "", "" };
        readonly bool[] _titleStashPhotoPicked = new bool[3];

        /* Keep unsaved Settings edits across a rebuild (org switch,
           logo change) instead of silently discarding them. */
        void HarvestSettingsBoxes()
        {
            if (_settingsBoxes != null)
                foreach (var kv in _settingsBoxes)
                    if (!kv.Value.IsDisposed)
                        _settings[kv.Key] = kv.Value.Text.Trim();
            StashTitleEditor();
        }

        /* Remember the half-edited পদবি entry so a rebuild (logo
           change, org switch and back) restores it instead of
           wiping the boxes (M-13). Tagged with the org the editor
           was built for, never the newly selected org. */
        void StashTitleEditor()
        {
            if (_titleBox == null || _titleBox.IsDisposed) return;
            int org = _titleEditorOrg;
            if (org < 0 || org > 2) return;
            _titleStashValid[org] = true;
            _titleStashIndex[org] = _titleList != null
                && !_titleList.IsDisposed ? _titleList.SelectedIndex : -1;
            _titleStashTitle[org] = _titleBox.Text;
            _titleStashName[org] = _nameBox != null ? _nameBox.Text : "";
            _titleStashPhoto[org] = _pendingPhoto;
            _titleStashPhotoPicked[org] = _photoPickedForCurrent;
        }

        void ShowSettings()
        {
            if (BlockedByExport()) return;
            // rebuilds from inside Settings (org/logo) keep edits and
            // never prompt; leaving the maker prompts on unsaved work
            bool rebuild = _onSettings;
            if (!rebuild && !ConfirmLeave()) return;
            if (rebuild) HarvestSettingsBoxes(); // M-13: stash first
            else // fresh visit starts clean
                for (int i = 0; i < 3; i++) _titleStashValid[i] = false;
            ClearContent();
            _onSettings = true;
            SetActiveNav("settings");
            Heading("Settings", 14);
            int y = 58;
            var boxes = new System.Collections.Generic.Dictionary<string, TextBox>();
            _settingsBoxes = boxes;

            for (int org = 0; org < 3; org++) {
                int captured = org;
                var h = new Label {
                    Text = Orgs.Names[org], Location = new Point(24, y), AutoSize = true,
                    Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = Renderer.Green2
                };
                _content.Controls.Add(h); y += 30;
                _content.Controls.Add(new Label {
                    Text = "Facebook Page-এর নাম (ফুটারে বসবে):",
                    Location = new Point(24, y), Width = 300
                });
                var pageBox = new TextBox {
                    Location = new Point(330, y), Width = 360, Text = PageName(org),
                    MaxLength = 45
                };
                boxes["PageName" + org] = pageBox;
                _content.Controls.Add(pageBox); y += 34;
                _content.Controls.Add(new Label {
                    // m-06: the link is the footer fallback when no
                    // page name is set — say so where it is typed
                    Text = "Facebook Page-এর লিংক (নাম না থাকলে ফুটারে বসবে):",
                    Location = new Point(24, y), Width = 302,
                    Font = new Font("Segoe UI", 9.5f)
                });
                var linkBox = new TextBox {
                    Location = new Point(330, y), Width = 360,
                    Text = IniFile.Get(_settings, "PageLink" + org, "")
                };
                boxes["PageLink" + org] = linkBox;
                _content.Controls.Add(linkBox); y += 38;
                string logoSetting = IniFile.Get(_settings, "Logo" + org, "");
                _content.Controls.Add(new Label {
                    Text = "লোগো: " + (logoSetting.Length > 0 ? logoSetting : "ডিফল্ট লোগো"),
                    Location = new Point(24, y), Width = 420, ForeColor = Color.Gray
                });
                ActionButton("লোগো বদলান", 460, y - 6, 130, (s, e) => {
                    using (var dlg = new OpenFileDialog { Filter = "ছবি|*.png;*.jpg;*.jpeg" }) {
                        if (dlg.ShowDialog() != DialogResult.OK) return;
                        try {
                            // validate it really is an image first
                            using (var test = LoadImageUnlocked(dlg.FileName)) { }
                            string dir = Path.Combine(_baseDir, "data", "logos");
                            Directory.CreateDirectory(dir);
                            // unique name: never overwrite a file the cached
                            // logo may still hold (C-05 crash)
                            string dest = Path.Combine(dir, "org" + captured + "-"
                                + Guid.NewGuid().ToString("N").Substring(0, 8)
                                + Path.GetExtension(dlg.FileName));
                            File.Copy(dlg.FileName, dest, false);
                            string oldSetting = IniFile.Get(_settings,
                                "Logo" + captured, "");
                            // M-13: harvest unsaved edits BEFORE the
                            // save, or the file keeps the old values
                            HarvestSettingsBoxes();
                            DropCachedOrgLogo(captured);
                            _settings["Logo" + captured] = Path.Combine(
                                "data", "logos", Path.GetFileName(dest));
                            if (!SaveSettings()) return;
                            // remove the replaced logo file, best effort
                            try {
                                if (oldSetting.Length > 0) {
                                    string oldPath = Path.IsPathRooted(oldSetting)
                                        ? oldSetting
                                        : Path.Combine(_baseDir, oldSetting);
                                    if (File.Exists(oldPath)
                                        && !PathGuard.SamePath(oldPath, dest))
                                        File.Delete(oldPath);
                                }
                            } catch { }
                            MessageBox.Show("লোগো বদলানো হয়েছে।");
                            ShowSettings();
                        } catch (Exception ex) {
                            ErrorLog.Append(_baseDir, "LogoChange", ex);
                            MessageBox.Show("লোগো বদলানো যায়নি: " + ex.Message
                                + "\nআগের লোগোই থাকবে।");
                        }
                    }
                });
                ActionButton("ডিফল্ট লোগো", 600, y - 6, 130, (s, e) => {
                    HarvestSettingsBoxes(); // M-13: before the save
                    _settings["Logo" + captured] = "";
                    if (!SaveSettings()) return;
                    DropCachedOrgLogo(captured);
                    ShowSettings();
                });
                y += 48;
            }

            _content.Controls.Add(new Label {
                Text = "ডিফল্ট সেভ ফোল্ডার:", Location = new Point(24, y), Width = 300
            });
            var folderBox = new TextBox {
                Location = new Point(330, y), Width = 360,
                Text = IniFile.Get(_settings, "SaveFolder", "")
            };
            boxes["SaveFolder"] = folderBox;
            _content.Controls.Add(folderBox);
            ActionButton("বেছে নিন", 700, y - 4, 110, (s, e) => {
                using (var dlg = new FolderBrowserDialog())
                    if (dlg.ShowDialog() == DialogResult.OK) folderBox.Text = dlg.SelectedPath;
            });
            y += 48;
            // m-06: the old "ডিফল্ট কার্ড সাইজ" combo did nothing
            // (each design has its own size) — removed; any stored
            // DefaultSize value in settings.ini is simply ignored.

            ActionButton("Settings সেভ করুন", 24, y, 200, (s, e) => {
                HarvestSettingsBoxes();
                if (SaveSettings()) MessageBox.Show("Settings সেভ হয়েছে।");
            }, primary: true);
            y += 60;

            // ----- পদবি তালিকা সম্পাদনা -----
            // bound to the org this list was built for (C-03): nav org
            // switches rebuild Settings, and writes can never land in
            // another organisation's list
            var titleEditor = new TitleListEditor(_titles, _org);
            var th = new Label {
                Text = "পদবির তালিকা — " + Orgs.Names[titleEditor.Org] +
                       "  (নাম ও ছবি নিজে বসান; ড্রপডাউনে সিলেক্ট করলেই চলে আসবে)",
                Location = new Point(24, y), AutoSize = true,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = Renderer.Green2
            };
            _content.Controls.Add(th); y += 62;
            var list = new ListBox { Location = new Point(24, y), Width = 300, Height = 220 };
            foreach (var entry in titleEditor.Entries) list.Items.Add(entry.Title);
            _content.Controls.Add(list);
            var titleBox = new TextBox { Location = new Point(340, y), Width = 300, MaxLength = 60 };
            var nameBox = new TextBox { Location = new Point(340, y + 40), Width = 300, MaxLength = 40 };
            var photoLabel = new Label {
                Location = new Point(340, y + 80), Width = 300, ForeColor = Color.Gray,
                Text = "ছবি: নেই"
            };
            _content.Controls.Add(new Label { Text = "পদবি:", Location = new Point(340, y - 22), AutoSize = true });
            _content.Controls.Add(titleBox);
            _content.Controls.Add(new Label { Text = "নাম:", Location = new Point(340, y + 18), AutoSize = true });
            _content.Controls.Add(nameBox);
            _content.Controls.Add(photoLabel);
            _titleList = list; _titleBox = titleBox;
            _nameBox = nameBox; _titlePhotoLabel = photoLabel;
            _titleEditorOrg = titleEditor.Org;
            _pendingPhoto = ""; _photoPickedForCurrent = false;
            Action<TitleEntry> syncFromEntry = entry => {
                titleBox.Text = entry.Title ?? "";
                nameBox.Text = entry.Name ?? "";
                _pendingPhoto = entry.PhotoPath ?? "";
                _photoPickedForCurrent = false;
                photoLabel.Text = "ছবি: " + (_pendingPhoto.Length > 0
                    ? Path.GetFileName(_pendingPhoto) : "নেই");
            };
            list.SelectedIndexChanged += (s, e) => {
                int i = list.SelectedIndex;
                if (i < 0 || i >= titleEditor.Entries.Count) return;
                syncFromEntry(titleEditor.Entries[i]);
            };
            // M-13: restore a half-edited entry stashed before the
            // rebuild. Select first (handler syncs from the entry),
            // then overwrite with the stashed boxes/photo.
            if (rebuild && _titleStashValid[titleEditor.Org]) {
                int org = titleEditor.Org;
                int idx = _titleStashIndex[org];
                if (idx >= 0 && idx < list.Items.Count)
                    list.SelectedIndex = idx;
                titleBox.Text = _titleStashTitle[org];
                nameBox.Text = _titleStashName[org];
                _pendingPhoto = _titleStashPhoto[org] ?? "";
                _photoPickedForCurrent = _titleStashPhotoPicked[org];
                photoLabel.Text = "ছবি: " + (_pendingPhoto.Length > 0
                    ? Path.GetFileName(_pendingPhoto) : "নেই");
                _titleStashValid[org] = false;
            }
            ActionButton("ছবি বেছে নিন", 340, y + 112, 150, (s, e) => {
                using (var dlg = new OpenFileDialog { Filter = "ছবি|*.jpg;*.jpeg;*.png" }) {
                    if (dlg.ShowDialog() != DialogResult.OK) return;
                    try {
                        using (var test = LoadImageUnlocked(dlg.FileName)) { }
                        string dir = Path.Combine(_baseDir, "data", "photos");
                        Directory.CreateDirectory(dir);
                        string dest = Path.Combine(dir,
                            Guid.NewGuid().ToString("N") + Path.GetExtension(dlg.FileName));
                        File.Copy(dlg.FileName, dest, false);
                        _pendingPhoto = dest;
                        _photoPickedForCurrent = true;
                        photoLabel.Text = "ছবি: " + Path.GetFileName(dest);
                    } catch (Exception ex) {
                        ErrorLog.Append(_baseDir, "TitlePhotoPick", ex);
                        MessageBox.Show("ছবি নেওয়া যায়নি: " + ex.Message);
                    }
                }
            });
            /* M-12: "সেভ করুন" renames/updates the selected entry
               in place; adding is the explicit separate button.
               After either, the list text, selection and boxes all
               show the saved entry. */
            Action<bool> saveTitle = forceAdd => {
                if (_updateBusy || UpdateGuard.IsRunning) {
                    MessageBox.Show("আপডেট চলছে — আপডেট শেষ হলে আবার চেষ্টা করুন।");
                    return;
                }
                string title = titleBox.Text.Trim();
                if (title.Length == 0) {
                    MessageBox.Show("পদবি লিখুন।"); return;
                }
                int selected = list.SelectedIndex;
                bool adding = forceAdd || selected < 0
                    || selected >= titleEditor.Entries.Count;
                var existing = TitleApply.FindExact(
                    titleEditor.Entries, title);
                if (adding && existing != null) {
                    /* Audit C4: force-adding an existing পদবি must
                       never erase/inherit its saved name/photo.
                       Change nothing; select it so the user can edit
                       it deliberately with "সেভ করুন". */
                    MessageBox.Show("এই পদবি (\"" + title + "\") আগেই তালিকায়"
                        + " আছে — আগের নাম ও ছবি বদলানো হয়নি।\n"
                        + "বদলাতে চাইলে তালিকা থেকে সিলেক্ট করে নাম/ছবি"
                        + " ঠিক করে \"সেভ করুন\" চাপুন।");
                    int idx = titleEditor.Entries.IndexOf(existing);
                    if (idx >= 0) {
                        list.SelectedIndex = idx; // handler syncs
                        syncFromEntry(existing);
                    }
                    return;
                }
                if (!adding && existing != null
                        && !object.ReferenceEquals(existing,
                            titleEditor.Entries[selected])) {
                    var answer = MessageBox.Show(
                        "এই পদবি (\"" + title + "\") আগেই তালিকায় আছে।\n"
                        + "চালিয়ে গেলে আগের এন্ট্রিটি বাদ যাবে এবং বাক্সে"
                        + " এখন যা নাম/ছবি আছে ঠিক তাই থাকবে"
                        + " (খালি থাকলে খালিই থাকবে)। চালিয়ে যাবেন?",
                        "পদবি আগেই আছে", MessageBoxButtons.YesNo);
                    if (answer != DialogResult.Yes) return;
                }
                // a brand-new title must not inherit the selected
                // person's photo unless one was picked for it (M-12)
                string photo = forceAdd && !_photoPickedForCurrent
                    ? "" : _pendingPhoto;
                try {
                    titleEditor.Save(selected,
                        titleBox.Text, nameBox.Text, photo, forceAdd);
                } catch (InvalidDataException ex) {
                    MessageBox.Show(ex.Message);
                    return;
                }
                /* Rebuild the list from the entries: Save may insert
                   before the final সদস্য, update an existing title,
                   or merge away a duplicate — rebuilding keeps the
                   UI exactly in sync in every case. */
                list.BeginUpdate();
                list.Items.Clear();
                foreach (var entry in titleEditor.Entries)
                    list.Items.Add(entry.Title);
                list.EndUpdate();
                int savedIndex = -1;
                for (int i = 0; i < titleEditor.Entries.Count; i++)
                    if (titleEditor.Entries[i].Title == title) {
                        savedIndex = i; break;
                    }
                if (savedIndex >= 0) {
                    list.SelectedIndex = savedIndex; // handler syncs
                    syncFromEntry(titleEditor.Entries[savedIndex]);
                }
                if (SaveTitles()) MessageBox.Show("সেভ হয়েছে।");
            };
            ActionButton("সেভ করুন", 340, y + 158, 130,
                (s, e) => saveTitle(false), primary: true);
            ActionButton("নতুন যোগ করুন", 478, y + 158, 150,
                (s, e) => saveTitle(true));
            ActionButton("বাদ দিন", 636, y + 158, 110, (s, e) => {
                int i = list.SelectedIndex;
                if (!titleEditor.DeleteAt(i)) return;
                list.Items.RemoveAt(i);
                // M-12: nothing of the deleted entry stays in the boxes
                list.SelectedIndex = -1;
                titleBox.Text = ""; nameBox.Text = "";
                _pendingPhoto = ""; _photoPickedForCurrent = false;
                photoLabel.Text = "ছবি: নেই";
                SaveTitles();
            });
            y += 248;

            // ----- update -----
            var uh = new Label {
                Text = "আপডেট (বর্তমান সংস্করণ v" + AppInfo.Version + ")",
                Location = new Point(24, y), AutoSize = true,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = Renderer.Green2
            };
            _content.Controls.Add(uh); y += 36;
            var status = new Label {
                Text = "ইন্টারনেট না থাকলেও সফটওয়্যার পুরোপুরি চলবে।",
                Location = new Point(24, y), Width = 700, ForeColor = Color.Gray
            };
            _content.Controls.Add(status); y += 32;
            ActionButton("আপডেট চেক করুন", 24, y, 200, (s, e) => CheckUpdate(status), primary: true);
        }

        /* M-29: the status label may be disposed / Settings left
           while a background update step finishes — never write to
           a stale label. */
        void SetUpdateStatus(Label status, string text)
        {
            if (status == null || status.IsDisposed || !_onSettings)
                return;
            try { status.Text = text; } catch { }
        }

        /* Single place that flips the update lock (audit C2):
           _updateBusy mirror + shared UpdateGuard + hard UI lock
           (nav/content disabled). UI thread only. Returns false if
           an update is already running. */
        bool SetUpdateBusy(bool busy)
        {
            if (busy) {
                if (_updateBusy) return true;
                if (!UpdateGuard.TryBegin()) return false;
                _updateBusy = true;
                SetUpdateLock(true);
                return true;
            }
            _updateBusy = false;
            UpdateGuard.End();
            SetUpdateLock(false);
            return true;
        }

        void CheckUpdate(Label status)
        {
            if (ExportGuard.IsRunning) {
                SetUpdateStatus(status,
                    "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।");
                return;
            }
            if (_updateBusy || UpdateGuard.IsRunning) return;
            if (!SetUpdateBusy(true)) return;
            SetUpdateStatus(status, "আপডেট চেক হচ্ছে…");
            var thread = new Thread(() => {
                try {
                    string url = IniFile.Get(_settings, "UpdateManifestUrl", AppInfo.DefaultManifestUrl);
                    var manifest = UpdateCore.FetchManifest(url);
                    if (UpdateCore.CompareVersions(manifest.version, AppInfo.Version) <= 0) {
                        UiInvoke(() => {
                            SetUpdateBusy(false);
                            SetUpdateStatus(status,
                                "আপনার সংস্করণই সর্বশেষ (v" + AppInfo.Version +
                                ") — সার্ভারে v" + manifest.version + "।");
                        });
                        return;
                    }
                    UiInvoke(() => {
                        if (status == null || status.IsDisposed
                                || !_onSettings) {
                            SetUpdateBusy(false); return;
                        }
                        if (ExportGuard.IsRunning) {
                            SetUpdateBusy(false);
                            SetUpdateStatus(status,
                                "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।");
                            return;
                        }
                        var answer = MessageBox.Show(
                            "নতুন সংস্করণ v" + manifest.version + " পাওয়া গেছে।\n" +
                            manifest.notes + "\n\nএখনই আপডেট করবেন? Settings ও প্রজেক্ট ঠিক থাকবে।",
                            "আপডেট", MessageBoxButtons.YesNo);
                        if (answer == DialogResult.Yes) DownloadAndApply(manifest, status);
                        else {
                            SetUpdateBusy(false);
                            SetUpdateStatus(status, "আপডেট পরে করা যাবে।");
                        }
                    });
                } catch (InvalidDataException ex) {
                    // m-17: bad/non-https manifest — show Core's own
                    // Bengali reason, not a misleading internet error
                    ErrorLog.Append(_baseDir, "CheckUpdate", ex);
                    UiInvoke(() => {
                        SetUpdateBusy(false);
                        SetUpdateStatus(status, ex.Message);
                    });
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "CheckUpdate", ex);
                    UiInvoke(() => {
                        SetUpdateBusy(false);
                        SetUpdateStatus(status,
                            "আপডেট সার্ভারে পৌঁছানো যায়নি (ইন্টারনেট চেক করুন)। সফটওয়্যার স্বাভাবিক চলবে।");
                    });
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void DownloadAndApply(UpdateManifest manifest, Label status)
        {
            if (ExportGuard.IsRunning) {
                SetUpdateBusy(false);
                SetUpdateStatus(status,
                    "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।");
                return;
            }
            SetUpdateStatus(status, "ডাউনলোড হচ্ছে…");
            var thread = new Thread(() => {
                string tmpZip = null;
                string staging = null;
                try {
                    // manifest.version is validated dotted-numeric in
                    // Core, so it is safe inside a file name (C3)
                    tmpZip = Path.Combine(Path.GetTempPath(),
                        "bj-update-" + manifest.version + "-"
                        + Guid.NewGuid().ToString("N") + ".zip");
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new UpdateCore.UpdateWebClient())
                    using (var done = new ManualResetEventSlim(false)) {
                        wc.TimeoutMs = 180000;
                        UpdateCore.SetNoCacheHeaders(wc);
                        Exception downloadError = null;
                        var progressSync = new object();
                        long received = 0, total = -1;
                        int lastPct = -1;
                        bool tooBig = false;
                        DateTime lastProgress = DateTime.UtcNow;
                        wc.DownloadProgressChanged += (s, e) => {
                            int pct = -1;
                            long recv, tot;
                            lock (progressSync) {
                                if (e.BytesReceived > received) {
                                    received = e.BytesReceived;
                                    lastProgress = DateTime.UtcNow;
                                }
                                total = e.TotalBytesToReceive;
                                if (total > UpdateCore.MaxDownloadBytes
                                        || received
                                            > UpdateCore.MaxDownloadBytes)
                                    tooBig = true;
                                recv = received; tot = total;
                                if (tot > 0)
                                    pct = (int)(100 * recv / tot);
                            }
                            if (pct >= 0 && pct != lastPct) {
                                lastPct = pct;
                                string text = "ডাউনলোড হচ্ছে… "
                                    + BengaliDate.Digits(pct.ToString())
                                    + "% ("
                                    + BengaliDate.Digits((recv / 1048576.0)
                                        .ToString("0.0",
                                            System.Globalization
                                                .CultureInfo.InvariantCulture))
                                    + " / "
                                    + BengaliDate.Digits((tot / 1048576.0)
                                        .ToString("0.0",
                                            System.Globalization
                                                .CultureInfo.InvariantCulture))
                                    + " MB) — এই সময়ে সফটওয়্যার বন্ধ করবেন না।";
                                UiInvoke(() =>
                                    SetUpdateStatus(status, text));
                            }
                        };
                        wc.DownloadFileCompleted += (s, e) => {
                            downloadError = e.Error;
                            done.Set();
                        };
                        wc.DownloadFileAsync(new Uri(
                            UpdateCore.CacheBustUrl(manifest.zipUrl)),
                            tmpZip);
                        /* Audit M17: no hard 120 s cap (a 53 MB zip on a
                           slow line needs far longer). Cancel only on
                           a real stall — no bytes for 3 minutes — or
                           an absurd 60-minute total, or over the size
                           cap. */
                        DateTime started = DateTime.UtcNow;
                        while (!done.Wait(1000)) {
                            bool over, stalled;
                            lock (progressSync) {
                                over = tooBig;
                                stalled = DateTime.UtcNow - lastProgress
                                    > TimeSpan.FromMinutes(3);
                            }
                            if (over) {
                                try { wc.CancelAsync(); } catch { }
                                done.Wait(5000);
                                throw new InvalidDataException(
                                    "Update ফাইল অস্বাভাবিক বড় — আপডেট বন্ধ করা হলো।");
                            }
                            if (stalled
                                    || DateTime.UtcNow - started
                                        > TimeSpan.FromMinutes(60)) {
                                try { wc.CancelAsync(); } catch { }
                                done.Wait(5000);
                                throw new TimeoutException(
                                    "ডাউনলোড থেমে গেছে — ইন্টারনেট চেক করে আবার চেষ্টা করুন।");
                            }
                        }
                        if (downloadError != null) throw downloadError;
                        // https -> http redirect downgrade check (M17);
                        // UpdateWebClient also enforces it live
                        if (wc.FinalUri.Length > 0
                                && !UpdateCore.IsHttps(wc.FinalUri))
                            throw new InvalidDataException(
                                "Update লিংক অনিরাপদ (http) ঠিকানায় চলে গেছে — আপডেট বন্ধ করা হলো।");
                    }
                    if (!File.Exists(tmpZip)
                            || new FileInfo(tmpZip).Length
                                > UpdateCore.MaxDownloadBytes)
                        throw new InvalidDataException(
                            "Update ফাইল অস্বাভাবিক বড় — আপডেট বন্ধ করা হলো।");
                    UiInvoke(() => SetUpdateStatus(status,
                        "ডাউনলোড যাচাই হচ্ছে…"));
                    if (!UpdateCore.VerifySha256(tmpZip, manifest.sha256))
                        throw new InvalidDataException("ডাউনলোড করা ফাইল যাচাই হয়নি (SHA-256 মেলেনি)।");
                    staging = Path.Combine(Path.GetTempPath(),
                        "bj-update-staging-" + Guid.NewGuid().ToString("N"));
                    string srcDir = UpdateCore.ExtractUpdate(tmpZip, staging);
                    if (ExportGuard.IsRunning)
                        throw new InvalidDataException(
                            "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।");
                    UiInvoke(() => SetUpdateStatus(status,
                        "নতুন সংস্করণ বসানো হচ্ছে…"));
                    // staging copy + verify, back up all replaced files
                    // into a UNIQUE folder, journal, swap with rollback
                    // on any failure (C-01, audit C2/M18)
                    string backupDir = Path.Combine(_baseDir,
                        "backup-v" + AppInfo.Version + "-"
                        + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-"
                        + Guid.NewGuid().ToString("N").Substring(0, 8));
                    UpdateCore.ApplyUpdate(srcDir, _baseDir, backupDir, null);
                    string exePath = Path.Combine(_baseDir, AppInfo.ExeName);
                    UiInvoke(() => {
                        /* Audit C2 restart: flag first so FormClosing
                           cannot prompt/cancel into two instances;
                           mutex released only immediately before the
                           new exe starts. The update lock stays on —
                           this process is exiting. */
                        _restartingAfterUpdate = true;
                        MessageBox.Show("আপডেট হয়ে গেছে। সফটওয়্যার আবার চালু হচ্ছে…");
                        try {
                            Program.ReleaseSingleInstance();
                            Process.Start(exePath);
                        } catch (Exception ex) {
                            Program.ReacquireSingleInstance();
                            _restartingAfterUpdate = false;
                            ErrorLog.Append(_baseDir,
                                "UpdateRestart", ex);
                            SetUpdateBusy(false);
                            SetUpdateStatus(status,
                                "আপডেট হয়েছে, কিন্তু সফটওয়্যার নিজে থেকে"
                                + " আবার চালু হয়নি — বন্ধ করে নিজে চালু করুন।");
                            return;
                        }
                        Application.Exit();
                    });
                } catch (InvalidDataException ex) {
                    // m-17: Core's Bengali reason (https/verify/etc.)
                    ErrorLog.Append(_baseDir, "DownloadAndApply", ex);
                    UiInvoke(() => {
                        SetUpdateBusy(false);
                        SetUpdateStatus(status, "আপডেট হয়নি: " + ex.Message);
                    });
                } catch (TimeoutException ex) {
                    ErrorLog.Append(_baseDir, "DownloadAndApply", ex);
                    UiInvoke(() => {
                        SetUpdateBusy(false);
                        SetUpdateStatus(status, "আপডেট হয়নি: " + ex.Message);
                    });
                } catch (WebException ex) {
                    ErrorLog.Append(_baseDir, "DownloadAndApply", ex);
                    UiInvoke(() => {
                        SetUpdateBusy(false);
                        SetUpdateStatus(status,
                            "আপডেট সার্ভারে পৌঁছানো যায়নি (ইন্টারনেট চেক করুন)। সফটওয়্যার স্বাভাবিক চলবে।");
                    });
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "DownloadAndApply", ex);
                    UiInvoke(() => {
                        SetUpdateBusy(false);
                        SetUpdateStatus(status, "আপডেট হয়নি: " + ex.Message);
                    });
                } finally {
                    try {
                        if (tmpZip != null && File.Exists(tmpZip))
                            File.Delete(tmpZip);
                    } catch { }
                    try {
                        if (staging != null && Directory.Exists(staging))
                            Directory.Delete(staging, true);
                    } catch { }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }
    }
}
