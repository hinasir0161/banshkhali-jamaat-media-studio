using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace BanshkhaliJamaatStudio
{
    public partial class MainForm
    {
        Dictionary<string, string> _keptFields = new Dictionary<string, string>();

        DesignInput CurrentInput()
        {
            var d = new DesignInput {
                Org = _org, PageName = PageName(_org), Logo = OrgLogo(_org),
                Photo = _photo, Zoom = _zoom, OffX = _offX, OffY = _offY
            };
            foreach (var kv in _boxes) d.F[kv.Key] = kv.Value.Text;
            foreach (var kv in _titleCombos) d.F[kv.Key] = kv.Value.Text;
            foreach (var kv in _datePickers) d.F[kv.Key] = BengaliDate.ToIso(kv.Value.Value);
            if (_titleTouched) d.F["__titleTouched"] = "1";
            return d;
        }

        void RefreshPreview()
        {
            if (_type == null || _preview == null) return;
            try {
                var bmp = Renderer.Render(_type.Id, CurrentInput());
                var old = _preview.Image;
                _preview.Image = bmp;
                if (old != null) old.Dispose();
            } catch { }
        }

        void BuildMaker(TypeDef type, bool keepFields = false)
        {
            if (keepFields && _type != null) {
                _keptFields.Clear();
                foreach (var kv in _boxes) _keptFields[kv.Key] = kv.Value.Text;
                foreach (var kv in _titleCombos) _keptFields[kv.Key] = kv.Value.Text;
                foreach (var kv in _datePickers)
                    _keptFields[kv.Key] = BengaliDate.ToIso(kv.Value.Value);
                if (_titleTouched) _keptFields["__titleTouched"] = "1";
            }
            // old projects: free-text chip becomes place text (preserved)
            string oldChip;
            if (_keptFields.TryGetValue("chip", out oldChip)
                && !_keptFields.ContainsKey("place") && oldChip.Trim().Length > 0)
                _keptFields["place"] = oldChip;
            _titleTouched = _keptFields.ContainsKey("__titleTouched");
            ClearContent();
            _type = type;
            Heading(type.Name + " — " + Orgs.Branch[_org], 14);

            // design switcher (same module)
            var switcher = new ComboBox {
                Location = new Point(24, 52), Width = 280,
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            foreach (var t in Catalog.Types)
                if (t.Group == type.Group) switcher.Items.Add(t.Name);
            switcher.SelectedItem = type.Name;
            switcher.SelectedIndexChanged += (s, e) => {
                foreach (var t in Catalog.Types)
                    if (t.Group == type.Group && t.Name == (string)switcher.SelectedItem && t.Id != _type.Id)
                        BuildMaker(t, keepFields: true);
            };
            _content.Controls.Add(switcher);

            int y = 94;
            foreach (var f in type.Fields) {
                var lab = new Label {
                    Text = f.Label, Location = new Point(24, y), Width = 300, Height = 20,
                    ForeColor = Renderer.Green2, Font = new Font("Segoe UI", 10f, FontStyle.Bold)
                };
                _content.Controls.Add(lab); y += 22;
                if (f.IsDate) {
                    var picker = new DateTimePicker {
                        Location = new Point(24, y), Width = 300,
                        Format = DateTimePickerFormat.Custom,
                        CustomFormat = "dddd, dd MMMM yyyy",
                        Value = DateTime.Today // default: today, changeable via calendar
                    };
                    string keptDate; DateTime parsed;
                    if (_keptFields.TryGetValue(f.Key, out keptDate)
                        && BengaliDate.TryParseIso(keptDate, out parsed))
                        picker.Value = parsed;
                    var preview = new Label {
                        Location = new Point(24, y + 30), Width = 300, Height = 20,
                        ForeColor = Renderer.Green,
                        Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                        Text = BengaliDate.Format(picker.Value)
                    };
                    picker.ValueChanged += (s2, e) => {
                        preview.Text = BengaliDate.Format(picker.Value);
                        RefreshPreview();
                    };
                    _datePickers[f.Key] = picker;
                    _content.Controls.Add(picker);
                    _content.Controls.Add(preview);
                    y += 54;
                } else if (f.IsTitle) {
                    var combo = new ComboBox {
                        Location = new Point(24, y), Width = 300,
                        DropDownStyle = ComboBoxStyle.DropDown,
                        MaxLength = f.MaxLen > 0 ? f.MaxLen : 60
                    };
                    foreach (var entry in _titles.ForOrg(_org)) combo.Items.Add(entry.Title);
                    string kept;
                    combo.Text = _keptFields.TryGetValue(f.Key, out kept) ? kept
                        : (_titles.ForOrg(_org).Count > 0 ? _titles.ForOrg(_org)[0].Title : "");
                    combo.TextChanged += (s2, e) => RefreshPreview();
                    combo.SelectedIndexChanged += (s2, e) => {
                        _titleTouched = true;
                        ApplyTitleEntry(combo.Text);
                        RefreshPreview();
                    };
                    _titleCombos[f.Key] = combo;
                    _content.Controls.Add(combo);
                    y += 32;
                } else {
                    var box = new TextBox {
                        Location = new Point(24, y), Width = 300,
                        Multiline = f.Multiline, Height = f.Multiline ? 64 : 28,
                        Font = new Font("Segoe UI", 11f),
                        MaxLength = f.MaxLen > 0 ? f.MaxLen : 0,
                        ScrollBars = f.Multiline ? ScrollBars.Vertical : ScrollBars.None
                    };
                    string kept;
                    string initial = _keptFields.TryGetValue(f.Key, out kept) ? kept : (f.Default ?? "");
                    if (f.MaxLen > 0 && initial.Length > f.MaxLen)
                        initial = initial.Substring(0, f.MaxLen);
                    box.Text = initial;
                    _boxes[f.Key] = box;
                    _content.Controls.Add(box);
                    int boxH = f.Multiline ? 64 : 28;
                    if (f.MaxLen > 0) {
                        var counter = new Label {
                            Location = new Point(24, y + boxH + 1), Width = 300, Height = 16,
                            ForeColor = Color.Gray, Font = new Font("Segoe UI", 8.5f),
                            TextAlign = ContentAlignment.MiddleRight
                        };
                        Action updateCounter = () => {
                            counter.Text = BengaliDate.Digits(box.Text.Length.ToString())
                                + "/" + BengaliDate.Digits(f.MaxLen.ToString()) + " অক্ষর";
                            counter.ForeColor = box.Text.Length >= f.MaxLen
                                ? Color.Firebrick : Color.Gray;
                        };
                        updateCounter();
                        box.TextChanged += (s2, e) => { updateCounter(); RefreshPreview(); };
                        _content.Controls.Add(counter);
                        y += boxH + 18;
                    } else {
                        box.TextChanged += (s2, e) => RefreshPreview();
                        y += boxH + 6;
                    }
                }
                if (f.Hint != null && f.Hint.Length > 0) {
                    var hint = new Label {
                        Text = f.Hint, Location = new Point(24, y), Width = 300, Height = 28,
                        ForeColor = Color.FromArgb(110, 110, 110),
                        Font = new Font("Segoe UI", 8.5f)
                    };
                    _content.Controls.Add(hint);
                    y += 30;
                } else y += 4;
            }

            if (type.HasPhoto) {
                ActionButton("ছবি বেছে নিন", 24, y, 146, (s, e) => PickPhoto());
                ActionButton("ছবি সরান", 178, y, 146, (s, e) => {
                    _photo = null; _photoPath = ""; _zoom = 1; _offX = _offY = 0; RefreshPreview();
                });
                y += 46;
                var zl = new Label { Text = "Zoom:", Location = new Point(24, y + 4), AutoSize = true };
                _content.Controls.Add(zl);
                var zoom = new TrackBar {
                    Location = new Point(80, y), Width = 244, Minimum = 100, Maximum = 300,
                    Value = (int)(_zoom * 100), TickStyle = TickStyle.None
                };
                zoom.Scroll += (s, e) => { _zoom = zoom.Value / 100.0; RefreshPreview(); };
                _content.Controls.Add(zoom);
                y += 40;
                _content.Controls.Add(new Label {
                    Text = "ছবি সরাতে প্রিভিউতে drag করুন।",
                    Location = new Point(24, y), Width = 300, ForeColor = Color.Gray
                });
                y += 28;
            }

            if (type.Module == "video") {
                ActionButton("ভিডিও বেছে নিন", 24, y, 300, (s, e) => PickVideo(), primary: true);
                y += 46;
                _videoInfo = new Label {
                    Text = _videoPath.Length > 0 ? Path.GetFileName(_videoPath) : "কোনো ভিডিও বেছে নেওয়া হয়নি",
                    Location = new Point(24, y), Width = 300, Height = 36, ForeColor = Color.Gray
                };
                _content.Controls.Add(_videoInfo); y += 40;
                _content.Controls.Add(new Label { Text = "শুরু (সেকেন্ড):", Location = new Point(24, y), AutoSize = true });
                _trimStart = new TextBox { Location = new Point(140, y), Width = 80, Text = "0" };
                _content.Controls.Add(_trimStart);
                _content.Controls.Add(new Label { Text = "শেষ (0=শেষ পর্যন্ত):", Location = new Point(24, y + 34), AutoSize = true });
                _trimEnd = new TextBox { Location = new Point(170, y + 34), Width = 80, Text = "0" };
                _content.Controls.Add(_trimEnd);
                y += 76;
                _smallUpload = new CheckBox {
                    Text = "ছোট upload সংস্করণ (দ্রুত)", Location = new Point(24, y), Width = 300
                };
                _content.Controls.Add(_smallUpload); y += 34;
                _exportBtn = ActionButton("MP4 Export করুন", 24, y, 190, (s, e) => ExportVideo(), primary: true);
                _cancelBtn = ActionButton("বাতিল", 222, y, 102, (s, e) => CancelExport());
                _cancelBtn.Enabled = false;
                y += 46;
                _progress = new ProgressBar { Location = new Point(24, y), Width = 300, Height = 20 };
                _content.Controls.Add(_progress);
                y += 30;
            }

            if (type.Module == "card") {
                ActionButton("PNG সেভ করুন", 24, y, 146, (s, e) => ExportImage(".png"), primary: true);
                ActionButton("JPG সেভ করুন", 178, y, 146, (s, e) => ExportImage(".jpg"));
                y += 48;
            }
            if (type.Module == "notice") {
                ActionButton("PDF সেভ করুন", 24, y, 146, (s, e) => ExportNoticePdf(), primary: true);
                ActionButton("PNG সেভ করুন", 178, y, 146, (s, e) => ExportImage(".png"));
                y += 48;
            }
            ActionButton("প্রজেক্ট সেভ", 24, y, 146, (s, e) => SaveProject());
            ActionButton("প্রজেক্ট খুলুন", 178, y, 146, (s, e) => {
                using (var dlg = new OpenFileDialog { Filter = "BJ Studio Project|*.bjstudio" })
                    if (dlg.ShowDialog() == DialogResult.OK) OpenProject(dlg.FileName);
            });

            _preview = new PictureBox {
                Location = new Point(348, 52), Size = new Size(560, 560),
                SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(230, 235, 230),
                BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand
            };
            _preview.MouseDown += (s, e) => {
                _dragging = true; _dragStart = e.Location; _dragOffX = _offX; _dragOffY = _offY;
            };
            _preview.MouseMove += (s, e) => {
                if (!_dragging) return;
                _offX = Math.Max(-1, Math.Min(1, _dragOffX - (e.X - _dragStart.X) / 220.0));
                _offY = Math.Max(-1, Math.Min(1, _dragOffY - (e.Y - _dragStart.Y) / 220.0));
                RefreshPreview();
            };
            _preview.MouseUp += (s, e) => _dragging = false;
            _content.Controls.Add(_preview);
            RefreshPreview();
        }

        void ApplyTitleEntry(string title)
        {
            foreach (var entry in _titles.ForOrg(_org)) {
                if (entry.Title != title) continue;
                TextBox nameBox;
                if (entry.Name.Length > 0 && _boxes.TryGetValue("name", out nameBox))
                    nameBox.Text = entry.Name;
                if (entry.PhotoPath.Length > 0 && File.Exists(entry.PhotoPath)) {
                    try {
                        _photo = Image.FromFile(entry.PhotoPath);
                        _photoPath = entry.PhotoPath;
                    } catch { }
                }
                break;
            }
        }

        void PickPhoto()
        {
            using (var dlg = new OpenFileDialog {
                Filter = "ছবি|*.jpg;*.jpeg;*.png;*.bmp",
                InitialDirectory = IniFile.Get(_settings, "SaveFolder", "")
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try {
                    _photo = Image.FromFile(dlg.FileName);
                    _photoPath = dlg.FileName;
                    _zoom = 1; _offX = _offY = 0;
                    RefreshPreview();
                } catch (Exception ex) {
                    MessageBox.Show("ছবি খোলা যায়নি: " + ex.Message);
                }
            }
        }

        string SaveFolder()
        {
            string f = IniFile.Get(_settings, "SaveFolder", "");
            if (f.Length == 0 || !Directory.Exists(f))
                f = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            return f;
        }

        bool ConfirmNoPhoto()
        {
            if (_type == null || !_type.HasPhoto || _photo != null) return true;
            return MessageBox.Show(
                "এই ডিজাইনে এখনো ছবি বসানো হয়নি, placeholder দেখাবে। তবুও সেভ করবেন?",
                "ছবি নেই", MessageBoxButtons.YesNo) == DialogResult.Yes;
        }
        void ExportImage(string ext)
        {
            if (!ConfirmNoPhoto()) return;
            using (var dlg = new SaveFileDialog {
                Filter = ext == ".png" ? "PNG ছবি|*.png" : "JPG ছবি|*.jpg",
                InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ext
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                using (var bmp = Renderer.Render(_type.Id, CurrentInput()))
                    Renderer.SaveImage(bmp, dlg.FileName);
                MessageBox.Show("সেভ হয়েছে:\n" + dlg.FileName);
            }
        }
        void ExportNoticePdf()
        {
            using (var dlg = new SaveFileDialog {
                Filter = "PDF|*.pdf", InitialDirectory = SaveFolder(),
                FileName = "notice-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".pdf"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                using (var bmp = Renderer.Render("notice", CurrentInput()))
                    Renderer.SavePdfA4(bmp, dlg.FileName);
                MessageBox.Show("সেভ হয়েছে:\n" + dlg.FileName);
            }
        }

        // ---------- project save/open ----------
        void SaveProject()
        {
            using (var dlg = new SaveFileDialog {
                Filter = "BJ Studio Project|*.bjstudio", InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-project.bjstudio"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                var p = new ProjectData {
                    Module = _type.Module, Type = _type.Id, Org = _org,
                    PhotoPath = _photoPath, PhotoZoom = _zoom, PhotoOffX = _offX, PhotoOffY = _offY,
                    VideoPath = _videoPath,
                    SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                };
                foreach (var kv in _boxes) p.Fields[kv.Key] = kv.Value.Text;
                foreach (var kv in _titleCombos) p.Fields[kv.Key] = kv.Value.Text;
                foreach (var kv in _datePickers)
                    p.Fields[kv.Key] = BengaliDate.ToIso(kv.Value.Value);
                if (_titleTouched) p.Fields["__titleTouched"] = "1";
                double ts, te;
                if (_trimStart != null && double.TryParse(_trimStart.Text, out ts)) p.TrimStart = ts;
                if (_trimEnd != null && double.TryParse(_trimEnd.Text, out te)) p.TrimEnd = te;
                JsonStore.Save(dlg.FileName, p);
                _projectPath = dlg.FileName;
                RecentStore.Add(RecentPath, dlg.FileName, _type.Name + " — " + Orgs.Branch[_org]);
                MessageBox.Show("প্রজেক্ট সেভ হয়েছে।");
            }
        }

        void OpenProject(string path)
        {
            var p = JsonStore.Load<ProjectData>(path);
            if (p == null) { MessageBox.Show("প্রজেক্ট ফাইল খোলা যায়নি।"); return; }
            _org = Math.Max(0, Math.Min(2, p.Org));
            _orgCombo.SelectedIndex = _org;
            _keptFields = new Dictionary<string, string>(p.Fields);
            _photoPath = p.PhotoPath;
            _photo = null;
            if (_photoPath.Length > 0 && File.Exists(_photoPath)) {
                try { _photo = Image.FromFile(_photoPath); } catch { }
            }
            _zoom = p.PhotoZoom; _offX = p.PhotoOffX; _offY = p.PhotoOffY;
            _videoPath = p.VideoPath;
            BuildMaker(Catalog.ById(p.Type));
            if (Catalog.IsLegacyLandscape(p.Type))
                MessageBox.Show("এই প্রজেক্টটি আগের ল্যান্ডস্কেপ ডিজাইনে করা। " +
                    "এখন ডিজাইনটি বর্গ (1080×1080) আকারে খোলা হয়েছে, লেখা-ছবি ঠিক আছে।");
            if (_trimStart != null) _trimStart.Text = p.TrimStart.ToString("0.###");
            if (_trimEnd != null) _trimEnd.Text = p.TrimEnd.ToString("0.###");
            if (_videoPath.Length > 0) ProbeVideo(_videoPath);
            _projectPath = path;
            RecentStore.Add(RecentPath, path, Catalog.ById(p.Type).Name + " — " + Orgs.Branch[_org]);
        }

        // ---------- video ----------
        string FfmpegPath { get { return Path.Combine(_baseDir, "ffmpeg.exe"); } }

        void PickVideo()
        {
            using (var dlg = new OpenFileDialog {
                Filter = "ভিডিও|*.mp4;*.mov;*.mkv;*.avi;*.webm;*.3gp"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                _videoPath = dlg.FileName;
                ProbeVideo(_videoPath);
            }
        }

        void ProbeVideo(string path)
        {
            _videoDuration = 0; _videoHasAudio = false;
            try {
                var psi = new ProcessStartInfo(FfmpegPath, FfmpegArgs.BuildProbeDuration(path)) {
                    UseShellExecute = false, RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi)) {
                    string err = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(15000);
                    _videoHasAudio = err.Contains("Audio:");
                    int i = err.IndexOf("Duration:");
                    if (i >= 0) {
                        string part = err.Substring(i + 9, 12).Trim();
                        TimeSpan ts;
                        if (TimeSpan.TryParse(part, out ts)) _videoDuration = ts.TotalSeconds;
                    }
                }
            } catch { }
            if (_videoInfo != null)
                _videoInfo.Text = Path.GetFileName(path) +
                    (_videoDuration > 0 ? "  (" + _videoDuration.ToString("0") + " সেকেন্ড)" : "");
        }

        void ExportVideo()
        {
            if (_videoPath.Length == 0 || !File.Exists(_videoPath)) {
                MessageBox.Show("আগে ভিডিও বেছে নিন।"); return;
            }
            if (!File.Exists(FfmpegPath)) {
                MessageBox.Show("ffmpeg.exe পাওয়া যায়নি — সফটওয়্যারের ফোল্ডারে থাকতে হবে।"); return;
            }
            using (var dlg = new SaveFileDialog {
                Filter = "MP4 ভিডিও|*.mp4", InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".mp4"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string output = dlg.FileName;
                var input = CurrentInput();
                string typeId = _type.Id;
                double ts = 0, te = 0;
                double.TryParse(_trimStart.Text, out ts);
                double.TryParse(_trimEnd.Text, out te);
                bool small = _smallUpload.Checked;
                _exportBtn.Enabled = false; _cancelBtn.Enabled = true;
                _progress.Value = 0;
                var thread = new Thread(() => {
                    string overlayPath = Path.Combine(Path.GetTempPath(),
                        "bj-overlay-" + Guid.NewGuid().ToString("N") + ".png");
                    try {
                        using (var overlay = typeId == "video-vertical"
                            ? Renderer.VideoVertical(input, true)
                            : Renderer.VideoSquare(input, true))
                            overlay.Save(overlayPath, System.Drawing.Imaging.ImageFormat.Png);
                        int ow, oh, fx, fy, fw, fh;
                        Renderer.FootageArea(typeId, out ow, out oh, out fx, out fy, out fw, out fh);
                        string args = FfmpegArgs.BuildVideoExport(_videoPath, overlayPath, output,
                            ow, oh, fx, fy, fw, fh, ts, te, _videoHasAudio, small);
                        double total = (te > ts + 0.1 ? te - ts
                            : Math.Max(1, _videoDuration - ts));
                        var psi = new ProcessStartInfo(FfmpegPath, args) {
                            UseShellExecute = false, RedirectStandardError = true,
                            CreateNoWindow = true
                        };
                        _ffmpegProc = Process.Start(psi);
                        string line;
                        while ((line = _ffmpegProc.StandardError.ReadLine()) != null) {
                            int ti = line.IndexOf("time=");
                            if (ti >= 0) {
                                string part = line.Substring(ti + 5, Math.Min(11, line.Length - ti - 5)).Trim();
                                TimeSpan cur;
                                if (TimeSpan.TryParse(part, out cur)) {
                                    int pct = (int)Math.Min(100, cur.TotalSeconds / total * 100);
                                    BeginInvoke((Action)(() => _progress.Value = Math.Max(0, pct)));
                                }
                            }
                        }
                        _ffmpegProc.WaitForExit();
                        int code = _ffmpegProc.ExitCode;
                        BeginInvoke((Action)(() => {
                            _exportBtn.Enabled = true; _cancelBtn.Enabled = false;
                            _progress.Value = code == 0 ? 100 : 0;
                            MessageBox.Show(code == 0
                                ? "ভিডিও তৈরি হয়েছে:\n" + output
                                : "ভিডিও তৈরি হয়নি (বাতিল বা ত্রুটি)। আবার চেষ্টা করুন।");
                        }));
                    } catch (Exception ex) {
                        BeginInvoke((Action)(() => {
                            _exportBtn.Enabled = true; _cancelBtn.Enabled = false;
                            MessageBox.Show("ত্রুটি: " + ex.Message);
                        }));
                    } finally {
                        try { File.Delete(overlayPath); } catch { }
                    }
                });
                thread.IsBackground = true;
                thread.Start();
            }
        }
        void CancelExport()
        {
            try { if (_ffmpegProc != null && !_ffmpegProc.HasExited) _ffmpegProc.Kill(); } catch { }
        }
    }
}
