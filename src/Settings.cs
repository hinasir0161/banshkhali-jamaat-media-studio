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
        /* Keep unsaved Settings edits across a rebuild (org switch,
           logo change) instead of silently discarding them. */
        void HarvestSettingsBoxes()
        {
            if (_settingsBoxes != null)
                foreach (var kv in _settingsBoxes)
                    _settings[kv.Key] = kv.Value.Text.Trim();
            if (_settingsSizeCombo != null)
                _settings["DefaultSize"] =
                    _settingsSizeCombo.SelectedIndex.ToString();
        }

        void ShowSettings()
        {
            if (BlockedByExport()) return;
            // rebuilds from inside Settings (org/logo) keep edits and
            // never prompt; leaving the maker prompts on unsaved work
            if (!_onSettings && !ConfirmLeave()) return;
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
                    Text = "Facebook Page-এর লিংক:",
                    Location = new Point(24, y), Width = 300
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
                            Image old;
                            if (_orgLogos.TryGetValue(captured, out old)) {
                                _orgLogos.Remove(captured); old.Dispose();
                            }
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
                            HarvestSettingsBoxes();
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
                    _settings["Logo" + captured] = "";
                    if (!SaveSettings()) return;
                    Image old;
                    if (_orgLogos.TryGetValue(captured, out old)) { _orgLogos.Remove(captured); old.Dispose(); }
                    HarvestSettingsBoxes();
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
            y += 40;
            _content.Controls.Add(new Label {
                Text = "ডিফল্ট কার্ড সাইজ:", Location = new Point(24, y), Width = 300
            });
            var sizeCombo = new ComboBox {
                Location = new Point(330, y), Width = 220, DropDownStyle = ComboBoxStyle.DropDownList
            };
            sizeCombo.Items.AddRange(new object[] { "Landscape 1280×787", "বর্গ 1080×1080" });
            sizeCombo.SelectedIndex = IniFile.Get(_settings, "DefaultSize", "0") == "1" ? 1 : 0;
            _settingsSizeCombo = sizeCombo;
            _content.Controls.Add(sizeCombo);
            y += 48;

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
            string pendingPhoto = "";
            list.SelectedIndexChanged += (s, e) => {
                int i = list.SelectedIndex;
                if (i < 0 || i >= titleEditor.Entries.Count) return;
                var entry = titleEditor.Entries[i];
                titleBox.Text = entry.Title;
                nameBox.Text = entry.Name;
                pendingPhoto = entry.PhotoPath;
                photoLabel.Text = "ছবি: " + ((entry.PhotoPath ?? "").Length > 0
                    ? Path.GetFileName(entry.PhotoPath) : "নেই");
            };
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
                        pendingPhoto = dest;
                        photoLabel.Text = "ছবি: " + Path.GetFileName(dest);
                    } catch (Exception ex) {
                        ErrorLog.Append(_baseDir, "TitlePhotoPick", ex);
                        MessageBox.Show("ছবি নেওয়া যায়নি: " + ex.Message);
                    }
                }
            });
            ActionButton("সেভ / যোগ করুন", 340, y + 158, 150, (s, e) => {
                if (titleBox.Text.Trim().Length == 0) {
                    MessageBox.Show("পদবি লিখুন।"); return;
                }
                bool added = titleEditor.Save(list.SelectedIndex,
                    titleBox.Text, nameBox.Text, pendingPhoto);
                if (added) list.Items.Add(titleBox.Text.Trim());
                if (SaveTitles()) MessageBox.Show("সেভ হয়েছে।");
            }, primary: true);
            ActionButton("বাদ দিন", 500, y + 158, 110, (s, e) => {
                int i = list.SelectedIndex;
                if (!titleEditor.DeleteAt(i)) return;
                list.Items.RemoveAt(i);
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

        void CheckUpdate(Label status)
        {
            if (ExportGuard.IsRunning) {
                status.Text = "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।";
                return;
            }
            if (_updateBusy) return;
            _updateBusy = true;
            status.Text = "আপডেট চেক হচ্ছে…";
            var thread = new Thread(() => {
                try {
                    string url = IniFile.Get(_settings, "UpdateManifestUrl", AppInfo.DefaultManifestUrl);
                    var manifest = UpdateCore.FetchManifest(url);
                    if (UpdateCore.CompareVersions(manifest.version, AppInfo.Version) <= 0) {
                        UiInvoke(() => {
                            _updateBusy = false;
                            status.Text = "আপনার সংস্করণই সর্বশেষ (v" + AppInfo.Version +
                                ") — সার্ভারে v" + manifest.version + "।";
                        });
                        return;
                    }
                    UiInvoke(() => {
                        if (ExportGuard.IsRunning) {
                            _updateBusy = false;
                            status.Text = "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।";
                            return;
                        }
                        var answer = MessageBox.Show(
                            "নতুন সংস্করণ v" + manifest.version + " পাওয়া গেছে।\n" +
                            manifest.notes + "\n\nএখনই আপডেট করবেন? Settings ও প্রজেক্ট ঠিক থাকবে।",
                            "আপডেট", MessageBoxButtons.YesNo);
                        if (answer == DialogResult.Yes) DownloadAndApply(manifest, status);
                        else {
                            _updateBusy = false;
                            status.Text = "আপডেট পরে করা যাবে।";
                        }
                    });
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "CheckUpdate", ex);
                    UiInvoke(() => {
                        _updateBusy = false;
                        status.Text = "আপডেট সার্ভারে পৌঁছানো যায়নি (ইন্টারনেট চেক করুন)। সফটওয়্যার স্বাভাবিক চলবে।";
                    });
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }

        void DownloadAndApply(UpdateManifest manifest, Label status)
        {
            if (ExportGuard.IsRunning) {
                _updateBusy = false;
                status.Text = "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।";
                return;
            }
            status.Text = "ডাউনলোড হচ্ছে…";
            var thread = new Thread(() => {
                try {
                    string tmpZip = Path.Combine(Path.GetTempPath(),
                        "bj-update-" + manifest.version + "-"
                        + Guid.NewGuid().ToString("N") + ".zip");
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (var wc = new WebClient()) {
                        UpdateCore.SetNoCacheHeaders(wc);
                        wc.DownloadFile(UpdateCore.CacheBustUrl(manifest.zipUrl), tmpZip);
                    }
                    if (!UpdateCore.VerifySha256(tmpZip, manifest.sha256))
                        throw new InvalidDataException("ডাউনলোড করা ফাইল যাচাই হয়নি (SHA-256 মেলেনি)।");
                    string staging = Path.Combine(Path.GetTempPath(),
                        "bj-update-staging-" + Guid.NewGuid().ToString("N"));
                    string srcDir = UpdateCore.ExtractUpdate(tmpZip, staging);
                    if (ExportGuard.IsRunning)
                        throw new InvalidDataException(
                            "ভিডিও এক্সপোর্ট চলছে — এক্সপোর্ট শেষ হলে আপডেট করুন।");
                    // staging copy + verify, back up all replaced files,
                    // swap with rollback on any failure (C-01)
                    string backupDir = Path.Combine(_baseDir,
                        "backup-v" + AppInfo.Version);
                    UpdateCore.ApplyUpdate(srcDir, _baseDir, backupDir, null);
                    string exePath = Path.Combine(_baseDir, AppInfo.ExeName);
                    UiInvoke(() => {
                        _updateBusy = false;
                        MessageBox.Show("আপডেট হয়ে গেছে। সফটওয়্যার আবার চালু হচ্ছে…");
                        Program.ReleaseSingleInstance();
                        Process.Start(exePath);
                        Application.Exit();
                    });
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "DownloadAndApply", ex);
                    UiInvoke(() => {
                        _updateBusy = false;
                        status.Text = "আপডেট হয়নি: " + ex.Message;
                    });
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }
    }
}
