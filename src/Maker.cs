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
            d.LogoPos = _videoOpt.LogoPos; d.LogoSize = _videoOpt.LogoSize;
            if (_type != null && _type.Module == "video") {
                d.Speakers = CloneSpeakers(_speakers);
                d.VideoOpt = CloneOptions(_videoOpt);
                d.PreviewTime = MainPreviewTime();
                if (_speakers.Count > 0) {
                    d.F["name"] = _speakers[0].Name ?? "";
                    d.F["title"] = _speakers[0].Title ?? "";
                }
            }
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

        static List<SpeakerEntry> CloneSpeakers(List<SpeakerEntry> list)
        {
            var copy = new List<SpeakerEntry>();
            if (list != null) foreach (var sp in list)
                if (sp != null) copy.Add(sp.Clone());
            return copy;
        }
        /* Playhead position on the main footage timeline (all clips
           joined, intro card excluded). No clip yet: 2s demo point so
           headline + first name are visible in the design preview. */
        double MainPreviewTime()
        {
            var clip = PreviewClip();
            if (clip == null) return 2;
            double t = 0;
            foreach (var c in _clips) {
                if (c == clip) break;
                t += c.EffectiveDuration;
            }
            return t + Math.Max(0, _previewPos - clip.TrimStart);
        }
        string QuoteTextCurrent()
        {
            if (_type == null) return "";
            string q = "";
            foreach (string k in new[] { "quote1", "quote2", "quote3" }) {
                TextBox b;
                if (_boxes.TryGetValue(k, out b)) q += " " + b.Text;
            }
            return q.Trim();
        }
        /* Seed the speaker list once per video session / project: old
           single name/title (kept fields or design defaults) becomes
           the first entry in its old LowerStart/LowerDur window. */
        void EnsureSpeakersSeeded(TypeDef type)
        {
            if (_speakersFromProject) { _speakersFromProject = false; return; }
            if (_speakers.Count > 0) return;
            string name = "", title = "";
            string kept;
            if (_keptFields.TryGetValue("name", out kept)) name = kept;
            if (_keptFields.TryGetValue("title", out kept)) title = kept;
            foreach (var f in type.Fields) {
                if (f.Key == "name" && name.Length == 0) name = f.Default ?? "";
            }
            _speakers.Add(SpeakerTiming.FromLegacy(name, title, "",
                _videoOpt.LowerStart, _videoOpt.LowerDur));
        }

        void BuildMaker(TypeDef type, bool keepFields = false)
        {
            if (ExportGuard.IsRunning) { BlockedByExport(); return; }
            if (!keepFields && _type != null && !ConfirmLeave()) return;
            bool wasDirty = _dirty;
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
            _building = true;
            SetActiveNav(type.Module == "video" ? "video"
                : type.Module == "notice" ? "notice" : "card");
            BuildMakerLayout(type);

            if (type.Module == "video") EnsureSpeakersSeeded(type);
            int y = 14;
            string lastGroup = null;
            foreach (var f in type.Fields) {
                // video name/পদবি live in the speaker list editor below
                if (type.Module == "video" && (f.Key == "name" || f.IsTitle))
                    continue;
                string group = FieldGroups.Of(f);
                if (group != lastGroup) {
                    lastGroup = group;
                    y = GroupHeader(group, y);
                }
                var lab = new Label {
                    Text = f.Label, Location = new Point(24, y), Width = 300, Height = 20,
                    ForeColor = Renderer.Green2, Font = new Font("Segoe UI", 10f, FontStyle.Bold)
                };
                Host.Controls.Add(lab); y += 22;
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
                        MarkDirty(); RefreshPreview();
                    };
                    _datePickers[f.Key] = picker;
                    Host.Controls.Add(picker);
                    Host.Controls.Add(preview);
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
                    string lastAppliedTitle = null;
                    combo.TextChanged += (s2, e) => {
                        // typing a পদবি exactly applies it too (C-08)
                        var exact = TitleApply.FindExact(
                            _titles.ForOrg(_org), combo.Text);
                        if (exact != null && exact.Title != lastAppliedTitle) {
                            lastAppliedTitle = exact.Title;
                            _titleTouched = true;
                            ApplyTitleEntry(exact.Title);
                        } else if (exact == null) lastAppliedTitle = null;
                        SchedulePreview();
                    };
                    combo.SelectedIndexChanged += (s2, e) => {
                        _titleTouched = true;
                        lastAppliedTitle = combo.Text.Trim();
                        ApplyTitleEntry(combo.Text);
                        RefreshPreview();
                    };
                    // re-selecting the already-selected title fires no
                    // SelectedIndexChanged — apply again explicitly
                    combo.SelectionChangeCommitted += (s2, e) => {
                        _titleTouched = true;
                        lastAppliedTitle = combo.Text.Trim();
                        ApplyTitleEntry(combo.Text);
                        RefreshPreview();
                    };
                    _titleCombos[f.Key] = combo;
                    Host.Controls.Add(combo);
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
                    Host.Controls.Add(box);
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
                        box.TextChanged += (s2, e) => { updateCounter(); SchedulePreview(); };
                        Host.Controls.Add(counter);
                        y += boxH + 18;
                    } else {
                        box.TextChanged += (s2, e) => SchedulePreview();
                        y += boxH + 6;
                    }
                }
                if (f.Hint != null && f.Hint.Length > 0) {
                    var hint = new Label {
                        Text = f.Hint, Location = new Point(24, y), Width = 300, Height = 28,
                        ForeColor = Color.FromArgb(110, 110, 110),
                        Font = new Font("Segoe UI", 8.5f)
                    };
                    Host.Controls.Add(hint);
                    y += 30;
                } else y += 4;
            }

            if (type.HasPhoto) {
                y = GroupHeader(FieldGroups.Photo, y);
                ActionButton("ছবি বেছে নিন", 24, y, 146, (s, e) => PickPhoto());
                ActionButton("ছবি সরান", 178, y, 146, (s, e) => {
                    SetPhoto(null, "");
                    _zoom = 1; _offX = _offY = 0;
                    MarkDirty(); RefreshPreview();
                });
                y += 46;
                var zl = new Label { Text = "Zoom:", Location = new Point(24, y + 4), AutoSize = true };
                Host.Controls.Add(zl);
                var zoom = new TrackBar {
                    Location = new Point(80, y), Width = 244, Minimum = 100, Maximum = 300,
                    Value = (int)(_zoom * 100), TickStyle = TickStyle.None
                };
                zoom.Scroll += (s, e) => { _zoom = zoom.Value / 100.0; MarkDirty(); SchedulePreview(); };
                Host.Controls.Add(zoom);
                y += 40;
                Host.Controls.Add(new Label {
                    Text = "ছবি সরাতে প্রিভিউতে drag করুন।",
                    Location = new Point(24, y), Width = 300, ForeColor = Color.Gray
                });
                y += 28;
            }

            if (type.Module == "video") {
                y = BuildVideoEditor(y);
            }

            if (type.Module == "video") {
                ActionButton("প্রজেক্ট সেভ (Ctrl+S)", 24, y, 146,
                    (s, e) => SaveProject());
                ActionButton("প্রজেক্ট খুলুন", 178, y, 146, (s, e) => {
                    using (var dlg = new OpenFileDialog {
                        Filter = "BJ Studio Project|*.bjstudio" })
                        if (dlg.ShowDialog() == DialogResult.OK)
                            OpenProject(dlg.FileName);
                });
                y += 48;
            } else {
                BuildExportPanel(type);
            }
            if (_fieldHost != null)
                _fieldHost.AutoScrollMinSize = new Size(0, y + 24);

            if (type.Module == "video") {
                BuildPreviewPanel();
                if (_clips.Count > 0) SetPreviewClip(Math.Min(
                    Math.Max(0, _clipList.SelectedIndex), _clips.Count - 1));
            } else {
                _preview = new PictureBox {
                    Dock = DockStyle.Fill,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Color.FromArgb(230, 235, 230),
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
                _preview.MouseUp += (s, e) => {
                    bool wasDrag = Math.Abs(e.X - _dragStart.X) > 5
                        || Math.Abs(e.Y - _dragStart.Y) > 5;
                    _dragging = false;
                    if (!wasDrag && _preview.Height > 0)
                        FocusFieldForPreviewClick(
                            (double)e.Y / _preview.Height);
                    else MarkDirty();
                };
                _centreHost.Controls.Add(_preview);
            }
            RefreshPreview();
            RefreshTimeline();
            _building = false;
            _dirty = keepFields && wasDirty;
        }

        void SetPhoto(Image img, string path)
        {
            var old = _photo;
            _photo = img;
            _photoPath = path ?? "";
            if (old != null && old != img) old.Dispose();
        }

        /* Always set name/photo from the entry — blank clears at once,
           so the previous person's name/photo never stays (C-08). */
        void ApplyTitleEntry(string title)
        {
            var entry = TitleApply.FindExact(_titles.ForOrg(_org), title);
            if (entry == null) return;
            string name, photoPath;
            TitleApply.Resolve(entry, out name, out photoPath);
            if (_type != null && _type.Module == "video") {
                // speaker editor: blank entry clears name/photo at once
                var sp = SelectedSpeaker();
                if (sp != null) {
                    sp.Name = name; sp.PhotoPath = photoPath;
                    if (_speakerName != null) _speakerName.Text = name;
                    RefreshSpeakerList(false);
                }
                return;
            }
            TextBox nameBox;
            if (_boxes.TryGetValue("name", out nameBox)) nameBox.Text = name;
            if (_boxes.TryGetValue("signname", out nameBox)) nameBox.Text = name;
            if (photoPath.Length > 0 && File.Exists(photoPath)) {
                try {
                    SetPhoto(LoadImageUnlocked(photoPath), photoPath);
                    _zoom = 1; _offX = _offY = 0;
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "ApplyTitlePhoto", ex);
                    SetPhoto(null, "");
                    _zoom = 1; _offX = _offY = 0;
                    MessageBox.Show("এই পদবির ছবি খোলা যায়নি, তাই আগের ছবি "
                        + "সরিয়ে দেওয়া হয়েছে। Settings থেকে ছবি আবার বসান।");
                }
            } else {
                if (photoPath.Length > 0)
                    MessageBox.Show("এই পদবির ছবির ফাইল পাওয়া যায়নি, তাই আগের "
                        + "ছবি সরিয়ে দেওয়া হয়েছে। Settings থেকে ছবি আবার বসান।");
                SetPhoto(null, "");
                _zoom = 1; _offX = _offY = 0;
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
                    SetPhoto(LoadImageUnlocked(dlg.FileName), dlg.FileName);
                    _zoom = 1; _offX = _offY = 0;
                    MarkDirty(); RefreshPreview();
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
        /* Reject an output that would overwrite a source file (C-06). */
        bool OutputOverwritesInput(string output)
        {
            var inputs = new List<string> { _photoPath, _projectPath, _videoPath };
            foreach (var c in _clips) inputs.Add(c.Path);
            string conflict = PathGuard.OutputConflict(output, inputs);
            if (conflict == null) return false;
            MessageBox.Show("এই ফাইলের উপরেই সেভ করা যাবে না — এটি মূল ছবি/ভিডিও/"
                + "প্রজেক্ট ফাইল, সেভ করলে সেটি নষ্ট হয়ে যাবে:\n" + conflict
                + "\nঅন্য নাম বা অন্য ফোল্ডার বেছে নিন।");
            return true;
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
                if (OutputOverwritesInput(dlg.FileName)) return;
                try {
                    using (var bmp = Renderer.Render(_type.Id, CurrentInput()))
                        Renderer.SaveImage(bmp, dlg.FileName);
                    MessageBox.Show("সেভ হয়েছে:\n" + dlg.FileName);
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "ExportImage", ex);
                    MessageBox.Show("ছবি সেভ করা যায়নি: " + ex.Message);
                }
            }
        }
        void ExportNoticePdf()
        {
            using (var dlg = new SaveFileDialog {
                Filter = "PDF|*.pdf", InitialDirectory = SaveFolder(),
                FileName = "notice-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".pdf"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                if (OutputOverwritesInput(dlg.FileName)) return;
                try {
                    using (var bmp = Renderer.Render(_type.Id, CurrentInput()))
                        Renderer.SavePdfA4(bmp, dlg.FileName);
                    MessageBox.Show("সেভ হয়েছে:\n" + dlg.FileName);
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "ExportNoticePdf", ex);
                    MessageBox.Show("PDF সেভ করা যায়নি: " + ex.Message);
                }
            }
        }

        // ---------- project save/open ----------
        bool SaveProject()
        {
            using (var dlg = new SaveFileDialog {
                Filter = "BJ Studio Project|*.bjstudio", InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-project.bjstudio"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return false;
                var inputs = new List<string> { _photoPath, _videoPath };
                foreach (var c in _clips) inputs.Add(c.Path);
                string conflict = PathGuard.OutputConflict(dlg.FileName, inputs);
                if (conflict != null) {
                    MessageBox.Show("এই ফাইলের উপরেই প্রজেক্ট সেভ করা যাবে না — "
                        + "এটি মূল ছবি/ভিডিও ফাইল, সেভ করলে সেটি নষ্ট হয়ে যাবে:\n"
                        + conflict + "\nঅন্য নাম বেছে নিন।");
                    return false;
                }
                try {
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
                p.Clips = new List<ClipItem>();
                foreach (var c in _clips) p.Clips.Add(c.Clone());
                p.VideoOptions = CloneOptions(_videoOpt);
                p.Speakers = CloneSpeakers(_speakers);
                if (_speakers.Count > 0) {
                    p.Fields["name"] = _speakers[0].Name ?? "";
                    p.Fields["title"] = _speakers[0].Title ?? "";
                }
                if (_clips.Count > 0) p.VideoPath = _clips[0].Path;
                JsonStore.Save(dlg.FileName, p);
                _projectPath = dlg.FileName;
                try {
                    RecentStore.Add(RecentPath, dlg.FileName,
                        _type.Name + " — " + Orgs.Branch[_org]);
                } catch { }
                _dirty = false;
                MessageBox.Show("প্রজেক্ট সেভ হয়েছে।");
                return true;
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "SaveProject", ex);
                    MessageBox.Show("প্রজেক্ট সেভ করা যায়নি: " + ex.Message);
                    return false;
                }
            }
        }

        void OpenProject(string path)
        {
            if (BlockedByExport()) return;
            if (!ConfirmLeave()) return;
            _dirty = false;
            ProjectData p;
            try {
                p = JsonStore.Load<ProjectData>(path);
            } catch (Exception ex) {
                ErrorLog.Append(_baseDir, "OpenProject", ex);
                p = null;
            }
            if (p == null) {
                string recovery = JsonStore.TakeRecoveryMessage();
                MessageBox.Show(recovery ?? "প্রজেক্ট ফাইল খোলা যায়নি।");
                return;
            }
            p.Normalize(); // corrupt/old members never crash (C-04)
            _org = p.Org;
            _orgCombo.SelectedIndex = _org;
            _keptFields = new Dictionary<string, string>(p.Fields);
            SetPhoto(null, p.PhotoPath);
            if (_photoPath.Length > 0 && File.Exists(_photoPath)) {
                try { SetPhoto(LoadImageUnlocked(_photoPath), _photoPath); }
                catch { SetPhoto(null, ""); }
            } else if (_photoPath.Length > 0) _photoPath = "";
            _zoom = p.PhotoZoom; _offX = p.PhotoOffX; _offY = p.PhotoOffY;
            _videoPath = p.VideoPath;
            _clips.Clear();
            if (p.Clips != null && p.Clips.Count > 0) {
                foreach (var c in p.Clips) if (c != null) _clips.Add(c.Clone());
            } else if (_videoPath.Length > 0) {
                // legacy single-video project
                _clips.Add(new ClipItem { Path = _videoPath,
                    TrimStart = p.TrimStart, TrimEnd = p.TrimEnd });
            }
            if (p.VideoOptions != null) _videoOpt = CloneOptions(p.VideoOptions);
            // old projects: single name/title -> first speaker entry
            _speakers.Clear();
            foreach (var sp in p.EnsureSpeakers()) _speakers.Add(sp.Clone());
            _speakersFromProject = true;
            bool wasLive = p.Type == "video-live";
            BuildMaker(Catalog.ById(p.Type));
            if (wasLive)
                MessageBox.Show("লাইভ ফ্রেম ডিজাইনটি বাদ দেওয়া হয়েছে (সফটওয়্যারে "
                    + "লাইভ ফিচার নেই)। প্রজেক্টটি কাছাকাছি ওয়াইডস্ক্রিন প্যাকেজ "
                    + "(১৬:৯) ডিজাইনে খোলা হয়েছে — লেখা, ক্লিপ ও নাম ঠিক আছে।");
            if (Catalog.IsLegacyLandscape(p.Type))
                MessageBox.Show("এই প্রজেক্টটি আগের ল্যান্ডস্কেপ ডিজাইনে করা। " +
                    "এখন ডিজাইনটি বর্গ (1080×1080) আকারে খোলা হয়েছে, লেখা-ছবি ঠিক আছে।");
            foreach (var c in _clips) if (c.Duration <= 0) ProbeClipAsync(c);
            RefreshClipList(); SyncClipEditor();
            _projectPath = path;
            try {
                RecentStore.Add(RecentPath, path,
                    Catalog.ById(p.Type).Name + " — " + Orgs.Branch[_org]);
            } catch { }
            string recovery2 = JsonStore.TakeRecoveryMessage();
            if (!string.IsNullOrEmpty(recovery2)) MessageBox.Show(recovery2);
        }

        // ---------- v0.4.0 video editor ----------
        string FfmpegPath { get { return Path.Combine(_baseDir, "ffmpeg.exe"); } }

        Label SmallLabel(string text, int x, int y, int w = 300)
        {
            var l = new Label { Text = text, Location = new Point(x, y), Width = w,
                Height = 20, ForeColor = Renderer.Green2,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            Host.Controls.Add(l); return l;
        }
        CheckBox OptCheck(string text, int x, int y, bool value, Action<bool> onChange)
        {
            var c = new CheckBox { Text = text, Location = new Point(x, y),
                Width = 300, Height = 26, Checked = value };
            c.CheckedChanged += (s, e) => onChange(c.Checked);
            Host.Controls.Add(c); return c;
        }
        ComboBox OptCombo(int x, int y, int w, string[] items, int selected,
            Action<int> onChange)
        {
            var c = new ComboBox { Location = new Point(x, y), Width = w,
                DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selected));
            c.SelectedIndexChanged += (s, e) => onChange(c.SelectedIndex);
            Host.Controls.Add(c); return c;
        }

        int BuildVideoEditor(int y)
        {
            SmallLabel("ভিডিও ক্লিপ (একাধিক জোড়া দেওয়া যাবে)", 24, y); y += 24;
            _clipList = new ListBox { Location = new Point(24, y), Width = 300,
                Height = 104, Font = new Font("Segoe UI", 9.5f) };
            _clipList.SelectedIndexChanged += (s, e) => {
                SyncClipEditor();
                if (_clipList.SelectedIndex >= 0)
                    SetPreviewClip(_clipList.SelectedIndex);
            };
            Host.Controls.Add(_clipList); y += 110;
            ActionButton("＋ ক্লিপ যোগ করুন", 24, y, 146, (s, e) => PickVideos(), primary: true);
            ActionButton("বাদ দিন", 178, y, 146, (s, e) => RemoveClip());
            y += 44;
            ActionButton("↑ উপরে", 24, y, 146, (s, e) => MoveClip(-1));
            ActionButton("↓ নিচে", 178, y, 146, (s, e) => MoveClip(1));
            y += 48;
            _totalDurLabel = new Label { Location = new Point(24, y), Width = 300,
                Height = 22, ForeColor = Renderer.Green,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold) };
            Host.Controls.Add(_totalDurLabel); y += 28;

            SmallLabel("বেছে নেওয়া ক্লিপ কাটুন (trim)", 24, y); y += 24;
            Host.Controls.Add(new Label { Text = "শুরু (সেকেন্ড):",
                Location = new Point(24, y), AutoSize = true });
            _trimStart = new TextBox { Location = new Point(150, y), Width = 80, Text = "0" };
            _trimStart.Leave += (s, e) => ApplyTrim();
            Host.Controls.Add(_trimStart);
            Host.Controls.Add(new Label { Text = "শেষ (0=শেষ পর্যন্ত):",
                Location = new Point(24, y + 34), AutoSize = true });
            _trimEnd = new TextBox { Location = new Point(180, y + 34), Width = 80, Text = "0" };
            _trimEnd.Leave += (s, e) => ApplyTrim();
            Host.Controls.Add(_trimEnd);
            y += 72;
            ActionButton("প্রিভিউ থেকে শুরু ধরুন", 24, y, 146,
                (s, e) => TrimFromPreview(true));
            ActionButton("প্রিভিউ থেকে শেষ ধরুন", 178, y, 146,
                (s, e) => TrimFromPreview(false));
            y += 48;
            _muteCheck = OptCheck("এই ক্লিপের শব্দ বন্ধ (mute)", 24, y, false, v => {
                var c = SelectedClip(); if (c != null) c.Mute = v;
            }); y += 30;
            Host.Controls.Add(new Label { Text = "ক্লিপ ঘোরানো:",
                Location = new Point(24, y + 3), AutoSize = true });
            _rotateCombo = OptCombo(130, y, 120,
                new[] { "ঘোরানো নয়", "90°", "180°", "270°" }, 0, idx => {
                    var c = SelectedClip();
                    if (c != null) c.Rotate = idx * 90;
                });
            y += 38;

            SmallLabel("শব্দ ও ছবি", 24, y); y += 24;
            Host.Controls.Add(new Label { Text = "ফ্রেম:",
                Location = new Point(24, y + 3), AutoSize = true });
            _fillCombo = OptCombo(80, y, 244,
                new[] { "ফ্রেম ভরিয়ে (crop)", "পুরোটা দেখিয়ে (কালো বার)" },
                _videoOpt.Fill ? 0 : 1, idx => _videoOpt.Fill = idx == 0);
            y += 36;
            Host.Controls.Add(new Label { Text = "Volume:",
                Location = new Point(24, y + 4), AutoSize = true });
            _volumeBar = new TrackBar { Location = new Point(90, y), Width = 234,
                Minimum = 0, Maximum = 150, Value = (int)(_videoOpt.Volume * 100),
                TickStyle = TickStyle.None };
            _volumeBar.Scroll += (s, e) => _videoOpt.Volume = _volumeBar.Value / 100.0;
            Host.Controls.Add(_volumeBar); y += 40;
            _loudnormCheck = OptCheck("অডিও পরিষ্কার (loudnorm)", 24, y,
                _videoOpt.Loudnorm, v => _videoOpt.Loudnorm = v); y += 30;
            _fadeCheck = OptCheck("শুরু-শেষে fade", 24, y,
                _videoOpt.Fade, v => _videoOpt.Fade = v); y += 30;

            // ---- v0.7.0 multi-speaker lower thirds ----
            SmallLabel("বক্তার নাম (লোয়ার থার্ড) — যার পালা, তার নাম তখনই আসবে", 24, y); y += 24;
            _speakerList = new ListBox { Location = new Point(24, y), Width = 300,
                Height = 76, Font = new Font("Segoe UI", 9.5f) };
            _speakerList.SelectedIndexChanged += (s, e) => SyncSpeakerEditor();
            Host.Controls.Add(_speakerList); y += 82;
            ActionButton("＋ বক্তা যোগ করুন", 24, y, 146,
                (s, e) => AddSpeaker(false), primary: true);
            ActionButton("বাদ দিন", 178, y, 146, (s, e) => RemoveSpeaker());
            y += 44;
            ActionButton("একই বক্তা আবার বসান", 24, y, 146,
                (s, e) => AddSpeaker(true));
            ActionButton("সময় অনুযায়ী সাজান", 178, y, 146, (s, e) => {
                var sel = SelectedSpeaker();
                SpeakerTiming.SortByTime(_speakers);
                RefreshSpeakerList(true);
                if (sel != null) _speakerList.SelectedIndex = _speakers.IndexOf(sel);
            });
            y += 48;
            Host.Controls.Add(new Label { Text = "নাম:",
                Location = new Point(24, y + 3), AutoSize = true });
            _speakerName = new TextBox { Location = new Point(80, y), Width = 244,
                MaxLength = 40, Font = new Font("Segoe UI", 11f) };
            _speakerName.TextChanged += (s, e) => {
                var sp = SelectedSpeaker(); if (sp == null) return;
                sp.Name = _speakerName.Text;
                RefreshSpeakerList(false); SchedulePreview();
            };
            Host.Controls.Add(_speakerName); y += 36;
            Host.Controls.Add(new Label { Text = "পদবি:",
                Location = new Point(24, y + 3), AutoSize = true });
            _speakerTitle = new ComboBox { Location = new Point(80, y), Width = 244,
                DropDownStyle = ComboBoxStyle.DropDown, MaxLength = 60 };
            foreach (var entry in _titles.ForOrg(_org))
                _speakerTitle.Items.Add(entry.Title);
            string lastSpeakerTitle = null;
            _speakerTitle.TextChanged += (s, e) => {
                var sp = SelectedSpeaker(); if (sp == null) return;
                sp.Title = _speakerTitle.Text;
                var exact = TitleApply.FindExact(_titles.ForOrg(_org),
                    _speakerTitle.Text);
                if (exact != null && exact.Title != lastSpeakerTitle) {
                    lastSpeakerTitle = exact.Title;
                    ApplyTitleEntry(exact.Title); // blank clears name/photo
                } else if (exact == null) lastSpeakerTitle = null;
                RefreshSpeakerList(false); SchedulePreview();
            };
            _speakerTitle.SelectionChangeCommitted += (s, e) => {
                lastSpeakerTitle = _speakerTitle.Text.Trim();
                ApplyTitleEntry(_speakerTitle.Text);
                RefreshPreview();
            };
            Host.Controls.Add(_speakerTitle); y += 36;
            Host.Controls.Add(new Label { Text = "শুরু (সেকেন্ড):",
                Location = new Point(24, y + 3), AutoSize = true });
            _speakerStart = new TextBox { Location = new Point(130, y), Width = 60 };
            _speakerStart.Leave += (s, e) => HarvestSpeakerTimes();
            Host.Controls.Add(_speakerStart);
            Host.Controls.Add(new Label { Text = "কতক্ষণ:",
                Location = new Point(202, y + 3), AutoSize = true });
            _speakerDur = new TextBox { Location = new Point(256, y), Width = 60 };
            _speakerDur.Leave += (s, e) => HarvestSpeakerTimes();
            Host.Controls.Add(_speakerDur); y += 38;
            ActionButton("প্রিভিউর এই জায়গায় নাম বসান", 24, y, 300, (s, e) => {
                var sp = SelectedSpeaker();
                if (sp == null) { AddSpeaker(false); sp = SelectedSpeaker(); }
                if (sp == null) return;
                sp.Start = Math.Round(MainPreviewTime(), 2);
                SpeakerTiming.SortByTime(_speakers);
                RefreshSpeakerList(true);
                _speakerList.SelectedIndex = _speakers.IndexOf(sp);
                SyncSpeakerEditor(); RefreshPreview();
            });
            y += 44;
            _speakerWarn = new Label { Location = new Point(24, y), Width = 300,
                Height = 44, ForeColor = Color.Firebrick,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            Host.Controls.Add(_speakerWarn); y += 48;
            Host.Controls.Add(new Label {
                Text = "নাম সাধারণত ৬ সেকেন্ড থাকে, তারপর চলে যায় — পুরো ভিডিও থাকে না। "
                    + "প্রিভিউ চালিয়ে বক্তা শুরুর জায়গায় থামিয়ে উপরের বোতাম চাপুন।",
                Location = new Point(24, y), Width = 300, Height = 44,
                ForeColor = Color.Gray, Font = new Font("Segoe UI", 9f) });
            y += 48;
            RefreshSpeakerList(true);

            SmallLabel("অ্যানিমেশন, লোগো ও সময়", 24, y); y += 24;
            _animCheck = OptCheck("অ্যানিমেশন (আসা-যাওয়া মসৃণ হবে; বন্ধ করলেও সময় থাকবে)", 24, y,
                _videoOpt.Animation, v => _videoOpt.Animation = v); y += 30;
            _logoCheck = OptCheck("লোগো দেখান (পুরো ভিডিও, কোণে স্থির)", 24, y,
                _videoOpt.LogoOn, v => { _videoOpt.LogoOn = v; RefreshPreview(); }); y += 30;
            _shineCheck = OptCheck("লোগো ঝলক/flip (৩০ সেকেন্ডে একবার; ডিফল্ট বন্ধ)", 24, y,
                _videoOpt.LogoShine, v => _videoOpt.LogoShine = v); y += 32;
            Host.Controls.Add(new Label { Text = "লোগোর জায়গা:",
                Location = new Point(24, y + 3), AutoSize = true });
            _logoPosCombo = OptCombo(130, y, 90, new[] { "ডানে", "বামে" },
                _videoOpt.LogoPos, idx => { _videoOpt.LogoPos = idx; RefreshPreview(); });
            _logoSizeCombo = OptCombo(228, y, 96, new[] { "ছোট", "মাঝারি", "বড়" },
                _videoOpt.LogoSize, idx => { _videoOpt.LogoSize = idx; RefreshPreview(); });
            y += 40;
            _strapCheck = OptCheck("হেডলাইন/প্যানেল পুরো ভিডিও রাখুন (ডিফল্ট বন্ধ)", 24, y,
                _videoOpt.PersistentStrap,
                v => { _videoOpt.PersistentStrap = v; RefreshPreview(); }); y += 30;
            Host.Controls.Add(new Label { Text = "হেডলাইন কতক্ষণ (সেকেন্ড):",
                Location = new Point(24, y + 3), AutoSize = true });
            _headlineDurBox = new TextBox { Location = new Point(210, y), Width = 60,
                Text = _videoOpt.HeadlineDur.ToString("0.###") };
            _headlineDurBox.Leave += (s, e) => {
                double v;
                if (double.TryParse(_headlineDurBox.Text, out v))
                    _videoOpt.HeadlineDur = Math.Max(2, Math.Min(30, v));
                _headlineDurBox.Text = _videoOpt.HeadlineDur.ToString("0.###");
                RefreshPreview();
            };
            Host.Controls.Add(_headlineDurBox); y += 38;
            if (VideoDesigns.HasTicker(_type.Id)) {
                _tickerCheck = OptCheck("চলমান লেখা (টিকার) — ডিফল্ট বন্ধ", 24, y,
                    _videoOpt.TickerOn,
                    v => { _videoOpt.TickerOn = v; RefreshPreview(); });
                y += 32;
            }

            var spec = VideoDesigns.Spec(_type.Id);
            SmallLabel("ইনট্রো ও আউট্রো কার্ড (ঐচ্ছিক)", 24, y); y += 24;
            _introCheck = OptCheck("ইনট্রো কার্ড (শুরুতে)", 24, y,
                _videoOpt.EffectiveIntro(spec), v => {
                    _videoOpt.IntroSetting = v ? 1 : 2;
                    if (v && _videoOpt.TitleDur <= 0.1) _videoOpt.TitleDur = 3;
                    UpdateTotalDuration();
                }); y += 30;
            _outroCheck = OptCheck("আউট্রো কার্ড (শেষে)", 24, y,
                _videoOpt.EffectiveOutro(spec), v => {
                    _videoOpt.OutroSetting = v ? 1 : 2;
                    if (v && _videoOpt.OutroDur <= 0.1) _videoOpt.OutroDur = 3.5;
                    UpdateTotalDuration();
                }); y += 32;
            Host.Controls.Add(new Label { Text = "ইনট্রো:",
                Location = new Point(24, y + 3), AutoSize = true });
            _titleDurBox = new TextBox { Location = new Point(90, y), Width = 60,
                Text = _videoOpt.TitleDur.ToString("0.###") };
            _titleDurBox.Leave += (s, e) => {
                double v; if (double.TryParse(_titleDurBox.Text, out v))
                    _videoOpt.TitleDur = Math.Max(0, Math.Min(10, v));
                UpdateTotalDuration();
            };
            Host.Controls.Add(_titleDurBox);
            Host.Controls.Add(new Label { Text = "আউট্রো:",
                Location = new Point(170, y + 3), AutoSize = true });
            _outroDurBox = new TextBox { Location = new Point(232, y), Width = 60,
                Text = _videoOpt.OutroDur.ToString("0.###") };
            _outroDurBox.Leave += (s, e) => {
                double v; if (double.TryParse(_outroDurBox.Text, out v))
                    _videoOpt.OutroDur = Math.Max(0, Math.Min(10, v));
                UpdateTotalDuration();
            };
            Host.Controls.Add(_outroDurBox);
            y += 44;

            SmallLabel("এক্সপোর্ট", 24, y); y += 24;
            Host.Controls.Add(new Label { Text = "মান:",
                Location = new Point(24, y + 3), AutoSize = true });
            _qualityCombo = OptCombo(70, y, 254,
                new[] { "ছোট আপলোড (দ্রুত, কম MB)", "সাধারণ (সুপারিশ)", "উচ্চ মান" },
                _videoOpt.Quality, idx => _videoOpt.Quality = idx);
            y += 40;
            // Export button/progress/ETA live in the header (top-right,
            // blueprint 4.3); keep the same fields wired to them.
            _exportBtn = _headerExportBtn;
            _cancelBtn = _headerCancelBtn;
            _progress = _headerProgress;
            _etaLabel = _headerEtaLabel;
            Host.Controls.Add(new Label {
                Text = "Export বোতাম উপরে ডানদিকে — অগ্রগতি ও বাকি সময় সেখানেই দেখাবে।",
                Location = new Point(24, y), Width = 300, Height = 36,
                ForeColor = Color.Gray, Font = new Font("Segoe UI", 9f) });
            y += 42;
            _openFolderBtn = ActionButton("তৈরি ভিডিওর ফোল্ডার খুলুন", 24, y, 300,
                (s, e) => {
                    if (_lastExportPath.Length > 0 && File.Exists(_lastExportPath))
                        Process.Start("explorer.exe", "/select,\"" + _lastExportPath + "\"");
                });
            _openFolderBtn.Enabled = _lastExportPath.Length > 0;
            y += 48;
            RefreshClipList();
            return y;
        }

        SpeakerEntry SelectedSpeaker()
        {
            int i = _speakerList != null ? _speakerList.SelectedIndex : -1;
            return i >= 0 && i < _speakers.Count ? _speakers[i] : null;
        }
        void RefreshSpeakerList(bool reselect)
        {
            if (_speakerList == null) return;
            int sel = _speakerList.SelectedIndex;
            _speakerList.Items.Clear();
            for (int i = 0; i < _speakers.Count; i++) {
                var sp = _speakers[i];
                string nm = (sp.Name ?? "").Trim().Length > 0
                    ? sp.Name.Trim() : "(নাম বসান)";
                _speakerList.Items.Add((i + 1) + ". " + nm
                    + "  —  " + FfmpegVideo.FormatClock(sp.Start)
                    + " থেকে " + BengaliDate.Digits(sp.Duration.ToString("0.#"))
                    + " সেকেন্ড");
            }
            if (_speakers.Count > 0)
                _speakerList.SelectedIndex = Math.Max(0,
                    Math.Min(reselect ? 0 : sel, _speakers.Count - 1));
            if (_speakerWarn != null)
                _speakerWarn.Text = SpeakerTiming.Validate(_speakers) ?? "";
            RefreshTimeline();
        }
        void SyncSpeakerEditor()
        {
            var sp = SelectedSpeaker();
            if (sp == null) return;
            if (_speakerName != null && _speakerName.Text != (sp.Name ?? ""))
                _speakerName.Text = sp.Name ?? "";
            if (_speakerTitle != null && _speakerTitle.Text != (sp.Title ?? ""))
                _speakerTitle.Text = sp.Title ?? "";
            if (_speakerStart != null)
                _speakerStart.Text = sp.Start.ToString("0.##");
            if (_speakerDur != null)
                _speakerDur.Text = sp.Duration.ToString("0.##");
            if (_speakerWarn != null)
                _speakerWarn.Text = SpeakerTiming.Validate(_speakers) ?? "";
        }
        void HarvestSpeakerTimes()
        {
            var sp = SelectedSpeaker(); if (sp == null) return;
            double v;
            if (double.TryParse(_speakerStart.Text, out v))
                sp.Start = Math.Max(0, v);
            if (double.TryParse(_speakerDur.Text, out v))
                sp.Duration = Math.Max(1, v);
            SpeakerTiming.SortByTime(_speakers);
            RefreshSpeakerList(false);
            _speakerList.SelectedIndex = _speakers.IndexOf(sp);
            SyncSpeakerEditor(); RefreshPreview();
        }
        void AddSpeaker(bool samePerson)
        {
            var sel = SelectedSpeaker();
            var sp = new SpeakerEntry();
            if (samePerson && sel != null) {
                sp.Name = sel.Name; sp.Title = sel.Title;
                sp.PhotoPath = sel.PhotoPath;
            }
            sp.Start = Math.Round(MainPreviewTime(), 2);
            if (_clips.Count == 0 && _speakers.Count > 0) {
                double lastEnd = 0;
                foreach (var e in _speakers) lastEnd = Math.Max(lastEnd, e.End);
                sp.Start = Math.Round(lastEnd + 0.3, 2);
            }
            sp.Duration = SpeakerTiming.DefaultDuration(_speakers, sp.Name);
            _speakers.Add(sp);
            MarkDirty();
            SpeakerTiming.SortByTime(_speakers);
            RefreshSpeakerList(false);
            _speakerList.SelectedIndex = _speakers.IndexOf(sp);
            SyncSpeakerEditor(); RefreshPreview();
        }
        void RemoveSpeaker()
        {
            int i = _speakerList != null ? _speakerList.SelectedIndex : -1;
            if (i < 0 || i >= _speakers.Count) return;
            _speakers.RemoveAt(i);
            MarkDirty();
            if (_speakers.Count == 0)
                _speakers.Add(new SpeakerEntry()); // keep one blank entry
            RefreshSpeakerList(true);
            SyncSpeakerEditor(); RefreshPreview();
        }

        ClipItem SelectedClip()
        {
            int i = _clipList != null ? _clipList.SelectedIndex : -1;
            return i >= 0 && i < _clips.Count ? _clips[i] : null;
        }
        void RefreshClipList()
        {
            if (_clipList == null) return;
            int sel = _clipList.SelectedIndex;
            _clipList.Items.Clear();
            for (int i = 0; i < _clips.Count; i++) {
                var c = _clips[i];
                _clipList.Items.Add((i + 1) + ". " + Path.GetFileName(c.Path)
                    + "  (" + FfmpegVideo.FormatClock(c.EffectiveDuration)
                    + (c.Mute ? ", mute" : "") + ")");
            }
            if (_clips.Count > 0)
                _clipList.SelectedIndex = Math.Max(0, Math.Min(sel, _clips.Count - 1));
            UpdateTotalDuration();
            RefreshTimeline();
        }
        void UpdateTotalDuration()
        {
            if (_totalDurLabel == null) return;
            double main = 0;
            foreach (var c in _clips) main += c.EffectiveDuration;
            double total = main;
            if (_type != null) {
                var spec = VideoDesigns.Spec(_type.Id);
                if (_videoOpt.EffectiveIntro(spec)) total += _videoOpt.TitleDur;
                if (_videoOpt.EffectiveOutro(spec)) total += _videoOpt.OutroDur;
            }
            _totalDurLabel.Text = _clips.Count == 0
                ? "কোনো ক্লিপ যোগ করা হয়নি"
                : "মোট দৈর্ঘ্য: " + FfmpegVideo.FormatClock(total)
                  + " (" + BengaliDate.Digits(_clips.Count.ToString()) + "টি ক্লিপ)";
        }
        void SyncClipEditor()
        {
            var c = SelectedClip();
            if (c == null) return;
            if (_trimStart != null) _trimStart.Text = c.TrimStart.ToString("0.###");
            if (_trimEnd != null) _trimEnd.Text = c.TrimEnd.ToString("0.###");
            if (_muteCheck != null) _muteCheck.Checked = c.Mute;
            if (_rotateCombo != null) _rotateCombo.SelectedIndex = c.Rotate / 90;
        }
        void ApplyTrim()
        {
            var c = SelectedClip(); if (c == null) return;
            double v;
            if (double.TryParse(_trimStart.Text, out v)) c.TrimStart = Math.Max(0, v);
            if (double.TryParse(_trimEnd.Text, out v)) c.TrimEnd = Math.Max(0, v);
            RefreshClipList();
        }
        void TrimFromPreview(bool isStart)
        {
            var c = SelectedClip();
            if (c == null) { MessageBox.Show("আগে একটি ক্লিপ বেছে নিন।"); return; }
            if (isStart) { c.TrimStart = Math.Round(_previewPos, 2); _trimStart.Text = c.TrimStart.ToString("0.##"); }
            else { c.TrimEnd = Math.Round(_previewPos, 2); _trimEnd.Text = c.TrimEnd.ToString("0.##"); }
            RefreshClipList();
        }
        void PickVideos()
        {
            using (var dlg = new OpenFileDialog {
                Filter = "ভিডিও|*.mp4;*.mov;*.mkv;*.avi;*.webm;*.3gp;*.m4v",
                Multiselect = true
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                foreach (string path in dlg.FileNames) AddClip(path);
            }
        }
        void AddClip(string path)
        {
            var clip = new ClipItem { Path = path };
            _clips.Add(clip);
            MarkDirty();
            RefreshClipList();
            _clipList.SelectedIndex = _clips.Count - 1;
            ProbeClipAsync(clip);
        }
        void RemoveClip()
        {
            int i = _clipList.SelectedIndex;
            if (i < 0 || i >= _clips.Count) return;
            _clips.RemoveAt(i);
            MarkDirty();
            _previewClipIndex = -1;
            RefreshClipList();
        }
        void MoveClip(int dir)
        {
            int i = _clipList.SelectedIndex;
            int j = i + dir;
            if (i < 0 || j < 0 || j >= _clips.Count) return;
            var tmp = _clips[i]; _clips[i] = _clips[j]; _clips[j] = tmp;
            MarkDirty();
            RefreshClipList();
            _clipList.SelectedIndex = j;
        }
        /* Probe on a background thread — big files never hang the UI. */
        void ProbeClipAsync(ClipItem clip)
        {
            var thread = new Thread(() => {
                var probe = ProbeFile(clip.Path);
                try {
                    BeginInvoke((Action)(() => {
                        clip.Duration = probe.Duration;
                        clip.HasAudio = probe.HasAudio;
                        if (probe.Rotation == 90 || probe.Rotation == -90)
                            clip.Rotate = probe.Rotation == 90 ? 90 : 270;
                        RefreshClipList();
                        SyncClipEditor();
                        if (_previewClipIndex == _clips.IndexOf(clip))
                            UpdateSeekRange();
                    }));
                } catch { }
            });
            thread.IsBackground = true;
            thread.Start();
        }
        FfmpegVideo.ProbeResult ProbeFile(string path)
        {
            try {
                var psi = new ProcessStartInfo(FfmpegPath,
                    FfmpegArgs.BuildProbeDuration(path)) {
                    UseShellExecute = false, RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi)) {
                    string err = proc.StandardError.ReadToEnd();
                    proc.WaitForExit(20000);
                    return FfmpegVideo.ParseProbe(err);
                }
            } catch { return new FfmpegVideo.ProbeResult(); }
        }
        // ---------- preview player ----------
        void BuildPreviewPanel()
        {
            // centre column: preview player fills, timeline strip below
            _timeline = new TimelinePanel { Dock = DockStyle.Bottom,
                Height = 172 };
            WireTimeline();
            _previewPanel = new Panel { Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(230, 235, 230),
                BorderStyle = BorderStyle.FixedSingle };
            _preview = new PictureBox {
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom
                    | AnchorStyles.Left | AnchorStyles.Right,
                SizeMode = PictureBoxSizeMode.Zoom,
                BackColor = Color.FromArgb(230, 235, 230),
                Cursor = Cursors.Hand };
            _preview.Click += (s, e) => {
                var me = e as MouseEventArgs;
                if (me != null && _preview.Height > 0)
                    FocusFieldForPreviewClick((double)me.Y / _preview.Height);
            };
            _preview.Resize += (s, e) => LayoutWmp();
            _previewPanel.Controls.Add(_preview);
            _playBtn = new Button { Text = "▶ চালান",
                Width = 110, Height = 38, FlatStyle = FlatStyle.Flat,
                BackColor = Renderer.Green, ForeColor = Color.White,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Cursor = Cursors.Hand,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            _playBtn.FlatAppearance.BorderColor = Renderer.Green;
            _playBtn.Click += (s, e) => TogglePlay();
            _previewPanel.Controls.Add(_playBtn);
            _seekBar = new TrackBar {
                Minimum = 0, Maximum = 1000, Value = 0,
                TickStyle = TickStyle.None,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
                    | AnchorStyles.Right };
            _seekBar.MouseDown += (s, e) => _seekDragging = true;
            _seekBar.MouseUp += (s, e) => {
                _seekDragging = false;
                var c = PreviewClip();
                if (c != null && c.Duration > 0)
                    SeekPreview(_seekBar.Value / 1000.0 * c.Duration);
            };
            _previewPanel.Controls.Add(_seekBar);
            _previewTimeLabel = new Label {
                Width = 120, Height = 24, ForeColor = Renderer.Green2,
                Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                Text = "০:০০ / ০:০০",
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            _previewPanel.Controls.Add(_previewTimeLabel);
            _timingLabel = new Label {
                Height = 22, ForeColor = Renderer.Green,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Text = "সময় অনুযায়ী: হেডলাইন ও নাম আসবে-যাবে, লোগো থাকবে পুরো ভিডিও।",
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
                    | AnchorStyles.Right };
            _previewPanel.Controls.Add(_timingLabel);
            var note = new Label {
                Height = 24, ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 9f),
                Text = "নিচের টাইমলাইনে নামের ব্লক টেনে সময় বদলান, প্রান্ত টেনে বাড়ান-কমান; ক্লিপ ব্লক টেনে ক্রম বদলান।",
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
                    | AnchorStyles.Right };
            _previewPanel.Controls.Add(note);
            Action layout = () => {
                int w = _previewPanel.ClientSize.Width;
                int h = _previewPanel.ClientSize.Height;
                _preview.Location = new Point(0, 0);
                _preview.Size = new Size(w, Math.Max(120, h - 108));
                _playBtn.Location = new Point(8, h - 100);
                _seekBar.Location = new Point(126, h - 100);
                _seekBar.Width = Math.Max(80, w - 262);
                _previewTimeLabel.Location = new Point(w - 128, h - 92);
                _timingLabel.Location = new Point(8, h - 56);
                _timingLabel.Width = Math.Max(80, w - 16);
                note.Location = new Point(8, h - 30);
                note.Width = Math.Max(80, w - 16);
                LayoutWmp();
            };
            _previewPanel.Resize += (s, e) => layout();
            // dock order: Fill first, Bottom last
            _centreHost.Controls.Add(_previewPanel);
            _centreHost.Controls.Add(_timeline);
            layout();
            _previewTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _previewTimer.Tick += (s, e) => PreviewTick();
            _previewTimer.Start();
        }
        /* Inset the WMP host into the footage area of the (resizable)
           preview, matching the design aspect letterbox. */
        void LayoutWmp()
        {
            if (_wmpHost == null || _preview == null || _type == null) return;
            try {
                var spec = VideoDesigns.Spec(_type.Id);
                double scale = Math.Min((double)_preview.Width / spec.W,
                    (double)_preview.Height / spec.H);
                int pw = (int)(spec.W * scale), ph = (int)(spec.H * scale);
                int ox = (_preview.Width - pw) / 2;
                int oy = (_preview.Height - ph) / 2;
                _wmpHost.Location = new Point(ox + (int)(spec.FootX * scale),
                    oy + (int)(spec.FootY * scale));
                _wmpHost.Size = new Size(
                    Math.Max(80, (int)(spec.FootW * scale)),
                    Math.Max(60, (int)(spec.FootH * scale)));
            } catch { }
        }
        ClipItem PreviewClip()
        {
            return _previewClipIndex >= 0 && _previewClipIndex < _clips.Count
                ? _clips[_previewClipIndex] : SelectedClip();
        }
        void UpdateSeekRange() { PreviewTick(); }
        void SetPreviewClip(int index)
        {
            if (index < 0 || index >= _clips.Count) return;
            _previewClipIndex = index;
            _previewPos = _clips[index].TrimStart;
            EnsureWmp();
            if (_wmpOk) {
                try {
                    _wmpOcx.GetType().InvokeMember("URL",
                        System.Reflection.BindingFlags.SetProperty, null,
                        _wmpOcx, new object[] { _clips[index].Path });
                    var controls = GetProp(_wmpOcx, "controls");
                    SetProp(controls, "currentPosition", _previewPos);
                    CallMethod(controls, "pause");
                } catch { _wmpOk = false; }
            }
            if (!_wmpOk || !_previewPlaying) {
                if (_wmpHost != null && !_previewPlaying)
                    _wmpHost.Visible = false;
                ExtractFramePreview();
            }
            _previewSignature = "";
            PreviewTick();
        }
        void EnsureWmp()
        {
            if (_wmpHost != null || _previewPanel == null) return;
            try {
                var host = new WmpHost();
                _previewPanel.Controls.Add(host);
                host.BringToFront();
                _wmpHost = host;
                LayoutWmp();
                _wmpOcx = host.OcxObject;
                var settings = GetProp(_wmpOcx, "settings");
                SetProp(settings, "autoStart", false);
                SetProp(_wmpOcx, "uiMode", "none");
                _wmpOk = _wmpOcx != null;
            } catch {
                _wmpOk = false; // frame-preview fallback, never crash
                if (_wmpHost != null) { _previewPanel.Controls.Remove(_wmpHost); _wmpHost = null; }
            }
        }
        static object GetProp(object obj, string name)
        {
            return obj.GetType().InvokeMember(name,
                System.Reflection.BindingFlags.GetProperty, null, obj, null);
        }
        static void SetProp(object obj, string name, object value)
        {
            obj.GetType().InvokeMember(name,
                System.Reflection.BindingFlags.SetProperty, null, obj,
                new[] { value });
        }
        static void CallMethod(object obj, string name)
        {
            obj.GetType().InvokeMember(name,
                System.Reflection.BindingFlags.InvokeMethod, null, obj, null);
        }
        void TogglePlay()
        {
            var clip = PreviewClip();
            if (clip == null) { MessageBox.Show("আগে একটি ক্লিপ যোগ করুন।"); return; }
            if (_previewClipIndex < 0) SetPreviewClip(_clips.IndexOf(clip));
            _previewPlaying = !_previewPlaying;
            _playBtn.Text = _previewPlaying ? "⏸ থামান" : "▶ চালান";
            if (_wmpOk) {
                try {
                    var controls = GetProp(_wmpOcx, "controls");
                    CallMethod(controls, _previewPlaying ? "play" : "pause");
                } catch { _wmpOk = false; }
            }
            if (_previewPlaying) {
                if (_wmpHost != null) _wmpHost.Visible = true;
            } else {
                // paused: show the design composite at this moment
                if (_wmpHost != null) _wmpHost.Visible = false;
                ExtractFramePreview();
                _previewSignature = "";
                RefreshPreview();
            }
            PreviewTick();
        }
        void SeekPreview(double pos)
        {
            var clip = PreviewClip(); if (clip == null) return;
            _previewPos = Math.Max(0, Math.Min(clip.Duration > 0 ? clip.Duration : pos, pos));
            if (_wmpOk) {
                try {
                    var controls = GetProp(_wmpOcx, "controls");
                    SetProp(controls, "currentPosition", _previewPos);
                } catch { _wmpOk = false; }
            }
            if (!_wmpOk || !_previewPlaying) {
                if (_wmpHost != null && !_previewPlaying)
                    _wmpHost.Visible = false;
                ExtractFramePreview();
                _previewSignature = "";
                RefreshPreview();
            }
            PreviewTick();
        }
        void PreviewTick()
        {
            if (_previewPanel == null || _type == null || _type.Module != "video") return;
            var clip = PreviewClip();
            if (clip == null) return;
            if (_wmpOk) {
                try {
                    var controls = GetProp(_wmpOcx, "controls");
                    _previewPos = Convert.ToDouble(GetProp(controls, "currentPosition"));
                } catch { }
            } else if (_previewPlaying) {
                _previewPos += 0.5;
                if (clip.Duration > 0 && _previewPos >= clip.Duration) {
                    _previewPos = clip.Duration;
                    _previewPlaying = false;
                    if (_playBtn != null) _playBtn.Text = "▶ চালান";
                } else ExtractFramePreview();
            }
            if (_previewTimeLabel != null)
                _previewTimeLabel.Text = FfmpegVideo.FormatClock(_previewPos)
                    + " / " + FfmpegVideo.FormatClock(clip.Duration);
            if (_seekBar != null && !_seekDragging && clip.Duration > 0)
                _seekBar.Value = Math.Max(0, Math.Min(1000,
                    (int)(_previewPos / clip.Duration * 1000)));
            // timing approximation: label + design refresh when the
            // on-screen element set changes at the playhead
            double mainT = MainPreviewTime();
            double quoteSec = VideoTiming.QuoteDuration(QuoteTextCurrent());
            if (_timingLabel != null)
                _timingLabel.Text = VideoTiming.VisibleLabel(_type.Id,
                    _videoOpt, _speakers, quoteSec, mainT)
                    + "  (" + FfmpegVideo.FormatClock(mainT) + ")";
            if (_timeline != null) {
                _timeline.PlayheadSec = mainT;
                _timeline.Invalidate();
            }
            string sig = VideoTiming.VisibleSignature(_type.Id, _videoOpt,
                _speakers, quoteSec, mainT);
            if (sig != _previewSignature) {
                _previewSignature = sig;
                RefreshPreview();
            }
        }
        /* Frame-preview fallback: extract one small frame with FFmpeg
           (input seeking = fast even on long/large files) and composite
           it into the design. Runs in background, UI never hangs. */
        void ExtractFramePreview()
        {
            var clip = PreviewClip();
            if (clip == null || !File.Exists(FfmpegPath)) return;
            string path = clip.Path;
            double pos = _previewPos;
            var thread = new Thread(() => {
                string tmp = Path.Combine(Path.GetTempPath(),
                    "bj-frame-" + Guid.NewGuid().ToString("N") + ".jpg");
                try {
                    string args = "-y -ss " + pos.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                        + " -i \"" + path + "\" -frames:v 1 -vf scale=720:-2 \""
                        + tmp + "\"";
                    var psi = new ProcessStartInfo(FfmpegPath, args) {
                        UseShellExecute = false, RedirectStandardError = true,
                        CreateNoWindow = true };
                    using (var proc = Process.Start(psi)) {
                        proc.StandardError.ReadToEnd();
                        proc.WaitForExit(15000);
                    }
                    if (!File.Exists(tmp)) return;
                    Image frame;
                    using (var fs = File.OpenRead(tmp))
                        frame = Image.FromStream(new MemoryStream(ReadAll(fs)));
                    BeginInvoke((Action)(() => {
                        var old = _photo;
                        _photo = frame;
                        RefreshPreview();
                        if (old != null && old != frame) { /* keep: may be user photo */ }
                    }));
                } catch { }
                finally { try { File.Delete(tmp); } catch { } }
            });
            thread.IsBackground = true;
            thread.Start();
        }
        static byte[] ReadAll(Stream s)
        {
            using (var ms = new MemoryStream()) { s.CopyTo(ms); return ms.ToArray(); }
        }
        void StopPreview()
        {
            _previewPlaying = false;
            if (_previewTimer != null) { _previewTimer.Stop(); _previewTimer = null; }
            if (_wmpOk && _wmpOcx != null) {
                try { CallMethod(GetProp(_wmpOcx, "controls"), "stop"); } catch { }
            }
            _wmpHost = null; _wmpOcx = null; _wmpOk = false;
            _previewPanel = null; _previewClipIndex = -1;
        }

        // ---------- export ----------
        /* Export runs with: UI navigation/design/org locked, no second
           export, cloned images (never the UI thread's), per-export
           session for cancel/progress (v0.6.0 C-02). */
        void ExportVideo()
        {
            if (ExportGuard.IsRunning) {
                MessageBox.Show("একটি ভিডিও এক্সপোর্ট ইতিমধ্যে চলছে। "
                    + "শেষ হলে বা বাতিল করলে আবার এক্সপোর্ট করা যাবে।");
                return;
            }
            if (_clips.Count == 0) {
                MessageBox.Show("আগে অন্তত একটি ভিডিও ক্লিপ যোগ করুন।"); return;
            }
            foreach (var c in _clips)
                if (!File.Exists(c.Path)) {
                    MessageBox.Show("ক্লিপ পাওয়া যাচ্ছে না:\n" + c.Path); return;
                }
            if (!File.Exists(FfmpegPath)) {
                MessageBox.Show("ffmpeg.exe পাওয়া যায়নি — সফটওয়্যারের ফোল্ডারে থাকতে হবে।");
                return;
            }
            string speakerWarning = SpeakerTiming.Validate(_speakers);
            if (speakerWarning != null && MessageBox.Show(speakerWarning
                    + "\nতবুও এক্সপোর্ট করবেন?", "বক্তার নামের সময়",
                    MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            using (var dlg = new SaveFileDialog {
                Filter = "MP4 ভিডিও|*.mp4", InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm") + ".mp4"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string output = dlg.FileName;
                if (OutputOverwritesInput(output)) return; // C-06
                // disk-space warning (rough estimate)
                try {
                    var drive = new DriveInfo(Path.GetPathRoot(output));
                    double totalSec = 0;
                    foreach (var c in _clips) totalSec += c.EffectiveDuration;
                    long estimate = (long)(totalSec * (_videoOpt.Quality == 0 ? 0.6 : 1.4)
                        * 1024 * 1024);
                    if (drive.AvailableFreeSpace < estimate * 2
                        && MessageBox.Show("ডিস্কে জায়গা কম মনে হচ্ছে (ফাঁকা: "
                            + (drive.AvailableFreeSpace / 1048576) + " MB)। তবুও শুরু করবেন?",
                            "ডিস্কে জায়গা কম", MessageBoxButtons.YesNo) != DialogResult.Yes)
                        return;
                } catch { }
                var session = ExportGuard.TryBegin();
                if (session == null) {
                    MessageBox.Show("একটি ভিডিও এক্সপোর্ট ইতিমধ্যে চলছে।");
                    return;
                }
                _exportSession = session;
                // snapshot input with cloned images: the background
                // thread never touches the UI thread's Image objects
                var input = CurrentInput();
                input.LogoPos = _videoOpt.LogoPos;
                input.LogoSize = _videoOpt.LogoSize;
                Image photoClone = input.Photo != null
                    ? new Bitmap(input.Photo) : null;
                Image logoClone = input.Logo != null
                    ? new Bitmap(input.Logo) : null;
                input.Photo = photoClone;
                input.Logo = logoClone;
                string typeId = _type.Id;
                var plan = new VideoExportPlan {
                    DesignId = typeId, OutputPath = output,
                    Opt = CloneOptions(_videoOpt),
                    Speakers = CloneSpeakers(_speakers)
                };
                foreach (var c in _clips) plan.Clips.Add(c.Clone());
                double total = Math.Max(0.1, plan.TotalDuration);
                // capture this screen's controls for this export only
                var exportBtn = _exportBtn;
                var cancelBtn = _cancelBtn;
                var progress = _progress;
                var etaLabel = _etaLabel;
                var openFolderBtn = _openFolderBtn;
                exportBtn.Enabled = false; cancelBtn.Enabled = true;
                progress.Value = 0;
                etaLabel.Text = "এক্সপোর্ট শুরু হচ্ছে… (এক্সপোর্ট চলাকালে অন্য "
                    + "ডিজাইন/সংগঠনে যাওয়া যাবে না)";
                SetExportLock(true, cancelBtn);
                var thread = new Thread(() => {
                    string layerDir = Path.Combine(Path.GetTempPath(),
                        "bj-layers-" + Guid.NewGuid().ToString("N"));
                    var errTail = new List<string>();
                    try {
                        Directory.CreateDirectory(layerDir);
                        foreach (var layer in Renderer.VideoLayers(typeId, input)) {
                            string p = Path.Combine(layerDir, layer.Kind + ".png");
                            layer.Image.Save(p, System.Drawing.Imaging.ImageFormat.Png);
                            plan.Layers.Add(new LayerFile(layer.Kind, p, layer.X,
                                layer.Y, layer.Image.Width, layer.Image.Height,
                                layer.Start, layer.End));
                            layer.Image.Dispose();
                        }
                        if (session.Cancelled)
                            throw new OperationCanceledException();
                        string args = FfmpegVideo.BuildExport(plan);
                        var psi = new ProcessStartInfo(FfmpegPath, args) {
                            UseShellExecute = false, RedirectStandardOutput = true,
                            RedirectStandardError = true, CreateNoWindow = true };
                        var proc = Process.Start(psi);
                        session.AttachKill(() => {
                            try { if (!proc.HasExited) proc.Kill(); } catch { }
                        });
                        var errThread = new Thread(() => {
                            try {
                                string line;
                                while ((line = proc.StandardError.ReadLine()) != null) {
                                    lock (errTail) {
                                        errTail.Add(line);
                                        if (errTail.Count > 30) errTail.RemoveAt(0);
                                    }
                                }
                            } catch { }
                        });
                        errThread.IsBackground = true;
                        errThread.Start();
                        var state = new FfmpegVideo.ProgressState();
                        string pline;
                        while ((pline = proc.StandardOutput.ReadLine()) != null) {
                            if (!FfmpegVideo.ParseProgressLine(pline, state)) continue;
                            int pct = (int)state.Percent(total);
                            double eta = state.EtaSec(total);
                            string etaText = FfmpegVideo.FormatEta(eta)
                                + "\nঅগ্রগতি: " + BengaliDate.Digits(pct.ToString()) + "% ("
                                + FfmpegVideo.FormatClock(state.OutTimeSec) + " / "
                                + FfmpegVideo.FormatClock(total) + ")";
                            UiInvoke(() => {
                                progress.Value = Math.Max(0, Math.Min(100, pct));
                                etaLabel.Text = etaText;
                            });
                        }
                        proc.WaitForExit();
                        int code = proc.ExitCode;
                        proc.Dispose();
                        bool cancelled = session.Cancelled;
                        UiInvoke(() => {
                            FinishExportUi(session, exportBtn, cancelBtn);
                            if (code == 0 && !cancelled) {
                                progress.Value = 100;
                                etaLabel.Text = "সম্পন্ন হয়েছে।";
                                _lastExportPath = output;
                                if (openFolderBtn != null)
                                    openFolderBtn.Enabled = true;
                                MessageBox.Show("ভিডিও তৈরি হয়েছে:\n" + output);
                            } else {
                                progress.Value = 0;
                                etaLabel.Text = cancelled ? "বাতিল করা হয়েছে।"
                                    : "এক্সপোর্ট হয়নি, আবার চেষ্টা করুন।";
                                try { if (File.Exists(output)) File.Delete(output); }
                                catch { }
                                if (!cancelled) {
                                    string tail;
                                    lock (errTail)
                                        tail = string.Join("\n", errTail.ToArray());
                                    MessageBox.Show("ভিডিও তৈরি হয়নি।\n" + tail);
                                }
                            }
                        });
                    } catch (OperationCanceledException) {
                        UiInvoke(() => {
                            FinishExportUi(session, exportBtn, cancelBtn);
                            progress.Value = 0;
                            etaLabel.Text = "বাতিল করা হয়েছে।";
                        });
                    } catch (Exception ex) {
                        ErrorLog.Append(_baseDir, "ExportVideo", ex);
                        UiInvoke(() => {
                            FinishExportUi(session, exportBtn, cancelBtn);
                            etaLabel.Text = "ত্রুটি হয়েছে।";
                            MessageBox.Show("ভিডিও এক্সপোর্টে ত্রুটি: " + ex.Message);
                        });
                    } finally {
                        ExportGuard.End(session);
                        try { Directory.Delete(layerDir, true); } catch { }
                        if (photoClone != null) photoClone.Dispose();
                        if (logoClone != null) logoClone.Dispose();
                    }
                });
                thread.IsBackground = true;
                thread.Start();
            }
        }
        void FinishExportUi(ExportSession session, Button exportBtn,
            Button cancelBtn)
        {
            if (_exportSession == session) _exportSession = null;
            SetExportLock(false, null);
            if (exportBtn != null) exportBtn.Enabled = true;
            if (cancelBtn != null) cancelBtn.Enabled = false;
        }
        static VideoOptionsData CloneOptions(VideoOptionsData o)
        {
            o.Normalize();
            return new VideoOptionsData {
                Fill = o.Fill, Volume = o.Volume, Loudnorm = o.Loudnorm,
                Fade = o.Fade, Animation = o.Animation, LogoOn = o.LogoOn,
                LogoPos = o.LogoPos, LogoSize = o.LogoSize, Quality = o.Quality,
                TitleDur = o.TitleDur, OutroDur = o.OutroDur,
                LowerStart = o.LowerStart, LowerDur = o.LowerDur,
                TickerOn = o.TickerOn, LogoShine = o.LogoShine,
                PersistentStrap = o.PersistentStrap,
                IntroSetting = o.IntroSetting, OutroSetting = o.OutroSetting,
                HeadlineDur = o.HeadlineDur, LocatorDur = o.LocatorDur };
        }
        void CancelExport()
        {
            var session = _exportSession ?? ExportGuard.Current;
            if (session != null) session.RequestCancel();
        }
    }

    /* Windows Media Player ActiveX host (late-bound, no interop assembly
       needed). If creation fails on a PC, the maker falls back to
       FFmpeg frame preview — never crashes. */
    public class WmpHost : AxHost
    {
        public WmpHost() : base("6BF52A52-394A-11D3-B153-00C04FBBEF6E") { }
        public object OcxObject { get { return GetOcx(); } }
    }

}
