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
        // v0.9.0 glitch-phase maker state (M-04..M-38)
        readonly Dictionary<string, string> _dateTextOverride =
            new Dictionary<string, string>(); // "" = no date, else legacy text
        readonly Dictionary<string, CheckBox> _dateNoChecks =
            new Dictionary<string, CheckBox>();
        bool _dateSyncing;
        bool _refreshingClips, _syncingClipEditor, _updatingSeekBar;
        ClipItem _previewClipRef;          // tracked by reference (M-08)
        bool _previewClipLoaded;
        double? _pendingSeek; bool _pendingPlay; // M-32 WMP open race
        Image _frameImage;                 // fallback frame, never _photo (M-06)
        int _frameSeq; bool _frameInFlight, _framePending;
        int _previewGen;                   // background render generation (M-16)
        bool _speakersDeletedAll;          // user removed every speaker (C5)
        DateTime _lastFallbackTick;        // frame-fallback clock (M22)
        // M13: preview render single-flight, latest-wins (max 1 running
        // + 1 pending) so typing on a weak PC never piles up threads.
        readonly object _previewSync = new object();
        bool _previewRenderRunning;
        PreviewJob _previewPendingJob;
        class PreviewJob
        {
            public Action Run;
            public Image Photo, Logo;
            public void DisposeClones()
            {
                if (Photo != null) Photo.Dispose();
                if (Logo != null) Logo.Dispose();
                Photo = Logo = null;
            }
        }
        void QueuePreviewRender(PreviewJob job)
        {
            lock (_previewSync) {
                if (_previewRenderRunning) {
                    var old = _previewPendingJob;
                    _previewPendingJob = job;
                    if (old != null) old.DisposeClones();
                    return;
                }
                _previewRenderRunning = true;
            }
            StartPreviewThread(job);
        }
        void StartPreviewThread(PreviewJob job)
        {
            var thread = new Thread(() => {
                try { job.Run(); }
                finally {
                    PreviewJob next;
                    lock (_previewSync) {
                        next = _previewPendingJob;
                        _previewPendingJob = null;
                        if (next == null) _previewRenderRunning = false;
                    }
                    if (next != null) StartPreviewThread(next);
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }
        /* Preview photo clone capped at 1600px (M13): a 24MP phone
           photo is never cloned full-size per keystroke burst. Aspect
           is preserved, so zoom/offset placement is unchanged; export
           still clones at full resolution. */
        static Image CloneDownscaled(Image src, int maxDim)
        {
            if (src == null) return null;
            int w = src.Width, h = src.Height;
            if (Math.Max(w, h) <= maxDim) return new Bitmap(src);
            double k = (double)maxDim / Math.Max(w, h);
            var bmp = new Bitmap(Math.Max(1, (int)Math.Round(w * k)),
                Math.Max(1, (int)Math.Round(h * k)));
            using (var g = Graphics.FromImage(bmp)) {
                g.InterpolationMode = System.Drawing.Drawing2D
                    .InterpolationMode.HighQualityBicubic;
                g.DrawImage(src, 0, 0, bmp.Width, bmp.Height);
            }
            return bmp;
        }
        /* Grapheme-safe truncation (M10): never split a Bengali
           conjunct/combining sequence or a surrogate pair. */
        static string TruncateGraphemes(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || max <= 0) return text ?? "";
            var els = TextUtil.Elements(text);
            if (els.Count <= max) return text;
            return string.Concat(els.GetRange(0, max).ToArray());
        }
        /* Atomic file save (M19): write a temp file in the same folder
           (same extension, so format-by-extension still works), then
           replace — a power cut never corrupts the previous file. */
        static void AtomicSaveFile(string path, Action<string> write)
        {
            string full = Path.GetFullPath(path);
            string dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = Path.Combine(dir ?? "",
                Path.GetFileNameWithoutExtension(full) + ".tmp-"
                + Guid.NewGuid().ToString("N") + Path.GetExtension(full));
            try {
                write(tmp);
                if (File.Exists(full)) File.Replace(tmp, full, null);
                else File.Move(tmp, full);
            } finally {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
        /* Update swap lock (C2): navigation/export/save/open are
           refused while an update is being applied. */
        bool BlockedByUpdate()
        {
            if (!UpdateGuard.IsRunning) return false;
            MessageBox.Show("সফটওয়্যার আপডেট চলছে। আপডেট শেষ হলে আবার "
                + "চেষ্টা করুন।");
            return true;
        }
        /* BeginInvoke that reports whether the callback was actually
           queued (C1) — a disposed form drops it silently otherwise. */
        bool TryUiInvoke(Action action)
        {
            try {
                if (IsDisposed || !IsHandleCreated) return false;
                BeginInvoke(action);
                return true;
            } catch { return false; }
        }
        Label _previewError;
        DesignOverlayControl _overlay;     // design layers over WMP (M-04)
        bool _noticeActualSize;            // M-38

        DesignInput CurrentInput()
        {
            var previewClip = PreviewClip();
            var d = new DesignInput {
                Org = _org, PageName = PageName(_org), Logo = OrgLogo(_org),
                // video footage frame lives apart from the user photo (M-06)
                Photo = (_type != null && _type.Module == "video"
                    && _frameImage != null) ? _frameImage : _photo,
                Zoom = _zoom, OffX = _offX, OffY = _offY,
                PageLink = IniFile.Get(_settings, "PageLink" + _org, ""),
                Fill = _videoOpt.Fill,
                // M5: the extracted frame already has the transpose
                // baked in — rotating it again in PhotoBox would
                // double-rotate the paused preview.
                Rotate = (_type != null && _type.Module == "video"
                    && _frameImage != null) ? 0
                    : previewClip != null ? previewClip.Rotate : 0,
                LogoOn = _videoOpt.LogoOn
            };
            foreach (var kv in _boxes) d.F[kv.Key] = kv.Value.Text;
            foreach (var kv in _titleCombos) d.F[kv.Key] = kv.Value.Text;
            foreach (var kv in _datePickers) {
                string ov;
                d.F[kv.Key] = _dateTextOverride.TryGetValue(kv.Key, out ov)
                    ? ov : BengaliDate.ToIso(kv.Value.Value);
            }
            d.LogoPos = _videoOpt.LogoPos; d.LogoSize = _videoOpt.LogoSize;
            if (_type != null && _type.Module == "video") {
                d.Speakers = CloneSpeakers(_speakers);
                d.VideoOpt = CloneOptions(_videoOpt);
                d.PreviewTime = MainPreviewTime();
                if (_speakers.Count > 0) {
                    d.F["name"] = _speakers[0].Name ?? "";
                    d.F["title"] = _speakers[0].Title ?? "";
                } else {
                    // deleted-all stays deleted (C5): no stale name
                    d.F["name"] = ""; d.F["title"] = "";
                }
            }
            if (_titleTouched) d.F["__titleTouched"] = "1";
            return d;
        }

        /* M-16: render on a background thread (cloned photo/logo
           snapshot, generation counter drops stale results) so typing
           never lags; errors surface in a small badge instead of a
           silently stale preview. While WMP plays, the same pass also
           renders the transparent design-layer composite for the
           overlay above the footage (M-04). */
        void RefreshPreview()
        {
            if (_type == null || _preview == null) return;
            int gen = ++_previewGen;
            var preview = _preview;
            string typeId = _type.Id;
            DesignInput input;
            try { input = CurrentInput(); }
            catch (Exception ex) {
                ErrorLog.Append(_baseDir, "RefreshPreview", ex);
                ShowPreviewBadge("প্রিভিউ তৈরি হয়নি: " + ex.Message, true);
                return;
            }
            Image photoClone = null, logoClone = null;
            try {
                photoClone = CloneDownscaled(input.Photo, 1600);
                logoClone = CloneDownscaled(input.Logo, 1600);
            } catch { }
            input.Photo = photoClone; input.Logo = logoClone;
            bool wantOverlay = _type.Module == "video" && _previewPlaying
                && _wmpOk && _overlay != null;
            double quoteSec = VideoTiming.QuoteDuration(QuoteTextCurrent());
            Action<Bitmap, Bitmap, string, string> apply =
                (bmp, overlayBmp, err, trunc) => {
                    if (gen != _previewGen || preview != _preview
                        || preview.IsDisposed) {
                        if (bmp != null) bmp.Dispose();
                        if (overlayBmp != null) overlayBmp.Dispose();
                        return;
                    }
                    if (err != null) {
                        if (bmp != null) bmp.Dispose();
                        if (overlayBmp != null) overlayBmp.Dispose();
                        ShowPreviewBadge("প্রিভিউ তৈরি হয়নি: " + err, true);
                        return;
                    }
                    var old = preview.Image;
                    preview.Image = bmp;
                    if (old != null && old != bmp) old.Dispose();
                    if (_noticeActualSize && preview.Dock == DockStyle.None
                        && bmp != null)
                        preview.Size = bmp.Size;
                    if (overlayBmp != null) {
                        if (_overlay != null && _previewPlaying && _wmpOk)
                            _overlay.SetBitmap(overlayBmp);
                        else overlayBmp.Dispose();
                    }
                    if (!string.IsNullOrEmpty(trunc))
                        ShowPreviewBadge(trunc, false);
                    else HidePreviewBadge();
                };
            if (!IsHandleCreated) { // very early: synchronous fallback
                Bitmap bmp = null; string err = null, trunc = null;
                try {
                    bmp = Renderer.Render(typeId, input);
                    trunc = input.TruncationWarning;
                } catch (Exception ex) { err = ex.Message; }
                if (photoClone != null) photoClone.Dispose();
                if (logoClone != null) logoClone.Dispose();
                apply(bmp, null, err, trunc);
                return;
            }
            // M13: at most one render thread + one pending job; a
            // newer keystroke burst replaces the pending job (and its
            // clones are disposed) instead of spawning another thread.
            var job = new PreviewJob { Photo = photoClone, Logo = logoClone };
            job.Run = () => {
                Bitmap bmp = null, overlayBmp = null;
                string err = null, trunc = null;
                try {
                    bmp = Renderer.Render(typeId, input);
                    trunc = input.TruncationWarning;
                    if (wantOverlay)
                        overlayBmp = RenderOverlayComposite(typeId, input, quoteSec);
                } catch (Exception ex) {
                    err = ex.Message;
                    ErrorLog.Append(_baseDir, "RefreshPreview", ex);
                } finally {
                    job.DisposeClones();
                }
                UiInvoke(() => apply(bmp, overlayBmp, err, trunc));
            };
            QueuePreviewRender(job);
        }
        /* Transparent composite of the timed design layers visible at
           the playhead (footage excluded) for the WMP overlay (M-04).
           Ticker text is not drawn here (bar only) — the timing label
           already says the preview is আনুমানিক. */
        Bitmap RenderOverlayComposite(string typeId, DesignInput input,
            double quoteSec)
        {
            var spec = VideoDesigns.Spec(typeId);
            var opt = input.VideoOpt ?? new VideoOptionsData();
            double t = input.PreviewTime;
            var bmp = new Bitmap(spec.W, spec.H,
                System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp)) {
                g.Clear(Color.Transparent);
                var kinds = new List<string>();
                foreach (string kind in spec.Layers) {
                    if (kind == "logo") continue;
                    if (kind == "ticker" && !opt.TickerOn) continue;
                    if (kind == "tickerbar" && !opt.TickerOn) continue;
                    double st, en;
                    VideoTiming.WindowFor(typeId, kind, opt, quoteSec,
                        out st, out en);
                    if (VideoTiming.VisibleAt(st, en, t)) kinds.Add(kind);
                }
                if (input.Speakers != null)
                    for (int i = 0; i < input.Speakers.Count; i++) {
                        var sp = input.Speakers[i];
                        if (sp != null && (sp.Name ?? "").Trim().Length > 0
                            && VideoTiming.VisibleAt(sp.Start, sp.End, t))
                            kinds.Add("speaker" + i);
                    }
                if (opt.LogoOn) kinds.Add("logo");
                foreach (string kind in kinds) {
                    if (kind == "ticker") {
                        int stripH = typeId == "video-press" ? 86 : 64;
                        Renderer.DrawTickerPreview(g, input, spec.W,
                            spec.H - stripH, stripH);
                        continue;
                    }
                    double st2, en2;
                    if (kind.StartsWith("speaker")) {
                        int idx; int.TryParse(kind.Substring(7), out idx);
                        st2 = input.Speakers[idx].Start;
                        en2 = input.Speakers[idx].End;
                    } else VideoTiming.WindowFor(typeId, kind, opt,
                        quoteSec, out st2, out en2);
                    double dx, dy, alpha, scale;
                    VideoTiming.LayerAnim(kind, t, st2, en2, opt.Animation,
                        spec.W, spec.H, out dx, out dy, out alpha, out scale);
                    using (var layer = Renderer.VideoFrame(typeId, input, kind)) {
                        if (alpha >= 0.999 && dx == 0 && dy == 0 && scale == 1)
                            g.DrawImage(layer, 0, 0);
                        else {
                            var cm = new System.Drawing.Imaging.ColorMatrix();
                            cm.Matrix33 = (float)Math.Max(0, Math.Min(1, alpha));
                            using (var ia = new System.Drawing.Imaging.ImageAttributes()) {
                                ia.SetColorMatrix(cm);
                                float w2 = (float)(layer.Width * scale);
                                float h2 = (float)(layer.Height * scale);
                                g.DrawImage(layer,
                                    new Rectangle(
                                        (int)Math.Round(dx + (layer.Width - w2) / 2),
                                        (int)Math.Round(dy + (layer.Height - h2) / 2),
                                        Math.Max(1, (int)Math.Round(w2)),
                                        Math.Max(1, (int)Math.Round(h2))),
                                    0, 0, layer.Width, layer.Height,
                                    GraphicsUnit.Pixel, ia);
                            }
                        }
                    }
                }
            }
            return bmp;
        }
        void EnsurePreviewBadge(Control parent)
        {
            if (parent == null) return;
            _previewError = new Label {
                Location = new Point(10, 10), AutoSize = true,
                MaximumSize = new Size(560, 0), Visible = false,
                BackColor = Color.Firebrick, ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Padding = new Padding(8, 4, 8, 4)
            };
            parent.Controls.Add(_previewError);
            _previewError.BringToFront();
        }
        void ShowPreviewBadge(string text, bool isError)
        {
            if (_previewError == null || _previewError.IsDisposed) return;
            _previewError.Text = text;
            _previewError.BackColor = isError
                ? Color.Firebrick : Color.FromArgb(146, 96, 10);
            _previewError.Visible = true;
            _previewError.BringToFront();
        }
        void HidePreviewBadge()
        {
            if (_previewError != null && !_previewError.IsDisposed)
                _previewError.Visible = false;
        }
        double MainDurationSec()
        {
            double t = 0;
            foreach (var c in _clips) t += c.EffectiveDuration;
            return t;
        }
        /* Effective end of a clip on its own timeline (trim-aware). */
        static double ClipEnd(ClipItem c)
        {
            if (c == null) return 0;
            double end = c.TrimEnd > c.TrimStart + 0.05 ? c.TrimEnd : c.Duration;
            if (c.Duration > 0 && end > c.Duration) end = c.Duration;
            return end;
        }
        /* M-31/m-07: one numeric-box reader — Bengali digits/comma via
           NumText; invalid input resets the box to the current value
           with a brief red flash instead of silently keeping the old
           value while showing something else. */
        bool ReadNumberBox(TextBox box, double current, double min,
            double max, Action<double> apply)
        {
            if (box == null) return true;
            double v;
            if (!NumText.TryParse(box.Text, out v)) {
                box.Text = NumText.Format(current);
                FlashBoxError(box);
                return false;
            }
            double clamped = Math.Max(min, Math.Min(max, v));
            apply(clamped);
            box.Text = NumText.Format(clamped);
            box.ForeColor = SystemColors.WindowText;
            if (clamped != v) {
                // M9: clamping is visible, never silent — flash the box
                // and say what value will actually be used.
                FlashBoxError(box);
                ShowPreviewBadge("সময়ের মান সীমার বাইরে ছিল — "
                    + NumText.Format(clamped)
                    + " সেকেন্ড ধরে নেওয়া হয়েছে।", false);
            }
            return true;
        }
        void FlashBoxError(TextBox box)
        {
            box.ForeColor = Color.Firebrick;
            var timer = new System.Windows.Forms.Timer { Interval = 1400 };
            timer.Tick += (s, e) => {
                timer.Stop(); timer.Dispose();
                if (!box.IsDisposed) box.ForeColor = SystemColors.WindowText;
            };
            timer.Start();
        }
        /* m-10: sample/placeholder wording must not be published by
           accident — warn once per export, Yes/No to continue. */
        bool ConfirmNoPlaceholder()
        {
            var hits = new List<string>();
            foreach (var kv in _boxes)
                if (TextUtil.IsPlaceholder(kv.Value.Text))
                    hits.Add(FieldLabelOf(kv.Key));
            foreach (var kv in _titleCombos)
                if (TextUtil.IsPlaceholder(kv.Value.Text))
                    hits.Add(FieldLabelOf(kv.Key));
            if (_type != null && _type.Module == "video")
                foreach (var sp in _speakers)
                    if (sp != null && (TextUtil.IsPlaceholder(sp.Name)
                        || TextUtil.IsPlaceholder(sp.Title)))
                        hits.Add("বক্তার নাম/পদবি");
            if ((PageName(_org).Trim().Length == 0
                    && IniFile.Get(_settings, "PageLink" + _org, "").Trim().Length == 0)
                || TextUtil.IsPlaceholder(PageName(_org)))
                hits.Add("ফেসবুক পেজের নাম (Settings)");
            if (hits.Count == 0) return true;
            return MessageBox.Show(
                "এই জায়গাগুলোতে নমুনা/placeholder লেখা রয়ে গেছে:\n• "
                + string.Join("\n• ", hits.ToArray())
                + "\n\nতবুও এক্সপোর্ট করবেন?",
                "নমুনা লেখা আছে", MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning) == DialogResult.Yes;
        }
        string FieldLabelOf(string key)
        {
            if (_type != null)
                foreach (var f in _type.Fields)
                    if (f.Key == key) return f.Label;
            return key;
        }

        static List<SpeakerEntry> CloneSpeakers(List<SpeakerEntry> list)
        {
            var copy = new List<SpeakerEntry>();
            if (list != null) foreach (var sp in list)
                if (sp != null) copy.Add(sp.Clone());
            return copy;
        }
        /* Playhead position on the main footage timeline (all clips
           joined, intro card excluded). Phase 5: no clip yet = -1
           static identity preview (intro/wide title card reachable),
           not a fake t=2 timed frame. */
        double MainPreviewTime()
        {
            var clip = PreviewClip();
            if (clip == null) return VideoTiming.PreviewTimeFor(false, 0);
            double t = 0;
            foreach (var c in _clips) {
                if (c == clip) break;
                t += c.EffectiveDuration;
            }
            // never negative, never past the clip's trim end (M-05)
            double within = Math.Max(0, _previewPos - clip.TrimStart);
            double end = ClipEnd(clip);
            if (end > clip.TrimStart)
                within = Math.Min(within, end - clip.TrimStart);
            return VideoTiming.PreviewTimeFor(true, t + within);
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
            // C5: a deliberately emptied list stays empty across design
            // switches — only a fresh maker (which clears the flag) or
            // "+ বক্তা যোগ করুন" brings an entry back.
            if (_speakersDeletedAll) return;
            if (_speakers.Count > 0) return;
            string name = "", title = "";
            string kept;
            if (_keptFields.TryGetValue("name", out kept)) name = kept;
            if (_keptFields.TryGetValue("title", out kept)) title = kept;
            // C5: the design's placeholder default ("নাম এখানে বসবে")
            // is never seeded as a real speaker; a fresh design gets
            // one BLANK entry so the editor is usable, and the
            // renderer shows its placeholder for a blank name.
            if (TextUtil.IsPlaceholder(name)) name = "";
            if (TextUtil.IsPlaceholder(title)) title = "";
            _speakers.Add(SpeakerTiming.FromLegacy(name, title, "",
                _videoOpt.LowerStart, _videoOpt.LowerDur));
        }

        void BuildMaker(TypeDef type, bool keepFields = false,
            bool fromProject = false)
        {
            if (ExportGuard.IsRunning) { BlockedByExport(); return; }
            if (BlockedByUpdate()) return;
            if (!keepFields && _type != null && !ConfirmLeave()) return;
            bool wasDirty = _dirty;
            // M-09: a fresh maker (gallery/nav, not a project, not a
            // design/org switch) must not inherit the last session's
            // fields or title state.
            if (!keepFields && !fromProject) {
                _keptFields.Clear();
                _titleTouched = false;
                _projectPath = "";
                // M8: a fresh maker inherits NOTHING from the last
                // session/project — clips, speakers, video options,
                // photo and its zoom/offset all start clean.
                _clips.Clear();
                _speakers.Clear();
                _speakersDeletedAll = false;
                _speakersFromProject = false;
                _videoOpt = new VideoOptionsData();
                _videoPath = "";
                SetPhoto(null, "");
                _zoom = 1; _offX = _offY = 0;
                _previewPos = 0;
                _previewClipRef = null;
                _previewClipIndex = -1;
                _previewClipLoaded = false;
                ClearFrameImage();
            }
            if (keepFields && _type != null) {
                _keptFields.Clear();
                foreach (var kv in _boxes) _keptFields[kv.Key] = kv.Value.Text;
                foreach (var kv in _titleCombos) _keptFields[kv.Key] = kv.Value.Text;
                foreach (var kv in _datePickers) {
                    string ov;
                    _keptFields[kv.Key] =
                        _dateTextOverride.TryGetValue(kv.Key, out ov)
                        ? ov : BengaliDate.ToIso(kv.Value.Value);
                }
                if (_titleTouched) _keptFields["__titleTouched"] = "1";
            }
            // date overrides are re-derived from kept values below (M-11)
            _dateTextOverride.Clear();
            _dateNoChecks.Clear();
            _noticeActualSize = false;
            var truncatedFields = new List<string>(); // M-30
            var dateClampedFields = new List<string>(); // M10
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
                // M-15: labels wrap instead of clipping; y follows the
                // measured height.
                var lab = new Label {
                    Text = f.Label, Location = new Point(24, y),
                    AutoSize = true, MaximumSize = new Size(300, 0),
                    ForeColor = Renderer.Green2, Font = new Font("Segoe UI", 10f, FontStyle.Bold)
                };
                Host.Controls.Add(lab);
                y += Math.Max(20, lab.Height) + 2;
                if (f.IsDate) {
                    var picker = new DateTimePicker {
                        Location = new Point(24, y), Width = 184,
                        Format = DateTimePickerFormat.Custom,
                        CustomFormat = "dd/MM/yyyy", // m-22 numeric
                        Value = DateTime.Today // default: today, changeable via calendar
                    };
                    // M-11: "" = তারিখ নেই, legacy free text is preserved
                    // verbatim until the user touches the picker.
                    string keptDate; DateTime parsed;
                    bool hasKept = _keptFields.TryGetValue(f.Key, out keptDate);
                    if (hasKept && BengaliDate.TryParseIso(keptDate, out parsed)) {
                        // M10: a project date outside the picker's range
                        // (e.g. year 0001) is clamped, never a crash.
                        DateTime clampedDate = parsed < picker.MinDate
                            ? picker.MinDate
                            : parsed > picker.MaxDate
                                ? picker.MaxDate : parsed;
                        if (clampedDate != parsed)
                            dateClampedFields.Add(f.Label);
                        picker.Value = clampedDate;
                    }
                    else if (hasKept)
                        _dateTextOverride[f.Key] = keptDate ?? "";
                    string ovInit;
                    bool hasOverride =
                        _dateTextOverride.TryGetValue(f.Key, out ovInit);
                    var preview = new Label {
                        Location = new Point(24, y + 30), Width = 300, Height = 20,
                        ForeColor = Renderer.Green,
                        Font = new Font("Segoe UI", 10f, FontStyle.Bold),
                        Text = hasOverride
                            ? (ovInit.Trim().Length == 0
                                ? "তারিখ নেই" : ovInit)
                            : BengaliDate.Format(picker.Value)
                    };
                    var noDate = new CheckBox {
                        Text = "তারিখ নেই", Location = new Point(216, y + 2),
                        Width = 108, Height = 24,
                        Checked = hasOverride && ovInit.Trim().Length == 0
                    };
                    picker.Enabled = !noDate.Checked;
                    noDate.CheckedChanged += (s2, e) => {
                        if (_dateSyncing) return;
                        if (noDate.Checked) {
                            _dateTextOverride[f.Key] = "";
                            picker.Enabled = false;
                            preview.Text = "তারিখ নেই";
                        } else {
                            _dateTextOverride.Remove(f.Key);
                            picker.Enabled = true;
                            preview.Text = BengaliDate.Format(picker.Value);
                        }
                        SchedulePreview();
                    };
                    picker.ValueChanged += (s2, e) => {
                        // touching the picker ends legacy/no-date mode
                        _dateTextOverride.Remove(f.Key);
                        if (noDate.Checked) {
                            _dateSyncing = true;
                            noDate.Checked = false;
                            _dateSyncing = false;
                            picker.Enabled = true;
                        }
                        preview.Text = BengaliDate.Format(picker.Value);
                        SchedulePreview();
                    };
                    _datePickers[f.Key] = picker;
                    _dateNoChecks[f.Key] = noDate;
                    Host.Controls.Add(picker);
                    Host.Controls.Add(noDate);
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
                    // m-09: no kept value = blank, never the first title
                    string initialTitle =
                        _keptFields.TryGetValue(f.Key, out kept) ? kept : "";
                    if (f.MaxLen > 0
                        && TextUtil.GraphemeCount(initialTitle) > f.MaxLen) {
                        truncatedFields.Add(f.Label);
                        initialTitle = TruncateGraphemes(initialTitle, f.MaxLen);
                    }
                    // loaded text may exceed MaxLength in UTF-16 units
                    // while fitting the grapheme limit — never let the
                    // control itself cut mid-grapheme (M10)
                    if (initialTitle.Length > combo.MaxLength)
                        combo.MaxLength = initialTitle.Length;
                    combo.Text = initialTitle;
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
                        SchedulePreview();
                    };
                    // re-selecting the already-selected title fires no
                    // SelectedIndexChanged — apply again explicitly
                    combo.SelectionChangeCommitted += (s2, e) => {
                        _titleTouched = true;
                        lastAppliedTitle = combo.Text.Trim();
                        ApplyTitleEntry(combo.Text);
                        SchedulePreview();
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
                    if (f.MaxLen > 0
                        && TextUtil.GraphemeCount(initial) > f.MaxLen) {
                        truncatedFields.Add(f.Label); // M-30: warn, not silent
                        initial = TruncateGraphemes(initial, f.MaxLen);
                    }
                    if (f.MaxLen > 0 && initial.Length > box.MaxLength)
                        box.MaxLength = initial.Length; // M10, see combo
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
                            // m-03: grapheme count, not UTF-16 units
                            int n = TextUtil.GraphemeCount(box.Text);
                            counter.Text = BengaliDate.Digits(n.ToString())
                                + "/" + BengaliDate.Digits(f.MaxLen.ToString()) + " অক্ষর";
                            counter.ForeColor = n >= f.MaxLen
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
                        Text = f.Hint, Location = new Point(24, y),
                        AutoSize = true, MaximumSize = new Size(300, 0),
                        ForeColor = Color.FromArgb(110, 110, 110),
                        Font = new Font("Segoe UI", 8.5f)
                    };
                    Host.Controls.Add(hint);
                    y += Math.Max(16, hint.Height) + 4;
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
                    Location = new Point(80, y), Width = 244, Minimum = 50, Maximum = 300,
                    Value = Math.Max(50, Math.Min(300, (int)(_zoom * 100))),
                    TickStyle = TickStyle.None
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
                // M-38: notice preview Zoom <-> actual size (scroll)
                if (type.Module == "notice" && _exportHost != null) {
                    var zoomBtn = new Button {
                        Text = "প্রিভিউ: আসল সাইজে দেখুন",
                        Dock = DockStyle.Bottom, Height = 42,
                        FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                        BackColor = Color.White, ForeColor = Renderer.Green,
                        Font = new Font("Segoe UI", 10.5f)
                    };
                    zoomBtn.FlatAppearance.BorderColor = Renderer.Green;
                    zoomBtn.Click += (s, e) => {
                        _noticeActualSize = !_noticeActualSize;
                        zoomBtn.Text = _noticeActualSize
                            ? "প্রিভিউ: পুরো পেজ (Zoom)"
                            : "প্রিভিউ: আসল সাইজে দেখুন";
                        if (_preview == null || _centreHost == null) return;
                        if (_noticeActualSize) {
                            _centreHost.AutoScroll = true;
                            _preview.Dock = DockStyle.None;
                            _preview.SizeMode = PictureBoxSizeMode.Normal;
                            _preview.Location = new Point(0, 0);
                            if (_preview.Image != null)
                                _preview.Size = _preview.Image.Size;
                        } else {
                            _centreHost.AutoScroll = false;
                            _preview.SizeMode = PictureBoxSizeMode.Zoom;
                            _preview.Dock = DockStyle.Fill;
                        }
                    };
                    _exportHost.Controls.Add(zoomBtn);
                }
            }
            if (_fieldHost != null)
                _fieldHost.AutoScrollMinSize = new Size(0, y + 24);

            if (type.Module == "video") {
                BuildPreviewPanel();
                if (_clips.Count > 0) SetPreviewClip(Math.Min(
                    Math.Max(0, _clipList.SelectedIndex), _clips.Count - 1));
                SyncClipEditor();
            } else {
                _preview = new PictureBox {
                    Dock = DockStyle.Fill,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Color.FromArgb(230, 235, 230),
                    BorderStyle = BorderStyle.FixedSingle, Cursor = Cursors.Hand
                };
                _preview.MouseDown += (s, e) => {
                    _dragStart = e.Location; _dragOffX = _offX; _dragOffY = _offY;
                    // M-17: drag only with a photo; capture so a fast
                    // drag outside the box still tracks/releases.
                    _dragging = _photo != null;
                    if (_dragging) _preview.Capture = true;
                };
                _preview.MouseMove += (s, e) => {
                    if (!_dragging) return;
                    // photo follows the mouse (sign flipped, M-17);
                    // debounced render (M-16)
                    _offX = Math.Max(-1, Math.Min(1, _dragOffX + (e.X - _dragStart.X) / 220.0));
                    _offY = Math.Max(-1, Math.Min(1, _dragOffY + (e.Y - _dragStart.Y) / 220.0));
                    SchedulePreview();
                };
                _preview.MouseUp += (s, e) => {
                    bool wasDrag = _dragging && (Math.Abs(e.X - _dragStart.X) > 5
                        || Math.Abs(e.Y - _dragStart.Y) > 5);
                    _dragging = false;
                    _preview.Capture = false;
                    if (!wasDrag && _preview.Height > 0)
                        FocusFieldForPreviewClick(
                            (double)e.Y / _preview.Height);
                    else { MarkDirty(); RefreshPreview(); }
                };
                _centreHost.Controls.Add(_preview);
                EnsurePreviewBadge(_centreHost);
            }
            RefreshPreview();
            RefreshTimeline();
            _building = false;
            _dirty = keepFields && wasDirty;
            // M-30: over-length field text was cut to fit its box —
            // say so once, listing the fields, never silently.
            if (truncatedFields.Count > 0)
                MessageBox.Show(
                    "এই ফিল্ডগুলোর লেখা বেশি লম্বা ছিল, বাক্সের সীমা অনুযায়ী "
                    + "কেটে রাখা হয়েছে:\n• "
                    + string.Join("\n• ", truncatedFields.ToArray())
                    + "\nদরকার হলে লেখা ছোট করে আবার বসান।",
                    "লেখা কাটা হয়েছে", MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            if (dateClampedFields.Count > 0)
                MessageBox.Show(
                    "এই তারিখগুলো ক্যালেন্ডারের সীমার বাইরে ছিল, কাছের "
                    + "বৈধ তারিখ বসানো হয়েছে:\n• "
                    + string.Join("\n• ", dateClampedFields.ToArray())
                    + "\nতারিখটি যাচাই করে নিন।",
                    "তারিখ ঠিক করা হয়েছে", MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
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
                // m-04: only formats GDI+ can actually decode
                Filter = "ছবি|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff",
                InitialDirectory = SaveFolder()
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try {
                    SetPhoto(LoadImageUnlocked(dlg.FileName), dlg.FileName);
                    _zoom = 1; _offX = _offY = 0;
                    MarkDirty(); RefreshPreview();
                } catch (Exception ex) {
                    MessageBox.Show("ছবি খোলা যায়নি — ফাইলটি নষ্ট হতে পারে, "
                        + "অথবা এই ফরম্যাট (যেমন WebP/HEIC) এই সফটওয়্যারে "
                        + "খোলে না। JPG/PNG করে আবার চেষ্টা করুন।\n"
                        + ex.Message);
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
        /* Every file an output must never overwrite (M19): source
           photo/clips, speaker + title-entry photos, custom logos,
           and the app's own files (settings/titles/recent/ffmpeg/exe).
           includeProject=false for project save (re-saving over the
           project's own path is the normal Ctrl+S). */
        List<string> ProtectedInputPaths(bool includeProject)
        {
            var inputs = new List<string> { _photoPath, _videoPath };
            if (includeProject) inputs.Add(_projectPath);
            foreach (var c in _clips) inputs.Add(c.Path);
            foreach (var sp in _speakers)
                if (sp != null) inputs.Add(sp.PhotoPath);
            if (_titles != null)
                for (int org = 0; org < 3; org++)
                    foreach (var entry in _titles.ForOrg(org))
                        if (entry != null) inputs.Add(entry.PhotoPath);
            for (int org = 0; org < 3; org++) {
                string logo = IniFile.Get(_settings, "Logo" + org, "");
                if (logo.Length > 0)
                    inputs.Add(Path.IsPathRooted(logo) ? logo
                        : Path.Combine(_baseDir, logo));
            }
            inputs.Add(SettingsPath);
            inputs.Add(TitlesPath);
            inputs.Add(RecentPath);
            inputs.Add(FfmpegPath);
            inputs.Add(Application.ExecutablePath);
            inputs.Add(Path.Combine(_baseDir, "update.json"));
            inputs.Add(ErrorLog.LogPath(_baseDir));
            return inputs;
        }
        /* Reject an output that would overwrite a source file (C-06). */
        bool OutputOverwritesInput(string output)
        {
            string conflict = PathGuard.OutputConflict(output,
                ProtectedInputPaths(true));
            if (conflict == null) return false;
            MessageBox.Show("এই ফাইলের উপরেই সেভ করা যাবে না — এটি মূল ছবি/ভিডিও/"
                + "প্রজেক্ট বা সফটওয়্যারের নিজের ফাইল, সেভ করলে সেটি নষ্ট "
                + "হয়ে যাবে:\n" + conflict
                + "\nঅন্য নাম বা অন্য ফোল্ডার বেছে নিন।");
            return true;
        }
        void ExportImage(string ext)
        {
            if (ExportGuard.IsRunning) { BlockedByExport(); return; }
            if (BlockedByUpdate()) return;
            if (!ConfirmNoPhoto()) return;
            if (!ConfirmNoPlaceholder()) return;
            using (var dlg = new SaveFileDialog {
                Filter = ext == ".png" ? "PNG ছবি|*.png" : "JPG ছবি|*.jpg",
                InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ext
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                if (OutputOverwritesInput(dlg.FileName)) return;
                try {
                    using (var bmp = Renderer.Render(_type.Id, CurrentInput()))
                        AtomicSaveFile(dlg.FileName,
                            tmp => Renderer.SaveImage(bmp, tmp));
                    MessageBox.Show("সেভ হয়েছে:\n" + dlg.FileName);
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "ExportImage", ex);
                    MessageBox.Show("ছবি সেভ করা যায়নি: " + ex.Message);
                }
            }
        }
        void ExportNoticePdf()
        {
            if (ExportGuard.IsRunning) { BlockedByExport(); return; }
            if (BlockedByUpdate()) return;
            if (!ConfirmNoPlaceholder()) return;
            using (var dlg = new SaveFileDialog {
                Filter = "PDF|*.pdf", InitialDirectory = SaveFolder(),
                FileName = "notice-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".pdf"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                if (OutputOverwritesInput(dlg.FileName)) return;
                try {
                    using (var bmp = Renderer.Render(_type.Id, CurrentInput()))
                        AtomicSaveFile(dlg.FileName,
                            tmp => Renderer.SavePdfA4(bmp, tmp));
                    MessageBox.Show("সেভ হয়েছে:\n" + dlg.FileName);
                } catch (Exception ex) {
                    ErrorLog.Append(_baseDir, "ExportNoticePdf", ex);
                    MessageBox.Show("PDF সেভ করা যায়নি: " + ex.Message);
                }
            }
        }

        // ---------- project save/open ----------
        /* M-30: Ctrl+S / save button re-save straight to the known
           project path; the dialog only appears for Save-As or when
           no path is known yet. */
        bool SaveProject(bool saveAs = false)
        {
            if (_type == null) return false;
            // C1: Ctrl+S during an export/update must not race it
            if (ExportGuard.IsRunning) { BlockedByExport(); return false; }
            if (BlockedByUpdate()) return false;
            if (!saveAs && _projectPath.Length > 0)
                return WriteProject(_projectPath);
            using (var dlg = new SaveFileDialog {
                Filter = "BJ Studio Project|*.bjstudio", InitialDirectory = SaveFolder(),
                FileName = _projectPath.Length > 0
                    ? Path.GetFileName(_projectPath)
                    : _type.Id + "-project.bjstudio"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return false;
                return WriteProject(dlg.FileName);
            }
        }
        bool WriteProject(string path)
        {
            if (ExportGuard.IsRunning) { BlockedByExport(); return false; }
            if (BlockedByUpdate()) return false;
            string conflict = PathGuard.OutputConflict(path,
                ProtectedInputPaths(false));
            if (conflict != null) {
                MessageBox.Show("এই ফাইলের উপরেই প্রজেক্ট সেভ করা যাবে না — "
                    + "এটি মূল ছবি/ভিডিও ফাইল, সেভ করলে সেটি নষ্ট হয়ে যাবে:\n"
                    + conflict + "\nঅন্য নাম বেছে নিন।");
                return false;
            }
            // M9: sync every numeric box (trim/speaker/headline/
            // intro/outro) into its object, clamped with a visible
            // correction, BEFORE the project is written — Ctrl+S with
            // focus still in a box saves what the box shows.
            if (_type.Module == "video"
                && !ApplyNumericBoxesForExport()) return false;
            try {
                bool isVideo = _type.Module == "video";
                var p = new ProjectData {
                    Module = _type.Module, Type = _type.Id, Org = _org,
                    PhotoPath = _photoPath, PhotoZoom = _zoom,
                    PhotoOffX = _offX, PhotoOffY = _offY,
                    // M-30: card/notice projects carry no stale video data
                    VideoPath = isVideo ? _videoPath : "",
                    SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
                };
                foreach (var kv in _boxes) p.Fields[kv.Key] = kv.Value.Text;
                foreach (var kv in _titleCombos) p.Fields[kv.Key] = kv.Value.Text;
                foreach (var kv in _datePickers) {
                    string ov;
                    p.Fields[kv.Key] =
                        _dateTextOverride.TryGetValue(kv.Key, out ov)
                        ? ov : BengaliDate.ToIso(kv.Value.Value);
                }
                if (_titleTouched) p.Fields["__titleTouched"] = "1";
                if (isVideo) {
                    // trim comes from the (just-synced, clamped) clip
                    // object, never the raw box text (M9)
                    var selClip = SelectedClip();
                    if (selClip != null) {
                        p.TrimStart = selClip.TrimStart;
                        p.TrimEnd = selClip.TrimEnd;
                    }
                    p.Clips = new List<ClipItem>();
                    foreach (var c in _clips) p.Clips.Add(c.Clone());
                    p.VideoOptions = CloneOptions(_videoOpt);
                    // C5: an emptied speaker list is saved as an empty
                    // list (not null) and the legacy name/title fields
                    // are blanked, so reopening can never resurrect a
                    // deleted name.
                    p.Speakers = CloneSpeakers(_speakers);
                    if (_speakers.Count > 0) {
                        p.Fields["name"] = _speakers[0].Name ?? "";
                        p.Fields["title"] = _speakers[0].Title ?? "";
                    } else {
                        p.Fields["name"] = "";
                        p.Fields["title"] = "";
                        _speakersDeletedAll = true;
                    }
                    if (_clips.Count > 0) p.VideoPath = _clips[0].Path;
                } else {
                    p.Clips = new List<ClipItem>();
                    p.VideoOptions = null;
                    p.Speakers = null;
                }
                JsonStore.Save(path, p);
                _projectPath = path;
                try {
                    RecentStore.Add(RecentPath, path,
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

        void OpenProject(string path)
        {
            if (BlockedByExport()) return;
            if (BlockedByUpdate()) return;
            // m-08: a recent entry whose file moved/was deleted gets a
            // specific message, not a generic open failure.
            if (!File.Exists(path)) {
                MessageBox.Show("প্রজেক্ট ফাইলটি পাওয়া যাচ্ছে না:\n" + path
                    + "\nফাইলটি হয়তো সরানো বা মুছে ফেলা হয়েছে। "
                    + "ফাইলটি যেখানে আছে সেখান থেকে আবার খুলুন।");
                return;
            }
            // M10: dirty is cleared only after a SUCCESSFUL load — a
            // corrupt/future project leaves the current work protected.
            bool wasDirty = _dirty;
            if (!ConfirmLeave()) return;
            ProjectData p;
            try {
                p = JsonStore.Load<ProjectData>(path);
            } catch (Exception ex) {
                ErrorLog.Append(_baseDir, "OpenProject", ex);
                p = null;
            }
            if (p == null) {
                _dirty = wasDirty;
                string recovery = JsonStore.TakeRecoveryMessage();
                MessageBox.Show(recovery ?? "প্রজেক্ট ফাইল খোলা যায়নি।");
                return;
            }
            p.Normalize(); // corrupt/old members never crash (C-04)
            // M10: a project saved by a newer format version is opened
            // only with the user's explicit OK.
            if (p.FormatVersion > 1
                && MessageBox.Show("এই প্রজেক্টটি সফটওয়্যারের নতুন "
                    + "সংস্করণে তৈরি (ফরম্যাট "
                    + BengaliDate.Digits(p.FormatVersion.ToString())
                    + ")। এই সংস্করণে খুললে কিছু তথ্য বাদ পড়তে পারে।"
                    + "\nতবুও খুলবেন?",
                    "নতুন ফরম্যাটের প্রজেক্ট", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes) {
                _dirty = wasDirty;
                return;
            }
            _org = p.Org;
            // M-10: set the combo without firing the org-switch rebuild
            // (which would harvest the old maker's fields over the
            // project's); persist the default org manually.
            _suppressOrgHandler = true;
            try { _orgCombo.SelectedIndex = _org; }
            finally { _suppressOrgHandler = false; }
            _settings["DefaultOrg"] = _org.ToString();
            SaveSettings();
            _keptFields = new Dictionary<string, string>(p.Fields);
            // M10: a missing/corrupt photo is reported, and its path is
            // KEPT in the project (not silently cleared) so a later
            // save does not destroy the reference.
            var missingPhotos = new List<string>();
            SetPhoto(null, p.PhotoPath);
            if (_photoPath.Length > 0) {
                if (File.Exists(_photoPath)) {
                    try { SetPhoto(LoadImageUnlocked(_photoPath), _photoPath); }
                    catch { missingPhotos.Add(_photoPath); }
                } else missingPhotos.Add(_photoPath);
            }
            _zoom = double.IsNaN(p.PhotoZoom) || double.IsInfinity(p.PhotoZoom)
                ? 1 : Math.Max(0.5, Math.Min(3.0, p.PhotoZoom));
            _offX = double.IsNaN(p.PhotoOffX) || double.IsInfinity(p.PhotoOffX)
                ? 0 : Math.Max(-1, Math.Min(1, p.PhotoOffX));
            _offY = double.IsNaN(p.PhotoOffY) || double.IsInfinity(p.PhotoOffY)
                ? 0 : Math.Max(-1, Math.Min(1, p.PhotoOffY));
            var openType = Catalog.ById(p.Type);
            bool isVideo = openType.Module == "video";
            _videoPath = isVideo ? p.VideoPath : "";
            _clips.Clear();
            if (isVideo && p.Clips != null && p.Clips.Count > 0) {
                foreach (var c in p.Clips) if (c != null) _clips.Add(c.Clone());
            } else if (isVideo && _videoPath.Length > 0) {
                // legacy single-video project
                _clips.Add(new ClipItem { Path = _videoPath,
                    TrimStart = p.TrimStart, TrimEnd = p.TrimEnd });
            }
            // M8: old project without VideoOptions gets DEFAULTS, never
            // the previous session's options; card/notice projects
            // clear all video state so nothing leaks onwards.
            _videoOpt = isVideo && p.VideoOptions != null
                ? CloneOptions(p.VideoOptions)
                : new VideoOptionsData();
            _speakers.Clear();
            _speakersDeletedAll = false;
            if (isVideo) {
                if (p.Speakers != null) {
                    // C5: a saved list is honoured exactly — including
                    // EMPTY (user deleted every speaker).
                    foreach (var sp in p.Speakers)
                        if (sp != null) _speakers.Add(sp.Clone());
                    _speakersDeletedAll = _speakers.Count == 0;
                } else {
                    // Legacy project (no Speakers member): one entry
                    // from the old name/title fields. The card photo
                    // is NEVER used as the speaker photo (C5).
                    string legacyName, legacyTitle;
                    p.Fields.TryGetValue("name", out legacyName);
                    p.Fields.TryGetValue("title", out legacyTitle);
                    _speakers.Add(SpeakerTiming.FromLegacy(
                        legacyName ?? "", legacyTitle ?? "", "",
                        _videoOpt.LowerStart, _videoOpt.LowerDur));
                }
                foreach (var sp in _speakers)
                    if (!string.IsNullOrEmpty(sp.PhotoPath)
                        && !File.Exists(sp.PhotoPath))
                        missingPhotos.Add(sp.PhotoPath);
            }
            // M8: only a video project suppresses speaker seeding
            _speakersFromProject = isVideo;
            bool wasLive = p.Type == "video-live";
            bool unknownType = !Catalog.IsKnownId(p.Type);
            BuildMaker(openType, fromProject: true);
            _dirty = false; // load succeeded (M10)
            if (missingPhotos.Count > 0)
                MessageBox.Show("প্রজেক্টের এই ছবির ফাইলগুলো পাওয়া "
                    + "যায়নি, তাই ছবি ছাড়া খোলা হয়েছে:\n• "
                    + string.Join("\n• ", missingPhotos.ToArray())
                    + "\nছবির পথ প্রজেক্টে রাখা হয়েছে — ফাইলটি আগের "
                    + "জায়গায় ফিরিয়ে আনলে আবার দেখাবে, অথবা নতুন ছবি "
                    + "বেছে নিন।",
                    "ছবি পাওয়া যায়নি", MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            if (unknownType)
                MessageBox.Show("এই প্রজেক্টের ডিজাইনটি (\"" + p.Type
                    + "\") এই সংস্করণে নেই। প্রজেক্টটি কাছাকাছি একটি "
                    + "ডিজাইনে খোলা হয়েছে — লেখা ও ছবি ঠিক আছে, "
                    + "ডিজাইনটি যাচাই করে নিন।");
            else if (wasLive)
                MessageBox.Show("লাইভ ফ্রেম ডিজাইনটি বাদ দেওয়া হয়েছে (সফটওয়্যারে "
                    + "লাইভ ফিচার নেই)। প্রজেক্টটি কাছাকাছি ওয়াইডস্ক্রিন প্যাকেজ "
                    + "(১৬:৯) ডিজাইনে খোলা হয়েছে — লেখা, ক্লিপ ও নাম ঠিক আছে।");
            else if (Catalog.IsLegacyLandscape(p.Type))
                MessageBox.Show("এই প্রজেক্টটি আগের ল্যান্ডস্কেপ ডিজাইনে করা। " +
                    "এখন ডিজাইনটি বর্গ (1080×1080) আকারে খোলা হয়েছে, লেখা-ছবি ঠিক আছে।");
            foreach (var c in _clips) if (c.Duration <= 0) ProbeClipAsync(c);
            RefreshClipList(); SyncClipEditor();
            _projectPath = path;
            try {
                RecentStore.Add(RecentPath, path,
                    openType.Name + " — " + Orgs.Branch[_org]);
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
            c.CheckedChanged += (s, e) => {
                if (_syncingClipEditor) return;
                MarkDirty(); onChange(c.Checked);
            };
            Host.Controls.Add(c); return c;
        }
        ComboBox OptCombo(int x, int y, int w, string[] items, int selected,
            Action<int> onChange)
        {
            var c = new ComboBox { Location = new Point(x, y), Width = w,
                DropDownStyle = ComboBoxStyle.DropDownList };
            c.Items.AddRange(items);
            c.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, selected));
            c.SelectedIndexChanged += (s, e) => {
                if (_syncingClipEditor) return;
                MarkDirty(); onChange(c.SelectedIndex);
            };
            Host.Controls.Add(c); return c;
        }

        int BuildVideoEditor(int y)
        {
            SmallLabel("ভিডিও ক্লিপ (একাধিক জোড়া দেওয়া যাবে)", 24, y); y += 24;
            _clipList = new ListBox { Location = new Point(24, y), Width = 300,
                Height = 104, Font = new Font("Segoe UI", 9.5f) };
            _clipList.SelectedIndexChanged += (s, e) => {
                // M-07: list refreshes restore selection under a guard;
                // only a real selection change to a different clip
                // (by reference) reloads the preview.
                if (_refreshingClips) return;
                SyncClipEditor();
                var c = SelectedClip();
                if (c != null && c != _previewClipRef)
                    SetPreviewClip(_clipList.SelectedIndex);
                RefreshTimeline();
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
                ApplyWmpAudio(); // M-05: preview hears it at once
            }); y += 30;
            Host.Controls.Add(new Label { Text = "ক্লিপ ঘোরানো:",
                Location = new Point(24, y + 3), AutoSize = true });
            _rotateCombo = OptCombo(130, y, 120,
                new[] { "ঘোরানো নয়", "90°", "180°", "270°" }, 0, idx => {
                    var c = SelectedClip();
                    if (c != null) {
                        c.Rotate = idx * 90;
                        c.RotateTouched = true; // M-27: probe won't undo
                    }
                    SchedulePreview();
                    if (!_previewPlaying || !_wmpOk) ExtractFramePreview();
                });
            y += 38;

            SmallLabel("শব্দ ও ছবি", 24, y); y += 24;
            Host.Controls.Add(new Label { Text = "ফ্রেম:",
                Location = new Point(24, y + 3), AutoSize = true });
            _videoOpt.Normalize();
            _fillCombo = OptCombo(80, y, 244,
                new[] { "ফ্রেম ভরিয়ে (মাঝখান crop)",
                    "ঝাপসা পেছনসহ পুরোটা (blur fill)",
                    "পুরোটা দেখিয়ে (সবুজ বার)",
                    "crop — মাথা/উপর রাখুন", "crop — নিচ রাখুন" },
                _videoOpt.Framing, idx => {
                    _videoOpt.Framing = idx;
                    _videoOpt.Fill = idx != 2;
                    SchedulePreview();
                    if (!_previewPlaying || !_wmpOk) ExtractFramePreview();
                });
            y += 36;
            Host.Controls.Add(new Label { Text = "Volume:",
                Location = new Point(24, y + 4), AutoSize = true });
            _volumeBar = new TrackBar { Location = new Point(90, y), Width = 234,
                Minimum = 0, Maximum = 150, Value = (int)(_videoOpt.Volume * 100),
                TickStyle = TickStyle.None };
            _volumeBar.Scroll += (s, e) => {
                _videoOpt.Volume = _volumeBar.Value / 100.0;
                MarkDirty();
                ApplyWmpAudio(); // M-05
            };
            Host.Controls.Add(_volumeBar); y += 40;
            _loudnormCheck = OptCheck("অডিও পরিষ্কার (loudnorm)", 24, y,
                _videoOpt.Loudnorm, v => _videoOpt.Loudnorm = v); y += 30;
            _fadeCheck = OptCheck("শুরু-শেষে fade", 24, y,
                _videoOpt.Fade, v => _videoOpt.Fade = v); y += 30;
            OptCheck("উজ্জ্বল গ্রেড (মিডিয়া উইং ধাঁচের উজ্জ্বল রঙ)", 24, y,
                _videoOpt.BrightGrade, v => {
                    _videoOpt.BrightGrade = v; SchedulePreview();
                    if (!_previewPlaying || !_wmpOk) ExtractFramePreview();
                }); y += 30;
            Host.Controls.Add(new Label { Text = "উজ্জ্বলতার মাত্রা:",
                Location = new Point(24, y + 3), AutoSize = true });
            OptCombo(150, y, 174,
                new[] { "হালকা", "মাঝারি (সুপারিশ)", "বেশি" },
                _videoOpt.BrightLevel, idx => {
                    _videoOpt.BrightLevel = idx; SchedulePreview();
                    if (!_previewPlaying || !_wmpOk) ExtractFramePreview();
                });
            y += 38;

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
                SchedulePreview();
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
                _videoOpt.Animation, v => { _videoOpt.Animation = v; SchedulePreview(); }); y += 30;
            _logoCheck = OptCheck("লোগো দেখান (পুরো ভিডিও, কোণে স্থির)", 24, y,
                _videoOpt.LogoOn, v => { _videoOpt.LogoOn = v; SchedulePreview(); }); y += 30;
            _shineCheck = OptCheck("লোগো flip (৩০ সেকেন্ডে একবার; ডিফল্ট বন্ধ)", 24, y,
                _videoOpt.LogoShine, v => { _videoOpt.LogoShine = v; SchedulePreview(); }); y += 32;
            Host.Controls.Add(new Label { Text = "লোগোর জায়গা:",
                Location = new Point(24, y + 3), AutoSize = true });
            _logoPosCombo = OptCombo(130, y, 90, new[] { "ডানে", "বামে" },
                _videoOpt.LogoPos, idx => { _videoOpt.LogoPos = idx; SchedulePreview(); });
            _logoSizeCombo = OptCombo(228, y, 96, new[] { "ছোট", "মাঝারি", "বড়" },
                _videoOpt.LogoSize, idx => { _videoOpt.LogoSize = idx; SchedulePreview(); });
            y += 40;
            _strapCheck = OptCheck("হেডলাইন/প্যানেল পুরো ভিডিও রাখুন (ডিফল্ট চালু)", 24, y,
                _videoOpt.PersistentStrap,
                v => { _videoOpt.PersistentStrap = v; SchedulePreview(); }); y += 30;
            Host.Controls.Add(new Label { Text = "হেডলাইন কতক্ষণ (সেকেন্ড):",
                Location = new Point(24, y + 3), AutoSize = true });
            _headlineDurBox = new TextBox { Location = new Point(210, y), Width = 60,
                Text = NumText.Format(_videoOpt.HeadlineDur) };
            _headlineDurBox.Leave += (s, e) => {
                if (ReadNumberBox(_headlineDurBox, _videoOpt.HeadlineDur,
                        2, 30, v => _videoOpt.HeadlineDur = v))
                    MarkDirty();
                SchedulePreview();
            };
            Host.Controls.Add(_headlineDurBox); y += 38;
            if (VideoDesigns.HasTicker(_type.Id)) {
                _tickerCheck = OptCheck("চলমান লেখা (টিকার) — ডিফল্ট বন্ধ", 24, y,
                    _videoOpt.TickerOn,
                    v => { _videoOpt.TickerOn = v; SchedulePreview(); });
                y += 32;
            }

            var spec = VideoDesigns.Spec(_type.Id);
            SmallLabel("ইনট্রো ও আউট্রো কার্ড (ঐচ্ছিক)", 24, y); y += 24;
            _introCheck = OptCheck("ইনট্রো কার্ড (শুরুতে)", 24, y,
                _videoOpt.EffectiveIntro(spec), v => {
                    _videoOpt.IntroSetting = v ? 1 : 2;
                    if (v && _videoOpt.TitleDur <= 0.1) _videoOpt.TitleDur = 2.2;
                    UpdateTotalDuration(); SchedulePreview();
                }); y += 30;
            _outroCheck = OptCheck("আউট্রো কার্ড (শেষে)", 24, y,
                _videoOpt.EffectiveOutro(spec), v => {
                    _videoOpt.OutroSetting = v ? 1 : 2;
                    if (v && _videoOpt.OutroDur <= 0.1) _videoOpt.OutroDur = 2.5;
                    UpdateTotalDuration(); SchedulePreview();
                }); y += 32;
            Host.Controls.Add(new Label { Text = "ইনট্রো:",
                Location = new Point(24, y + 3), AutoSize = true });
            _titleDurBox = new TextBox { Location = new Point(90, y), Width = 60,
                Text = NumText.Format(_videoOpt.TitleDur) };
            _titleDurBox.Leave += (s, e) => {
                if (ReadNumberBox(_titleDurBox, _videoOpt.TitleDur,
                        0, 10, v => _videoOpt.TitleDur = v))
                    MarkDirty();
                UpdateTotalDuration(); SchedulePreview();
            };
            Host.Controls.Add(_titleDurBox);
            Host.Controls.Add(new Label { Text = "আউট্রো:",
                Location = new Point(170, y + 3), AutoSize = true });
            _outroDurBox = new TextBox { Location = new Point(232, y), Width = 60,
                Text = NumText.Format(_videoOpt.OutroDur) };
            _outroDurBox.Leave += (s, e) => {
                if (ReadNumberBox(_outroDurBox, _videoOpt.OutroDur,
                        0, 10, v => _videoOpt.OutroDur = v))
                    MarkDirty();
                UpdateTotalDuration(); SchedulePreview();
            };
            Host.Controls.Add(_outroDurBox);
            y += 44;

            SmallLabel("এক্সপোর্ট", 24, y); y += 24;
            Host.Controls.Add(new Label { Text = "মান:",
                Location = new Point(24, y + 3), AutoSize = true });
            _qualityCombo = OptCombo(70, y, 254,
                new[] { "ভালো মান, দ্রুত — সুপারিশ (দুর্বল PC)",
                    "সাধারণ (আরও ভালো)", "উচ্চ মান (ধীর)" },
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
            else ClearSpeakerEditor(); // empty list: no stale name (C5)
            if (_speakerWarn != null)
                _speakerWarn.Text = SpeakerTiming.Validate(_speakers, MainDurationSec()) ?? "";
            RefreshTimeline();
        }
        void ClearSpeakerEditor()
        {
            if (_speakerName != null) _speakerName.Text = "";
            if (_speakerTitle != null) _speakerTitle.Text = "";
            if (_speakerStart != null) _speakerStart.Text = "";
            if (_speakerDur != null) _speakerDur.Text = "";
        }
        void SyncSpeakerEditor()
        {
            var sp = SelectedSpeaker();
            if (sp == null) { ClearSpeakerEditor(); return; }
            if (_speakerName != null && _speakerName.Text != (sp.Name ?? ""))
                _speakerName.Text = sp.Name ?? "";
            if (_speakerTitle != null && _speakerTitle.Text != (sp.Title ?? ""))
                _speakerTitle.Text = sp.Title ?? "";
            if (_speakerStart != null)
                _speakerStart.Text = NumText.Format(sp.Start);
            if (_speakerDur != null)
                _speakerDur.Text = NumText.Format(sp.Duration);
            if (_speakerWarn != null)
                _speakerWarn.Text = SpeakerTiming.Validate(_speakers, MainDurationSec()) ?? "";
        }
        void HarvestSpeakerTimes()
        {
            var sp = SelectedSpeaker(); if (sp == null) return;
            bool okStart = ReadNumberBox(_speakerStart, sp.Start,
                0, 86400, v => sp.Start = v);
            bool okDur = ReadNumberBox(_speakerDur, sp.Duration,
                1, 60, v => sp.Duration = v);
            if (okStart || okDur) MarkDirty();
            SpeakerTiming.SortByTime(_speakers);
            RefreshSpeakerList(false);
            _speakerList.SelectedIndex = _speakers.IndexOf(sp);
            SyncSpeakerEditor(); SchedulePreview();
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
            // first speaker defaults AFTER the headline leaves, so
            // chip+headline+name never pile up (audit phase 3)
            if (_speakers.Count == 0 && sp.Start < 5.8) sp.Start = 5.8;
            if (_clips.Count == 0 && _speakers.Count > 0) {
                double lastEnd = 0;
                foreach (var e in _speakers) lastEnd = Math.Max(lastEnd, e.End);
                sp.Start = Math.Round(lastEnd + 0.3, 2);
            }
            sp.Duration = SpeakerTiming.DefaultDuration(_speakers, sp.Name, sp.Start);
            _speakers.Add(sp);
            _speakersDeletedAll = false;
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
            // C5: removing the LAST speaker is allowed — the list
            // stays empty (saved empty, reopened empty) until the
            // user adds a speaker again.
            if (_speakers.Count == 0) _speakersDeletedAll = true;
            RefreshSpeakerList(true);
            SyncSpeakerEditor(); RefreshPreview();
        }

        ClipItem SelectedClip()
        {
            int i = _clipList != null ? _clipList.SelectedIndex : -1;
            return i >= 0 && i < _clips.Count ? _clips[i] : null;
        }
        /* M-07: refresh under a guard, restoring selection by clip
           reference — position/playing state of the preview clip is
           never disturbed by a list rebuild (probe, trim, move…). */
        void RefreshClipList()
        {
            _videoPath = _clips.Count > 0 ? _clips[0].Path : "";
            if (_previewClipRef != null && _clips.Contains(_previewClipRef))
                _previewClipIndex = _clips.IndexOf(_previewClipRef);
            if (_clipList == null) {
                UpdateTotalDuration(); RefreshTimeline(); return;
            }
            var selRef = SelectedClip();
            int sel = _clipList.SelectedIndex;
            _refreshingClips = true;
            try {
                _clipList.Items.Clear();
                for (int i = 0; i < _clips.Count; i++) {
                    var c = _clips[i];
                    _clipList.Items.Add((i + 1) + ". " + Path.GetFileName(c.Path)
                        + "  (" + FfmpegVideo.FormatClock(c.EffectiveDuration)
                        + (c.Mute ? ", mute" : "") + ")");
                }
                if (_clips.Count > 0)
                    _clipList.SelectedIndex =
                        selRef != null && _clips.Contains(selRef)
                        ? _clips.IndexOf(selRef)
                        : Math.Max(0, Math.Min(sel, _clips.Count - 1));
            } finally { _refreshingClips = false; }
            UpdateTotalDuration();
            RefreshTimeline();
        }
        void UpdateTotalDuration()
        {
            if (_totalDurLabel == null) return;
            double total = MainDurationSec();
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
            _syncingClipEditor = true;
            try {
                if (_trimStart != null) _trimStart.Text = NumText.Format(c.TrimStart);
                if (_trimEnd != null) _trimEnd.Text = NumText.Format(c.TrimEnd);
                if (_muteCheck != null) _muteCheck.Checked = c.Mute;
                if (_rotateCombo != null) _rotateCombo.SelectedIndex = c.Rotate / 90;
            } finally { _syncingClipEditor = false; }
        }
        void ApplyTrim()
        {
            var c = SelectedClip(); if (c == null) return;
            double maxT = c.Duration > 0 ? c.Duration : 86400;
            bool okStart = ReadNumberBox(_trimStart, c.TrimStart,
                0, maxT, v => c.TrimStart = v);
            bool okEnd = ReadNumberBox(_trimEnd, c.TrimEnd,
                0, maxT, v => c.TrimEnd = v);
            if (okStart || okEnd) MarkDirty();
            if (c.TrimEnd > 0 && c.TrimEnd <= c.TrimStart + 0.05) {
                FlashBoxError(_trimEnd);
                ShowPreviewBadge("trim শেষের সময় শুরুর সময়ের পরে হতে হবে "
                    + "(অথবা 0 = শেষ পর্যন্ত)।", true);
            }
            RefreshClipList();
            // keep the playhead inside the new trim window (M-05)
            if (c == _previewClipRef
                && (_previewPos < c.TrimStart || _previewPos > ClipEnd(c)))
                SeekPreview(Math.Max(c.TrimStart,
                    Math.Min(ClipEnd(c), _previewPos)));
            SchedulePreview();
        }
        void TrimFromPreview(bool isStart)
        {
            var c = SelectedClip();
            if (c == null) { MessageBox.Show("আগে একটি ক্লিপ বেছে নিন।"); return; }
            double pos = Math.Round(Math.Max(0,
                c.Duration > 0 ? Math.Min(c.Duration, _previewPos)
                : _previewPos), 2);
            if (isStart) { c.TrimStart = pos; _trimStart.Text = NumText.Format(pos); }
            else { c.TrimEnd = pos; _trimEnd.Text = NumText.Format(pos); }
            MarkDirty();
            RefreshClipList();
            SchedulePreview();
        }
        void PickVideos()
        {
            using (var dlg = new OpenFileDialog {
                Filter = "ভিডিও|*.mp4;*.mov;*.mkv;*.avi;*.webm;*.3gp;*.m4v"
                    + ";*.ts;*.mts;*.m2ts;*.wmv",
                InitialDirectory = SaveFolder(),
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
            // real selection change -> preview loads the new clip
            if (_clipList != null) _clipList.SelectedIndex = _clips.Count - 1;
            ProbeClipAsync(clip);
        }
        /* M-08: removing the preview (or last) clip stops playback,
           clears the WMP URL, hides host+overlay and resets the play
           button; a neighbour clip, if any, loads paused. */
        void RemoveClip()
        {
            int i = _clipList != null ? _clipList.SelectedIndex : -1;
            if (i < 0 || i >= _clips.Count) return;
            var removed = _clips[i];
            bool wasPreview = removed == _previewClipRef;
            _clips.RemoveAt(i);
            MarkDirty();
            if (wasPreview) {
                StopPlaybackClear();
                RefreshClipList();
                if (_clips.Count > 0) {
                    SyncClipEditor();
                    SetPreviewClip(_clipList.SelectedIndex);
                } else {
                    ClearFrameImage();
                    _previewPos = 0;
                    if (_seekBar != null) _seekBar.Value = 0;
                    if (_previewTimeLabel != null)
                        _previewTimeLabel.Text = "০:০০ / ০:০০";
                    RefreshPreview();
                }
            } else {
                RefreshClipList();
                SyncClipEditor();
            }
            RefreshTimeline();
        }
        void MoveClip(int dir)
        {
            int i = _clipList != null ? _clipList.SelectedIndex : -1;
            int j = i + dir;
            if (i < 0 || j < 0 || j >= _clips.Count) return;
            var tmp = _clips[i]; _clips[i] = _clips[j]; _clips[j] = tmp;
            MarkDirty();
            // selection + preview follow the clip by reference; the
            // preview is NOT reloaded (M-08)
            RefreshClipList();
            RefreshTimeline();
        }
        /* Probe on a background thread — big files never hang the UI. */
        void ProbeClipAsync(ClipItem clip)
        {
            var thread = new Thread(() => {
                var probe = ProbeFile(clip.Path);
                UiInvoke(() => {
                    // M-27: clip may have been removed meanwhile
                    if (!_clips.Contains(clip)) return;
                    clip.Duration = probe.Duration;
                    clip.HasAudio = probe.HasAudio;
                    // manual rotation is never overwritten (M-27)
                    if (!clip.RotateTouched && probe.Rotation != 0) {
                        int rot = probe.NormalizedRotation;
                        if (rot == 90 || rot == 180 || rot == 270)
                            clip.Rotate = rot;
                    }
                    RefreshClipList();
                    SyncClipEditor();
                    if (clip == _previewClipRef) PreviewTick();
                });
            });
            thread.IsBackground = true;
            thread.Start();
        }
        FfmpegVideo.ProbeResult ProbeFile(string path)
        {
            string err;
            RunFfmpegCapture(FfmpegArgs.BuildProbeDuration(path),
                20000, out err);
            return FfmpegVideo.ParseProbe(err ?? "");
        }
        /* M-27: stderr drained on its own thread (a full pipe can
           deadlock a plain ReadToEnd+WaitForExit), hard timeout with
           Kill so a stuck ffmpeg never hangs a worker forever. */
        bool RunFfmpegCapture(string args, int timeoutMs, out string stderr)
        {
            stderr = "";
            try {
                var psi = new ProcessStartInfo(FfmpegPath, args) {
                    UseShellExecute = false, RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi)) {
                    string captured = "";
                    var reader = new Thread(() => {
                        try { captured = proc.StandardError.ReadToEnd(); }
                        catch { }
                    });
                    reader.IsBackground = true;
                    reader.Start();
                    bool exited = proc.WaitForExit(timeoutMs);
                    if (!exited) {
                        try { proc.Kill(); } catch { }
                        proc.WaitForExit(3000);
                    }
                    reader.Join(3000);
                    stderr = captured;
                    return exited;
                }
            } catch { return false; }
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
            // M-04: transparent design-layer overlay above the WMP host
            _overlay = new DesignOverlayControl { Visible = false };
            _previewPanel.Controls.Add(_overlay);
            EnsurePreviewBadge(_previewPanel);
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
                SeekFromBar();
            };
            // M-32: released outside the bar — capture loss ends drag
            _seekBar.MouseCaptureChanged += (s, e) => {
                if (_seekDragging && !_seekBar.Capture) {
                    _seekDragging = false;
                    SeekFromBar();
                }
            };
            // M-32: keyboard arrows seek too (not while dragging, and
            // not when PreviewTick itself sets the value)
            _seekBar.ValueChanged += (s, e) => {
                if (_seekDragging || _updatingSeekBar) return;
                SeekFromBar();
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
                Text = "সময় অনুযায়ী: হেডলাইন ও নাম আসবে-যাবে, লোগো থাকবে পুরো ভিডিও। (আনুমানিক)",
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left
                    | AnchorStyles.Right };
            _previewPanel.Controls.Add(_timingLabel);
            var note = new Label {
                Height = 24, ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 9f),
                Text = "নিচের টাইমলাইনে নামের ব্লক টেনে সময় বদলান, প্রান্ত টেনে বাড়ান-কমান; ক্লিপ ব্লক টেনে ক্রম বদলান। অ্যানিমেশন/কার্ড প্রিভিউ আনুমানিক।",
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
        void SeekFromBar()
        {
            var c = PreviewClip();
            if (c == null || _seekBar == null) return;
            double end = ClipEnd(c);
            if (end <= c.TrimStart) return;
            SeekPreview(c.TrimStart
                + _seekBar.Value / 1000.0 * (end - c.TrimStart));
        }
        /* Inset the WMP host into the footage area of the (resizable)
           preview, matching the design aspect letterbox. The design
           overlay covers the whole preview letterbox (M-04). */
        void LayoutWmp()
        {
            if (_overlay != null && _preview != null)
                _overlay.Bounds = _preview.Bounds;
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
            if (_previewClipRef != null && _clips.Contains(_previewClipRef))
                return _previewClipRef;
            return _previewClipIndex >= 0 && _previewClipIndex < _clips.Count
                ? _clips[_previewClipIndex] : SelectedClip();
        }
        void UpdateSeekRange() { PreviewTick(); }
        void SetPreviewClip(int index)
        {
            if (index < 0 || index >= _clips.Count) return;
            var clip = _clips[index];
            // M-07/M-08: same clip already loaded — keep position and
            // playing state, never reload.
            if (clip == _previewClipRef && _previewClipLoaded) {
                _previewClipIndex = index;
                return;
            }
            _previewClipRef = clip;
            _previewClipIndex = index;
            _previewPos = clip.TrimStart;
            _previewPlaying = false;
            _pendingPlay = false;
            if (_playBtn != null) _playBtn.Text = "▶ চালান";
            if (_overlay != null) _overlay.Visible = false;
            EnsureWmp();
            _previewClipLoaded = false;
            if (_wmpOk) {
                try {
                    SetProp(_wmpOcx, "URL", clip.Path);
                    _previewClipLoaded = true;
                    ApplyWmpAudio();
                    // M-32: seek once the media actually opens
                    _pendingSeek = _previewPos;
                    var controls = GetProp(_wmpOcx, "controls");
                    CallMethod(controls, "pause");
                } catch { _wmpOk = false; }
            }
            if (_wmpHost != null) _wmpHost.Visible = false;
            ExtractFramePreview();
            _previewSignature = "";
            RefreshPreview();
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
                ApplyWmpAudio();
            } catch {
                _wmpOk = false; // frame-preview fallback, never crash
                if (_wmpHost != null) { _previewPanel.Controls.Remove(_wmpHost); _wmpHost = null; }
            }
            // overlay + badge stay above the ActiveX host (M-04)
            if (_overlay != null) _overlay.BringToFront();
            if (_previewError != null) _previewError.BringToFront();
        }
        /* M-05: preview volume/mute follow the export options and the
           preview clip's mute flag. */
        void ApplyWmpAudio()
        {
            if (!_wmpOk || _wmpOcx == null) return;
            try {
                var settings = GetProp(_wmpOcx, "settings");
                int vol = (int)Math.Round(
                    Math.Max(0, Math.Min(1.5, _videoOpt.Volume)) * 100);
                SetProp(settings, "volume", Math.Min(100, vol));
                var clip = PreviewClip();
                SetProp(settings, "mute", clip != null && clip.Mute);
            } catch { }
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
        bool WmpMediaOpen()
        {
            if (!_wmpOk || _wmpOcx == null) return false;
            try {
                int openState = Convert.ToInt32(GetProp(_wmpOcx, "openState"));
                if (openState >= 13) return true; // mediaOpen and beyond
                int playState = Convert.ToInt32(GetProp(_wmpOcx, "playState"));
                return playState == 2 || playState == 3 || playState == 10;
            } catch { return false; }
        }
        void TogglePlay()
        {
            var clip = PreviewClip();
            if (clip == null) { MessageBox.Show("আগে একটি ক্লিপ যোগ করুন।"); return; }
            if (_previewPlaying) {
                PausePreview();
                PreviewTick();
                return;
            }
            if (_previewClipRef != clip || !_previewClipLoaded)
                SetPreviewClip(_clips.IndexOf(clip));
            if (!_previewPlaying) {
                // restart from trim start when at/past the trim end
                double end = ClipEnd(clip);
                if (_previewPos < clip.TrimStart
                    || (end > clip.TrimStart && _previewPos >= end - 0.05))
                    _previewPos = clip.TrimStart;
                _previewPlaying = true;
                // Phase 5: WMP ignores rotation/framing — use the
                // framing-accurate frame fallback instead of lying.
                bool wmpHonest = clip.Rotate == 0 && _videoOpt.Framing == 0;
                if (!wmpHonest)
                    ShowPreviewBadge("ঘোরানো/ফ্রেমিংসহ প্রিভিউ — ফ্রেম ধরে দেখানো হচ্ছে (export-এর মতো)", false);
                _lastFallbackTick = DateTime.MinValue; // M22 clock reset
                _playBtn.Text = "⏸ থামান";
                ApplyWmpAudio();
                if (_wmpOk && wmpHonest) {
                    if (_wmpHost != null) _wmpHost.Visible = true;
                    if (_overlay != null) _overlay.Visible = true;
                    try {
                        var controls = GetProp(_wmpOcx, "controls");
                        if (WmpMediaOpen()) {
                            SetProp(controls, "currentPosition", _previewPos);
                            _pendingSeek = null;
                            CallMethod(controls, "play");
                        } else {
                            _pendingSeek = _previewPos;
                            _pendingPlay = true; // M-32
                        }
                    } catch { _wmpOk = false; }
                }
                _previewSignature = ""; // overlay refreshes on next tick
            } else {
                PausePreview();
            }
            PreviewTick();
        }
        /* Pause + show the design composite at this moment. */
        void PausePreview()
        {
            _previewPlaying = false;
            _pendingPlay = false;
            if (_playBtn != null) _playBtn.Text = "▶ চালান";
            if (_wmpOk && _wmpOcx != null) {
                try { CallMethod(GetProp(_wmpOcx, "controls"), "pause"); }
                catch { _wmpOk = false; }
            }
            if (_wmpHost != null) _wmpHost.Visible = false;
            if (_overlay != null) _overlay.Visible = false;
            ExtractFramePreview();
            _previewSignature = "";
            RefreshPreview();
        }
        /* M-08: full stop + clear, used when the preview clip goes. */
        void StopPlaybackClear()
        {
            _previewPlaying = false;
            _pendingPlay = false;
            _pendingSeek = null;
            _previewClipLoaded = false;
            _previewClipRef = null;
            _previewClipIndex = -1;
            if (_playBtn != null) _playBtn.Text = "▶ চালান";
            if (_wmpOk && _wmpOcx != null) {
                try {
                    CallMethod(GetProp(_wmpOcx, "controls"), "stop");
                    SetProp(_wmpOcx, "URL", "");
                } catch { }
            }
            if (_wmpHost != null) _wmpHost.Visible = false;
            if (_overlay != null) _overlay.Visible = false;
        }
        void SeekPreview(double pos)
        {
            var clip = PreviewClip(); if (clip == null) return;
            // M-05: playback is clamped to the trim window
            double end = ClipEnd(clip);
            double hi = end > clip.TrimStart ? end
                : Math.Max(clip.TrimStart, pos);
            _previewPos = Math.Max(clip.TrimStart, Math.Min(hi, pos));
            if (_wmpOk && _wmpOcx != null) {
                if (WmpMediaOpen()) {
                    try {
                        SetProp(GetProp(_wmpOcx, "controls"),
                            "currentPosition", _previewPos);
                        _pendingSeek = null;
                    } catch { _wmpOk = false; }
                } else _pendingSeek = _previewPos; // M-32
            }
            if (!_wmpOk || !_previewPlaying) {
                if (_wmpHost != null && !_previewPlaying)
                    _wmpHost.Visible = false;
                if (_overlay != null && !_previewPlaying)
                    _overlay.Visible = false;
                ExtractFramePreview();
                _previewSignature = "";
                RefreshPreview();
            }
            PreviewTick();
        }
        /* Phase 5: playback follows export concatenation — at a
           clip's trim end, advance to the next clip and keep playing. */
        bool AdvancePreviewClip()
        {
            int i = _clips.IndexOf(PreviewClip());
            if (i < 0 || i + 1 >= _clips.Count) return false;
            _previewPlaying = false; // SetPreviewClip resets cleanly
            SetPreviewClip(i + 1);
            _previewPos = _clips[i + 1].TrimStart;
            TogglePlay();
            return true;
        }
        void PreviewTick()
        {
            if (_previewPanel == null || _type == null || _type.Module != "video") return;
            var clip = PreviewClip();
            if (clip == null) {
                if (_timingLabel != null)
                    _timingLabel.Text = "ক্লিপ যোগ করলে সময় অনুযায়ী হেডলাইন ও নাম আসবে-যাবে (আনুমানিক)";
                return;
            }
            double end = ClipEnd(clip);
            if (_wmpOk && _wmpOcx != null) {
                // M-32: apply the pending seek/play once media opens
                if (_pendingSeek.HasValue && WmpMediaOpen()) {
                    try {
                        var controls = GetProp(_wmpOcx, "controls");
                        SetProp(controls, "currentPosition",
                            _pendingSeek.Value);
                        _previewPos = _pendingSeek.Value;
                        _pendingSeek = null;
                        if (_pendingPlay && _previewPlaying) {
                            CallMethod(controls, "play");
                            _pendingPlay = false;
                        }
                    } catch { }
                } else if (!_pendingSeek.HasValue) {
                    try {
                        var controls = GetProp(_wmpOcx, "controls");
                        _previewPos = Convert.ToDouble(
                            GetProp(controls, "currentPosition"));
                        int playState = Convert.ToInt32(
                            GetProp(_wmpOcx, "playState"));
                        // M-32: media ended under us
                        if (_previewPlaying && playState == 8) {
                            _previewPos = end > clip.TrimStart
                                ? end : _previewPos;
                            if (!AdvancePreviewClip()) PausePreview();
                            return;
                        }
                    } catch { }
                }
                // clamp display/playback to the trim window (M-05)
                if (_previewPos < clip.TrimStart)
                    _previewPos = clip.TrimStart;
                if (end > clip.TrimStart && _previewPos > end)
                    _previewPos = end;
                if (_previewPlaying && end > clip.TrimStart
                    && _previewPos >= end - 0.03
                    && !_pendingSeek.HasValue) {
                    _previewPos = end;
                    if (!AdvancePreviewClip()) PausePreview();
                    return;
                }
            } else if (_previewPlaying) {
                // M22: frame fallback advances by REAL elapsed time,
                // not a fixed 0.25s per tick — timer coalescing under
                // load must not turn playback into slow motion.
                DateTime nowTick = DateTime.UtcNow;
                double dt = _lastFallbackTick == DateTime.MinValue
                    ? 0.25 : (nowTick - _lastFallbackTick).TotalSeconds;
                _lastFallbackTick = nowTick;
                _previewPos += Math.Max(0, Math.Min(1.0, dt));
                if (end > clip.TrimStart && _previewPos >= end) {
                    _previewPos = end;
                    if (!AdvancePreviewClip()) PausePreview();
                    return;
                }
                ExtractFramePreview();
            }
            if (_previewTimeLabel != null)
                _previewTimeLabel.Text = FfmpegVideo.FormatClock(_previewPos)
                    + " / " + FfmpegVideo.FormatClock(clip.Duration);
            if (_seekBar != null && !_seekDragging && end > clip.TrimStart) {
                _updatingSeekBar = true;
                try {
                    _seekBar.Value = Math.Max(0, Math.Min(1000,
                        (int)((_previewPos - clip.TrimStart)
                            / (end - clip.TrimStart) * 1000)));
                } finally { _updatingSeekBar = false; }
            }
            // timing approximation: label + design refresh when the
            // on-screen element set changes at the playhead
            double mainT = MainPreviewTime();
            double quoteSec = VideoTiming.QuoteDuration(QuoteTextCurrent());
            if (_timingLabel != null)
                _timingLabel.Text = VideoTiming.VisibleLabel(_type.Id,
                    _videoOpt, _speakers, quoteSec, mainT)
                    + "  (" + FfmpegVideo.FormatClock(mainT) + ") (আনুমানিক)";
            if (_timeline != null) {
                _timeline.PlayheadSec = mainT;
                _timeline.Invalidate();
            }
            string sig = VideoTiming.VisibleSignature(_type.Id, _videoOpt,
                _speakers, quoteSec, mainT);
            if (sig != _previewSignature) {
                _previewSignature = sig;
                RefreshPreview(); // also re-renders overlay (M-04)
            }
        }
        void ClearFrameImage()
        {
            _frameSeq++;
            var old = _frameImage;
            _frameImage = null;
            if (old != null) old.Dispose();
        }
        /* Frame-preview fallback (M-06): one small frame via FFmpeg,
           stored apart from the user photo, single-flight with a
           sequence number so stale frames never land; rotate and
           fill/fit are baked into the extraction filter. */
        void ExtractFramePreview()
        {
            var clip = PreviewClip();
            if (clip == null || _type == null || !File.Exists(FfmpegPath))
                return;
            if (_frameInFlight) { _framePending = true; return; }
            _frameInFlight = true;
            int seq = ++_frameSeq;
            string path = clip.Path;
            double pos = Math.Max(0, _previewPos);
            int rotate = clip.Rotate;
            _videoOpt.Normalize();
            int framing = _videoOpt.Framing;
            var spec = VideoDesigns.Spec(_type.Id);
            int tw = 720;
            int th = Math.Max(2, (int)Math.Round(
                720.0 * spec.FootH / Math.Max(1, spec.FootW)));
            if (th % 2 == 1) th++;
            var thread = new Thread(() => {
                string tmp = Path.Combine(Path.GetTempPath(),
                    "bj-frame-" + Guid.NewGuid().ToString("N") + ".jpg");
                Image frame = null;
                try {
                    string rot = rotate == 90 ? "transpose=1,"
                        : rotate == 270 ? "transpose=2,"
                        : rotate == 180 ? "hflip,vflip," : "";
                    // same framing maths as export (preview=export)
                    string fit;
                    if (framing == 1)
                        fit = "split[fb][ff];[fb]scale=" + tw + ":" + th
                            + ":force_original_aspect_ratio=increase,crop="
                            + tw + ":" + th + ",gblur=sigma=16,"
                            + "eq=brightness=-0.12:saturation=0.85[bg];"
                            + "[ff]scale=" + tw + ":" + th
                            + ":force_original_aspect_ratio=decrease[fg];"
                            + "[bg][fg]overlay=(W-w)/2:(H-h)/2";
                    else if (framing == 2)
                        fit = "scale=" + tw + ":" + th
                            + ":force_original_aspect_ratio=decrease,pad="
                            + tw + ":" + th
                            + ":(ow-iw)/2:(oh-ih)/2:color=0x043D1E";
                    else
                        fit = "scale=" + tw + ":" + th
                            + ":force_original_aspect_ratio=increase,crop="
                            + tw + ":" + th + ":((iw-ow)/2)"
                            + (framing == 3 ? ":0"
                               : framing == 4 ? ":(ih-oh)" : "");
                    // M5: -noautorotate — ffmpeg must not auto-rotate
                    // AND apply our transpose (double rotation); the
                    // transpose below is the single rotation, exactly
                    // as in export.
                    string grade = FfmpegVideo.BrightGradeFilter(_videoOpt);
                    if (grade.Length > 0) fit = fit + "," + grade;
                    string args = "-y -noautorotate -ss " + pos.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture)
                        + " -i \"" + path + "\" -frames:v 1 -vf \""
                        + rot + fit + "\" \"" + tmp + "\"";
                    string err;
                    RunFfmpegCapture(args, 15000, out err);
                    if (File.Exists(tmp)) {
                        using (var fs = File.OpenRead(tmp))
                            frame = Image.FromStream(
                                new MemoryStream(ReadAll(fs)));
                    }
                } catch { }
                finally { try { File.Delete(tmp); } catch { } }
                var captured = frame;
                UiInvoke(() => {
                    _frameInFlight = false;
                    bool again = _framePending;
                    _framePending = false;
                    if (captured != null) {
                        if (seq == _frameSeq && _type != null
                            && _type.Module == "video") {
                            var old = _frameImage;
                            _frameImage = captured;
                            if (old != null && old != captured)
                                old.Dispose();
                            RefreshPreview();
                        } else captured.Dispose();
                    }
                    if (again) ExtractFramePreview();
                });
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
            _previewGen++; // drop in-flight preview renders
            _previewPlaying = false;
            _pendingPlay = false;
            _pendingSeek = null;
            _previewClipLoaded = false;
            _previewClipRef = null;
            if (_previewTimer != null) { _previewTimer.Stop(); _previewTimer = null; }
            if (_wmpOk && _wmpOcx != null) {
                try {
                    CallMethod(GetProp(_wmpOcx, "controls"), "stop");
                    SetProp(_wmpOcx, "URL", "");
                } catch { }
            }
            _wmpHost = null; _wmpOcx = null; _wmpOk = false;
            // M22: do NOT reset _frameInFlight while its thread may
            // still run — that allowed two concurrent extractions
            // after navigation. ClearFrameImage() bumps the sequence
            // so the stale frame is dropped; the completion clears
            // the flag and runs any pending request for the new clip.
            _framePending = false;
            _lastFallbackTick = DateTime.MinValue;
            _overlay = null; _previewError = null;
            _previewPanel = null; _previewClipIndex = -1;
            ClearFrameImage();
        }

        // ---------- export ----------
        /* Export runs with: UI navigation/design/org locked, no second
           export, cloned images (never the UI thread's), per-export
           session for cancel/progress (v0.6.0 C-02). */
        /* Re-read every numeric box (trim/speaker/headline/intro/
           outro) with NumText; an invalid box blocks export with a
           Bengali message instead of exporting stale values (M-31). */
        bool ApplyNumericBoxesForExport()
        {
            var bad = new List<string>();
            var clip = SelectedClip();
            if (clip != null) {
                double maxT = clip.Duration > 0 ? clip.Duration : 86400;
                if (!ReadNumberBox(_trimStart, clip.TrimStart, 0, maxT,
                        v => clip.TrimStart = v))
                    bad.Add("trim শুরুর সময়");
                if (!ReadNumberBox(_trimEnd, clip.TrimEnd, 0, maxT,
                        v => clip.TrimEnd = v))
                    bad.Add("trim শেষের সময়");
            }
            var sp = SelectedSpeaker();
            if (sp != null) {
                if (!ReadNumberBox(_speakerStart, sp.Start, 0, 86400,
                        v => sp.Start = v))
                    bad.Add("বক্তার শুরুর সময়");
                if (!ReadNumberBox(_speakerDur, sp.Duration, 1, 60,
                        v => sp.Duration = v))
                    bad.Add("বক্তার নামের সময়কাল");
            }
            if (!ReadNumberBox(_headlineDurBox, _videoOpt.HeadlineDur,
                    2, 30, v => _videoOpt.HeadlineDur = v))
                bad.Add("হেডলাইনের সময়");
            if (!ReadNumberBox(_titleDurBox, _videoOpt.TitleDur,
                    0, 10, v => _videoOpt.TitleDur = v))
                bad.Add("ইনট্রোর সময়");
            if (!ReadNumberBox(_outroDurBox, _videoOpt.OutroDur,
                    0, 10, v => _videoOpt.OutroDur = v))
                bad.Add("আউট্রোর সময়");
            if (bad.Count == 0) {
                RefreshClipList();
                return true;
            }
            MessageBox.Show("এই সময়ের বাক্সগুলোতে ঠিক সংখ্যা নেই: "
                + string.Join(", ", bad.ToArray())
                + "। সংখ্যা ঠিক করে আবার এক্সপোর্ট করুন "
                + "(বাংলা সংখ্যা ও দশমিক কমা চলবে)।",
                "সময়ের সংখ্যা ঠিক নেই", MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return false;
        }
        /* M1: map common FFmpeg failures to a Bengali summary the
           user can act on; the raw tail is kept in the error log and
           shown after the summary, never as the only message. */
        static string BengaliFfmpegError(string tail)
        {
            string t = (tail ?? "").ToLowerInvariant();
            if (t.Contains("no space left") || t.Contains("disk full")
                || t.Contains("not enough space"))
                return "ডিস্কে জায়গা শেষ হয়ে গেছে। কিছু ফাইল মুছে জায়গা "
                    + "খালি করে আবার এক্সপোর্ট করুন।";
            if (t.Contains("permission denied")
                || t.Contains("access is denied")
                || t.Contains("operation not permitted"))
                return "ওই ফোল্ডারে ফাইল লেখার অনুমতি পাওয়া যায়নি। অন্য "
                    + "ফোল্ডারে সেভ করুন, অথবা ফাইলটি অন্য কোনো "
                    + "সফটওয়্যারে খোলা থাকলে বন্ধ করুন।";
            if (t.Contains("unknown encoder")
                || t.Contains("encoder not found")
                || t.Contains("could not find tag for codec")
                || t.Contains("unsupported codec")
                || t.Contains("codec not currently supported"))
                return "ভিডিওর কোডেক/ফরম্যাট এই FFmpeg-এ সমর্থিত নয়। "
                    + "ক্লিপটি অন্য ফরম্যাটে (MP4) রূপান্তর করে আবার "
                    + "যোগ করুন।";
            if (t.Contains("invalid data found")
                || t.Contains("moov atom not found")
                || t.Contains("error opening input")
                || t.Contains("invalid argument"))
                return "একটি ক্লিপের ফাইল নষ্ট বা পড়া যাচ্ছে না। ক্লিপটি "
                    + "বাদ দিয়ে আবার যোগ করুন।";
            if (t.Contains("no such file") || t.Contains("does not exist"))
                return "দরকারি একটি ফাইল পাওয়া যাচ্ছে না (ক্লিপ/ছবি হয়তো "
                    + "সরানো হয়েছে)। ফাইলগুলো যাচাই করে আবার চেষ্টা করুন।";
            return "ভিডিও তৈরি হয়নি। আবার চেষ্টা করুন; বারবার হলে "
                + "নিচের কারিগরি বিবরণসহ জানান।";
        }
        static void DeletePartialOutput(string output)
        {
            try { if (File.Exists(output)) File.Delete(output); }
            catch { }
        }
        void ExportVideo()
        {
            if (ExportGuard.IsRunning) {
                MessageBox.Show("একটি ভিডিও এক্সপোর্ট ইতিমধ্যে চলছে। "
                    + "শেষ হলে বা বাতিল করলে আবার এক্সপোর্ট করা যাবে।");
                return;
            }
            if (BlockedByUpdate()) return;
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
            // M-31: numeric boxes are re-read/validated at export —
            // what the box shows is what export uses, or it blocks.
            if (!ApplyNumericBoxesForExport()) return;
            // M-24: hard validation before the save dialog
            var checkPlan = new VideoExportPlan {
                DesignId = _type.Id, Opt = CloneOptions(_videoOpt),
                Speakers = CloneSpeakers(_speakers)
            };
            foreach (var c in _clips) checkPlan.Clips.Add(c.Clone());
            var planErrors = checkPlan.Validate();
            if (planErrors != null && planErrors.Count > 0) {
                MessageBox.Show("এক্সপোর্ট করা যাবে না:\n• "
                    + string.Join("\n• ", planErrors.ToArray()),
                    "ভিডিও যাচাই", MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }
            // C6: overlapping speaker bars silently hide one name —
            // block export until the times are separated. A name
            // ending after the footage is a confirmable warning.
            double mainDur = MainDurationSec();
            var namedSpeakers = new List<SpeakerEntry>();
            foreach (var sp in _speakers)
                if (sp != null && (sp.Name ?? "").Trim().Length > 0)
                    namedSpeakers.Add(sp);
            SpeakerTiming.SortByTime(namedSpeakers);
            for (int i = 1; i < namedSpeakers.Count; i++) {
                if (namedSpeakers[i].Start < namedSpeakers[i - 1].End - 0.01) {
                    MessageBox.Show("এক্সপোর্ট করা যাবে না: \""
                        + namedSpeakers[i - 1].Name.Trim() + "\" আর \""
                        + namedSpeakers[i].Name.Trim()
                        + "\"-এর নাম একই সময়ে উঠছে — একটি নাম আরেকটির "
                        + "নিচে ঢাকা পড়ে যাবে। শুরুর সময় বদলে নাম দুটি "
                        + "আলাদা সময়ে বসান।",
                        "বক্তার নামের সময়", MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
            }
            string speakerWarning = SpeakerTiming.Validate(
                _speakers, mainDur);
            if (speakerWarning == null && mainDur > 0)
                foreach (var sp in namedSpeakers)
                    if (sp.End > mainDur + 0.05) {
                        speakerWarning = "সতর্কবার্তা: \""
                            + sp.Name.Trim()
                            + "\"-এর নাম ভিডিও শেষ হওয়ার পরেও থাকছে ("
                            + FfmpegVideo.FormatClock(sp.End)
                            + " পর্যন্ত, ভিডিও "
                            + FfmpegVideo.FormatClock(mainDur)
                            + ") — শেষ অংশ কেটে যাবে।";
                        break;
                    }
            if (speakerWarning != null && MessageBox.Show(speakerWarning
                    + "\nতবুও এক্সপোর্ট করবেন?", "বক্তার নামের সময়",
                    MessageBoxButtons.YesNo) != DialogResult.Yes)
                return;
            if (!ConfirmNoPlaceholder()) return;
            using (var dlg = new SaveFileDialog {
                Filter = "MP4 ভিডিও|*.mp4", InitialDirectory = SaveFolder(),
                FileName = _type.Id + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".mp4"
            }) {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string output = dlg.FileName;
                if (OutputOverwritesInput(output)) return; // C-06/M19
                // disk-space warning (rough estimate, intro/outro
                // included — m-16; UNC paths say so instead of
                // silently skipping the check)
                if (output.StartsWith("\\\\")) {
                    if (MessageBox.Show("নেটওয়ার্ক (UNC) পথে সেভ হচ্ছে — "
                            + "ওই জায়গায় ফাঁকা ডিস্ক যাচাই করা যায়নি। "
                            + "তবুও শুরু করবেন?",
                            "নেটওয়ার্ক পথ", MessageBoxButtons.YesNo)
                        != DialogResult.Yes)
                        return;
                } else try {
                    var drive = new DriveInfo(Path.GetPathRoot(output));
                    double totalSec = MainDurationSec();
                    var spec = VideoDesigns.Spec(_type.Id);
                    if (_videoOpt.EffectiveIntro(spec))
                        totalSec += _videoOpt.TitleDur;
                    if (_videoOpt.EffectiveOutro(spec))
                        totalSec += _videoOpt.OutroDur;
                    long estimate = (long)(totalSec * (_videoOpt.Quality == 0 ? 1.0 : _videoOpt.Quality == 1 ? 1.5 : 2.5)
                        * 1024 * 1024);
                    if (drive.AvailableFreeSpace < estimate * 2
                        && MessageBox.Show("ডিস্কে জায়গা কম মনে হচ্ছে (ফাঁকা: "
                            + (drive.AvailableFreeSpace / 1048576) + " MB)। তবুও শুরু করবেন?",
                            "ডিস্কে জায়গা কম", MessageBoxButtons.YesNo) != DialogResult.Yes)
                        return;
                } catch { }
                // snapshot input with cloned images BEFORE taking the
                // export guard: the background thread never touches the
                // UI thread's Image objects, and a snapshot failure can
                // never leave the guard stuck on.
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
                var session = ExportGuard.TryBegin();
                if (session == null) {
                    if (photoClone != null) photoClone.Dispose();
                    if (logoClone != null) logoClone.Dispose();
                    MessageBox.Show("একটি ভিডিও এক্সপোর্ট ইতিমধ্যে চলছে।");
                    return;
                }
                _exportSession = session;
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
                    bool success = false, cancelled = false;
                    string failMessage = null;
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
                        errThread.Join(3000);
                        cancelled = session.Cancelled;
                        if (code == 0 && !cancelled) {
                            // M1: exit code 0 is not proof — probe the
                            // output and compare with the planned
                            // duration (±1s) before claiming success.
                            var probe = ProbeFile(output);
                            if (probe.Duration > 0
                                && Math.Abs(probe.Duration - total) <= 1.0)
                                success = true;
                            else
                                failMessage = "ভিডিও তৈরি হলেও যাচাইয়ে "
                                    + "দৈর্ঘ্য মেলেনি (হওয়ার কথা "
                                    + FfmpegVideo.FormatClock(total)
                                    + ", পাওয়া গেছে "
                                    + FfmpegVideo.FormatClock(
                                        Math.Max(0, probe.Duration))
                                    + ") — ফাইলটি অসম্পূর্ণ হতে পারে, তাই "
                                    + "বাদ দেওয়া হয়েছে। ডিস্কে জায়গা "
                                    + "যাচাই করে আবার এক্সপোর্ট করুন।";
                        } else if (!cancelled) {
                            string tail;
                            lock (errTail)
                                tail = string.Join("\n", errTail.ToArray());
                            ErrorLog.Append(_baseDir, "ExportVideo ffmpeg",
                                new Exception(tail));
                            failMessage = BengaliFfmpegError(tail)
                                + "\n\nকারিগরি বিবরণ:\n" + tail;
                        }
                    } catch (OperationCanceledException) {
                        cancelled = true;
                    } catch (Exception ex) {
                        ErrorLog.Append(_baseDir, "ExportVideo", ex);
                        failMessage = "ভিডিও এক্সপোর্টে ত্রুটি হয়েছে। আবার "
                            + "চেষ্টা করুন; বারবার হলে error-log.txt সহ "
                            + "জানান।\n" + ex.Message;
                    } finally {
                        try { Directory.Delete(layerDir, true); } catch { }
                        if (photoClone != null) photoClone.Dispose();
                        if (logoClone != null) logoClone.Dispose();
                    }
                    // C1: the export guard is released INSIDE the UI
                    // completion, after FinishExportUi — never in the
                    // worker before the queued callback runs (that let
                    // the form close / a second export start in the
                    // gap, and the partial file was never deleted).
                    // Exactly-once via Interlocked; if the completion
                    // cannot even be queued (form disposed), the worker
                    // deletes the partial file and ends the guard here.
                    int guardEnded = 0;
                    Action endGuard = () => {
                        if (Interlocked.Exchange(ref guardEnded, 1) == 0)
                            ExportGuard.End(session);
                    };
                    bool queued = TryUiInvoke(() => {
                        try {
                            FinishExportUi(session, exportBtn, cancelBtn);
                            if (success) {
                                progress.Value = 100;
                                etaLabel.Text = "সম্পন্ন হয়েছে।";
                                _lastExportPath = output;
                                if (openFolderBtn != null)
                                    openFolderBtn.Enabled = true;
                                MessageBox.Show("ভিডিও তৈরি হয়েছে:\n" + output);
                            } else {
                                progress.Value = 0;
                                etaLabel.Text = cancelled
                                    ? "বাতিল করা হয়েছে।"
                                    : "এক্সপোর্ট হয়নি, আবার চেষ্টা করুন।";
                                DeletePartialOutput(output);
                                if (!cancelled && failMessage != null)
                                    MessageBox.Show(failMessage);
                            }
                        } finally { endGuard(); }
                    });
                    if (!queued) {
                        if (!success) DeletePartialOutput(output);
                        endGuard();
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
                Fill = o.Fill, Framing = o.Framing, Volume = o.Volume, Loudnorm = o.Loudnorm,
                Fade = o.Fade, Animation = o.Animation, LogoOn = o.LogoOn,
                LogoPos = o.LogoPos, LogoSize = o.LogoSize, Quality = o.Quality,
                TitleDur = o.TitleDur, OutroDur = o.OutroDur,
                LowerStart = o.LowerStart, LowerDur = o.LowerDur,
                TickerOn = o.TickerOn, LogoShine = o.LogoShine,
                PersistentStrap = o.PersistentStrap,
                BrightGrade = o.BrightGrade, BrightLevel = o.BrightLevel,
                BrightMigrated = o.BrightMigrated,
                LogoLeftMigrated = o.LogoLeftMigrated,
                PanelStayMigrated = o.PanelStayMigrated,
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

    /* M-04: click-through layered window painting the transparent
       design-layer composite (panel/chip/speaker/logo) above the WMP
       ActiveX footage while it plays. UpdateLayeredWindow composites
       per-pixel alpha over sibling windows, which plain WinForms
       transparency cannot do over ActiveX. Best-effort: any failure
       leaves the paused composite preview as before. */
    public class DesignOverlayControl : Control
    {
        Bitmap _bitmap; // design-size transparent composite

        public DesignOverlayControl()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.SupportsTransparentBackColor
                | ControlStyles.DoubleBuffer, true);
            BackColor = Color.Transparent;
            TabStop = false;
        }
        protected override CreateParams CreateParams
        {
            get {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x00080000; // WS_EX_LAYERED
                cp.ExStyle |= 0x00000020; // WS_EX_TRANSPARENT (click-through)
                return cp;
            }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0084) { // WM_NCHITTEST -> HTTRANSPARENT
                m.Result = (IntPtr)(-1);
                return;
            }
            base.WndProc(ref m);
        }
        public void SetBitmap(Bitmap bmp)
        {
            var old = _bitmap;
            _bitmap = bmp;
            ApplyLayered();
            Invalidate();
            if (old != null && old != bmp) old.Dispose();
        }
        protected override void OnResize(EventArgs e)
        { base.OnResize(e); ApplyLayered(); }
        protected override void OnLocationChanged(EventArgs e)
        { base.OnLocationChanged(e); ApplyLayered(); }
        protected override void OnVisibleChanged(EventArgs e)
        { base.OnVisibleChanged(e); if (Visible) ApplyLayered(); }
        Rectangle Letterbox()
        {
            if (_bitmap == null || Width <= 0 || Height <= 0)
                return ClientRectangle;
            double scale = Math.Min((double)Width / _bitmap.Width,
                (double)Height / _bitmap.Height);
            int w = (int)(_bitmap.Width * scale);
            int h = (int)(_bitmap.Height * scale);
            return new Rectangle((Width - w) / 2, (Height - h) / 2, w, h);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            // fallback if layered update is unavailable
            if (_bitmap != null)
                e.Graphics.DrawImage(_bitmap, Letterbox());
        }
        void ApplyLayered()
        {
            if (!IsHandleCreated || _bitmap == null
                || Width <= 0 || Height <= 0 || !Visible) return;
            Bitmap scaled = null;
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero, oldBitmap = IntPtr.Zero;
            try {
                scaled = new Bitmap(Width, Height,
                    System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(scaled)) {
                    g.Clear(Color.Transparent);
                    g.InterpolationMode = System.Drawing.Drawing2D
                        .InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_bitmap, Letterbox());
                }
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                hBitmap = scaled.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);
                var size = new NativeSize(Width, Height);
                var src = new NativePoint(0, 0);
                Point screen = PointToScreen(Point.Empty);
                var dst = new NativePoint(screen.X, screen.Y);
                var blend = new BlendFunction {
                    BlendOp = 0, BlendFlags = 0,
                    SourceConstantAlpha = 255, AlphaFormat = 1 };
                UpdateLayeredWindow(Handle, screenDc, ref dst, ref size,
                    memDc, ref src, 0, ref blend, 2); // ULW_ALPHA
            } catch { /* best-effort overlay */ }
            finally {
                if (oldBitmap != IntPtr.Zero)
                    SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
                if (scaled != null) scaled.Dispose();
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && _bitmap != null) {
                _bitmap.Dispose();
                _bitmap = null;
            }
            base.Dispose(disposing);
        }
        [System.Runtime.InteropServices.StructLayout(
            System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct NativePoint { public int X, Y;
            public NativePoint(int x, int y) { X = x; Y = y; } }
        [System.Runtime.InteropServices.StructLayout(
            System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct NativeSize { public int Cx, Cy;
            public NativeSize(int cx, int cy) { Cx = cx; Cy = cy; } }
        [System.Runtime.InteropServices.StructLayout(
            System.Runtime.InteropServices.LayoutKind.Sequential,
            Pack = 1)]
        struct BlendFunction {
            public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr dc);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [System.Runtime.InteropServices.DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr obj);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDc,
            ref NativePoint dst, ref NativeSize size, IntPtr srcDc,
            ref NativePoint src, int colorKey, ref BlendFunction blend,
            int flags);
    }

}
