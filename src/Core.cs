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
        public const string Version = "0.5.1";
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
        /* Trim text with … until measure(text) <= maxWidth. */
        public static string Ellipsize(string text, Func<string, float> measure, float maxWidth)
        {
            if (text == null) return "";
            if (measure(text) <= maxWidth) return text;
            string t = text.TrimEnd();
            while (t.Length > 1 && measure(t + "…") > maxWidth)
                t = t.Substring(0, t.Length - 1).TrimEnd();
            return t + "…";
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

    public static class Catalog
    {
        static FieldDef[] NewsFields(string kicker, string h1, string h2, string sub, string h3 = null)
        {
            var list = new List<FieldDef> {
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী"),
                new FieldDef("kicker", "ক্যাটাগরি লেবেল", kicker),
                new FieldDef("h1", "শিরোনাম লাইন ১", h1),
                new FieldDef("h2", "শিরোনাম লাইন ২", h2) };
            if (h3 != null) list.Add(new FieldDef("h3", "শিরোনাম লাইন ৩", h3));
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
                    "বিষয় এখানে বসবে  ।  প্রধান আলোচক: নাম এখানে বসবে")),
            new TypeDef("training", "প্রশিক্ষণ কর্মশালা", "card", "কর্মসূচি",
                NewsFields("প্রশিক্ষণ", "প্রশিক্ষণ কর্মশালা", "",
                    "তারিখ ও স্থান এখানে বসবে  ।  প্রশিক্ষক: নাম এখানে বসবে")),
            new TypeDef("iftar", "ইফতার মাহফিল", "card", "কর্মসূচি",
                NewsFields("ইফতার মাহফিল", "ইফতার ও দোয়া", "মাহফিল অনুষ্ঠিত",
                    "স্থানের নাম এখানে বসবে  ।  প্রধান অতিথি: নাম এখানে বসবে")),
            new TypeDef("sports", "ক্রীড়া প্রতিযোগিতা", "card", "কর্মসূচি",
                NewsFields("ক্রীড়া", "ক্রীড়া প্রতিযোগিতা", "ফাইনাল ও পুরস্কার বিতরণ",
                    "স্থানের নাম এখানে বসবে")),
            new TypeDef("cultural", "সাংস্কৃতিক অনুষ্ঠান", "card", "কর্মসূচি",
                NewsFields("সাংস্কৃতিক অনুষ্ঠান", "সাংস্কৃতিক অনুষ্ঠান", "",
                    "পরিবেশনায়: দলের নাম এখানে বসবে  ।  স্থান এখানে বসবে")),
            new TypeDef("tree", "বৃক্ষরোপণ/পরিচ্ছন্নতা", "card", "কর্মসূচি",
                NewsFields("অভিযান", "বৃক্ষরোপণ ও পরিচ্ছন্নতা", "অভিযান",
                    "স্থানের নাম এখানে বসবে")),
            new TypeDef("blood", "রক্তদান কর্মসূচি", "card", "কর্মসূচি",
                NewsFields("রক্তদান", "স্বেচ্ছায় রক্তদান", "কর্মসূচি",
                    "তারিখ ও স্থান এখানে বসবে")),
            new TypeDef("scholarship", "বৃত্তি/পুরস্কার", "card", "কর্মসূচি",
                NewsFields("বৃত্তি ও পুরস্কার", "মেধাবী শিক্ষার্থীদের", "বৃত্তি প্রদান",
                    "প্রধান অতিথি: নাম এখানে বসবে")),
            new TypeDef("welcome", "স্বাগতম/সংবর্ধনা", "card", "কর্মসূচি",
                NewsFields("স্বাগতম", "স্বাগতম ও সংবর্ধনা", "",
                    "নাম এখানে বসবে  ।  পদবি এখানে বসবে")),
            new TypeDef("farewell", "বিদায় সংবর্ধনা", "card", "কর্মসূচি",
                NewsFields("বিদায় সংবর্ধনা", "বিদায় সংবর্ধনা", "",
                    "নাম এখানে বসবে  ।  দীর্ঘদিনের অবদানের জন্য কৃতজ্ঞতা (নমুনা লেখা)")),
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
                new FieldDef("sub", "শুভেচ্ছা লাইন", "নতুন দায়িত্ব পাওয়ায় আন্তরিক শুভেচ্ছা"),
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
            // ভিডিও (12 designs, v0.4.0)
            new TypeDef("video-square", "ভিডিও বর্গ প্যানেল (১:১)", "video", "ভিডিও",
                new FieldDef("quote1", "উক্তি (প্রথম লাইন)", "“বক্তব্যের মূল উক্তি এখানে বসবে,"),
                new FieldDef("quote2", "উক্তি (দ্বিতীয় লাইন)", "দ্বিতীয় লাইন এখানে বসবে”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-vertical", "ভিডিও রিলস (৯:১৬)", "video", "ভিডিও",
                new FieldDef("headline", "শিরোনাম", "ভিডিওর শিরোনাম এখানে বসবে"),
                new FieldDef("headline2", "শিরোনাম লাইন ২", "দ্বিতীয় লাইন এখানে বসবে"),
                new FieldDef("quote1", "উক্তি", "“বক্তব্যের মূল উক্তি এখানে বসবে”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)")) { HasPhoto = false },
            new TypeDef("video-wide", "ওয়াইডস্ক্রিন প্যাকেজ (১৬:৯)", "video", "ভিডিও",
                new FieldDef("programme", "কর্মসূচির নাম (টাইটেল কার্ডে)", "কর্মসূচির নাম এখানে বসবে"),
                new FieldDef("name", "নাম (লোয়ার থার্ডে)", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-wide-news", "ওয়াইডস্ক্রিন সংবাদ (১৬:৯)", "video", "ভিডিও",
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
                new FieldDef("quote1", "উক্তি লাইন ১", "বড় উক্তি এখানে বসবে,"),
                new FieldDef("quote2", "উক্তি লাইন ২", "তিন লাইন পর্যন্ত"),
                new FieldDef("quote3", "উক্তি লাইন ৩", "সুন্দরভাবে সাজানো”"),
                new FieldDef("name", "নাম", "নাম এখানে বসবে"),
                new FieldDef("title", "পদবি", title: true),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)")) { HasPhoto = false },
            new TypeDef("video-live", "লাইভ ফ্রেম (১৬:৯)", "video", "ভিডিও",
                new FieldDef("programme", "কর্মসূচির নাম", "কর্মসূচির নাম এখানে বসবে"),
                new FieldDef("date", "তারিখ (ক্যালেন্ডার থেকে বাছুন)"),
                new FieldDef("place", "স্থান", "বাঁশখালী")) { HasPhoto = false },
            new TypeDef("video-press", "প্রেস ব্রিফিং (১৬:৯)", "video", "ভিডিও",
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
            if (id == "quote-square") return "quote";
            if (id == "notice") return "notice-meeting";
            foreach (var t in Types) if (t.Id == id) return id;
            return "programme";
        }
        public static bool IsLegacyLandscape(string id)
        {
            return id == "programme" || id == "quote" || id == "quote-square"
                || id == "condolence" || id == "congratulations"
                || id == "greetings" || id == "invitation";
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
        /* Cache-busting: raw.githubusercontent/CDN and WinINet can serve a
           stale manifest, making update check wrongly say "latest"
           (seen on user PC v0.4.0 vs manifest v0.5.0). Unique query +
           no-cache headers force a fresh copy every check. */
        public static string CacheBustUrl(string url)
        {
            string sep = url.Contains("?") ? "&" : "?";
            return url + sep + "t=" +
                DateTime.UtcNow.Ticks.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
        }
        public static void SetNoCacheHeaders(WebClient wc)
        {
            wc.Headers[HttpRequestHeader.UserAgent] =
                "BanshkhaliJamaatMediaStudio/" + AppInfo.Version;
            wc.Headers[HttpRequestHeader.CacheControl] = "no-cache, no-store";
            wc.Headers[HttpRequestHeader.Pragma] = "no-cache";
        }
        public static UpdateManifest FetchManifest(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var wc = new WebClient()) {
                SetNoCacheHeaders(wc);
                string json = wc.DownloadString(CacheBustUrl(url));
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
