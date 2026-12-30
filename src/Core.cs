using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace BanshkhaliJamaatStudio
{
    /* Core logic: organisations, settings, title (পদবি) store, projects,
       recent list, update mechanism, FFmpeg argument building.
       Free of WinForms/Drawing so it can be tested headlessly. */

    public static class AppInfo
    {
        public const string Version = "0.1.1";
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

    // ---------- settings.ini ----------
    public static class IniFile
    {
        public static Dictionary<string, string> Load(string path)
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
            foreach (var kv in d) lines.Add(kv.Key + "=" + kv.Value);
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllLines(path, lines.ToArray(), Encoding.UTF8);
        }
        public static string Get(Dictionary<string, string> d, string key, string fallback)
        { string v; return d.TryGetValue(key, out v) && v.Length > 0 ? v : fallback; }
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
        public List<TitleEntry> ForOrg(int org)
        { return org == 0 ? Org0 : org == 1 ? Org1 : Org2; }
    }

    public static class JsonStore
    {
        public static void Save<T>(string path, T obj)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var ser = new DataContractJsonSerializer(typeof(T));
            using (var fs = File.Create(path)) ser.WriteObject(fs, obj);
        }
        public static T Load<T>(string path) where T : class, new()
        {
            try {
                if (!File.Exists(path)) return null;
                var ser = new DataContractJsonSerializer(typeof(T));
                using (var fs = File.OpenRead(path)) return (T)ser.ReadObject(fs);
            } catch { return null; }
        }
    }

    public static class TitleStore
    {
        /* Load titles, seeding a fresh store or merging an existing one
           (e.g. from v0.1.0) with the current default lists: missing seeded
           titles are added in default order, names/photos/titles the user
           already entered are preserved, duplicates are removed, user-added
           titles keep their place before the final সদস্য, and সদস্য always
           ends last. */
        public static TitleStoreData LoadOrSeed(string path)
        {
            var data = JsonStore.Load<TitleStoreData>(path);
            if (data == null) data = new TitleStoreData();
            bool changed = false;
            for (int org = 0; org < 3; org++) {
                var merged = MergeOrg(data.ForOrg(org), Orgs.DefaultTitles(org));
                if (!SameList(data.ForOrg(org), merged)) changed = true;
                if (org == 0) data.Org0 = merged;
                else if (org == 1) data.Org1 = merged;
                else data.Org2 = merged;
            }
            if (changed) JsonStore.Save(path, data);
            return data;
        }

        static List<TitleEntry> MergeOrg(List<TitleEntry> existing, List<string> defaults)
        {
            var byTitle = new Dictionary<string, TitleEntry>();
            var extras = new List<TitleEntry>();
            foreach (var e in existing) {
                if (e == null || string.IsNullOrEmpty(e.Title)) continue;
                TitleEntry kept;
                if (byTitle.TryGetValue(e.Title, out kept)) {
                    // duplicate: keep any user data the first copy lacks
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
                if (t == "সদস্য") continue; // appended after user extras
                TitleEntry e;
                result.Add(byTitle.TryGetValue(t, out e) ? e : new TitleEntry { Title = t });
            }
            result.AddRange(extras);
            TitleEntry member;
            result.Add(byTitle.TryGetValue("সদস্য", out member)
                ? member : new TitleEntry { Title = "সদস্য" });
            return result;
        }

        static bool SameList(List<TitleEntry> a, List<TitleEntry> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (a[i].Title != b[i].Title || (a[i].Name ?? "") != (b[i].Name ?? "")
                    || (a[i].PhotoPath ?? "") != (b[i].PhotoPath ?? "")) return false;
            return true;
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
    { [DataMember] public List<RecentEntry> Items = new List<RecentEntry>(); }

    public static class RecentStore
    {
        public static void Add(string storePath, string projectPath, string label)
        {
            var data = JsonStore.Load<RecentData>(storePath) ?? new RecentData();
            data.Items.RemoveAll(r => string.Equals(r.Path, projectPath, StringComparison.OrdinalIgnoreCase));
            data.Items.Insert(0, new RecentEntry {
                Path = projectPath, Label = label,
                When = DateTime.Now.ToString("yyyy-MM-dd HH:mm") });
            while (data.Items.Count > 12) data.Items.RemoveAt(data.Items.Count - 1);
            JsonStore.Save(storePath, data);
        }
        public static List<RecentEntry> List(string storePath)
        {
            var data = JsonStore.Load<RecentData>(storePath);
            return data == null ? new List<RecentEntry>() : data.Items;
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
        public static int CompareVersions(string a, string b)
        {
            var pa = (a ?? "0").Split('.'); var pb = (b ?? "0").Split('.');
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++) {
                int va = 0, vb = 0;
                if (i < pa.Length) int.TryParse(pa[i], out va);
                if (i < pb.Length) int.TryParse(pb[i], out vb);
                if (va != vb) return va.CompareTo(vb);
            }
            return 0;
        }
        public static UpdateManifest ParseManifest(string json)
        {
            var ser = new DataContractJsonSerializer(typeof(UpdateManifest));
            using (var ms = new MemoryStream(Encoding.UTF8.GetBytes(json))) {
                var m = (UpdateManifest)ser.ReadObject(ms);
                if (m == null || string.IsNullOrEmpty(m.version) || string.IsNullOrEmpty(m.zipUrl))
                    throw new InvalidDataException("Update তথ্য ঠিক নেই");
                return m;
            }
        }
        public static UpdateManifest FetchManifest(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient()) {
                wc.Headers[HttpRequestHeader.UserAgent] = "BanshkhaliJamaatMediaStudio/" + AppInfo.Version;
                string json = wc.DownloadString(url);
                return ParseManifest(json);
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
            if (string.IsNullOrEmpty(expectedHex)) return false;
            return string.Equals(Sha256Hex(path), expectedHex.Trim(),
                StringComparison.OrdinalIgnoreCase);
        }
        /* Extract update zip into staging; returns folder containing exe. */
        public static string ExtractUpdate(string zipPath, string stagingDir)
        {
            if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
            Directory.CreateDirectory(stagingDir);
            ZipFile.ExtractToDirectory(zipPath, stagingDir);
            foreach (string f in Directory.GetFiles(stagingDir, AppInfo.ExeName, SearchOption.AllDirectories))
                return Path.GetDirectoryName(f);
            throw new InvalidDataException("Update ফাইলে software পাওয়া যায়নি");
        }
    }

    // ---------- FFmpeg argument building (pure, testable) ----------
    public static class FfmpegArgs
    {
        static string Q(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }
        static string Num(double v)
        { return v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture); }

        /* Video package export: footage scaled/cropped into the top area of
           the design frame; a pre-rendered transparent overlay PNG (panel,
           logo bug, chip, texts) is composited over it. Audio loudnorm. */
        public static string BuildVideoExport(
            string inputVideo, string overlayPng, string outputMp4,
            int outW, int outH, int footX, int footY, int footW, int footH,
            double trimStart, double trimEnd, bool hasAudio, bool smallUpload)
        {
            var sb = new StringBuilder();
            sb.Append("-y ");
            if (trimStart > 0.01) sb.Append("-ss ").Append(Num(trimStart)).Append(' ');
            if (trimEnd > trimStart + 0.1)
                sb.Append("-t ").Append(Num(trimEnd - trimStart)).Append(' ');
            sb.Append("-i ").Append(Q(inputVideo)).Append(' ');
            sb.Append("-loop 1 -i ").Append(Q(overlayPng)).Append(' ');
            sb.Append("-filter_complex \"");
            sb.Append("[0:v]scale=").Append(footW).Append(':').Append(footH)
              .Append(":force_original_aspect_ratio=increase,crop=")
              .Append(footW).Append(':').Append(footH)
              .Append(",fps=30,setsar=1[foot];");
            sb.Append("color=c=0x0B4B29:s=").Append(outW).Append('x').Append(outH)
              .Append(":r=30[bg];");
            sb.Append("[bg][foot]overlay=").Append(footX).Append(':').Append(footY).Append(":shortest=1[base];");
            sb.Append("[base][1:v]overlay=0:0:shortest=1,format=yuv420p[vout]\" ");
            sb.Append("-map \"[vout]\" ");
            if (hasAudio) {
                sb.Append("-map 0:a? -af \"loudnorm=I=-14:TP=-1.5:LRA=11\" ")
                  .Append("-c:a aac -b:a 160k -ar 48000 ");
            } else sb.Append("-an ");
            sb.Append("-c:v libx264 -preset ").Append(smallUpload ? "veryfast" : "medium")
              .Append(" -crf ").Append(smallUpload ? "26" : "21")
              .Append(" -profile:v high -movflags +faststart ");
            sb.Append(Q(outputMp4));
            return sb.ToString();
        }

        public static string BuildProbeDuration(string inputVideo)
        { return "-i " + Q(inputVideo); } // parse Duration from stderr
    }
}
