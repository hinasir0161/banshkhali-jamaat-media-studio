using System;
using System.Collections.Generic;
using System.IO;
using BanshkhaliJamaatStudio;

class Harness
{
    static int _pass, _fail;
    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS " : "FAIL ") + name);
        if (ok) _pass++; else _fail++;
    }
    static int Main(string[] args)
    {
        string dir = Path.Combine(Path.GetTempPath(), "bj-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);

        // org names exact
        Check("org0 name", Orgs.Names[0] == "বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী পৌরসভা");
        Check("org1 name", Orgs.Names[1] == "বাংলাদেশ জামায়াতে ইসলামী, বাঁশখালী");
        Check("org2 name", Orgs.Names[2] == "যুব বিভাগ, বাঁশখালী পৌরসভা");

        // titles seeded, names/photos blank
        string titlesPath = Path.Combine(dir, "titles.json");
        var titles = TitleStore.LoadOrSeed(titlesPath);
        Check("org0 titles seeded 24", titles.Org0.Count == 24);
        Check("org1 titles seeded 23", titles.Org1.Count == 23);
        Check("org2 titles seeded 40", titles.Org2.Count == 40);
        bool allBlank = true;
        foreach (var list in new[] { titles.Org0, titles.Org1, titles.Org2 })
            foreach (var e in list) if (e.Name.Length > 0 || e.PhotoPath.Length > 0) allBlank = false;
        Check("no prefilled names/photos", allBlank);
        Check("org0 first title আমীর", titles.Org0[0].Title == "আমীর");
        Check("youth সহ-সভাপতি second", titles.Org2[1].Title == "সহ-সভাপতি");
        Check("সদস্য last all orgs", titles.Org0[23].Title == "সদস্য"
            && titles.Org1[22].Title == "সদস্য" && titles.Org2[39].Title == "সদস্য");
        Check("common before সদস্য", titles.Org0[22].Title == "সঞ্চালক"
            && titles.Org2[38].Title == "সঞ্চালক");
        Check("no duplicate titles", new HashSet<string>(
            titles.Org2.ConvertAll(e => e.Title)).Count == 40);

        // title edit persistence
        titles.Org0[0].Name = "পরীক্ষা নাম";
        titles.Org0.Add(new TitleEntry { Title = "নতুন পদবি" });
        JsonStore.Save(titlesPath, titles);
        var reloaded = TitleStore.LoadOrSeed(titlesPath);
        Check("title name persists", reloaded.Org0[0].Name == "পরীক্ষা নাম");
        Check("added title persists", reloaded.Org0.Count == 25);
        Check("added title before সদস্য", reloaded.Org0[23].Title == "নতুন পদবি"
            && reloaded.Org0[24].Title == "সদস্য");

        // migration from v0.1.0-format titles.json (old seed lists,
        // one filled name/photo, one user-added title, one duplicate)
        string migPath = Path.Combine(dir, "titles-v010.json");
        var old = new TitleStoreData();
        foreach (string t in new[] { "আমীর", "নায়েবে আমীর", "সেক্রেটারি",
            "যুগ্ম সেক্রেটারি", "সাংগঠনিক সম্পাদক", "বায়তুলমাল সম্পাদক",
            "প্রচার সম্পাদক", "শ্রম সম্পাদক", "ওলামা সম্পাদক",
            "শিক্ষা ও গবেষণা সম্পাদক", "যুব সম্পাদক",
            "সংসদ সদস্য, চট্টগ্রাম-১৬ (বাঁশখালী)", "প্রধান অতিথি",
            "বিশেষ অতিথি", "সভাপতি", "সঞ্চালক" })
            old.Org0.Add(new TitleEntry { Title = t });
        old.Org0[0].Name = "আগের নাম"; old.Org0[0].PhotoPath = @"D:\ছবি\amir.jpg";
        old.Org0.Add(new TitleEntry { Title = "আমার নিজের পদবি", Name = "নিজের নাম" });
        old.Org0.Add(new TitleEntry { Title = "আমীর" }); // duplicate
        foreach (string t in new[] { "আমীর", "নায়েবে আমীর", "সেক্রেটারি",
            "সহকারী সেক্রেটারি", "সংসদ সদস্য, চট্টগ্রাম-১৬ (বাঁশখালী)",
            "প্রধান অতিথি", "বিশেষ অতিথি", "সভাপতি", "সঞ্চালক" })
            old.Org1.Add(new TitleEntry { Title = t });
        foreach (string t in new[] { "সভাপতি", "সাংস্কৃতিক সম্পাদক",
            "সংসদ সদস্য, চট্টগ্রাম-১৬ (বাঁশখালী)", "প্রধান অতিথি",
            "বিশেষ অতিথি", "সঞ্চালক" })
            old.Org2.Add(new TitleEntry { Title = t });
        old.Org2[1].Name = "সাংস্কৃতিক নাম";
        JsonStore.Save(migPath, old);
        var mig = TitleStore.LoadOrSeed(migPath);
        Check("migration org0 count 25 (24 seed + 1 own)", mig.Org0.Count == 25);
        Check("migration org1 count 23", mig.Org1.Count == 23);
        Check("migration org2 count 40", mig.Org2.Count == 40);
        Check("migration name/photo preserved", mig.Org0[0].Name == "আগের নাম"
            && mig.Org0[0].PhotoPath == @"D:\ছবি\amir.jpg");
        Check("migration own title preserved before সদস্য",
            mig.Org0[23].Title == "আমার নিজের পদবি" && mig.Org0[23].Name == "নিজের নাম"
            && mig.Org0[24].Title == "সদস্য");
        Check("migration no duplicates", new HashSet<string>(
            mig.Org0.ConvertAll(e => e.Title)).Count == 25);
        Check("migration youth name kept at new position",
            mig.Org2[19].Title == "সাংস্কৃতিক সম্পাদক" && mig.Org2[19].Name == "সাংস্কৃতিক নাম");
        Check("migration সদস্য last all", mig.Org1[22].Title == "সদস্য"
            && mig.Org2[39].Title == "সদস্য");
        var mig2 = TitleStore.LoadOrSeed(migPath); // idempotent
        Check("migration idempotent", mig2.Org0.Count == 25 && mig2.Org2.Count == 40
            && mig2.Org0[0].Name == "আগের নাম");

        // settings roundtrip with Bengali
        string iniPath = Path.Combine(dir, "settings.ini");
        var settings = new Dictionary<string, string> {
            { "PageName0", "জামায়াতে ইসলামী, বাঁশখালী পৌরসভা" },
            { "DefaultOrg", "2" }, { "SaveFolder", @"D:\ছবি" } };
        IniFile.Save(iniPath, settings);
        var loaded = IniFile.Load(iniPath);
        Check("settings Bengali roundtrip", loaded["PageName0"] == "জামায়াতে ইসলামী, বাঁশখালী পৌরসভা");
        Check("settings folder roundtrip", loaded["SaveFolder"] == @"D:\ছবি");

        // project roundtrip
        string projPath = Path.Combine(dir, "test.bjstudio");
        var proj = new ProjectData { Module = "card", Type = "quote", Org = 2, PhotoZoom = 1.5 };
        proj.Fields["quote1"] = "উক্তি পরীক্ষা";
        proj.Fields["title"] = "সভাপতি";
        JsonStore.Save(projPath, proj);
        var proj2 = JsonStore.Load<ProjectData>(projPath);
        Check("project roundtrip", proj2 != null && proj2.Type == "quote" && proj2.Org == 2
            && proj2.Fields["quote1"] == "উক্তি পরীক্ষা" && Math.Abs(proj2.PhotoZoom - 1.5) < 0.001);

        // recent store
        string recentPath = Path.Combine(dir, "recent.json");
        RecentStore.Add(recentPath, projPath, "বক্তব্য কার্ড");
        RecentStore.Add(recentPath, projPath, "বক্তব্য কার্ড");
        Check("recent dedupe", RecentStore.List(recentPath).Count == 1);

        // update manifest + version compare
        var m = UpdateCore.ParseManifest(
            "{\"version\":\"0.3.0\",\"zipUrl\":\"https://example.com/x.zip\",\"sha256\":\"abc\",\"notes\":\"নতুন\"}");
        Check("manifest parse", m.version == "0.3.0" && m.notes == "নতুন");
        Check("version compare newer", UpdateCore.CompareVersions("0.3.0", "0.2.0") > 0);
        Check("version compare same", UpdateCore.CompareVersions("0.1.0", "0.1.0") == 0);
        Check("manifest url real repo", AppInfo.DefaultManifestUrl ==
            "https://raw.githubusercontent.com/hinasir0161/banshkhali-jamaat-media-studio/main/update.json");

        // sha256 verify
        string f = Path.Combine(dir, "f.bin");
        File.WriteAllBytes(f, new byte[] { 1, 2, 3, 4 });
        string sha = UpdateCore.Sha256Hex(f);
        Check("sha256 verify ok", UpdateCore.VerifySha256(f, sha));
        Check("sha256 verify reject", !UpdateCore.VerifySha256(f, "00" + sha.Substring(2)));

        // ffmpeg args
        string vargs = FfmpegArgs.BuildVideoExport("in.mp4", "ov.png", "out.mp4",
            1080, 1080, 0, 0, 1080, 669, 2, 12, true, false);
        Check("ffmpeg trim", vargs.Contains("-ss 2") && vargs.Contains("-t 10"));
        Check("ffmpeg loudnorm", vargs.Contains("loudnorm=I=-14"));
        Check("ffmpeg faststart", vargs.Contains("+faststart"));
        Check("ffmpeg overlay", vargs.Contains("overlay=0:0"));
        string vargs2 = FfmpegArgs.BuildVideoExport("in.mp4", "ov.png", "out.mp4",
            1080, 1920, 0, 430, 1080, 1080, 0, 0, false, true);
        Check("ffmpeg vertical no-audio small", vargs2.Contains("-an") && vargs2.Contains("-crf 26")
            && vargs2.Contains("overlay=0:430"));
        if (args.Length > 0 && args[0] == "--print-video-args")
            Console.WriteLine("ARGS:" + FfmpegArgs.BuildVideoExport(
                args[1], args[2], args[3], 1080, 1080, 0, 0, 1080, 669, 0, 0, true, false));


        // v0.2.0 catalog: 30 square designs + landscape thumb/title + video + notice
        Check("version 0.5.1", AppInfo.Version == "0.5.1");
        Check("cache-bust url", UpdateCore.CacheBustUrl("https://x/update.json").StartsWith("https://x/update.json?t=") && UpdateCore.CacheBustUrl("https://x/u?a=1").Contains("&t="));
        Check("catalog total 52", Catalog.Types.Length == 52);
        int news=0, prog=0, card=0, thumb=0, video=0, notice=0;
        var ids = new HashSet<string>();
        bool defaultsOk = true;
        foreach (var t in Catalog.Types) {
            ids.Add(t.Id);
            if (t.Group=="সংবাদ") news++; else if (t.Group=="কর্মসূচি") prog++;
            else if (t.Group=="কার্ড") card++; else if (t.Group=="থাম্বনেইল") thumb++;
            else if (t.Group=="ভিডিও") video++; else if (t.Group=="বিজ্ঞপ্তি") notice++;
            foreach (var fd in t.Fields) if (fd.Key.Length==0 || fd.Label.Length==0) defaultsOk=false;
        }
        Check("groups 10/10/7/5/12/8", news==10 && prog==10 && card==7 && thumb==5 && video==12 && notice==8);
        Check("30 square designs", news+prog+card+3 == 30);
        Check("unique ids", ids.Count == 52);
        Check("field keys/labels present", defaultsOk);
        Check("thumbnails 4 sizes present", ids.Contains("thumbnail") && ids.Contains("thumbnail-square")
            && ids.Contains("thumbnail-portrait") && ids.Contains("thumbnail-reels"));
        Check("old quote-square maps to quote", Catalog.MapOldId("quote-square")=="quote"
            && Catalog.ById("quote-square").Id=="quote");
        Check("legacy landscape detected", Catalog.IsLegacyLandscape("programme")
            && Catalog.IsLegacyLandscape("invitation") && !Catalog.IsLegacyLandscape("news"));
        Check("unknown id safe fallback", Catalog.ById("no-such").Id=="programme");
        bool newsFields=false;
        foreach (var fd in Catalog.ById("news").Fields)
            if (fd.Key=="h2" && fd.Default=="পরিদর্শন করলেন") newsFields=true;
        Check("news demo defaults", newsFields);
        bool titleDropdown=false;
        foreach (var fd in Catalog.ById("news").Fields) if (fd.IsTitle) titleDropdown=true;
        Check("news has পদবি dropdown field", titleDropdown);


        // v0.3.0 Bengali date picker formatting
        var wed = new DateTime(2026, 12, 30);
        Check("bengali date format", BengaliDate.Format(wed) == "বুধবার, ৩০ ডিসেম্বর ২০২৬");
        Check("bengali digits", BengaliDate.Digits("2027") == "২০২৭");
        Check("iso roundtrip", BengaliDate.ToIso(wed) == "2026-12-30"
            && BengaliDate.Display("2026-12-30") == "বুধবার, ৩০ ডিসেম্বর ২০২৬");
        Check("legacy date text passes through",
            BengaliDate.Display("তারিখ এখানে বসবে") == "তারিখ এখানে বসবে");
        Check("empty date empty", BengaliDate.Display("") == "");
        Check("friday format", BengaliDate.Format(new DateTime(2027, 1, 1))
            == "শুক্রবার, ১ জানুয়ারি ২০২৭");

        // v0.3.0 auto-fit helpers
        Check("fit choose size shrinks",
            TextFit.ChooseSize(sz => sz > 40 ? 3 : 2, 66, 36, 2) == 40);
        Check("fit choose size min floor",
            TextFit.ChooseSize(sz => 5, 66, 36, 2) == 36);
        Check("fit choose size keeps start",
            TextFit.ChooseSize(sz => 1, 66, 36, 2) == 66);
        string ell = TextFit.Ellipsize("abcdefghij", t => t.Length * 10, 55);
        Check("ellipsize fits", ell.Length * 10 <= 55 && ell.EndsWith("…"));
        Check("ellipsize short unchanged",
            TextFit.Ellipsize("abc", t => t.Length * 10, 55) == "abc");

        // v0.3.0 field limits, hints, date fields
        bool allMeta = true; int dateFields = 0;
        foreach (var t in Catalog.Types) foreach (var fd in t.Fields) {
            if (fd.IsDate) { dateFields++; if (fd.Key != "date") allMeta = false; }
            else if (!fd.IsTitle && fd.MaxLen <= 0) allMeta = false;
            if (fd.Hint == null || fd.Hint.Length == 0) allMeta = false;
        }
        Check("all fields have limit+hint or date", allMeta);
        Check("date picker fields present (news20+cards3+video12+notices8)",
            dateFields == 43);
        int hLimit = 0, nameLimit = 0, chipLimit = 0, bodyLimit = 0, thumbLimit = 0;
        foreach (var fd in Catalog.ById("news").Fields) {
            if (fd.Key == "h1") hLimit = fd.MaxLen;
            if (fd.Key == "name") nameLimit = fd.MaxLen;
        }
        foreach (var fd in Catalog.ById("thumbnail-square").Fields) {
            if (fd.Key == "chip") chipLimit = fd.MaxLen;
            if (fd.Key == "t1") thumbLimit = fd.MaxLen;
        }
        foreach (var fd in Catalog.ById("notice-meeting").Fields)
            if (fd.Key == "body1") bodyLimit = fd.MaxLen;
        Check("audit limits 34/40/40/22/1200", hLimit == 34 && nameLimit == 40
            && chipLimit == 40 && thumbLimit == 22 && bodyLimit == 1200);
        bool newsDatePlace = false;
        foreach (var fd in Catalog.ById("news").Fields)
            if (fd.Key == "place") newsDatePlace = true;
        Check("news has separate place field", newsDatePlace);
        // old project with chip field still loads (fields dict preserved)
        var oldProj = new ProjectData { Type = "news" };
        oldProj.Fields["chip"] = "বাঁশখালী, ৫ ডিসেম্বর ২০২৬";
        string oldPath = Path.Combine(dir, "old.bjstudio");
        JsonStore.Save(oldPath, oldProj);
        var oldLoaded = JsonStore.Load<ProjectData>(oldPath);
        Check("old chip project loads", oldLoaded != null
            && oldLoaded.Fields["chip"].Contains("বাঁশখালী"));
        // date in project roundtrip
        var dateProj = new ProjectData { Type = "news" };
        dateProj.Fields["date"] = "2027-01-02";
        string datePath = Path.Combine(dir, "date.bjstudio");
        JsonStore.Save(datePath, dateProj);
        var dateLoaded = JsonStore.Load<ProjectData>(datePath);
        Check("project date preserved", dateLoaded.Fields["date"] == "2027-01-02"
            && BengaliDate.Display(dateLoaded.Fields["date"]) == "শনিবার, ২ জানুয়ারি ২০২৭");


        // ---- v0.4.0 video overhaul ----
        Check("12 video designs", VideoDesigns.Specs.Length == 12);
        Check("wide spec 1920x1080 title/outro",
            VideoDesigns.Spec("video-wide").W == 1920
            && VideoDesigns.Spec("video-wide").TitleOutro);
        Check("portrait spec 1080x1350", VideoDesigns.Spec("video-portrait").H == 1350);
        Check("all video types in catalog", Catalog.ById("video-wide-news").Group == "ভিডিও"
            && Catalog.ById("video-intro").Module == "video"
            && Catalog.ById("video-press").Group == "ভিডিও");
        var clipA = new ClipItem { Path = "a.mp4", Duration = 20, HasAudio = true,
            TrimStart = 2, TrimEnd = 12 };
        var clipB = new ClipItem { Path = "b.mp4", Duration = 8, HasAudio = false,
            TrimStart = 1, Mute = true, Rotate = 90 };
        Check("clip effective duration trim", Math.Abs(clipA.EffectiveDuration - 10) < 0.01
            && Math.Abs(clipB.EffectiveDuration - 7) < 0.01);
        var plan = new VideoExportPlan { DesignId = "video-wide",
            OutputPath = "out.mp4" };
        plan.Clips.Add(clipA); plan.Clips.Add(clipB);
        plan.Layers.Add(new LayerFile("lower", "lower.png", 90, 780, 860, 172));
        plan.Layers.Add(new LayerFile("lowerline", "line.png", 90, 780, 14, 172));
        plan.Layers.Add(new LayerFile("chip", "chip.png", 36, 36, 420, 70));
        plan.Layers.Add(new LayerFile("logo", "logo.png", 1740, 30, 150, 150));
        plan.Layers.Add(new LayerFile("title", "title.png", 0, 0, 1920, 1080));
        plan.Layers.Add(new LayerFile("titlelogo", "tlogo.png", 780, 150, 360, 360));
        plan.Layers.Add(new LayerFile("outro", "outro.png", 0, 0, 1920, 1080));
        plan.Layers.Add(new LayerFile("outrologo", "ologo.png", 780, 150, 360, 360));
        string xargs = FfmpegVideo.BuildExport(plan);
        Check("multi-clip concat n=2 + title/outro concat n=3",
            xargs.Contains("concat=n=2:v=1:a=1") && xargs.Contains("concat=n=3:v=1:a=1"));
        Check("per-clip input trim seek", xargs.Contains("-ss 2 -t 10")
            && xargs.Contains("-ss 1 -t 7"));
        Check("silent clip anullsrc", xargs.Contains("anullsrc"));
        Check("rotate transpose", xargs.Contains("transpose=1"));
        Check("logo flip expression", xargs.Contains("abs(cos(PI*(mod(t\\,9)-8.1)/0.9))"));
        Check("logo shine geq + enable", xargs.Contains("geq=")
            && xargs.Contains("between(mod(t\\,9)\\,7.2\\,8.3)"));
        Check("lower third slide + enable window",
            xargs.Contains("between(t\\,1\\,7)"));
        Check("progress pipe", xargs.Contains("-progress pipe:1"));
        Check("total duration title+main+outro",
            Math.Abs(plan.TotalDuration - 22) < 0.01);
        var plan2 = new VideoExportPlan { DesignId = "video-wide-news",
            OutputPath = "n.mp4" };
        plan2.Clips.Add(new ClipItem { Path = "c.mp4", Duration = 30, HasAudio = true });
        plan2.Layers.Add(new LayerFile("panel", "panel.png", 0, 870, 1920, 210));
        plan2.Layers.Add(new LayerFile("ticker", "ticker.png", 0, 994, 2400, 86));
        plan2.Layers.Add(new LayerFile("logo", "logo.png", 1740, 30, 150, 150));
        string nargs = FfmpegVideo.BuildExport(plan2);
        Check("ticker scroll expression", nargs.Contains("-mod(t*150"));
        Check("panel rise animation", nargs.Contains("pow(1-min(max(t/0.7"));
        plan2.Opt.Animation = false;
        Check("animation off = static overlay",
            !FfmpegVideo.BuildExport(plan2).Contains("abs(cos"));
        // progress / ETA parse
        var st = new FfmpegVideo.ProgressState();
        FfmpegVideo.ParseProgressLine("out_time_ms=5000000", st);
        FfmpegVideo.ParseProgressLine("speed=2.0x", st);
        Check("progress parse time+speed", Math.Abs(st.OutTimeSec - 5) < 0.01
            && Math.Abs(st.Speed - 2.0) < 0.01);
        Check("eta calc", Math.Abs(st.EtaSec(25) - 10) < 0.01);
        Check("eta bengali format", FfmpegVideo.FormatEta(75).Contains("১ মিনিট")
            && FfmpegVideo.FormatEta(-1).Contains("হিসাব হচ্ছে"));
        Check("percent calc", Math.Abs(st.Percent(20) - 25) < 0.01);
        // probe parse
        var probe = FfmpegVideo.ParseProbe(
            "Duration: 00:01:30.50, start: 0.000000\nStream #0:0: Video: h264, 1920x1080\nStream #0:1: Audio: aac\nrotate : 90");
        Check("probe parse", Math.Abs(probe.Duration - 90.5) < 0.01 && probe.HasAudio
            && probe.Width == 1920 && probe.Rotation == 90);
        // old project (no Clips) loads null-safe
        var legacy = new ProjectData { Type = "video-square", VideoPath = "old.mp4",
            TrimStart = 1, TrimEnd = 9 };
        string legacyPath = Path.Combine(dir, "legacy.bjstudio");
        JsonStore.Save(legacyPath, legacy);
        var legacyLoaded = JsonStore.Load<ProjectData>(legacyPath);
        Check("legacy video project loads", legacyLoaded != null
            && legacyLoaded.VideoPath == "old.mp4");
        // clips+options roundtrip
        var vp = new ProjectData { Type = "video-wide" };
        vp.Clips = new List<ClipItem> { clipA, clipB };
        vp.VideoOptions = new VideoOptionsData { Quality = 2, Animation = true,
            LogoPos = 1, TitleDur = 4 };
        string vpPath = Path.Combine(dir, "vp.bjstudio");
        JsonStore.Save(vpPath, vp);
        var vp2 = JsonStore.Load<ProjectData>(vpPath);
        Check("clips+options roundtrip", vp2.Clips != null && vp2.Clips.Count == 2
            && vp2.Clips[1].Mute && vp2.VideoOptions.Quality == 2
            && vp2.VideoOptions.LogoPos == 1);

        // ---- v0.5.0 professional system + 8 notices ----
        string[] noticeIds = { "notice-meeting","notice-urgent","notice-press",
            "notice-condolence","notice-programme","notice-janaza","notice-order",
            "notice-invitation" };
        bool noticesOk = true;
        foreach (string nid in noticeIds) {
            var nt = Catalog.ById(nid);
            if (nt.Id != nid || nt.Module != "notice" || nt.Group != "বিজ্ঞপ্তি") noticesOk = false;
            bool hasMemo=false, hasDate=false, hasSubject=false, hasBody=false, hasSign=false;
            foreach (var fd in nt.Fields) {
                if (fd.Key=="memo") hasMemo=true;
                if (fd.Key=="date" && fd.IsDate) hasDate=true;
                if (fd.Key=="subject") hasSubject=true;
                if (fd.Key=="body1" && fd.MaxLen==1200) hasBody=true;
                if (fd.Key=="signtitle" && fd.IsTitle) hasSign=true;
            }
            if (!(hasMemo && hasDate && hasSubject && hasBody && hasSign)) noticesOk = false;
        }
        Check("8 notice categories with letterhead fields", noticesOk);
        Check("old notice id maps to meeting", Catalog.MapOldId("notice")=="notice-meeting"
            && Catalog.ById("notice").Id=="notice-meeting");
        var oldNotice = new ProjectData { Type = "notice", Module = "notice" };
        oldNotice.Fields["headline"] = "বিজ্ঞপ্তি";
        string onPath = Path.Combine(dir, "oldnotice.bjstudio");
        JsonStore.Save(onPath, oldNotice);
        var onLoaded = JsonStore.Load<ProjectData>(onPath);
        Check("old notice project loads + maps", onLoaded != null
            && Catalog.ById(onLoaded.Type).Module == "notice");

        // export-test mode: print real export args for a design + layer dir
        if (args.Length >= 4 && args[0] == "--export-test") {
            // args: --export-test <design> <layerDir> <output> <clip1> [clip2 ...]
            // clip spec: path|duration|audio|trimStart|trimEnd|mute|rotate
            var tp = new VideoExportPlan { DesignId = args[1], OutputPath = args[3] };
            tp.Opt.Quality = 0;
            string layerDir = args[2];
            foreach (string kind in VideoDesigns.Spec(args[1]).Layers) {
                string lp = Path.Combine(layerDir, kind + ".png");
                string meta = File.ReadAllText(Path.Combine(layerDir, kind + ".txt"));
                var parts = meta.Split(',');
                tp.Layers.Add(new LayerFile(kind, lp, int.Parse(parts[0]),
                    int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3])));
            }
            if (VideoDesigns.Spec(args[1]).TitleOutro)
                foreach (string kind in new[] { "title", "titlelogo", "outro", "outrologo" }) {
                    string lp = Path.Combine(layerDir, kind + ".png");
                    string meta = File.ReadAllText(Path.Combine(layerDir, kind + ".txt"));
                    var parts = meta.Split(',');
                    tp.Layers.Add(new LayerFile(kind, lp, int.Parse(parts[0]),
                        int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3])));
                }
            for (int i = 4; i < args.Length; i++) {
                var p = args[i].Split('|');
                tp.Clips.Add(new ClipItem { Path = p[0],
                    Duration = double.Parse(p[1]), HasAudio = p[2] == "1",
                    TrimStart = double.Parse(p[3]), TrimEnd = double.Parse(p[4]),
                    Mute = p.Length > 5 && p[5] == "1",
                    Rotate = p.Length > 6 ? int.Parse(p[6]) : 0 });
            }
            Console.WriteLine("TOTAL:" + tp.TotalDuration.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture));
            Console.WriteLine("ARGS:" + FfmpegVideo.BuildExport(tp));
        }

        Console.WriteLine("RESULT pass=" + _pass + " fail=" + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
