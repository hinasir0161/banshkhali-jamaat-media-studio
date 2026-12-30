using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BanshkhaliJamaatStudio
{
    /* Core logic: organisations, settings, title (পদবি) store, projects,
       recent list, update mechanism, FFmpeg argument building.
       Free of WinForms/Drawing so it can be tested headlessly. */

    public static class AppInfo
    {
        /* Single source of truth (m-24): the csproj <Version> becomes
           the assembly version; AppInfo reads it back, so the two can
           never drift. */
        public static readonly string Version = ReadVersion();
        static string ReadVersion()
        {
            try {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                if (v != null) {
                    string s = v.ToString();
                    if (v.Revision == 0 && s.EndsWith(".0"))
                        s = s.Substring(0, s.Length - 2);
                    if (s.Length > 0 && s != "0.0.0" && s != "1.0.0")
                        return s;
                }
            } catch { }
            return "0.9.4";
        }
        public const string ExeName = "Banshkhali Jamaat Media Studio.exe";
        /* Update hosting placeholder: repo hinasir0161/banshkhali-jamaat-media-studio
           is NOT created yet. Once the user creates it (public) and uploads
           update.json + release ZIP, one-click update goes live. Can be
           overridden per-PC with UpdateManifestUrl in settings.ini. */
        public const string DefaultManifestUrl =
            "https://raw.githubusercontent.com/hinasir0161/banshkhali-jamaat-media-studio/main/update.json";
    }

    public static class Orgs
    {
        public static readonly string[] Names = {
            "বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী পৌরসভা",
            "বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী",
            "যুব বিভাগ, বাঁশখালী পৌরসভা"
        };
        // Short branch line used under the main name on some designs.
        public static readonly string[] Branch = {
            "বাঁশখালী পৌরসভা", "বাঁশখালী", "বাঁশখালী পৌরসভা"
        };
        public static readonly string[] MainLine = {
            "বাংলাদেশ জামায়াতে ইসলামী", "বাংলাদেশ জামায়াতে ইসলামী", "যুব বিভাগ"
        };
        // Default পদবি lists (titles only, full lists collected online
        // 2026-12-30; names/photos are never prefilled — user enters them).
        // Common options sit before the final সদস্য, which is always last.
        public static List<string> DefaultTitles(int org)
        {
            var common = new List<string> {
                "সংসদ সদস্য, চট্টগ্রাম-১৬ (বাঁশখালী)", "প্রধান অতিথি",
                "বিশেষ অতিথি", "সভাপতি", "সঞ্চালক" };
            List<string> own;
            if (org == 0) own = new List<string> {
                "আমীর", "নায়েবে আমীর", "সেক্রেটারি", "যুগ্ম সেক্রেটারি",
                "সহকারী সেক্রেটারি", "সাংগঠনিক সম্পাদক", "অফিস সম্পাদক",
                "বায়তুলমাল সম্পাদক", "প্রচার সম্পাদক",
                "সাহিত্য ও সাংস্কৃতিক সম্পাদক", "ওলামা সম্পাদক",
                "শিক্ষা ও গবেষণা সম্পাদক", "শ্রম সম্পাদক", "যুব সম্পাদক",
                "যুব ও ক্রীড়া সম্পাদক", "মসজিদ মিশন ও মানবসম্পদ সম্পাদক",
                "শিল্প ও বাণিজ্য সম্পাদক", "কর্মপরিষদ সদস্য" };
            else if (org == 1) own = new List<string> {
                "আমীর", "নায়েবে আমীর", "সেক্রেটারি", "সহকারী সেক্রেটারি",
                "সাংগঠনিক সম্পাদক", "অফিস সম্পাদক", "বায়তুলমাল সম্পাদক",
                "প্রচার সম্পাদক", "সাহিত্য ও সাংস্কৃতিক সম্পাদক",
                "ওলামা সম্পাদক", "শিক্ষা ও গবেষণা সম্পাদক", "শ্রম সম্পাদক",
                "যুব সম্পাদক", "যুব ও ক্রীড়া সম্পাদক",
                "মসজিদ মিশন ও মানবসম্পদ সম্পাদক",
                "শিল্প ও বাণিজ্য সম্পাদক", "কর্মপরিষদ সদস্য" };
            else own = new List<string> {
                "সভাপতি", "সহ-সভাপতি", "সেক্রেটারি", "সহকারী সেক্রেটারি",
                "সাংগঠনিক সম্পাদক", "সহ-সাংগঠনিক সম্পাদক",
                "তারবিয়াত সম্পাদক", "সহ-তারবিয়াত সম্পাদক",
                "প্রশিক্ষণ সম্পাদক", "অফিস সম্পাদক",
                "দপ্তর ও এইচআরডি সম্পাদক", "অর্থ সম্পাদক",
                "বায়তুলমাল সম্পাদক", "প্রচার সম্পাদক",
                "প্রচার ও প্রকাশনা সম্পাদক", "প্রচার ও মিডিয়া সম্পাদক",
                "তথ্য ও প্রযুক্তি সম্পাদক", "সমাজকল্যাণ সম্পাদক",
                "সমাজসেবা সম্পাদক", "সাংস্কৃতিক সম্পাদক",
                "সাহিত্য ও পাঠাগার সম্পাদক", "ক্রীড়া সম্পাদক",
                "সহ-ক্রীড়া সম্পাদক", "শিক্ষা সম্পাদক",
                "ছাত্রকল্যাণ সম্পাদক", "আইন ও মানবাধিকার সম্পাদক",
                "স্বাস্থ্য সম্পাদক", "কৃষি সম্পাদক", "প্রবাস বিষয়ক সম্পাদক",
                "শ্রম বিষয়ক সম্পাদক", "যুব বিষয়ক সম্পাদক",
                "যুব উন্নয়ন ও প্রশিক্ষণ সম্পাদক", "কর্মসংস্থান সম্পাদক",
                "মানবসম্পদ সম্পাদক", "কার্যকরী সদস্য" };
            foreach (var c in common) if (!own.Contains(c)) own.Add(c);
            own.Add("সদস্য"); // always the very last option
            return own;
        }
    }

    // ---------- atomic file save (v0.6.0 safety) ----------
    /* Write via a temp file in the same folder, keep the previous good
       copy as <path>.bak, then replace. A power cut / crash mid-save can
       never truncate the only copy. */
    public static class AtomicFile
    {
        public static void WriteAllText(string path, string text)
        { WriteAllBytes(path, Encoding.UTF8.GetBytes(text ?? "")); }
        public static void WriteAllBytes(string path, byte[] bytes)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            try {
                using (var fs = new FileStream(tmp, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None)) {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                ReplaceWithBackup(tmp, path);
            } finally {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
        /* Move tmp over path, first copying the current path to path.bak. */
        public static void ReplaceWithBackup(string tmp, string path)
        {
            if (File.Exists(path)) {
                string bakTmp = path + ".bak.tmp-" + Guid.NewGuid().ToString("N");
                try {
                    File.Copy(path, bakTmp, true);
                    string bak = path + ".bak";
                    if (File.Exists(bak)) File.Replace(bakTmp, bak, null);
                    else File.Move(bakTmp, bak);
                } finally {
                    try { if (File.Exists(bakTmp)) File.Delete(bakTmp); } catch { }
                }
                File.Replace(tmp, path, null);
            } else File.Move(tmp, path);
        }
        /* Copy src over dest atomically (no .bak of dest). */
        public static void CopyOver(string src, string dest)
        {
            string dir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = dest + ".tmp-" + Guid.NewGuid().ToString("N");
            try {
                File.Copy(src, tmp, true);
                if (File.Exists(dest)) File.Replace(tmp, dest, null);
                else File.Move(tmp, dest);
            } finally {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }

    /* Append-only error log next to the exe (v0.6.0). Never throws. */
    public static class ErrorLog
    {
        public static string LogPath(string baseDir)
        { return Path.Combine(baseDir ?? "", "error-log.txt"); }
        public static void Append(string baseDir, string context, Exception ex)
        {
            try {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
                    + " [" + (context ?? "") + "] "
                    + (ex == null ? "" : ex.ToString()) + "\r\n";
                File.AppendAllText(LogPath(baseDir), line, Encoding.UTF8);
            } catch { }
        }
    }

    /* Output must never overwrite an input file (v0.6.0 C-06). */
    public static class PathGuard
    {
        public static string Normalize(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Trim().Length == 0) return "";
            try {
                string p = path.Trim();
                // Phase 5: Windows strips trailing dots/spaces and
                // treats "file:stream" as ADS — normalize both away
                // so the overwrite guard cannot be bypassed.
                int ads = p.LastIndexOf(':');
                if (ads > 1) p = p.Substring(0, ads);
                string full = Path.GetFullPath(p);
                return full.TrimEnd(Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar, '.', ' ');
            } catch { return path.Trim(); }
        }
        public static bool SamePath(string a, string b)
        {
            string na = Normalize(a), nb = Normalize(b);
            return na.Length > 0 && nb.Length > 0
                && string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }
        /* Returns the input path the output would overwrite, or null. */
        public static string OutputConflict(string output,
            IEnumerable<string> inputs)
        {
            if (inputs == null) return null;
            foreach (string input in inputs)
                if (SamePath(output, input)) return input;
            return null;
        }
    }

    /* One running export at a time; cancel targets that export only
       (v0.6.0 C-02). Pure state — UI locks navigation while running. */
    public class ExportSession
    {
        readonly object _sync = new object();
        bool _cancelled;
        Action _kill;
        public bool Cancelled { get { lock (_sync) return _cancelled; } }
        /* Register the ffmpeg kill action. If cancel was already
           requested (during layer rendering), kill immediately. */
        public void AttachKill(Action kill)
        {
            bool killNow;
            lock (_sync) { _kill = kill; killNow = _cancelled; }
            if (killNow && kill != null) try { kill(); } catch { }
        }
        public void RequestCancel()
        {
            Action kill;
            lock (_sync) { _cancelled = true; kill = _kill; }
            if (kill != null) try { kill(); } catch { }
        }
    }
    public static class ExportGuard
    {
        static readonly object Sync = new object();
        static ExportSession _current;
        public static bool IsRunning
        { get { lock (Sync) return _current != null; } }
        public static ExportSession Current
        { get { lock (Sync) return _current; } }
        /* Null when another export is already running. */
        public static ExportSession TryBegin()
        {
            lock (Sync) {
                if (_current != null) return null;
                _current = new ExportSession();
                return _current;
            }
        }
        public static void End(ExportSession session)
        {
            lock (Sync) { if (_current == session) _current = null; }
        }
    }

    /* One update (check/download/swap) at a time (audit C2). This is
       the shared lock every screen must consult: navigation, maker
       build, export start and form close are all blocked while
       IsRunning, so files can never be swapped under a running
       export or a closing form. Settings owns TryBegin/End. */
    public static class UpdateGuard
    {
        static readonly object Sync = new object();
        static bool _running;
        public static bool IsRunning
        { get { lock (Sync) return _running; } }
        /* False when an update is already running. */
        public static bool TryBegin()
        {
            lock (Sync) {
                if (_running) return false;
                _running = true;
                return true;
            }
        }
        public static void End()
        { lock (Sync) { _running = false; } }
    }

    // ---------- settings.ini ----------
    public static class IniFile
    {
        public static Dictionary<string, string> Load(string path)
        {
            /* Audit M26: an existing settings.ini is authoritative
               even when empty — the user may have cleared it on
               purpose, so never resurrect .bak over it. The backup
               is restored only when the file is missing entirely or
               plainly corrupt (NUL bytes / unreadable). */
            bool exists = File.Exists(path);
            if (exists && !LooksCorrupt(path)) return LoadOne(path);
            if (File.Exists(path + ".bak")) {
                var bak = LoadOne(path + ".bak");
                if (bak.Count > 0) {
                    try { AtomicFile.CopyOver(path + ".bak", path); } catch { }
                    JsonStore.NoteRecovery(
                        "Settings ফাইলটি নষ্ট হয়ে গিয়েছিল — আগের ভালো কপি (backup) থেকে ফিরিয়ে আনা হয়েছে।");
                    return bak;
                }
            }
            return exists ? LoadOne(path)
                : new Dictionary<string, string>();
        }
        static bool LooksCorrupt(string path)
        {
            try {
                byte[] bytes = File.ReadAllBytes(path);
                foreach (byte b in bytes) if (b == 0) return true;
                // non-empty but no valid key=value line at all = corrupt;
                // a truly empty file is a deliberate clear (M26)
                string text = Encoding.UTF8.GetString(bytes).Trim();
                if (text.Length == 0) return false;
                foreach (string line in text.Split('\n'))
                    if (line.IndexOf('=') > 0) return false;
                return true;
            } catch { return true; }
        }
        static Dictionary<string, string> LoadOne(string path)
        {
            var d = new Dictionary<string, string>();
            try {
                if (File.Exists(path))
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8)) {
                        int eq = line.IndexOf('=');
                        if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
            } catch { }
            return d;
        }
        public static void Save(string path, Dictionary<string, string> d)
        {
            var lines = new List<string>();
            foreach (var kv in d) lines.Add(kv.Key + "=" + (kv.Value ?? ""));
            AtomicFile.WriteAllText(path,
                string.Join("\r\n", lines.ToArray()) + "\r\n");
        }
        public static string Get(Dictionary<string, string> d, string key, string fallback)
        { string v; return d != null && d.TryGetValue(key, out v) && v != null && v.Length > 0 ? v : fallback; }
    }

    [DataContract]
    public class TitleEntry
    {
        [DataMember] public string Title = "";
        [DataMember] public string Name = "";      // blank by default, user-entered
        [DataMember] public string PhotoPath = ""; // blank by default, user-picked
    }

    [DataContract]
    public class TitleStoreData
    {
        [DataMember] public List<TitleEntry> Org0 = new List<TitleEntry>();
        [DataMember] public List<TitleEntry> Org1 = new List<TitleEntry>();
        [DataMember] public List<TitleEntry> Org2 = new List<TitleEntry>();
        /* v0.9.0 (M-12): once seeded, deleted default titles stay
           deleted (tombstones) and the user's order is preserved —
           defaults are never resurrected/reordered on startup. */
        [DataMember] public int SeededVersion = 0;
        [DataMember] public List<string> Deleted0 = new List<string>();
        [DataMember] public List<string> Deleted1 = new List<string>();
        [DataMember] public List<string> Deleted2 = new List<string>();
        public List<string> DeletedForOrg(int org)
        {
            Normalize();
            return org == 0 ? Deleted0 : org == 1 ? Deleted1 : Deleted2;
        }
        public List<TitleEntry> ForOrg(int org)
        {
            Normalize();
            return org == 0 ? Org0 : org == 1 ? Org1 : Org2;
        }
        /* DataContract deserialization skips field initializers, so any
           missing member arrives null — coalesce everything (C-04). */
        public void Normalize()
        {
            if (Org0 == null) Org0 = new List<TitleEntry>();
            if (Org1 == null) Org1 = new List<TitleEntry>();
            if (Org2 == null) Org2 = new List<TitleEntry>();
            if (Deleted0 == null) Deleted0 = new List<string>();
            if (Deleted1 == null) Deleted1 = new List<string>();
            if (Deleted2 == null) Deleted2 = new List<string>();
            Deleted0.RemoveAll(t => string.IsNullOrEmpty(t));
            Deleted1.RemoveAll(t => string.IsNullOrEmpty(t));
            Deleted2.RemoveAll(t => string.IsNullOrEmpty(t));
            foreach (var list in new[] { Org0, Org1, Org2 }) {
                list.RemoveAll(e => e == null);
                foreach (var e in list) {
                    e.Title = e.Title ?? ""; e.Name = e.Name ?? "";
                    e.PhotoPath = e.PhotoPath ?? "";
                }
            }
        }
    }

    public static class JsonStore
    {
        /* Bengali notice when a corrupt file was restored from .bak (or
           preserved as .corrupt). UI shows and clears it. */
        public static string LastRecoveryMessage;
        public static void NoteRecovery(string message)
        {
            if (string.IsNullOrEmpty(LastRecoveryMessage))
                LastRecoveryMessage = message;
        }
        public static string TakeRecoveryMessage()
        {
            string m = LastRecoveryMessage;
            LastRecoveryMessage = null;
            return m;
        }

        public static void Save<T>(string path, T obj)
        {
            var ser = new DataContractJsonSerializer(typeof(T));
            byte[] bytes;
            using (var ms = new MemoryStream()) {
                ser.WriteObject(ms, obj);
                bytes = ms.ToArray();
            }
            // verify the bytes parse before they replace the good copy
            using (var ms = new MemoryStream(bytes))
                if (ser.ReadObject(ms) == null)
                    throw new InvalidDataException("সেভ করা তথ্য যাচাই হয়নি।");
            AtomicFile.WriteAllBytes(path, bytes);
        }

        static T TryLoad<T>(string path) where T : class
        {
            var ser = new DataContractJsonSerializer(typeof(T));
            using (var fs = File.OpenRead(path)) return (T)ser.ReadObject(fs);
        }

        /* Tolerant load: corrupt main file -> restore last-good .bak and
           note a Bengali message; no backup -> preserve the corrupt file
           as .corrupt (never silently wipe names/photos) and return
           null. Missing file -> null, no message. */
        public static T Load<T>(string path) where T : class, new()
        {
            if (!File.Exists(path)) return null;
            try {
                var obj = TryLoad<T>(path);
                if (obj != null) return obj;
                throw new InvalidDataException("খালি ফাইল");
            } catch {
                string bak = path + ".bak";
                if (File.Exists(bak)) {
                    try {
                        var obj = TryLoad<T>(bak);
                        if (obj != null) {
                            try { AtomicFile.CopyOver(bak, path); } catch { }
                            NoteRecovery("একটি তথ্য ফাইল (" + Path.GetFileName(path)
                                + ") নষ্ট হয়ে গিয়েছিল — আগের ভালো কপি (backup) থেকে"
                                + " ফিরিয়ে আনা হয়েছে। আপনার নাম/ছবি ঠিক আছে।");
                            return obj;
                        }
                    } catch { }
                }
                try {
                    string keep = path + ".corrupt-"
                        + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    if (!File.Exists(keep)) File.Copy(path, keep);
                } catch { }
                NoteRecovery("একটি তথ্য ফাইল (" + Path.GetFileName(path)
                    + ") পড়া যায়নি। ফাইলটি মুছে ফেলা হয়নি — সফটওয়্যারের"
                    + " ফোল্ডারে .corrupt নামে রেখে দেওয়া হয়েছে।");
                return null;
            }
        }
    }

    /* Settings title-list editing bound to the organisation the list
       was built for — switching org in the nav can never write into
       another org's list (v0.6.0 C-03). */
    public class TitleListEditor
    {
        readonly TitleStoreData _store;
        public readonly int Org;
        public TitleListEditor(TitleStoreData store, int org)
        { _store = store; Org = Math.Max(0, Math.Min(2, org)); }
        public List<TitleEntry> Entries { get { return _store.ForOrg(Org); } }
        /* Update the selected entry IN PLACE (rename keeps its place
           — M-12); forceAdd appends a new entry just before the
           final সদস্য. Audit C4 data-integrity rules:
           - a blank title is rejected (InvalidDataException, Bengali);
           - adding a title that already exists changes NOTHING —
             the saved name/photo are never erased or inherited
             (returns false, entry untouched);
           - renaming onto an existing title honours the name/photo
             boxes exactly (blank stays blank, never inherits the
             other entry's person), and the duplicate is removed
             only after the boxes have been applied to the selected
             entry.
           Returns true only if a new entry was added. */
        public bool Save(int selectedIndex, string title, string name,
            string photoPath, bool forceAdd = false)
        {
            title = (title ?? "").Trim();
            if (title.Length == 0)
                throw new InvalidDataException(
                    "পদবি লিখুন — খালি পদবি সেভ করা যাবে না।");
            var list = Entries;
            if (!forceAdd && selectedIndex >= 0
                    && selectedIndex < list.Count) {
                TitleEntry entry = list[selectedIndex];
                // honour the boxes exactly, first
                entry.Title = title;
                entry.Name = (name ?? "").Trim();
                entry.PhotoPath = photoPath ?? "";
                // then drop any other entry with the same title
                for (int i = list.Count - 1; i >= 0; i--)
                    if (!object.ReferenceEquals(list[i], entry)
                            && list[i].Title == title)
                        list.RemoveAt(i);
                _store.DeletedForOrg(Org).RemoveAll(t => t == title);
                return false;
            }
            // adding: an existing title is left completely untouched
            if (TitleApply.FindExact(list, title) != null) return false;
            var added = new TitleEntry {
                Title = title,
                Name = (name ?? "").Trim(),
                PhotoPath = photoPath ?? ""
            };
            int at = list.Count;
            if (at > 0 && list[at - 1].Title == "সদস্য") at--;
            list.Insert(at, added);
            // a (re-)added default title is no longer deleted
            _store.DeletedForOrg(Org).RemoveAll(t => t == title);
            return true;
        }
        public bool DeleteAt(int index)
        {
            var list = Entries;
            if (index < 0 || index >= list.Count) return false;
            string title = list[index].Title;
            list.RemoveAt(index);
            // tombstone: a deleted default never resurrects (M-12)
            if (Orgs.DefaultTitles(Org).Contains(title)) {
                var deleted = _store.DeletedForOrg(Org);
                if (!deleted.Contains(title)) deleted.Add(title);
            }
            return true;
        }
    }

    /* Selecting a পদবি always sets name/photo from the entry — blank
       clears immediately, so the previous person's name/photo can
       never stay under a new title (v0.6.0 C-08). */
    public static class TitleApply
    {
        public static TitleEntry FindExact(List<TitleEntry> entries, string title)
        {
            if (entries == null || title == null) return null;
            string t = title.Trim();
            if (t.Length == 0) return null;
            foreach (var e in entries)
                if (e != null && e.Title == t) return e;
            return null;
        }
        /* Name/photo to show for this entry ("" = clear). */
        public static void Resolve(TitleEntry entry, out string name,
            out string photoPath)
        {
            name = entry == null ? "" : (entry.Name ?? "");
            photoPath = entry == null ? "" : (entry.PhotoPath ?? "");
        }
    }

    public static class TitleStore
    {
        public const int CurrentSeedVersion = 1;
        /* First load (or old v0.1.x file): merge with the current
           default lists — missing seeded titles added in default
           order, user names/photos/titles preserved, duplicates
           removed, user titles before the final সদস্য. After that
           (SeededVersion >= 1) the stored list is authoritative:
           deleted defaults stay deleted and user order is kept
           (M-12); only duplicates are dropped and সদস্য, if present,
           is moved last. */
        public static TitleStoreData LoadOrSeed(string path)
        {
            var data = JsonStore.Load<TitleStoreData>(path);
            bool fresh = data == null;
            if (fresh) data = new TitleStoreData();
            data.Normalize();
            bool changed = fresh;
            if (data.SeededVersion < CurrentSeedVersion) {
                for (int org = 0; org < 3; org++) {
                    var merged = MergeOrg(data.ForOrg(org),
                        Orgs.DefaultTitles(org), data.DeletedForOrg(org));
                    if (!SameList(data.ForOrg(org), merged)) changed = true;
                    if (org == 0) data.Org0 = merged;
                    else if (org == 1) data.Org1 = merged;
                    else data.Org2 = merged;
                }
                data.SeededVersion = CurrentSeedVersion;
                changed = true;
            } else {
                for (int org = 0; org < 3; org++) {
                    var list = data.ForOrg(org);
                    var seen = new HashSet<string>();
                    int before = list.Count;
                    list.RemoveAll(e => e == null
                        || string.IsNullOrEmpty(e.Title)
                        || !seen.Add(e.Title));
                    if (list.Count != before) changed = true;
                    int mi = list.FindIndex(e => e.Title == "সদস্য");
                    if (mi >= 0 && mi != list.Count - 1) {
                        var member = list[mi];
                        list.RemoveAt(mi); list.Add(member);
                        changed = true;
                    }
                }
            }
            if (changed) JsonStore.Save(path, data);
            return data;
        }

        static List<TitleEntry> MergeOrg(List<TitleEntry> existing,
            List<string> defaults, List<string> deleted)
        {
            var byTitle = new Dictionary<string, TitleEntry>();
            var extras = new List<TitleEntry>();
            foreach (var e in existing ?? new List<TitleEntry>()) {
                if (e == null || string.IsNullOrEmpty(e.Title)) continue;
                TitleEntry kept;
                if (byTitle.TryGetValue(e.Title, out kept)) {
                    if (string.IsNullOrEmpty(kept.Name)) kept.Name = e.Name ?? "";
                    if (string.IsNullOrEmpty(kept.PhotoPath)) kept.PhotoPath = e.PhotoPath ?? "";
                    continue;
                }
                e.Name = e.Name ?? ""; e.PhotoPath = e.PhotoPath ?? "";
                byTitle[e.Title] = e;
                if (!defaults.Contains(e.Title)) extras.Add(e);
            }
            var result = new List<TitleEntry>();
            foreach (string t in defaults) {
                if (t == "সদস্য") continue;
                if (deleted != null && deleted.Contains(t)
                    && !byTitle.ContainsKey(t)) continue;
                TitleEntry e;
                result.Add(byTitle.TryGetValue(t, out e) ? e : new TitleEntry { Title = t });
            }
            result.AddRange(extras);
            TitleEntry member;
            if (byTitle.TryGetValue("সদস্য", out member))
                result.Add(member);
            else if (deleted == null || !deleted.Contains("সদস্য"))
                result.Add(new TitleEntry { Title = "সদস্য" });
            return result;
        }

        static bool SameList(List<TitleEntry> a, List<TitleEntry> b)
        {
            if (a == null || b == null) return a == b;
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].Title != b[i].Title || (a[i].Name ?? "") != (b[i].Name ?? "")
                    || (a[i].PhotoPath ?? "") != (b[i].PhotoPath ?? "")) return false;
            return true;
        }
    }


    // ---------- design catalog (v0.2.0 square-first) ----------
    public class FieldDef
    {
        public string Key, Label, Default, Hint = "";
        public bool Multiline, IsTitle, IsDate;
        public int MaxLen; // 0 = no hard cap (renderer still auto-fits)
        public FieldDef(string k, string l, string def = "", bool multi = false, bool title = false)
        { Key = k; Label = l; Default = def; Multiline = multi; IsTitle = title; }
    }

    /* Bengali date formatting for the calendar date picker (v0.3.0).
       Stored in project fields as ISO yyyy-MM-dd; displayed Bengali. */
    public static class BengaliDate
    {
        static readonly string[] Months = { "জানুয়ারি", "ফেব্রুয়ারি", "মার্চ", "এপ্রিল",
            "মে", "জুন", "জুলাই", "আগস্ট", "সেপ্টেম্বর", "অক্টোবর", "নভেম্বর", "ডিসেম্বর" };
        static readonly string[] Weekdays = { "রবিবার", "সোমবার", "মঙ্গলবার", "বুধবার",
            "বৃহস্পতিবার", "শুক্রবার", "শনিবার" }; // index = (int)DayOfWeek
        public static string Digits(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (char c in s)
                sb.Append(c >= '0' && c <= '9' ? (char)('\u09E6' + (c - '0')) : c);
            return sb.ToString();
        }
        public static string Format(DateTime dt)
        {
            return Weekdays[(int)dt.DayOfWeek] + ", " + Digits(dt.Day.ToString()) + " "
                + Months[dt.Month - 1] + " " + Digits(dt.Year.ToString());
        }
        public static string ToIso(DateTime dt)
        { return dt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture); }
        public static bool TryParseIso(string s, out DateTime dt)
        {
            return DateTime.TryParseExact((s ?? "").Trim(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out dt);
        }
        /* Field value -> display text. ISO becomes Bengali; free text
           (old projects) passes through unchanged; empty stays empty. */
        public static string Display(string fieldValue)
        {
            if (string.IsNullOrEmpty(fieldValue) || fieldValue.Trim().Length == 0) return "";
            DateTime dt;
            return TryParseIso(fieldValue, out dt) ? Format(dt) : fieldValue.Trim();
        }
    }

    /* Pure auto-fit helpers (testable headlessly; Render.cs supplies
       real GDI+ measurement). */
    public static class TextFit
    {
        /* Largest size in [minSize..startSize] (step 2) whose wrapped line
           count fits maxLines; minSize if none fits. */
        public static float ChooseSize(Func<float, int> lineCountAtSize,
            float startSize, float minSize, int maxLines)
        {
            for (float size = startSize; size > minSize; size -= 2)
                if (lineCountAtSize(size) <= maxLines) return size;
            return minSize;
        }
        /* Trim text with … until measure(text) <= maxWidth. Cuts on
           grapheme (text-element) boundaries so Bengali conjuncts,
           combining marks and surrogate pairs are never split (M-20). */
        public static string Ellipsize(string text, Func<string, float> measure, float maxWidth)
        {
            if (text == null) return "";
            if (maxWidth <= 0) return "…";
            if (measure("…") > maxWidth) return "…";
            if (measure(text) <= maxWidth) return text;
            var elements = TextUtil.Elements(text.TrimEnd());
            // Phase 5 (M14): binary search longest fitting prefix
            // instead of re-measuring after every grapheme removal.
            int lo = 0, hi = elements.Count;
            while (lo < hi) {
                int mid = (lo + hi + 1) / 2;
                string cand = string.Join("",
                    elements.GetRange(0, mid).ToArray()).TrimEnd() + "…";
                if (measure(cand) <= maxWidth) lo = mid; else hi = mid - 1;
            }
            if (lo == 0) return "…";
            return string.Join("",
                elements.GetRange(0, lo).ToArray()).TrimEnd() + "…";
        }
    }

    /* Grapheme-aware text helpers (m-03 counter, M-20 ellipsize,
       m-10 placeholder warning, m-11 committee rows). */
    public static class TextUtil
    {
        public static List<string> Elements(string text)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            var en = System.Globalization.StringInfo
                .GetTextElementEnumerator(text);
            while (en.MoveNext()) list.Add(en.GetTextElement());
            return list;
        }
        public static int GraphemeCount(string text)
        {
            if (string.IsNullOrEmpty(text)) return 0;
            return new System.Globalization.StringInfo(text)
                .LengthInTextElements;
        }
        /* Sample/demo wording that must never be published by accident. */
        public static bool IsPlaceholder(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            return text.Contains("এখানে বসবে")
                || text.Contains("(নমুনা")
                || text.Contains("নমুনা লেখা");
        }
        /* Committee row "নাম — পদবি": split on the em-dash separator,
           else the LAST " - ", never a hyphen inside a name (m-11). */
        public static bool SplitCommitteeRow(string row,
            out string name, out string title)
        {
            name = (row ?? "").Trim(); title = "";
            if (name.Length == 0) return false;
            int i = name.IndexOf(" — ");
            int sepLen = 3;
            if (i < 0) { i = name.IndexOf("—"); sepLen = 1; }
            if (i < 0) { i = name.LastIndexOf(" - "); sepLen = 3; }
            if (i < 0) return false;
            title = name.Substring(i + sepLen).Trim();
            name = name.Substring(0, i).Trim();
            return name.Length > 0;
        }
    }

    /* Seconds boxes: Bengali digits, comma decimal and invariant
       parsing/formatting everywhere (M-31, m-07) — the typed value
       is the value export uses, on any Windows locale. */
    public static class NumText
    {
        public static string NormalizeDigits(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (char c in s.Trim()) {
                if (c >= '\u09E6' && c <= '\u09EF')
                    sb.Append((char)('0' + (c - '\u09E6')));
                else if (c == ',') sb.Append('.');
                else sb.Append(c);
            }
            return sb.ToString();
        }
        public static bool TryParse(string s, out double value)
        {
            value = 0;
            string n = NormalizeDigits(s);
            if (n.Length == 0) return false;
            // Phase 5: "1e2" in a seconds box is a typo, not 100
            if (n.IndexOf('e') >= 0 || n.IndexOf('E') >= 0) return false;
            return double.TryParse(n,
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture,
                out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }
        public static string Format(double value)
        {
            return value.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture);
        }
    }
    public class TypeDef
    {
        public string Id, Name, Module, Group;
        public FieldDef[] Fields;
        public bool HasPhoto = true;
        public TypeDef(string id, string name, string module, string group, params FieldDef[] f)
        { Id = id; Name = name; Module = module; Group = group; Fields = f; }
    }


    /* v0.9.3 design-diversity metadata (audit phase 4). Pure logic,
       headless-testable: every news/programme category owns a distinct
       layout treatment inside the green/paper/gold identity; kicker
       text never repeats the headline; the gold-on-paper pairing
       meets WCAG AA contrast. Renderer geometry keys off Variant(). */
    public static class DesignLayouts
    {
        public static string Variant(string id)
        {
            switch (id) {
                case "news": return "editorial";          // photo top, paper, left grid
                case "news-visit": return "dark-seamless"; // photo melts into dark panel
                case "news-inauguration": return "ceremonial"; // centred, double gold rule
                case "news-meeting": return "info-strip";  // paper + structured info band
                case "news-rally": return "full-bleed";    // dramatic overlay headline
                case "news-press": return "press-strap";   // strap band over photo foot
                case "news-statement": return "statement"; // text-first, portrait column
                case "news-service": return "framed-rail"; // inset framed photo, green rail
                case "news-visit-sick": return "soft";     // quiet paper, serif headline
                case "news-janaza": return "mourning";     // B/W, centred, ribbon
                case "seminar": return "agenda";           // agenda rows তারিখ/সময়/স্থান
                case "training": return "side-label";      // dark, vertical side label
                case "iftar": return "arch";               // arched photo, centred, evening
                case "sports": return "dynamic";           // tall photo, diagonal accent
                case "cultural": return "serif-frame";     // dark, gold inset frame, serif
                case "tree": return "green-band";          // paper, green info band
                case "blood": return "red-rail";           // white, red rail, info rows
                case "scholarship": return "gold-frame";   // ceremonial gold frame
                case "welcome": return "centre-dark";      // centred welcome, name-led
                case "farewell": return "serif-centre";    // muted serif farewell
                default: return "editorial";
            }
        }
        public static bool IsProgramme(string id)
        {
            switch (id) {
                case "seminar": case "training": case "iftar": case "sports":
                case "cultural": case "tree": case "blood":
                case "scholarship": case "welcome": case "farewell":
                    return true;
                default: return false;
            }
        }
        /* Kicker must add information: when it merely repeats a word
           already in the headline (সেমিনার/সেমিনার, স্বাগতম/স্বাগতম ও
           সংবর্ধনা), fall back to the group label instead. */
        public static string EffectiveKicker(string id, string kicker,
            string headlineJoined)
        {
            string k = (kicker ?? "").Trim();
            if (k.Length == 0) return k;
            string h = headlineJoined ?? "";
            if (h.IndexOf(k, StringComparison.Ordinal) >= 0)
                return IsProgramme(id) ? "কর্মসূচি" : ""; // news: hide rather than generic label
            return k;
        }
        /* WCAG contrast ratio between two sRGB colours. */
        public static double ContrastRatio(int r1, int g1, int b1,
            int r2, int g2, int b2)
        {
            double l1 = Luminance(r1, g1, b1), l2 = Luminance(r2, g2, b2);
            double hi = Math.Max(l1, l2), lo = Math.Min(l1, l2);
            return (hi + 0.05) / (lo + 0.05);
        }
        static double Luminance(int r, int g, int b)
        {
            return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
        }
        static double Lin(int v)
        {
            double c = v / 255.0;
            return c <= 0.03928 ? c / 12.92
                : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        /* Gold-dark on paper: was #A07C3E = 3.51:1 (audit Major).
           #826028 measures >5:1 — AA for the 27px semibold kicker. */
        public static readonly int[] GoldDarkRgb = { 130, 96, 40 };
        public static readonly int[] PaperRgb = { 247, 244, 236 };
        /* Thumbnail placeholder (camera icon + label) must sit clear
           of the headline block: returns the placeholder centre as a
           fraction of canvas height for a given headline top. */
        public static double PlaceholderCentreFrac(int h, double headlineTop)
        {
            // keep icon+label (~0.30*min(w,h) tall) above headlineTop
            double frac = (headlineTop - 250) / Math.Max(1, h);
            if (frac > 0.34) frac = 0.34;
            if (frac < 0.20) frac = 0.20;
            return frac;
        }
    }

    public static class Catalog
    {
        static FieldDef[] NewsFields(string kicker, string h1, string h2, string sub, string h3 = null,
            bool programme = false)
        {
            var list = new List<FieldDef> {
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী"),
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", kicker),
                new FieldDef("h1", "শিরোনাম লাইন ১", h1),
                new FieldDef("h2", "শিরোনাম লাইন ২", h2) };
            if (h3 != null) list.Add(new FieldDef("h3", "শিরোনাম লাইন ৩", h3));
            // v0.9.3: programme cards carry a real time field so the
            // তারিখ/সময়/স্থান structure is data, not buried in the sub
            // line. Default blank: old projects gain no sample time.
            if (programme) list.Add(new FieldDef("time", "সময় (ঐচ্ছিক)"));
            list.Add(new FieldDef("sub", "নিচের লাইন", sub));
            list.Add(new FieldDef("name", "নাম (ঐচ্ছিক, বসালে কার্ডে দেখাবে)"));
            list.Add(new FieldDef("title", "পদবি", title: true));
            return list.ToArray();
        }
        static FieldDef[] ThumbFields(string t2 = "পরিদর্শনে", string t3 = "সংসদ সদস্য")
        {
            return new[] {
                new FieldDef("chip", "স্থান / লেবেল", "বাঁশখালী"),
                new FieldDef("t1", "শিরোনাম লাইন ১", "সড়ক নির্মাণকাজ"),
                new FieldDef("t2", "শিরোনাম লাইন ২", t2),
                new FieldDef("t3", "শিরোনাম লাইন ৩", t3) };
        }


        static FieldDef[] NoticeFields(string headline, string subject, string body1, string body2 = "")
        {
            return new[] {
                new FieldDef("memo", "স্মারক নং", "বাঁশ/পৌর/২০২৭/০১"),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("headline", "শিরোনাম", headline),
                new FieldDef("subject", "বিষয়", subject),
                new FieldDef("body1", "মূল লেখা (প্রথম অনুচ্ছেদ)", body1, multi: true),
                new FieldDef("body2", "দ্বিতীয় অনুচ্ছেদ", body2, multi: true),
                new FieldDef("signname", "স্বাক্ষরকারীর নাম", "নাম এখানে বসবে"),
                new FieldDef("signtitle", "স্বাক্ষরকারীর পদবি", title: true) };
        }

        public static readonly string[] Groups =
            { "সংবাদ", "কর্মসূচি", "কার্ড", "থাম্বনেইল", "ভিডিও", "বিজ্ঞপ্তি" };

        public static readonly TypeDef[] Types = {
            // সংবাদ (10 square)
            new TypeDef("news", "সংবাদ কার্ড", "card", "সংবাদ",
                NewsFields("সংবাদ", "বাঁশখালীতে সড়ক নির্মাণকাজ", "পরিদর্শন করলেন",
                    "নাম এখানে বসবে, পদবি এখানে বসবে", "সংসদ সদস্য")),
            new TypeDef("news-visit", "পরিদর্শন/সফর", "card", "সংবাদ",
                NewsFields("পরিদর্শন", "উন্নয়নকাজ পরিদর্শনে", "নাম এখানে বসবে",
                    "স্থানের নাম এখানে বসবে")),
            new TypeDef("news-inauguration", "উদ্বোধন/ভিত্তিপ্রস্তর", "card", "সংবাদ",
                NewsFields("উদ্বোধন", "ভিত্তিপ্রস্তর স্থাপন ও", "শুভ উদ্বোধন",
                    "প্রকল্পের নাম এখানে বসবে  ।  উদ্বোধন করেন: নাম এখানে বসবে")),
            new TypeDef("news-meeting", "সভা/সমাবেশ", "card", "সংবাদ",
                NewsFields("সভা-সমাবেশ", "আলোচনা সভা ও", "সমাবেশ অনুষ্ঠিত",
                    "প্রধান অতিথি: নাম এখানে বসবে  ।  সভাপতি: নাম এখানে বসবে")),
            new TypeDef("news-rally", "মিছিল/বিক্ষোভ", "card", "সংবাদ",
                NewsFields("মিছিল-বিক্ষোভ", "বিক্ষোভ মিছিল ও", "প্রতিবাদ সমাবেশ",
                    "দাবির বিষয় এখানে বসবে (নমুনা লেখা)")),
            new TypeDef("news-press", "প্রেস ব্রিফিং", "card", "সংবাদ",
                NewsFields("প্রেস ব্রিফিং", "সংবাদ সম্মেলনে", "নাম এখানে বসবে",
                    "বক্তব্যের বিষয় এখানে বসবে")),
            new TypeDef("news-statement", "বিবৃতি/প্রতিবাদ", "card", "সংবাদ",
                NewsFields("বিবৃতি", "ঘটনার তীব্র", "নিন্দা ও প্রতিবাদ",
                    "বিবৃতি দিয়েছেন: নাম এখানে বসবে, পদবি এখানে বসবে")),
            new TypeDef("news-service", "সেবামূলক/ত্রাণ", "card", "সংবাদ",
                NewsFields("সেবামূলক কাজ", "অসহায় পরিবারের মাঝে", "ত্রাণ বিতরণ",
                    "স্থানের নাম এখানে বসবে  ।  উপস্থিত ছিলেন: নাম এখানে বসবে")),
            new TypeDef("news-visit-sick", "অসুস্থকে দেখতে যাওয়া", "card", "সংবাদ",
                NewsFields("খোঁজখবর", "অসুস্থ নেতার খোঁজখবর", "নিলেন নাম এখানে বসবে",
                    "দ্রুত সুস্থতা কামনা করে দোয়া করা হয় (নমুনা লেখা)")),
            new TypeDef("news-janaza", "জানাজা/দোয়া", "card", "সংবাদ",
                NewsFields("জানাজা ও দোয়া", "জানাজা ও দোয়া মাহফিল", "",
                    "মরহুমের নাম এখানে বসবে  ।  সময় ও স্থান এখানে বসবে")),
            // কর্মসূচি (10 square)
            new TypeDef("seminar", "সেমিনার", "card", "কর্মসূচি",
                NewsFields("সেমিনার", "আলোচনা সভা ও", "সেমিনার",
                    "বিষয় এখানে বসবে  ।  প্রধান আলোচক: নাম এখানে বসবে", programme: true)),
            new TypeDef("training", "প্রশিক্ষণ কর্মশালা", "card", "কর্মসূচি",
                NewsFields("প্রশিক্ষণ", "প্রশিক্ষণ কর্মশালা", "",
                    "প্রশিক্ষক: নাম এখানে বসবে", programme: true)),
            new TypeDef("iftar", "ইফতার মাহফিল", "card", "কর্মসূচি",
                NewsFields("ইফতার মাহফিল", "ইফতার ও দোয়া", "মাহফিল অনুষ্ঠিত",
                    "স্থানের নাম এখানে বসবে  ।  প্রধান অতিথি: নাম এখানে বসবে", programme: true)),
            new TypeDef("sports", "ক্রীড়া প্রতিযোগিতা", "card", "কর্মসূচি",
                NewsFields("ক্রীড়া", "ক্রীড়া প্রতিযোগিতা", "ফাইনাল ও পুরস্কার বিতরণ",
                    "স্থানের নাম এখানে বসবে", programme: true)),
            new TypeDef("cultural", "সাংস্কৃতিক অনুষ্ঠান", "card", "কর্মসূচি",
                NewsFields("সাংস্কৃতিক অনুষ্ঠান", "সাংস্কৃতিক অনুষ্ঠান", "",
                    "পরিবেশনায়: দলের নাম এখানে বসবে", programme: true)),
            new TypeDef("tree", "বৃক্ষরোপণ/পরিচ্ছন্নতা", "card", "কর্মসূচি",
                NewsFields("অভিযান", "বৃক্ষরোপণ ও পরিচ্ছন্নতা", "অভিযান",
                    "স্থানের নাম এখানে বসবে", programme: true)),
            new TypeDef("blood", "রক্তদান কর্মসূচি", "card", "কর্মসূচি",
                NewsFields("রক্তদান", "স্বেচ্ছায় রক্তদান", "কর্মসূচি",
                    "বিস্তারিত এখানে বসবে (নমুনা লেখা)", programme: true)),
            new TypeDef("scholarship", "বৃত্তি/পুরস্কার", "card", "কর্মসূচি",
                NewsFields("বৃত্তি ও পুরস্কার", "মেধাবী শিক্ষার্থীদের", "বৃত্তি প্রদান",
                    "প্রধান অতিথি: নাম এখানে বসবে", programme: true)),
            new TypeDef("welcome", "স্বাগতম/সংবর্ধনা", "card", "কর্মসূচি",
                NewsFields("স্বাগতম", "স্বাগতম ও সংবর্ধনা", "",
                    "নাম এখানে বসবে  ।  পদবি এখানে বসবে", programme: true)),
            new TypeDef("farewell", "বিদায় সংবর্ধনা", "card", "কর্মসূচি",
                NewsFields("বিদায় সংবর্ধনা", "বিদায় সংবর্ধনা", "",
                    "নাম এখানে বসবে  ।  দীর্ঘদিনের অবদানের জন্য কৃতজ্ঞতা (নমুনা লেখা)", programme: true)),
            // কার্ড (7 square)
            new TypeDef("programme", "কর্মসূচি কার্ড", "card", "কার্ড",
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("title1", "শিরোনাম (প্রথম লাইন)", "কর্মসূচির শিরোনাম"),
                new FieldDef("title2", "শিরোনাম (হলুদ বড় লাইন)", "এখানে বসবে"),
                new FieldDef("time", "সময়", "বিকাল ৩টা"),
                new FieldDef("place", "স্থান", "স্থানের নাম এখানে বসবে")),
            new TypeDef("quote", "বক্তব্য কার্ড", "card", "কার্ড",
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী"),
                new FieldDef("quote1", "উক্তি (প্রথম লাইন)", "“বক্তব্যের মূল উক্তি এখানে বসবে,"),
                new FieldDef("quote2", "উক্তি (দ্বিতীয় লাইন)", "দ্বিতীয় লাইন এখানে বসবে”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true)) { HasPhoto = false },
            new TypeDef("condolence", "শোক বার্তা", "card", "কার্ড",
                new FieldDef("deceased", "মরহুমের নাম", "নাম এখানে বসবে"),
                new FieldDef("dua", "দোয়ার লাইন",
                    "আল্লাহ তায়ালা মরহুমকে জান্নাতুল ফেরদাউস নসিব করুন। আমীন।", multi: true),
                new FieldDef("name", "শোক প্রকাশকারীর নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("congratulations", "অভিনন্দন কার্ড", "card", "কার্ড",
                new FieldDef("headline", "শিরোনাম", "অভিনন্দন"),
                new FieldDef("sub", "শুভেচ্ছা লাইন (ঐচ্ছিক)"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true)) { HasPhoto = false },
            new TypeDef("greetings", "শুভেচ্ছা কার্ড", "card", "কার্ড",
                new FieldDef("occasion", "উপলক্ষ", "পবিত্র ঈদুল ফিতর উপলক্ষে"),
                new FieldDef("headline", "বড় শিরোনাম", "ঈদ মোবারক"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true)),
            new TypeDef("invitation", "আমন্ত্রণ কার্ড", "card", "কার্ড",
                new FieldDef("headline", "শিরোনাম", "আমন্ত্রণ"),
                new FieldDef("programme", "কর্মসূচির নাম", "কর্মসূচির নাম এখানে বসবে"),
                new FieldDef("chief", "প্রধান অতিথি", "নাম এখানে বসবে"),
                new FieldDef("chair", "সভাপতি", "নাম এখানে বসবে"),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("time", "সময়", "বিকাল ৩টা"),
                new FieldDef("place", "স্থান", "স্থানের নাম এখানে বসবে"),
                new FieldDef("note", "নিচের লাইন",
                    "উপস্থিতির অনুরোধসহ আমন্ত্রণ জানানো হলো (নমুনা লেখা)")) { HasPhoto = false },
            new TypeDef("committee", "কমিটি ঘোষণা", "card", "কার্ড",
                new FieldDef("headline", "শিরোনাম", "কমিটি ঘোষণা"),
                new FieldDef("session", "সেশন লাইন", "সেশন এখানে বসবে (নমুনা)"),
                new FieldDef("rows", "নাম — পদবি (প্রতি লাইনে একজন)",
                    "নাম এখানে বসবে — আমীর\nনাম এখানে বসবে — নায়েবে আমীর\n" +
                    "নাম এখানে বসবে — সেক্রেটারি\nনাম এখানে বসবে — যুগ্ম সেক্রেটারি\n" +
                    "নাম এখানে বসবে — সাংগঠনিক সম্পাদক\nনাম এখানে বসবে — প্রচার সম্পাদক",
                    multi: true)) { HasPhoto = false },
            // থাম্বনেইল (4 sizes)
            new TypeDef("thumbnail", "থাম্বনেইল ল্যান্ডস্কেপ ১২৮০×৭২০", "card", "থাম্বনেইল",
                new FieldDef("t1", "শিরোনাম লাইন ১", "ভিডিওর"),
                new FieldDef("t2", "শিরোনাম লাইন ২", "শিরোনাম"),
                new FieldDef("t3", "শিরোনাম লাইন ৩", "এখানে বসবে"),
                new FieldDef("badge", "নিচের লেবেল")),
            new TypeDef("thumbnail-square", "থাম্বনেইল বর্গ ১০৮০×১০৮০", "card", "থাম্বনেইল",
                ThumbFields("পরিদর্শনে সংসদ সদস্য", "")),
            new TypeDef("thumbnail-portrait", "থাম্বনেইল পোর্ট্রেট ১০৮০×১৩৫০", "card", "থাম্বনেইল",
                ThumbFields()),
            new TypeDef("thumbnail-reels", "থাম্বনেইল রিলস ১০৮০×১৯২০", "card", "থাম্বনেইল",
                ThumbFields()),
            new TypeDef("titlecard", "টাইটেল কার্ড ১৯২০×১০৮০", "card", "থাম্বনেইল",
                new FieldDef("programme", "কর্মসূচির নাম", "কর্মসূচির নাম এখানে বসবে"))
                { HasPhoto = false },
            // ভিডিও (11 designs, v0.7.0 — live frame removed, no live feature)
            new TypeDef("video-square", "ভিডিও বর্গ প্যানেল (১:১)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "বক্তব্য"),
                new FieldDef("quote1", "উক্তি (প্রথম লাইন)", "“বক্তব্যের মূল উক্তি এখানে বসবে,"),
                new FieldDef("quote2", "উক্তি (দ্বিতীয় লাইন)", "দ্বিতীয় লাইন এখানে বসবে”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-vertical", "ভিডিও রিলস (৯:১৬)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "বক্তব্য"),
                new FieldDef("headline", "শিরোনাম", "ভিডিওর শিরোনাম এখানে বসবে"),
                new FieldDef("headline2", "শিরোনাম লাইন ২", "দ্বিতীয় লাইন এখানে বসবে"),
                new FieldDef("quote1", "উক্তি", "“বক্তব্যের মূল উক্তি এখানে বসবে”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true)) { HasPhoto = false },
            new TypeDef("video-wide", "ওয়াইডস্ক্রিন প্যাকেজ (১৬:৯)", "video", "ভিডিও",
                new FieldDef("programme", "কর্মসূচির নাম (টাইটেল কার্ডে)", "কর্মসূচির নাম এখানে বসবে"),
                new FieldDef("outro", "আউট্রোর বড় লেখা", "ধন্যবাদ"),
                new FieldDef("name", "নাম (লোয়ার থার্ডে)", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-wide-news", "ওয়াইডস্ক্রিন সংবাদ (১৬:৯)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "সংবাদ"),
                new FieldDef("headline", "হেডলাইন লাইন ১", "বাঁশখালীতে সড়ক নির্মাণকাজ পরিদর্শন"),
                new FieldDef("sub", "হেডলাইন লাইন ২", "করলেন সংসদ সদস্য — বিস্তারিত ভিডিওতে"),
                new FieldDef("ticker", "চলমান লেখা (টিকার)",
                    "সর্বশেষ: কর্মসূচির খবর এখানে চলমান লেখা হিসেবে যাবে"),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-square-news", "বর্গ সংবাদ ভিডিও (১:১)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "সংবাদ"),
                new FieldDef("h1", "হেডলাইন লাইন ১", "সড়ক নির্মাণকাজ পরিদর্শন"),
                new FieldDef("h2", "হেডলাইন লাইন ২", "করলেন সংসদ সদস্য"),
                new FieldDef("name", "নাম (ঐচ্ছিক)"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-reels-news", "রিলস সংবাদ (৯:১৬)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "সংবাদ"),
                new FieldDef("h1", "হেডলাইন লাইন ১", "সড়ক নির্মাণকাজ"),
                new FieldDef("h2", "হেডলাইন লাইন ২", "পরিদর্শন করলেন"),
                new FieldDef("h3", "হেডলাইন লাইন ৩", "সংসদ সদস্য"),
                new FieldDef("name", "নাম (ঐচ্ছিক)"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-speech", "বক্তব্য/উক্তি বর্গ (১:১)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "বক্তব্য"),
                new FieldDef("quote1", "উক্তি লাইন ১", "বড় উক্তি এখানে বসবে,"),
                new FieldDef("quote2", "উক্তি লাইন ২", "তিন লাইন পর্যন্ত"),
                new FieldDef("quote3", "উক্তি লাইন ৩", "সুন্দরভাবে সাজানো”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)")) { HasPhoto = false },
            new TypeDef("video-press", "প্রেস ব্রিফিং (১৬:৯)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "প্রেস ব্রিফিং"),
                new FieldDef("headline", "বক্তব্যের মূল কথা", "বক্তব্যের মূল কথা এখানে বসবে"),
                new FieldDef("ticker", "চলমান লেখা (টিকার)",
                    "চলমান লেখা এখানে যাবে — সংগঠনের নাম ও পেজের নামসহ"),
                new FieldDef("name", "নাম (ঐচ্ছিক)"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)")) { HasPhoto = false },
            new TypeDef("video-song", "সংগীত শিরোনাম (১৬:৯)", "video", "ভিডিও",
                new FieldDef("kicker", "ধরন", "ইসলামী সংগীত"),
                new FieldDef("headline", "সংগীতের শিরোনাম লাইন ১", "সংগীতের শিরোনাম"),
                new FieldDef("headline2", "শিরোনাম লাইন ২", "এখানে বসবে"),
                new FieldDef("name", "শিল্পীর নাম", "নাম এখানে বসবে"),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)")) { HasPhoto = false },
            new TypeDef("video-intro", "ইনট্রো/আউট্রো বর্গ (১:১)", "video", "ভিডিও",
                new FieldDef("programme", "কর্মসূচির নাম (ইনট্রোতে)", "কর্মসূচির নাম এখানে বসবে"),
                new FieldDef("outro", "আউট্রোর বড় লেখা", "ধন্যবাদ"),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)")) { HasPhoto = false },
            new TypeDef("video-portrait", "পোর্ট্রেট ভিডিও (৪:৫)", "video", "ভিডিও",
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", "সংবাদ"),
                new FieldDef("headline", "হেডলাইন লাইন ১", "হেডলাইন / বক্তব্যের"),
                new FieldDef("headline2", "হেডলাইন লাইন ২", "মূল কথা এখানে বসবে"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            // বিজ্ঞপ্তি (8 categories, v0.5.0 letterhead system)
            new TypeDef("notice-meeting", "সভা নোটিশ", "notice", "বিজ্ঞপ্তি",
                NoticeFields("সভা নোটিশ", "কর্মপরিষদ সভা আহ্বান প্রসঙ্গে",
                    "আগামী শুক্রবার, ২ জানুয়ারি ২০২৭ বিকাল ৩টায় বাঁশখালী পৌরসভা কার্যালয়ে কর্মপরিষদের জরুরি সভা অনুষ্ঠিত হবে।",
                    "সংশ্লিষ্ট সকল দায়িত্বশীলকে যথাসময়ে উপস্থিত থাকার জন্য অনুরোধ করা হলো। সভায় সাংগঠনিক কার্যক্রম ও আগামী কর্মসূচি নিয়ে আলোচনা হবে।"))
                { HasPhoto = false },
            new TypeDef("notice-urgent", "জরুরি বিজ্ঞপ্তি", "notice", "বিজ্ঞপ্তি",
                NoticeFields("জরুরি বিজ্ঞপ্তি", "জরুরি সভা ও নির্দেশনা প্রসঙ্গে",
                    "সকল ওয়ার্ড ও ইউনিট দায়িত্বশীলের অবগতির জন্য জানানো যাচ্ছে যে, আগামীকাল সকাল ১০টায় জরুরি সভা অনুষ্ঠিত হবে।",
                    "বিষয়টি অতীব জরুরি বিধায় সকলকে অবশ্যই উপস্থিত থাকতে হবে।"))
                { HasPhoto = false },
            new TypeDef("notice-press", "প্রেস বিজ্ঞপ্তি", "notice", "বিজ্ঞপ্তি",
                NoticeFields("প্রেস বিজ্ঞপ্তি", "সড়ক নির্মাণকাজ পরিদর্শন প্রসঙ্গে",
                    "বাঁশখালীতে চলমান সড়ক নির্মাণকাজ পরিদর্শন করেছেন সংসদ সদস্য। পরিদর্শনকালে তিনি কাজের মান যাচাই করেন এবং নির্ধারিত সময়ে কাজ শেষ করার নির্দেশ দেন।",
                    "এ সময় স্থানীয় নেতৃবৃন্দ ও সংশ্লিষ্ট কর্মকর্তারা উপস্থিত ছিলেন।"))
                { HasPhoto = false },
            new TypeDef("notice-condolence", "শোক বিজ্ঞপ্তি", "notice", "বিজ্ঞপ্তি",
                NoticeFields("শোক বিজ্ঞপ্তি", "",
                    "নাম এখানে বসবে-এর ইন্তেকালে আমরা গভীরভাবে শোকাহত। মরহুমের রূহের মাগফিরাত কামনা করছি এবং শোকসন্তপ্ত পরিবারের প্রতি আন্তরিক সমবেদনা জানাচ্ছি।",
                    "আল্লাহ তায়ালা মরহুমকে জান্নাতুল ফেরদাউস নসিব করুন। আমিন।"))
                { HasPhoto = false },
            new TypeDef("notice-programme", "কর্মসূচি বিজ্ঞপ্তি", "notice", "বিজ্ঞপ্তি",
                NoticeFields("কর্মসূচি বিজ্ঞপ্তি", "আলোচনা সভা ও দোয়া মাহফিল প্রসঙ্গে",
                    "আগামী শুক্রবার বিকাল ৩টায় বাঁশখালী পৌরসভা মিলনায়তনে আলোচনা সভা ও দোয়া মাহফিল অনুষ্ঠিত হবে।",
                    "প্রধান অতিথি হিসেবে উপস্থিত থাকবেন নাম এখানে বসবে। সকলকে উপস্থিত থাকার অনুরোধ করা হলো।"))
                { HasPhoto = false },
            new TypeDef("notice-janaza", "জানাজা ও দোয়া বিজ্ঞপ্তি", "notice", "বিজ্ঞপ্তি",
                NoticeFields("জানাজা ও দোয়া বিজ্ঞপ্তি", "",
                    "নাম এখানে বসবে-এর জানাজার নামাজ আগামীকাল বাদ জোহর বাঁশখালী কেন্দ্রীয় ঈদগাহ ময়দানে অনুষ্ঠিত হবে।",
                    "সকল মুসল্লিকে জানাজায় শরিক হওয়ার জন্য অনুরোধ করা হলো।"))
                { HasPhoto = false },
            new TypeDef("notice-order", "অফিস আদেশ", "notice", "বিজ্ঞপ্তি",
                NoticeFields("অফিস আদেশ", "দায়িত্ব বণ্টন প্রসঙ্গে",
                    "সাংগঠনিক কার্যক্রম সুষ্ঠুভাবে পরিচালনার লক্ষ্যে নিম্নোক্ত দায়িত্ব বণ্টন করা হলো। এ আদেশ অবিলম্বে কার্যকর হবে।",
                    "১. সাংগঠনিক বিভাগ — নাম এখানে বসবে\n২. প্রচার বিভাগ — নাম এখানে বসবে\n৩. বায়তুলমাল বিভাগ — নাম এখানে বসবে"))
                { HasPhoto = false },
            new TypeDef("notice-invitation", "আমন্ত্রণপত্র", "notice", "বিজ্ঞপ্তি",
                NoticeFields("আমন্ত্রণপত্র", "আলোচনা সভায় আমন্ত্রণ প্রসঙ্গে",
                    "আসসালামু আলাইকুম। আগামী শুক্রবার বিকাল ৩টায় বাঁশখালী পৌরসভা মিলনায়তনে অনুষ্ঠিতব্য আলোচনা সভা ও দোয়া মাহফিলে আপনি সাদরে আমন্ত্রিত।",
                    "আপনার উপস্থিতি আমাদের অনুষ্ঠানকে সাফল্যমণ্ডিত করবে, ইনশাআল্লাহ।"))
                { HasPhoto = false },
        };


        /* v0.3.0: per-field character limits, Bengali hints with examples,
           and date-picker flags (audit table). */
        static Catalog()
        {
            foreach (var t in Types) foreach (var f in t.Fields) ApplyMeta(t, f);
        }
        static void ApplyMeta(TypeDef t, FieldDef f)
        {
            if (f.Key == "date") {
                f.IsDate = true;
                f.Hint = "আজকের তারিখ নিজে থেকে বসেছে; বদলাতে ক্যালেন্ডারে ক্লিক করুন।";
                return;
            }
            if (f.IsTitle) {
                f.MaxLen = 60;
                f.Hint = "ড্রপডাউন থেকে পদবি বাছুন; নাম বসানো থাকলে নিজে থেকে চলে আসবে।";
                return;
            }
            switch (f.Key) {
                case "chip":
                    f.MaxLen = 40; f.Hint = "ছোট করে লিখুন, যেমন: বাঁশখালী"; break;
                case "place":
                    f.MaxLen = 40; f.Hint = "স্থানের নাম লিখুন, যেমন: বাঁশখালী পৌরসভা মিলনায়তন"; break;
                case "time":
                    f.MaxLen = 30; f.Hint = "সময় লিখুন, যেমন: বিকাল ৩টা"; break;
                case "kicker":
                    f.MaxLen = 24; f.Hint = "ক্যাটাগরির ছোট নাম, যেমন: সংবাদ / পরিদর্শন"; break;
                case "h1": case "h3": case "title1":
                    f.MaxLen = 34; f.Hint = "এক লাইনে ছোট শিরোনাম, যেমন: বাঁশখালীতে সড়ক নির্মাণকাজ"; break;
                case "h2": case "title2":
                    f.MaxLen = 34; f.Hint = "শিরোনামের দ্বিতীয় লাইন, যেমন: পরিদর্শন করলেন"; break;
                case "headline": case "headline2": case "outro":
                    f.MaxLen = 34; f.Hint = "বড় শিরোনাম ছোট রাখুন, যেমন: অভিনন্দন / ঈদ মোবারক"; break;
                case "ticker":
                    f.MaxLen = 140; f.Hint = "নিচে চলমান লেখা, যেমন: সর্বশেষ: কর্মসূচির খবর এখানে যাবে"; break;
                case "sub":
                    f.MaxLen = 70; f.Hint = "নিচের ছোট লাইন, যেমন: প্রধান অতিথি: নাম এখানে বসবে"; break;
                case "name": case "signname": case "deceased": case "chief": case "chair":
                    f.MaxLen = 40; f.Hint = "পুরো নাম লিখুন, যেমন: মাওলানা মুহাম্মদ আবদুর রহমান"; break;
                case "quote1": case "quote2": case "quote3":
                    f.MaxLen = 60; f.Hint = "উক্তির এক লাইন, যেমন: জনগণের সেবাই আমাদের অঙ্গীকার"; break;
                case "programme":
                    f.MaxLen = 45; f.Hint = "কর্মসূচির নাম, যেমন: বার্ষিক কর্মী সম্মেলন ২০২৭"; break;
                case "occasion":
                    f.MaxLen = 40; f.Hint = "উপলক্ষ লিখুন, যেমন: পবিত্র ঈদুল ফিতর উপলক্ষে"; break;
                case "dua":
                    f.MaxLen = 120; f.Hint = "দোয়ার লাইন, যেমন: আল্লাহ মরহুমকে জান্নাত নসিব করুন। আমীন।"; break;
                case "note":
                    f.MaxLen = 70; f.Hint = "নিচের অনুরোধের লাইন ছোট করে লিখুন।"; break;
                case "session":
                    f.MaxLen = 40; f.Hint = "সেশন লিখুন, যেমন: ২০২৭-২০২৮ সেশন"; break;
                case "rows":
                    f.MaxLen = 900; f.Hint = "প্রতি লাইনে একজন: নাম — পদবি। সর্বোচ্চ ১২ জন।"; break;
                case "t1": case "t2": case "t3":
                    f.MaxLen = 22; f.Hint = "থাম্বনেইলের বড় লেখা, প্রতি লাইনে অল্প শব্দ, যেমন: সড়ক নির্মাণকাজ"; break;
                case "badge":
                    f.MaxLen = 24; f.Hint = "নিচের ছোট লেবেল, যেমন: বাঁশখালী পৌরসভা"; break;
                case "memo":
                    f.MaxLen = 30; f.Hint = "স্মারক নম্বর লিখুন, যেমন: বাঁশ/পৌর/২০২৬/১২"; break;
                case "subject":
                    f.MaxLen = 80; f.Hint = "বিজ্ঞপ্তির বিষয় এক লাইনে লিখুন।"; break;
                case "body1":
                    f.MaxLen = 1200; f.Hint = "মূল লেখা লিখুন; বেশি লম্বা হলে ফন্ট নিজে ছোট হবে।"; break;
                case "body2":
                    f.MaxLen = 600; f.Hint = "দ্বিতীয় অনুচ্ছেদ (না থাকলে খালি রাখুন)।"; break;
                default:
                    f.MaxLen = 60; f.Hint = "ছোট করে লিখুন, ডিজাইনে নিজে থেকে মানিয়ে যাবে।"; break;
            }
        }

        /* v0.1.x landscape project ids -> v0.2.0 square equivalents. */
        public static string MapOldId(string id)
        {
            // v0.7.0: live design removed (no live feature) — old live
            // projects open in the nearest 16:9 design, fields/clips kept
            if (id == "video-live") return "video-wide";
            if (id == "quote-square") return "quote";
            if (id == "notice") return "notice-meeting";
            foreach (var t in Types) if (t.Id == id) return id;
            return "programme";
        }
        /* Only ids that no longer exist as current designs count as
           legacy — current square designs (programme/quote/…) must
           not warn "old landscape" on every reopen (M-30). */
        public static bool IsLegacyLandscape(string id)
        {
            return id == "quote-square";
        }
        public static bool IsKnownId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            if (id == "video-live" || id == "quote-square" || id == "notice")
                return true;
            foreach (var t in Types) if (t.Id == id) return true;
            return false;
        }
        public static TypeDef ById(string id)
        {
            string mapped = MapOldId(id);
            foreach (var t in Types) if (t.Id == mapped) return t;
            return Types[0];
        }
    }

    // ---------- project file (.bjstudio = JSON) ----------
    [DataContract]
    public class ProjectData
    {
        [DataMember] public int FormatVersion = 1;
        [DataMember] public string Module = "card";   // card | video | notice
        [DataMember] public string Type = "programme";
        [DataMember] public int Org = 0;
        [DataMember] public Dictionary<string, string> Fields = new Dictionary<string, string>();
        [DataMember] public string PhotoPath = "";
        [DataMember] public double PhotoZoom = 1.0;
        [DataMember] public double PhotoOffX = 0.0;   // -1..1 of box
        [DataMember] public double PhotoOffY = 0.0;
        [DataMember] public string VideoPath = "";
        [DataMember] public double TrimStart = 0;
        [DataMember] public double TrimEnd = 0;       // 0 = to end
        [DataMember] public string SavedAt = "";
        // v0.4.0 video editor (null in old projects — always null-check)
        [DataMember] public List<ClipItem> Clips;
        [DataMember] public VideoOptionsData VideoOptions;
        // v0.7.0 multi-speaker lower thirds (null in old projects —
        // EnsureSpeakers maps the old single name/title fields)
        [DataMember] public List<SpeakerEntry> Speakers;
        /* Coalesce every member a corrupt/old file may leave null (C-04). */
        public void Normalize()
        {
            Module = Module ?? "card";
            Type = string.IsNullOrEmpty(Type) ? "programme" : Type;
            if (Org < 0 || Org > 2) Org = 0;
            if (Fields == null) Fields = new Dictionary<string, string>();
            var keys = new List<string>(Fields.Keys);
            foreach (string k in keys)
                if (Fields[k] == null) Fields[k] = "";
            PhotoPath = PhotoPath ?? "";
            VideoPath = VideoPath ?? "";
            SavedAt = SavedAt ?? "";
            // NaN/Infinity from a hand-edited file must not survive
            // (audit C5/M16): they blank the photo placement
            if (double.IsNaN(PhotoZoom) || double.IsInfinity(PhotoZoom)
                    || !(PhotoZoom > 0)) PhotoZoom = 1.0;
            PhotoZoom = Math.Max(0.5, Math.Min(3.0, PhotoZoom));
            if (double.IsNaN(PhotoOffX) || double.IsInfinity(PhotoOffX))
                PhotoOffX = 0;
            if (double.IsNaN(PhotoOffY) || double.IsInfinity(PhotoOffY))
                PhotoOffY = 0;
            PhotoOffX = Math.Max(-1, Math.Min(1, PhotoOffX));
            PhotoOffY = Math.Max(-1, Math.Min(1, PhotoOffY));
            if (Clips != null) {
                Clips.RemoveAll(c => c == null);
                foreach (var c in Clips) c.Normalize();
            }
            if (VideoOptions != null) VideoOptions.Normalize();
            if (Speakers != null) {
                Speakers.RemoveAll(sp => sp == null);
                foreach (var sp in Speakers) sp.Normalize();
            }
        }
        /* Audit C5: null Speakers = old project (no member saved) —
           synthesise one entry from the legacy name/title fields so
           the single name keeps showing. An EMPTY list is different:
           the user deleted every speaker, and it stays empty —
           deleted speakers never resurrect. The card PhotoPath only
           becomes a speaker photo when a legacy name/title exists;
           a photo alone never invents a speaker. */
        public List<SpeakerEntry> EnsureSpeakers()
        {
            Normalize();
            if (Speakers != null) return Speakers;
            string name, title;
            Fields.TryGetValue("name", out name);
            Fields.TryGetValue("title", out title);
            name = (name ?? "").Trim();
            title = (title ?? "").Trim();
            if (name.Length == 0 && title.Length == 0) {
                Speakers = new List<SpeakerEntry>();
                return Speakers;
            }
            double start = VideoOptions != null ? VideoOptions.LowerStart : 5.8;
            double dur = VideoOptions != null ? VideoOptions.LowerDur : 6;
            Speakers = new List<SpeakerEntry> {
                SpeakerTiming.FromLegacy(name, title,
                    "", start, dur) }; // card photo is not speaker photo
            return Speakers;
        }
    }

    [DataContract]
    public class RecentEntry
    {
        [DataMember] public string Path = "";
        [DataMember] public string Label = "";
        [DataMember] public string When = "";
    }
    [DataContract]
    public class RecentData
    {
        [DataMember] public List<RecentEntry> Items = new List<RecentEntry>();
        public void Normalize()
        {
            if (Items == null) Items = new List<RecentEntry>();
            Items.RemoveAll(r => r == null
                || string.IsNullOrEmpty(r.Path));
            foreach (var r in Items) {
                r.Label = r.Label ?? ""; r.When = r.When ?? "";
            }
        }
    }

    public static class RecentStore
    {
        public static void Add(string storePath, string projectPath, string label)
        {
            var data = JsonStore.Load<RecentData>(storePath) ?? new RecentData();
            data.Normalize();
            data.Items.RemoveAll(r => string.Equals(r.Path, projectPath, StringComparison.OrdinalIgnoreCase));
            data.Items.Insert(0, new RecentEntry {
                Path = projectPath, Label = label,
                When = DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
            while (data.Items.Count > 12) data.Items.RemoveAt(data.Items.Count - 1);
            JsonStore.Save(storePath, data);
        }
        /* Drop entries whose project file is gone (m-08). */
        public static int PruneMissing(string storePath)
        {
            var data = JsonStore.Load<RecentData>(storePath);
            if (data == null) return 0;
            data.Normalize();
            int before = data.Items.Count;
            data.Items.RemoveAll(r => !File.Exists(r.Path));
            int removed = before - data.Items.Count;
            if (removed > 0) JsonStore.Save(storePath, data);
            return removed;
        }
        public static bool Remove(string storePath, string projectPath)
        {
            var data = JsonStore.Load<RecentData>(storePath);
            if (data == null) return false;
            data.Normalize();
            int n = data.Items.RemoveAll(r => string.Equals(
                r.Path, projectPath, StringComparison.OrdinalIgnoreCase));
            if (n > 0) JsonStore.Save(storePath, data);
            return n > 0;
        }
        public static List<RecentEntry> List(string storePath)
        {
            var data = JsonStore.Load<RecentData>(storePath);
            if (data == null) return new List<RecentEntry>();
            data.Normalize();
            return data.Items;
        }
    }

    // ---------- update ----------
    [DataContract]
    public class UpdateManifest
    {
        [DataMember] public string version = "";
        [DataMember] public string zipUrl = "";
        [DataMember] public string sha256 = "";
        [DataMember] public string notes = "";
    }

    public static class UpdateCore
    {
        /* Audit C3 caps: the real package is ~53 MB zipped / ~121 MB
           unpacked (ffmpeg.exe dominates), so these leave generous
           headroom while stopping a hostile/huge download or a
           zip-bomb from filling the disk. */
        public const long MaxDownloadBytes = 150L * 1024 * 1024;
        public const long MaxUncompressedBytes = 400L * 1024 * 1024;
        public const int MaxZipEntries = 100;
        public const string JournalFileName = "update-journal.txt";

        /* Overflow-safe (audit M26): parts are compared as digit
           strings, so "99999999999.0" no longer wraps to 0. */
        public static int CompareVersions(string a, string b)
        {
            var pa = (a ?? "0").Split('.'); var pb = (b ?? "0").Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++) {
                string va = i < pa.Length
                    ? LeadingDigits(pa[i]).TrimStart('0') : "";
                string vb = i < pb.Length
                    ? LeadingDigits(pb[i]).TrimStart('0') : "";
                if (va.Length != vb.Length)
                    return va.Length.CompareTo(vb.Length);
                int c = string.CompareOrdinal(va, vb);
                if (c != 0) return c;
            }
            return 0;
        }
        static string LeadingDigits(string part)
        {
            var sb = new StringBuilder();
            foreach (char c in (part ?? "").Trim()) {
                if (c >= '0' && c <= '9') sb.Append(c); else break;
            }
            return sb.Length == 0 ? "0" : sb.ToString();
        }
        public static bool IsHttps(string url)
        {
            Uri uri;
            return Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out uri)
                && uri.Scheme == Uri.UriSchemeHttps;
        }
        /* The version ends up in file/folder names, so it must be a
           plain dotted number — never a path (audit C3). */
        public static bool IsValidVersion(string version)
        {
            return version != null && Regex.IsMatch(version.Trim(),
                @"^\d+(\.\d+){1,3}$");
        }
        public static bool IsHexSha256(string sha)
        {
            return sha != null && Regex.IsMatch(sha.Trim(),
                @"^[0-9a-fA-F]{64}$");
        }
        public static UpdateManifest ParseManifest(string json)
        {
            if (string.IsNullOrEmpty(json) || json.Trim().Length == 0)
                throw new InvalidDataException("Update তথ্য ঠিক নেই।");
            var ser = new DataContractJsonSerializer(typeof(UpdateManifest));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json))) {
                var m = (UpdateManifest)ser.ReadObject(ms);
                if (m == null)
                    throw new InvalidDataException("Update তথ্য ঠিক নেই।");
                m.version = (m.version ?? "").Trim();
                m.zipUrl = (m.zipUrl ?? "").Trim();
                m.sha256 = (m.sha256 ?? "").Trim().ToLowerInvariant();
                m.notes = (m.notes ?? "").Trim();
                if (!IsValidVersion(m.version))
                    throw new InvalidDataException(
                        "Update তথ্যে সংস্করণ নম্বর ঠিক নেই — আপডেট বন্ধ করা হলো।");
                if (!IsHttps(m.zipUrl))
                    throw new InvalidDataException(
                        "Update ফাইলের লিংক নিরাপদ (https) নয় — আপডেট বন্ধ করা হলো।");
                if (!IsHexSha256(m.sha256))
                    throw new InvalidDataException(
                        "Update তথ্যে ফাইল যাচাইয়ের কোড (SHA-256) ঠিক নেই।");
                return m;
            }
        }
        /* Cache-busting: raw.githubusercontent/CDN and WinINet can serve a
           stale manifest, making update check wrongly say "latest"
           (seen on user PC v0.4.0 vs manifest v0.5.0). Unique query +
           no-cache headers force a fresh copy every check.
           Null/blank-safe (audit M24). */
        public static string CacheBustUrl(string url)
        {
            if (string.IsNullOrEmpty(url) || url.Trim().Length == 0)
                return "";
            url = url.Trim();
            // signed URLs break if a query is appended (M-29)
            string low = url.ToLowerInvariant();
            if (low.Contains("x-amz-signature") || low.Contains("sig=")
                || low.Contains("token=") || low.Contains("signature="))
                return url;
            string sep = url.Contains("?") ? "&" : "?";
            return url + sep + "t=" +
                DateTime.UtcNow.Ticks.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
        }
        public static void SetNoCacheHeaders(WebClient wc)
        {
            if (wc == null) return;
            wc.Headers[HttpRequestHeader.UserAgent] =
                "BanshkhaliJamaatMediaStudio/" + AppInfo.Version;
            wc.Headers[HttpRequestHeader.CacheControl] = "no-cache, no-store";
            wc.Headers[HttpRequestHeader.Pragma] = "no-cache";
        }
        /* WebClient that refuses an https -> http redirect downgrade
           (audit M17): the final response URI must still be https.
           Settings uses this for the zip download too. */
        public class UpdateWebClient : WebClient
        {
            public int TimeoutMs = 30000;
            public string FinalUri = "";
            protected override WebRequest GetWebRequest(Uri address)
            {
                var req = base.GetWebRequest(address);
                if (req != null) {
                    req.Timeout = TimeoutMs;
                    var http = req as HttpWebRequest;
                    if (http != null) http.ReadWriteTimeout = TimeoutMs;
                }
                return req;
            }
            protected override WebResponse GetWebResponse(WebRequest request)
            { return CheckResponse(base.GetWebResponse(request)); }
            // DownloadFileAsync goes through this overload
            protected override WebResponse GetWebResponse(
                WebRequest request, IAsyncResult result)
            { return CheckResponse(base.GetWebResponse(request, result)); }
            WebResponse CheckResponse(WebResponse resp)
            {
                if (resp != null && resp.ResponseUri != null) {
                    FinalUri = resp.ResponseUri.ToString();
                    if (resp.ResponseUri.Scheme != Uri.UriSchemeHttps) {
                        try { resp.Close(); } catch { }
                        throw new InvalidDataException(
                            "Update লিংক অনিরাপদ (http) ঠিকানায় চলে গেছে — আপডেট বন্ধ করা হলো।");
                    }
                }
                return resp;
            }
        }
        public static UpdateManifest FetchManifest(string url)
        {
            if (!IsHttps(url))
                throw new InvalidDataException(
                    "Update সার্ভারের লিংক নিরাপদ (https) নয় — আপডেট বন্ধ করা হলো।");
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new UpdateWebClient()) {
                SetNoCacheHeaders(wc);
                // size-capped read: a manifest is a few KB, never MBs
                using (var stream = wc.OpenRead(CacheBustUrl(url)))
                using (var ms = new MemoryStream()) {
                    var buf = new byte[8192];
                    int n;
                    while ((n = stream.Read(buf, 0, buf.Length)) > 0) {
                        if (ms.Length + n > 256 * 1024)
                            throw new InvalidDataException(
                                "Update তথ্য অস্বাভাবিক বড় — আপডেট বন্ধ করা হলো।");
                        ms.Write(buf, 0, n);
                    }
                    return ParseManifest(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
        }
        public static string Sha256Hex(string path)
        {
            using (var sha = SHA256.Create())
            using (var fs = File.OpenRead(path)) {
                var hash = sha.ComputeHash(fs);
                var sb = new StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
        public static bool VerifySha256(string path, string expectedHex)
        {
            if (!IsHexSha256(expectedHex)) return false;
            return string.Equals(Sha256Hex(path), expectedHex.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
        /* Extract update zip into staging; returns folder containing exe.
           Entry-count and total-uncompressed caps (audit C3); the
           byte count is enforced while copying, not just from the
           (spoofable) zip headers. */
        public static string ExtractUpdate(string zipPath, string stagingDir)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                throw new InvalidDataException("Update ফাইল পাওয়া যায়নি।");
            if (new FileInfo(zipPath).Length > MaxDownloadBytes)
                throw new InvalidDataException(
                    "Update ফাইল অস্বাভাবিক বড় — আপডেট বন্ধ করা হলো।");
            if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
            Directory.CreateDirectory(stagingDir);
            // entry-by-entry with zip-slip validation (m-19): no entry
            // may escape the staging folder
            string root = Path.GetFullPath(stagingDir)
                .TrimEnd(Path.DirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            long total = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var zip = ZipFile.OpenRead(zipPath)) {
                if (zip.Entries.Count > MaxZipEntries)
                    throw new InvalidDataException(
                        "Update ফাইলে অস্বাভাবিক বেশি ফাইল আছে — আপডেট বন্ধ করা হলো।");
                foreach (var entry in zip.Entries) {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string dest = Path.GetFullPath(
                        Path.Combine(stagingDir, entry.FullName));
                    if (!dest.StartsWith(root,
                            StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException(
                            "Update ফাইলে অনিরাপদ পথ পাওয়া গেছে — আপডেট বন্ধ করা হলো।");
                    if (!seen.Add(dest))
                        throw new InvalidDataException(
                            "Update ফাইলে একই ফাইল দুইবার আছে — আপডেট বন্ধ করা হলো।");
                    if (entry.Length > MaxUncompressedBytes - total)
                        throw new InvalidDataException(
                            "Update ফাইল খুললে অস্বাভাবিক বড় হয়ে যাবে — আপডেট বন্ধ করা হলো।");
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var src = entry.Open())
                    using (var dst = new FileStream(dest, FileMode.Create,
                            FileAccess.Write, FileShare.None)) {
                        var buf = new byte[81920];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0) {
                            total += n;
                            if (total > MaxUncompressedBytes)
                                throw new InvalidDataException(
                                    "Update ফাইল খুললে অস্বাভাবিক বড় হয়ে যাবে — আপডেট বন্ধ করা হলো।");
                            dst.Write(buf, 0, n);
                        }
                    }
                }
            }
            foreach (string f in Directory.GetFiles(stagingDir, AppInfo.ExeName, SearchOption.AllDirectories))
                return Path.GetDirectoryName(f);
            throw new InvalidDataException("Update ফাইলে software পাওয়া যায়নি");
        }

        /* Whitelist of files an update may install (audit C3): the
           app exe + its config, ffmpeg.exe, top-level .dll/.config,
           and licence/readme .txt files. Everything else — user data
           (settings.ini, settings.ini.bak, error-log.txt, data\),
           scripts, nested folders — is rejected outright, so a
           compromised package cannot overwrite user files. */
        public static bool IsInstallableFile(string rel)
        {
            if (string.IsNullOrEmpty(rel)) return false;
            rel = rel.Trim();
            // top-level only: no folder part, no traversal, no ADS
            if (rel.IndexOf('/') >= 0 || rel.IndexOf('\\') >= 0
                    || rel.IndexOf(':') >= 0)
                return false;
            string name = rel;
            if (name.Equals(AppInfo.ExeName, StringComparison.OrdinalIgnoreCase)
                    || name.Equals(AppInfo.ExeName + ".config",
                        StringComparison.OrdinalIgnoreCase)
                    || name.Equals("ffmpeg.exe",
                        StringComparison.OrdinalIgnoreCase))
                return true;
            string ext = Path.GetExtension(name).ToLowerInvariant();
            if (ext == ".dll" || ext == ".config") return true;
            if (ext == ".txt") {
                string up = name.ToUpperInvariant();
                return up.Contains("LICENSE") || up.Contains("LICENCE")
                    || up.Contains("README") || up.Contains("OFL")
                    || up.Contains("NOTICE") || up.Contains("COPYING")
                    || up.Contains("FFMPEG-SOURCE");
            }
            return false;
        }

        // ---------- update journal (audit C2/M18) ----------
        /* Written before the swap, removed on success/rollback. If
           power/process dies mid-swap, the journal survives and the
           next startup rolls back from the backup instead of
           running a mixed install. */
        class Journal
        {
            public string State = "";
            public string BackupDir = "";
            public readonly List<string> BackedUp = new List<string>();
            public readonly List<string> Added = new List<string>();
        }
        public static string JournalPath(string baseDir)
        { return Path.Combine(baseDir ?? "", JournalFileName); }
        static void WriteJournal(string baseDir, string state,
            string backupDir, List<string> backedUp, List<string> added)
        {
            var lines = new List<string> {
                "state=" + state,
                "backup=" + (backupDir ?? ""),
                "started=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };
            foreach (string rel in backedUp) lines.Add("backedup=" + rel);
            foreach (string rel in added) lines.Add("added=" + rel);
            AtomicFile.WriteAllText(JournalPath(baseDir),
                string.Join("\r\n", lines.ToArray()) + "\r\n");
        }
        static Journal ReadJournal(string baseDir)
        {
            string path = JournalPath(baseDir);
            if (!File.Exists(path)) return null;
            var j = new Journal();
            foreach (string line in File.ReadAllLines(path, Encoding.UTF8)) {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                if (key == "state") j.State = val;
                else if (key == "backup") j.BackupDir = val;
                else if (key == "backedup" && val.Length > 0) j.BackedUp.Add(val);
                else if (key == "added" && val.Length > 0) j.Added.Add(val);
            }
            return j;
        }
        static void DeleteJournal(string baseDir)
        {
            try {
                string path = JournalPath(baseDir);
                if (File.Exists(path)) File.Delete(path);
            } catch { }
        }
        /* Startup check (Program.Main, before the form opens).
           Returns a Bengali message to show, or null. On an
           interrupted swap it attempts rollback from the journal's
           backup; the backup and journal are deleted only after a
           proven rollback — on any doubt both are kept and the user
           is warned. Never throws. */
        public static string CheckUpdateJournal(string baseDir)
        {
            try {
                var j = ReadJournal(baseDir);
                if (j == null) return null;
                if (j.State == "complete" || j.State == "rolledback") {
                    DeleteJournal(baseDir);
                    return null;
                }
                // the backup must be a backup-* folder inside baseDir,
                // and every listed file must be installable — a
                // tampered journal must not delete/restore arbitrary
                // paths
                string baseFull = Path.GetFullPath(baseDir)
                    .TrimEnd(Path.DirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                string backupFull = "";
                bool backupOk = false;
                try {
                    backupFull = Path.GetFullPath(j.BackupDir);
                    backupOk = backupFull.StartsWith(baseFull,
                            StringComparison.OrdinalIgnoreCase)
                        && Path.GetFileName(backupFull).StartsWith(
                            "backup-", StringComparison.OrdinalIgnoreCase)
                        && Directory.Exists(backupFull);
                } catch { }
                foreach (string rel in j.BackedUp)
                    if (!IsInstallableFile(rel)) backupOk = false;
                foreach (string rel in j.Added)
                    if (!IsInstallableFile(rel)) backupOk = false;
                if (!backupOk) {
                    ErrorLog.Append(baseDir, "CheckUpdateJournal",
                        new InvalidDataException(
                            "Journal backup invalid: " + j.BackupDir));
                    return "আগের আপডেট মাঝপথে থেমে গিয়েছিল এবং backup ফোল্ডারটি"
                        + " ঠিকমতো পাওয়া যাচ্ছে না। কোনো ফাইল মোছা হয়নি —"
                        + " সফটওয়্যারের ফোল্ডারে " + JournalFileName
                        + " ফাইলটি আছে, সাহায্যের জন্য সেটি পাঠাবেন।";
                }
                var errors = RollbackFiles(baseDir, backupFull,
                    j.BackedUp, j.Added);
                if (errors.Count == 0) {
                    WriteJournal(baseDir, "rolledback", backupFull,
                        j.BackedUp, j.Added);
                    DeleteJournal(baseDir);
                    return "আগের আপডেট মাঝপথে থেমে গিয়েছিল — আগের সংস্করণ"
                        + " ফিরিয়ে আনা হয়েছে। সফটওয়্যারটি বন্ধ করে আবার"
                        + " চালু করুন। Backup ফোল্ডারটি রাখা আছে: "
                        + backupFull;
                }
                ErrorLog.Append(baseDir, "CheckUpdateJournal",
                    new InvalidDataException(
                        "Rollback incomplete: "
                        + string.Join(", ", errors.ToArray())));
                return "আগের আপডেট মাঝপথে থেমে গিয়েছিল এবং আগের সংস্করণ"
                    + " পুরোপুরি ফেরত আনা যায়নি। Backup ফোল্ডারটি মোছা"
                    + " হয়নি: " + backupFull
                    + " — সাহায্যের জন্য error-log.txt পাঠাবেন।";
            } catch (Exception ex) {
                ErrorLog.Append(baseDir, "CheckUpdateJournal", ex);
                return "আগের আপডেটের অবস্থা যাচাই করা যায়নি — backup"
                    + " ফোল্ডার মোছা হয়নি। সমস্যা হলে error-log.txt"
                    + " পাঠাবেন।";
            }
        }
        /* Shared rollback: remove added files, restore backed-up
           files (exe last, via rename so a running exe survives).
           Returns per-file errors; empty = fully rolled back. */
        static List<string> RollbackFiles(string baseDir, string backupDir,
            List<string> backedUp, List<string> added)
        {
            var errors = new List<string>();
            string exePath = Path.Combine(baseDir, AppInfo.ExeName);
            string oldExe = exePath + ".old";
            foreach (string rel in added) {
                try {
                    string dest = Path.Combine(baseDir, rel);
                    if (File.Exists(dest)) File.Delete(dest);
                } catch (Exception e2) { errors.Add(rel + ": " + e2.Message); }
            }
            var ordered = new List<string>(backedUp);
            ordered.Sort((a, b) => {
                bool ae = a.Equals(AppInfo.ExeName,
                    StringComparison.OrdinalIgnoreCase);
                bool be = b.Equals(AppInfo.ExeName,
                    StringComparison.OrdinalIgnoreCase);
                return ae == be ? 0 : ae ? 1 : -1;
            });
            foreach (string rel in ordered) {
                try {
                    string dest = Path.Combine(baseDir, rel);
                    string bak = Path.Combine(backupDir, rel);
                    if (rel.Equals(AppInfo.ExeName,
                            StringComparison.OrdinalIgnoreCase)) {
                        if (File.Exists(oldExe)
                                && (!File.Exists(bak) || VerifySha256(
                                    oldExe, Sha256Hex(bak)))) {
                            // .old is exactly the backed-up exe
                            if (File.Exists(dest)) {
                                string failed = dest + ".failed-"
                                    + Guid.NewGuid().ToString("N")
                                        .Substring(0, 8);
                                File.Move(dest, failed);
                                try { File.Move(oldExe, dest); }
                                catch {
                                    try { File.Move(failed, dest); }
                                    catch { }
                                    throw;
                                }
                                try { File.Delete(failed); } catch { }
                            } else File.Move(oldExe, dest);
                        } else if (File.Exists(bak)) {
                            if (File.Exists(dest)) {
                                string failed = dest + ".failed-"
                                    + Guid.NewGuid().ToString("N")
                                        .Substring(0, 8);
                                File.Move(dest, failed);
                                try { File.Copy(bak, dest, false); }
                                catch {
                                    try { File.Move(failed, dest); }
                                    catch { }
                                    throw;
                                }
                                try { File.Delete(failed); } catch { }
                            } else File.Copy(bak, dest, false);
                        } else throw new FileNotFoundException(
                            "backup-এ ফাইল নেই", bak);
                    } else {
                        if (!File.Exists(bak))
                            throw new FileNotFoundException(
                                "backup-এ ফাইল নেই", bak);
                        Directory.CreateDirectory(
                            Path.GetDirectoryName(dest));
                        File.Copy(bak, dest, true);
                    }
                } catch (Exception e2) { errors.Add(rel + ": " + e2.Message); }
            }
            // last resort: exe missing but .old present
            try {
                if (!File.Exists(exePath) && File.Exists(oldExe))
                    File.Move(oldExe, exePath);
            } catch (Exception e2) { errors.Add("exe: " + e2.Message); }
            return errors;
        }

        /* Safe update swap (v0.6.0 C-01, audit C2/C3/M18): whitelist
           first, staging copy + verify, back up ALL files that will
           be replaced into a UNIQUE backup folder (a previous
           backup is never overwritten), journal, then swap exe-last.
           Any failure rolls everything back; a power cut mid-swap is
           rolled back at next startup from the journal. User data
           is never touched (not on the whitelist).
           beforeSwapFile (test hook) runs before each file is swapped. */
        public static void ApplyUpdate(string srcDir, string baseDir,
            string backupDir, Action<string> beforeSwapFile)
        {
            if (string.IsNullOrEmpty(srcDir)
                    || !File.Exists(Path.Combine(srcDir, AppInfo.ExeName)))
                throw new InvalidDataException("Update ফাইলে software পাওয়া যায়নি");
            srcDir = srcDir.TrimEnd(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar);
            var relFiles = new List<string>();
            long totalBytes = 0;
            foreach (string f in Directory.GetFiles(srcDir, "*",
                SearchOption.AllDirectories)) {
                string rel = f.Substring(srcDir.Length)
                    .TrimStart(Path.DirectorySeparatorChar,
                        Path.AltDirectorySeparatorChar);
                string topSeg = rel.Split(Path.DirectorySeparatorChar,
                    Path.AltDirectorySeparatorChar)[0];
                if (rel.Equals("settings.ini", StringComparison.OrdinalIgnoreCase)
                    || topSeg.Equals("data", StringComparison.OrdinalIgnoreCase)
                    || topSeg.StartsWith("backup-", StringComparison.OrdinalIgnoreCase))
                    continue; // user data in zip is ignored, never installed
                if (!IsInstallableFile(rel))
                    throw new InvalidDataException(
                        "Update ফাইলে অনুমোদিত নয় এমন ফাইল আছে (" + rel
                        + ") — আপডেট বন্ধ করা হলো, কোনো ফাইল বদলায়নি।");
                totalBytes += new FileInfo(f).Length;
                if (totalBytes > MaxUncompressedBytes)
                    throw new InvalidDataException(
                        "Update ফাইল অস্বাভাবিক বড় — আপডেট বন্ধ করা হলো।");
                relFiles.Add(rel);
            }
            if (relFiles.Count == 0 || relFiles.Count > MaxZipEntries)
                throw new InvalidDataException("Update ফাইলে software পাওয়া যায়নি");
            // exe last, so a mid-swap failure leaves the old exe in place
            relFiles.Sort((a, b) => {
                bool ae = a.Equals(AppInfo.ExeName, StringComparison.OrdinalIgnoreCase);
                bool be = b.Equals(AppInfo.ExeName, StringComparison.OrdinalIgnoreCase);
                return ae == be ? string.Compare(a, b, StringComparison.OrdinalIgnoreCase)
                    : ae ? 1 : -1;
            });
            // unique backup per attempt: never overwrite a previous one
            if (string.IsNullOrEmpty(backupDir))
                backupDir = Path.Combine(baseDir, "backup-v" + AppInfo.Version);
            if (Directory.Exists(backupDir))
                backupDir = backupDir + "-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-"
                    + Guid.NewGuid().ToString("N").Substring(0, 8);

            string staging = Path.Combine(Path.GetTempPath(),
                "bj-update-apply-" + Guid.NewGuid().ToString("N"));
            var backedUp = new List<string>();  // existed before, in backupDir
            var added = new List<string>();     // did not exist before
            string exePath = Path.Combine(baseDir, AppInfo.ExeName);
            string oldExe = exePath + ".old";
            bool journalWritten = false;
            try {
                // 1) staging copy + verify
                foreach (string rel in relFiles) {
                    string staged = Path.Combine(staging, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(staged));
                    File.Copy(Path.Combine(srcDir, rel), staged, true);
                    if (!VerifySha256(staged, Sha256Hex(Path.Combine(srcDir, rel))))
                        throw new InvalidDataException(
                            "Update ফাইল যাচাই হয়নি: " + rel);
                }
                // 2) back up every file that will be replaced
                Directory.CreateDirectory(backupDir);
                foreach (string rel in relFiles) {
                    string dest = Path.Combine(baseDir, rel);
                    if (File.Exists(dest)) {
                        string bak = Path.Combine(backupDir, rel);
                        Directory.CreateDirectory(Path.GetDirectoryName(bak));
                        File.Copy(dest, bak, true);
                        backedUp.Add(rel);
                    } else added.Add(rel);
                }
                // 3) journal BEFORE the swap: a crash from here on is
                //    rolled back at next startup
                WriteJournal(baseDir, "swapping", backupDir, backedUp, added);
                journalWritten = true;
                // 4) swap
                foreach (string rel in relFiles) {
                    if (beforeSwapFile != null) beforeSwapFile(rel);
                    string dest = Path.Combine(baseDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    if (rel.Equals(AppInfo.ExeName,
                        StringComparison.OrdinalIgnoreCase)
                        && File.Exists(dest)) {
                        // running exe cannot be overwritten, but can be renamed
                        if (File.Exists(oldExe)) File.Delete(oldExe);
                        File.Move(dest, oldExe);
                    }
                    File.Copy(Path.Combine(staging, rel), dest, true);
                }
                // 5) verify the installed exe matches the staged one
                if (!File.Exists(exePath) || !VerifySha256(exePath,
                    Sha256Hex(Path.Combine(staging, AppInfo.ExeName))))
                    throw new InvalidDataException(
                        "নতুন software ঠিকমতো বসেনি।");
                // success: mark complete first, then remove the
                // journal — if removal fails, startup just cleans it
                // up instead of rolling back a good update
                WriteJournal(baseDir, "complete", backupDir, backedUp, added);
                DeleteJournal(baseDir);
            } catch (Exception ex) {
                // rollback: restore backups, remove added, restore exe
                var errors = journalWritten
                    ? RollbackFiles(baseDir, backupDir, backedUp, added)
                    : new List<string>();
                if (journalWritten && errors.Count == 0) {
                    try {
                        WriteJournal(baseDir, "rolledback", backupDir,
                            backedUp, added);
                        DeleteJournal(baseDir);
                    } catch { }
                }
                // rollback incomplete: journal + backup stay, so the
                // next startup retries instead of running mixed files
                string msg = "আপডেট হয়নি (" + ex.Message + ")। "
                    + (errors.Count == 0 && File.Exists(exePath)
                        ? "আগের সংস্করণই ঠিকমতো চলবে।"
                        : "আগের সংস্করণ backup ফোল্ডারে আছে: " + backupDir);
                if (errors.Count > 0)
                    msg += " কিছু ফাইল ফেরত আনা যায়নি: "
                        + string.Join(", ", errors.ToArray())
                        + " — সফটওয়্যার আবার চালু করলে ফেরত আনার চেষ্টা হবে।";
                throw new InvalidDataException(msg, ex);
            } finally {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
                catch { }
            }
        }

        /* After a successful update + restart, old .old exe and all
           but the newest backup-v* folder are clutter (m-18). The
           newest backup is always kept for manual rescue, a
           journal-referenced backup and the .old exe are kept while
           a journal exists, and nothing is deleted while an update
           is running (audit M18). Never throws. */
        public static int CleanupOldBackups(string baseDir)
        {
            int removed = 0;
            try {
                if (UpdateGuard.IsRunning) return 0;
                Journal journal = null;
                try { journal = ReadJournal(baseDir); } catch { }
                string journalBackup = journal == null ? ""
                    : Path.GetFileName((journal.BackupDir ?? "")
                        .TrimEnd(Path.DirectorySeparatorChar,
                            Path.AltDirectorySeparatorChar));
                if (journal == null) {
                    string oldExe = Path.Combine(baseDir,
                        AppInfo.ExeName + ".old");
                    if (File.Exists(oldExe)) { File.Delete(oldExe); removed++; }
                }
                var backups = new List<string>(
                    Directory.GetDirectories(baseDir, "backup-v*"));
                backups.Sort((a, b) => Directory.GetLastWriteTime(b)
                    .CompareTo(Directory.GetLastWriteTime(a)));
                for (int i = 1; i < backups.Count; i++) {
                    if (journalBackup.Length > 0 && string.Equals(
                            Path.GetFileName(backups[i]), journalBackup,
                            StringComparison.OrdinalIgnoreCase))
                        continue; // journal-related: never delete
                    try { Directory.Delete(backups[i], true); removed++; }
                    catch { }
                }
            } catch { }
            return removed;
        }
    }

    // ---------- FFmpeg argument building (pure, testable) ----------
    public static class FfmpegArgs
    {
        static string Q(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }
        static string Num(double v)
        { return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }

        public static string BuildProbeDuration(string inputVideo)
        { return "-i " + Q(inputVideo); } // parse Duration from stderr
    }
}
