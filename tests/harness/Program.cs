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
            "{\"version\":\"0.3.0\",\"zipUrl\":\"https://example.com/x.zip\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"notes\":\"নতুন\"}");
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

        // v0.2.0 catalog: 30 square designs + landscape thumb/title + video + notice
        Check("version is current", AppInfo.Version.Length > 0);
        Check("cache-bust url", UpdateCore.CacheBustUrl("https://x/update.json").StartsWith("https://x/update.json?t=") && UpdateCore.CacheBustUrl("https://x/u?a=1").Contains("&t="));
        Check("catalog total 51 (live removed)", Catalog.Types.Length == 51);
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
        Check("groups 10/10/7/5/11/8", news==10 && prog==10 && card==7 && thumb==5 && video==11 && notice==8);
        Check("30 square designs", news+prog+card+3 == 30);
        Check("unique ids", ids.Count == 51);
        Check("field keys/labels present", defaultsOk);
        Check("thumbnails 4 sizes present", ids.Contains("thumbnail") && ids.Contains("thumbnail-square")
            && ids.Contains("thumbnail-portrait") && ids.Contains("thumbnail-reels"));
        Check("old quote-square maps to quote", Catalog.MapOldId("quote-square")=="quote"
            && Catalog.ById("quote-square").Id=="quote");
        Check("legacy landscape only truly-old ids (M-30)",
            Catalog.IsLegacyLandscape("quote-square")
            && !Catalog.IsLegacyLandscape("programme")
            && !Catalog.IsLegacyLandscape("invitation")
            && !Catalog.IsLegacyLandscape("news"));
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
        Check("date picker fields present (news20+cards3+video10+notices8)",
            dateFields == 41);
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
        Check("11 video designs (live removed)", VideoDesigns.Specs.Length == 11);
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
        plan.Layers.Add(new LayerFile("speaker0", "speaker0.png", 0, 830, 1180, 128, 1, 7));
        plan.Layers.Add(new LayerFile("chip", "chip.png", 36, 36, 420, 70, 0, 4.5));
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
        Check("logo bug static after build-in (shine/flip default off)",
            !xargs.Contains("mod(t\\,30)") && !xargs.Contains("mod(t\\,9)")
            && xargs.Contains("fade=t=in:st=0:d=0.5:alpha=1"));
        Check("speaker slide + enable window 1-7",
            xargs.Contains("between(t\\,1\\,7)"));
        Check("chip locator window 0-4.5",
            xargs.Contains("between(t\\,0\\,4.5)"));
        Check("progress pipe", xargs.Contains("-progress pipe:1"));
        Check("total duration intro2.2+main+outro2.5",
            Math.Abs(plan.TotalDuration - 21.7) < 0.01);
        var plan2 = new VideoExportPlan { DesignId = "video-wide-news",
            OutputPath = "n.mp4" };
        plan2.Clips.Add(new ClipItem { Path = "c.mp4", Duration = 30, HasAudio = true });
        plan2.Layers.Add(new LayerFile("panel", "panel.png", 0, 650, 1920, 366, 0.5, 6));
        plan2.Layers.Add(new LayerFile("tickerbar", "tickerbar.png", 0, 1016, 1920, 64));
        plan2.Layers.Add(new LayerFile("ticker", "ticker.png", 300, 1016, 2400, 64));
        plan2.Layers.Add(new LayerFile("logo", "logo.png", 1740, 30, 150, 150));
        string nargs = FfmpegVideo.BuildExport(plan2);
        Check("ticker default OFF (not rendered)", !nargs.Contains("crop=w=1620"));
        Check("headline panel window 0.5-6 + exit 0.4",
            nargs.Contains("between(t\\,0.5\\,6)")
            && nargs.Contains("fade=t=out:st=5.6:d=0.4:alpha=1"));
        plan2.Opt.TickerOn = true;
        Check("ticker scroll when enabled, starts on-screen in viewport (M-03)",
            FfmpegVideo.BuildExport(plan2).Contains("crop=w=1620")
            && FfmpegVideo.BuildExport(plan2).Contains("overlay=x=300"));
        plan2.Opt.TickerOn = false;
        plan2.Opt.Animation = false;
        string noAnim = FfmpegVideo.BuildExport(plan2);
        Check("animation off = static but timing window stays",
            !noAnim.Contains("abs(cos")
            && noAnim.Contains("between(t\\,0.5\\,6)"));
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


        // ================= v0.6.0 safety fixes =================
        string sdir = Path.Combine(dir, "v060");
        Directory.CreateDirectory(sdir);

        // C-04 atomic save + .bak + corrupt recovery (titles)
        string tPath = Path.Combine(sdir, "titles.json");
        var tStore = TitleStore.LoadOrSeed(tPath);
        tStore.Org0[0].Name = "প্রথম নাম";
        JsonStore.Save(tPath, tStore);          // .bak = seeded (blank)
        tStore.Org0[0].Name = "দ্বিতীয় নাম";
        JsonStore.Save(tPath, tStore);          // .bak = প্রথম নাম
        Check("atomic save keeps .bak", File.Exists(tPath + ".bak"));
        Check("atomic save no tmp leftovers",
            Directory.GetFiles(sdir, "*.tmp-*").Length == 0);
        File.WriteAllText(tPath, "{corrupt json!!!");
        var recovered = TitleStore.LoadOrSeed(tPath);
        Check("corrupt titles restored from .bak (name kept)",
            recovered.Org0[0].Name == "প্রথম নাম");
        Check("recovery notice Bengali",
            (JsonStore.TakeRecoveryMessage() ?? "").Contains("backup"));
        Check("main file restored valid",
            JsonStore.Load<TitleStoreData>(tPath) != null);
        // corrupt with no backup: preserved as .corrupt, seeded, no crash
        string t2Path = Path.Combine(sdir, "titles2.json");
        File.WriteAllText(t2Path, "not json at all");
        var seeded2 = TitleStore.LoadOrSeed(t2Path);
        Check("corrupt no-backup seeds without crash", seeded2.Org0.Count == 24);
        Check("corrupt file preserved",
            Directory.GetFiles(sdir, "titles2.json.corrupt-*").Length == 1);
        JsonStore.TakeRecoveryMessage();
        // missing members (null lists/fields) never crash
        string t3Path = Path.Combine(sdir, "titles3.json");
        File.WriteAllText(t3Path,
            "{\"Org0\":[{\"Title\":\"আমীর\"}]}"); // Org1/Org2/Name/Photo missing
        var partial = TitleStore.LoadOrSeed(t3Path);
        Check("partial titles json null-coalesced",
            partial.Org0.Count == 24 && partial.Org1.Count == 23
            && partial.Org2.Count == 40 && partial.Org0[0].Name == "");
        // settings.ini atomic + bak
        string ini2 = Path.Combine(sdir, "settings.ini");
        IniFile.Save(ini2, new Dictionary<string, string> { { "PageName0", "এক" } });
        IniFile.Save(ini2, new Dictionary<string, string> { { "PageName0", "দুই" } });
        Check("ini .bak kept", File.Exists(ini2 + ".bak")
            && IniFile.Load(ini2)["PageName0"] == "দুই");
        File.WriteAllText(ini2, "garbage without equals");
        Check("ini corrupt restored from .bak",
            IniFile.Load(ini2)["PageName0"] == "এক");
        JsonStore.TakeRecoveryMessage();
        // project with null members
        string pPath = Path.Combine(sdir, "bad.bjstudio");
        File.WriteAllText(pPath,
            "{\"Type\":\"video-wide\",\"Org\":9,\"Fields\":null,"
            + "\"PhotoPath\":null,\"Clips\":[null,{\"Path\":null}],"
            + "\"VideoOptions\":{\"Quality\":99}}");
        var badProj = JsonStore.Load<ProjectData>(pPath);
        badProj.Normalize();
        Check("project null members coalesced",
            badProj.Fields != null && badProj.PhotoPath == ""
            && badProj.Org == 0 && badProj.Clips.Count == 1
            && badProj.Clips[0].Path == ""
            && badProj.VideoOptions.Quality == 0);
        // recent with null items/entries
        string rPath = Path.Combine(sdir, "recent.json");
        File.WriteAllText(rPath, "{\"Items\":[null,{\"Path\":\"x.bjstudio\"}]}");
        var recents2 = RecentStore.List(rPath);
        Check("recent null entries filtered",
            recents2.Count == 1 && recents2[0].Label == "");
        string r2Path = Path.Combine(sdir, "recent2.json");
        File.WriteAllText(r2Path, "{\"Items\":null}");
        Check("recent null items safe", RecentStore.List(r2Path).Count == 0);
        RecentStore.Add(r2Path, "y.bjstudio", "লেবেল");
        Check("recent add after null", RecentStore.List(r2Path).Count == 1);
        // corrupt project recovers from .bak
        string p2Path = Path.Combine(sdir, "proj.bjstudio");
        JsonStore.Save(p2Path, new ProjectData { Type = "quote" });
        JsonStore.Save(p2Path, new ProjectData { Type = "news" });
        File.WriteAllText(p2Path, "###");
        var p2 = JsonStore.Load<ProjectData>(p2Path);
        Check("corrupt project restored from .bak",
            p2 != null && p2.Type == "quote");
        JsonStore.TakeRecoveryMessage();

        // C-03 org-switch isolation: editor bound to its org
        var isoStore = TitleStore.LoadOrSeed(Path.Combine(sdir, "iso.json"));
        var editor0 = new TitleListEditor(isoStore, 0);
        int org1CountBefore = isoStore.Org1.Count;
        string org1FirstBefore = isoStore.Org1[0].Title;
        editor0.Save(0, isoStore.Org0[0].Title, "পৌরসভার নাম", "photo.jpg");
        editor0.Save(-1, "শুধু পৌরসভার পদবি", "নাম", "");
        editor0.DeleteAt(1);
        Check("settings editor writes only its org",
            isoStore.Org1.Count == org1CountBefore
            && isoStore.Org1[0].Title == org1FirstBefore
            && isoStore.Org1[0].Name == ""
            && isoStore.Org0[0].Name == "পৌরসভার নাম");
        Check("settings editor delete only its org",
            isoStore.Org2.Count == 40);

        // C-08 empty পদবি clears; exact-text match
        string nm, ph;
        TitleApply.Resolve(new TitleEntry { Title = "সদস্য" }, out nm, out ph);
        Check("blank title entry clears name/photo", nm == "" && ph == "");
        TitleApply.Resolve(new TitleEntry { Title = "আমীর", Name = "নাম",
            PhotoPath = "p.jpg" }, out nm, out ph);
        Check("filled title entry sets name/photo", nm == "নাম" && ph == "p.jpg");
        TitleApply.Resolve(null, out nm, out ph);
        Check("null entry clears", nm == "" && ph == "");
        var entries = new List<TitleEntry> {
            new TitleEntry { Title = "সভাপতি", Name = "ক" },
            new TitleEntry { Title = "সহ-সভাপতি" } };
        Check("exact text match applies",
            TitleApply.FindExact(entries, "সভাপতি").Name == "ক");
        Check("exact match trims",
            TitleApply.FindExact(entries, "  সহ-সভাপতি ") != null);
        Check("partial text does not apply",
            TitleApply.FindExact(entries, "সভা") == null
            && TitleApply.FindExact(entries, "") == null);

        // C-06 output=input block
        string clipPath = Path.Combine(sdir, "clip.mp4");
        Check("output=input same path blocked",
            PathGuard.OutputConflict(clipPath,
                new[] { clipPath }) == clipPath);
        Check("output=input case-insensitive blocked",
            PathGuard.SamePath(clipPath.ToUpperInvariant(), clipPath));
        Check("output=input relative vs absolute blocked",
            PathGuard.SamePath(clipPath,
                Path.Combine(sdir, ".", "clip.mp4")));
        Check("different output allowed",
            PathGuard.OutputConflict(Path.Combine(sdir, "out.mp4"),
                new[] { clipPath, "", null }) == null);

        // C-02 export lock guard + cancel targeting
        var sess1 = ExportGuard.TryBegin();
        Check("export guard first begins", sess1 != null && ExportGuard.IsRunning);
        Check("export guard second blocked", ExportGuard.TryBegin() == null);
        bool killed = false;
        sess1.AttachKill(() => killed = true);
        sess1.RequestCancel();
        Check("cancel kills attached ffmpeg", killed && sess1.Cancelled);
        ExportGuard.End(sess1);
        Check("export guard released", !ExportGuard.IsRunning);
        var sess2 = ExportGuard.TryBegin();
        sess2.RequestCancel(); // cancel before ffmpeg starts
        bool killed2 = false;
        sess2.AttachKill(() => killed2 = true);
        Check("cancel before ffmpeg kills on attach", killed2);
        ExportGuard.End(sess2);
        var sess3 = ExportGuard.TryBegin();
        Check("new export after end, not cancelled",
            sess3 != null && !sess3.Cancelled);
        ExportGuard.End(sess3);

        // C-01 update swap + rollback simulation on temp dirs
        string updSrc = Path.Combine(sdir, "upd-src");
        string updBase = Path.Combine(sdir, "upd-base");
        string updBackup = Path.Combine(updBase, "backup-v0.5.1");
        Directory.CreateDirectory(updSrc);
        Directory.CreateDirectory(updBase);
        Directory.CreateDirectory(Path.Combine(updBase, "data"));
        File.WriteAllText(Path.Combine(updBase, AppInfo.ExeName), "OLD-EXE");
        File.WriteAllText(Path.Combine(updBase, "ffmpeg.exe"), "OLD-FF");
        File.WriteAllText(Path.Combine(updBase, "settings.ini"), "PageName0=আমার");
        File.WriteAllText(Path.Combine(updBase, "data", "titles.json"), "MY-TITLES");
        File.WriteAllText(Path.Combine(updSrc, AppInfo.ExeName), "NEW-EXE");
        File.WriteAllText(Path.Combine(updSrc, "ffmpeg.exe"), "NEW-FF");
        File.WriteAllText(Path.Combine(updSrc, "NOTICE.txt"), "NEW-FILE");
        File.WriteAllText(Path.Combine(updSrc, "settings.ini"), "SHOULD-NOT-COPY");
        UpdateCore.ApplyUpdate(updSrc, updBase, updBackup, null);
        Check("update swap installs new exe+ffmpeg",
            File.ReadAllText(Path.Combine(updBase, AppInfo.ExeName)) == "NEW-EXE"
            && File.ReadAllText(Path.Combine(updBase, "ffmpeg.exe")) == "NEW-FF"
            && File.ReadAllText(Path.Combine(updBase, "NOTICE.txt")) == "NEW-FILE");
        Check("update keeps settings+data",
            File.ReadAllText(Path.Combine(updBase, "settings.ini")) == "PageName0=আমার"
            && File.ReadAllText(Path.Combine(updBase, "data", "titles.json")) == "MY-TITLES");
        Check("update backs up all replaced files",
            File.ReadAllText(Path.Combine(updBackup, AppInfo.ExeName)) == "OLD-EXE"
            && File.ReadAllText(Path.Combine(updBackup, "ffmpeg.exe")) == "OLD-FF");
        // failure mid-swap (ffmpeg locked simulation) -> full rollback
        string rbSrc = Path.Combine(sdir, "rb-src");
        string rbBase = Path.Combine(sdir, "rb-base");
        string rbBackup = Path.Combine(rbBase, "backup-v0.5.1");
        Directory.CreateDirectory(rbSrc);
        Directory.CreateDirectory(rbBase);
        File.WriteAllText(Path.Combine(rbBase, AppInfo.ExeName), "OLD-EXE");
        File.WriteAllText(Path.Combine(rbBase, "ffmpeg.exe"), "OLD-FF");
        File.WriteAllText(Path.Combine(rbSrc, AppInfo.ExeName), "NEW-EXE");
        File.WriteAllText(Path.Combine(rbSrc, "README-aaa.txt"), "AAA");
        File.WriteAllText(Path.Combine(rbSrc, "ffmpeg.exe"), "NEW-FF");
        bool threw = false;
        try {
            UpdateCore.ApplyUpdate(rbSrc, rbBase, rbBackup, rel => {
                if (rel == "ffmpeg.exe")
                    throw new IOException("file locked (simulated)");
            });
        } catch (InvalidDataException ex) {
            threw = ex.Message.Contains("আগের সংস্করণই");
        }
        Check("failed update throws Bengali rollback message", threw);
        Check("rollback restores exe (never bricked)",
            File.Exists(Path.Combine(rbBase, AppInfo.ExeName))
            && File.ReadAllText(Path.Combine(rbBase, AppInfo.ExeName)) == "OLD-EXE");
        Check("rollback restores ffmpeg + removes added file",
            File.ReadAllText(Path.Combine(rbBase, "ffmpeg.exe")) == "OLD-FF"
            && !File.Exists(Path.Combine(rbBase, "README-aaa.txt")));
        // failure at exe swap itself -> .old restored
        bool threw2 = false;
        try {
            UpdateCore.ApplyUpdate(rbSrc, rbBase, rbBackup, rel => {
                if (rel == AppInfo.ExeName)
                    throw new IOException("exe locked (simulated)");
            });
        } catch (InvalidDataException) { threw2 = true; }
        Check("exe-swap failure rolls back too", threw2
            && File.ReadAllText(Path.Combine(rbBase, AppInfo.ExeName)) == "OLD-EXE"
            && File.ReadAllText(Path.Combine(rbBase, "ffmpeg.exe")) == "OLD-FF");
        // missing exe in update -> refused before touching anything
        string badSrc = Path.Combine(sdir, "bad-src");
        Directory.CreateDirectory(badSrc);
        File.WriteAllText(Path.Combine(badSrc, "ffmpeg.exe"), "X");
        bool threw3 = false;
        try { UpdateCore.ApplyUpdate(badSrc, rbBase, rbBackup, null); }
        catch (InvalidDataException) { threw3 = true; }
        Check("update without exe refused, base untouched", threw3
            && File.ReadAllText(Path.Combine(rbBase, "ffmpeg.exe")) == "OLD-FF");

        // C-07 error log appends, never throws
        ErrorLog.Append(sdir, "test", new Exception("পরীক্ষা ত্রুটি"));
        Check("error log written",
            File.ReadAllText(ErrorLog.LogPath(sdir)).Contains("পরীক্ষা ত্রুটি"));


        // ================= v0.7.0 video timing system =================
        // live design removed; old live project maps to nearest design
        bool liveInCatalog = false, liveInSpecs = false;
        foreach (var t in Catalog.Types) if (t.Id == "video-live") liveInCatalog = true;
        foreach (var sp2 in VideoDesigns.Specs) if (sp2.Id == "video-live") liveInSpecs = true;
        Check("live design removed from catalogue+specs",
            !liveInCatalog && !liveInSpecs && !VideoDesigns.IsVideo("video-live"));
        Check("old live project maps to video-wide",
            Catalog.MapOldId("video-live") == "video-wide"
            && Catalog.ById("video-live").Id == "video-wide"
            && VideoDesigns.Spec("video-live").Id == "video-wide");

        // defaults: ticker off, logo shine off, intro 3 / outro 3.5
        var defOpt = new VideoOptionsData();
        Check("ticker+shine off, panel-stays default ON (v0.9.5)",
            !defOpt.TickerOn && !defOpt.LogoShine && defOpt.PersistentStrap);
        Check("intro 2.2s outro 2.5s staggered defaults",
            defOpt.TitleDur == 2.2 && defOpt.OutroDur == 2.5
            && defOpt.HeadlineDur == 5.0 && defOpt.LocatorDur == 3.5
            && defOpt.LogoSize == 0 && defOpt.LowerStart == 5.8
            && new SpeakerEntry().Start == 5.8);
        // old partial options JSON: new members missing -> defaults, no crash
        string optPath = Path.Combine(dir, "oldopt.bjstudio");
        File.WriteAllText(optPath,
            "{\"Type\":\"video-wide-news\",\"VideoOptions\":{\"Quality\":2}}");
        var oldOptProj = JsonStore.Load<ProjectData>(optPath);
        oldOptProj.Normalize();
        Check("old options coalesce to timing defaults",
            oldOptProj.VideoOptions.Quality == 2
            && !oldOptProj.VideoOptions.TickerOn
            && oldOptProj.VideoOptions.HeadlineDur == 5.0);

        // element windows (blueprint table)
        double ws, we;
        VideoTiming.WindowFor("video-square-news", "panel", defOpt, 6, out ws, out we);
        Check("panel stays whole video by default (v0.9.5)", ws == 0 && we < 0);
        var exitOpt = new VideoOptionsData { PersistentStrap = false };
        VideoTiming.WindowFor("video-square-news", "panel", exitOpt, 6, out ws, out we);
        Check("headline panel exit-mode 0.4-5.4s", ws == 0.4 && Math.Abs(we - 5.4) < 0.01);
        VideoTiming.WindowFor("video-square", "panel", exitOpt, 5.4, out ws, out we);
        Check("quote panel 0.4 + word-count duration",
            ws == 0.4 && Math.Abs(we - 5.8) < 0.01);
        VideoTiming.WindowFor("video-wide", "chip", defOpt, 6, out ws, out we);
        Check("locator chip 0.2-3.7s pop window", ws == 0.2 && Math.Abs(we - 3.7) < 0.01);
        VideoTiming.WindowFor("video-wide", "logo", defOpt, 6, out ws, out we);
        Check("logo bug whole video", ws == 0 && we < 0);
        var pressSpec = VideoDesigns.Spec("video-press");
        Check("press rebuilt full-frame, no backdrop layer",
            pressSpec.FootW == 1920 && pressSpec.FootH == 1080
            && Array.IndexOf(pressSpec.Layers, "backdrop") < 0
            && Array.IndexOf(pressSpec.Layers, "chip") >= 0);
        var strapOpt = new VideoOptionsData { PersistentStrap = true };
        VideoTiming.WindowFor("video-square-news", "panel", strapOpt, 6, out ws, out we);
        Check("persistent strap whole video", we < 0);
        Check("quote duration formula min6 words*0.55 cap14",
            VideoTiming.QuoteDuration("এক দুই") == 6
            && Math.Abs(VideoTiming.QuoteDuration(
                "এক দুই তিন চার পাঁচ ছয় সাত আট নয় দশ") - 6) < 0.01
            && Math.Abs(VideoTiming.QuoteDuration(
                string.Join(" ", System.Linq.Enumerable.Repeat("শব্দ", 20))) - 11) < 0.01
            && VideoTiming.QuoteDuration(
                string.Join(" ", System.Linq.Enumerable.Repeat("শব্দ", 40))) == 14);

        // intro/outro optional per design
        var squareSpec = VideoDesigns.Spec("video-square");
        var wideSpec = VideoDesigns.Spec("video-wide");
        Check("intro/outro default on wide+intro only",
            defOpt.EffectiveIntro(wideSpec) && defOpt.EffectiveOutro(wideSpec)
            && !defOpt.EffectiveIntro(squareSpec));
        var introOpt = new VideoOptionsData { IntroSetting = 1, OutroSetting = 1 };
        Check("intro/outro can enable on square",
            introOpt.EffectiveIntro(squareSpec) && introOpt.EffectiveOutro(squareSpec));
        var noCardOpt = new VideoOptionsData { IntroSetting = 2, OutroSetting = 2 };
        Check("intro/outro can disable on wide",
            !noCardOpt.EffectiveIntro(wideSpec) && !noCardOpt.EffectiveOutro(wideSpec));

        // logo shine/flip: 30s cycle only when toggled on
        var shinePlan = new VideoExportPlan { DesignId = "video-wide",
            OutputPath = "s.mp4" };
        shinePlan.Clips.Add(new ClipItem { Path = "c.mp4", Duration = 90, HasAudio = true });
        shinePlan.Layers.Add(new LayerFile("logo", "logo.png", 1740, 30, 150, 150));
        shinePlan.Opt.LogoShine = true;
        string shineArgs = FfmpegVideo.BuildExport(shinePlan);
        Check("logo flip 30s cycle, geq shine removed (audit speed)",
            shineArgs.Contains("mod(t\\,30)")
            && !shineArgs.Contains("geq=")
            && !shineArgs.Contains("mod(t\\,9)"));
        shinePlan.Opt.Animation = false;
        Check("animation off kills shine too",
            !FfmpegVideo.BuildExport(shinePlan).Contains("geq="));

        // multi-speaker validation / sort / defaults
        var speakers = new List<SpeakerEntry> {
            new SpeakerEntry { Name = "দ্বিতীয় বক্তা", Title = "সেক্রেটারি",
                Start = 20, Duration = 6 },
            new SpeakerEntry { Name = "প্রথম বক্তা", Title = "আমীর",
                Start = 1, Duration = 6 } };
        Check("speakers no overlap = no warning",
            SpeakerTiming.Validate(speakers) == null);
        SpeakerTiming.SortByTime(speakers);
        Check("speakers sort by time", speakers[0].Name == "প্রথম বক্তা");
        var overlap = new List<SpeakerEntry> {
            new SpeakerEntry { Name = "ক", Start = 1, Duration = 6 },
            new SpeakerEntry { Name = "খ", Start = 5, Duration = 6 } };
        string overlapWarn = SpeakerTiming.Validate(overlap);
        Check("overlap Bengali warning",
            overlapWarn != null && overlapWarn.Contains("একসঙ্গে উঠছে"));
        var tightGap = new List<SpeakerEntry> {
            new SpeakerEntry { Name = "ক", Start = 1, Duration = 6 },
            new SpeakerEntry { Name = "খ", Start = 7.1, Duration = 6 } };
        Check("gap under 0.3s warned", SpeakerTiming.Validate(tightGap) != null);
        var longName = new List<SpeakerEntry> {
            new SpeakerEntry { Name = "ক", Start = 1, Duration = 14 } };
        string longWarn = SpeakerTiming.Validate(longName);
        Check("name over 10s warned",
            longWarn != null && longWarn.Contains("১০ সেকেন্ডের বেশি"));
        Check("return speaker default 4.5s, new speaker 6s",
            SpeakerTiming.DefaultDuration(speakers, "প্রথম বক্তা") == 4.5
            && SpeakerTiming.DefaultDuration(speakers, "নতুন বক্তা") == 6);

        // multi-speaker export filtergraph windows
        var msPlan = new VideoExportPlan { DesignId = "video-wide",
            OutputPath = "ms.mp4", Speakers = speakers };
        msPlan.Clips.Add(new ClipItem { Path = "c.mp4", Duration = 40, HasAudio = true });
        msPlan.Layers.Add(new LayerFile("speaker0", "sp0.png", 0, 830, 1180, 128, 1, 7));
        msPlan.Layers.Add(new LayerFile("speaker1", "sp1.png", 0, 830, 1180, 128, 20, 26));
        msPlan.Layers.Add(new LayerFile("logo", "logo.png", 1740, 30, 150, 150));
        string msArgs = FfmpegVideo.BuildExport(msPlan);
        Check("two speaker windows in filtergraph",
            msArgs.Contains("between(t\\,1\\,7)")
            && msArgs.Contains("between(t\\,20\\,26)")
            && msArgs.Contains("sp0.png") && msArgs.Contains("sp1.png"));
        msPlan.Opt.Animation = false;
        string msNoAnim = FfmpegVideo.BuildExport(msPlan);
        Check("speaker timing kept with animation off",
            msNoAnim.Contains("between(t\\,1\\,7)")
            && msNoAnim.Contains("between(t\\,20\\,26)"));

        // preview visibility at playhead
        string sigEarly = VideoTiming.VisibleSignature("video-square-news",
            defOpt, speakers, 6, 2);
        string sigLate = VideoTiming.VisibleSignature("video-square-news",
            defOpt, speakers, 6, 12);
        string sigSecond = VideoTiming.VisibleSignature("video-square-news",
            defOpt, speakers, 6, 22);
        Check("preview: panel stays, speakers appear/disappear",
            sigEarly.Contains("panel") && sigEarly.Contains("speaker0")
            && sigLate.Contains("panel") && !sigLate.Contains("speaker")
            && sigLate.Contains("logo")
            && sigSecond.Contains("speaker1") && sigSecond.Contains("panel"));
        Check("preview label Bengali",
            VideoTiming.VisibleLabel("video-square-news", defOpt, speakers, 6, 22)
                .Contains("বক্তার নাম: দ্বিতীয় বক্তা"));

        // old project: name/title fields -> first speaker, live -> wide
        var oldLive = new ProjectData { Type = "video-live", Module = "video" };
        oldLive.Fields["programme"] = "পথসভা";
        oldLive.Fields["name"] = "আগের বক্তা";
        oldLive.Fields["title"] = "আমীর";
        oldLive.VideoOptions = new VideoOptionsData { LowerStart = 2, LowerDur = 5 };
        string oldLivePath = Path.Combine(dir, "oldlive.bjstudio");
        JsonStore.Save(oldLivePath, oldLive);
        var oldLiveLoaded = JsonStore.Load<ProjectData>(oldLivePath);
        var mappedSpeakers = oldLiveLoaded.EnsureSpeakers();
        Check("old project opens: live->wide, name->first speaker window",
            Catalog.ById(oldLiveLoaded.Type).Id == "video-wide"
            && mappedSpeakers.Count == 1
            && mappedSpeakers[0].Name == "আগের বক্তা"
            && mappedSpeakers[0].Title == "আমীর"
            && mappedSpeakers[0].Start == 2 && mappedSpeakers[0].Duration == 5);
        // speakers roundtrip in project file
        var spProj = new ProjectData { Type = "video-wide", Module = "video" };
        spProj.Speakers = speakers;
        spProj.VideoOptions = new VideoOptionsData { TickerOn = true, LogoShine = true };
        string spPath = Path.Combine(dir, "speakers.bjstudio");
        JsonStore.Save(spPath, spProj);
        var spLoaded = JsonStore.Load<ProjectData>(spPath);
        spLoaded.Normalize();
        Check("speakers+timing options roundtrip",
            spLoaded.Speakers != null && spLoaded.Speakers.Count == 2
            && spLoaded.Speakers[1].Start == 20
            && spLoaded.VideoOptions.TickerOn && spLoaded.VideoOptions.LogoShine);
        // corrupt speaker members coalesce
        string badSpPath = Path.Combine(dir, "badspeakers.bjstudio");
        File.WriteAllText(badSpPath,
            "{\"Type\":\"video-wide\",\"Speakers\":[null,{\"Name\":null,\"Start\":-3,\"Duration\":0}]}");
        var badSp = JsonStore.Load<ProjectData>(badSpPath);
        badSp.Normalize();
        Check("corrupt speaker members coalesced",
            badSp.Speakers.Count == 1 && badSp.Speakers[0].Name == ""
            && badSp.Speakers[0].Start == 0 && badSp.Speakers[0].Duration == 6);



        // ---- v0.8.0 UI logic (Blueprint Phase 3) ----
        Check("gallery all = 51 makers",
            Gallery.Filter(Gallery.AllCategory, "").Count == 51);
        Check("gallery category সংবাদ = 10",
            Gallery.Filter("সংবাদ", "").Count == 10);
        Check("gallery category ভিডিও = 11",
            Gallery.Filter("ভিডিও", "").Count == 11);
        Check("gallery category বিজ্ঞপ্তি = 8",
            Gallery.Filter("বিজ্ঞপ্তি", "").Count == 8);
        Check("gallery search name",
            Gallery.Filter(Gallery.AllCategory, "শোক").Count >= 2);
        Check("gallery search within category",
            Gallery.Filter("কার্ড", "শোক").Count == 1);
        Check("gallery search no match",
            Gallery.Filter(Gallery.AllCategory, "zzzz").Count == 0);
        Check("gallery search id",
            Gallery.Filter(Gallery.AllCategory, "video-wide").Count >= 2);
        Check("size label square card",
            Gallery.SizeLabel(Catalog.ById("programme")) == "১০৮০×১০৮০");
        Check("size label thumbnail",
            Gallery.SizeLabel(Catalog.ById("thumbnail")) == "১২৮০×৭২০");
        Check("size label notice A4",
            Gallery.SizeLabel(Catalog.ById("notice-meeting"))
                .StartsWith("A4"));
        Check("size label video wide",
            Gallery.SizeLabel(Catalog.ById("video-wide"))
                == "১৯২০×১০৮০ ভিডিও");
        var thumbCache = new ThumbCache();
        object tv;
        Check("thumb cache miss first",
            !thumbCache.TryGet(ThumbCache.Key(0, "news", "s1"), out tv)
            && thumbCache.Misses == 1);
        thumbCache.Put(ThumbCache.Key(0, "news", "s1"), "img");
        Check("thumb cache hit after put",
            thumbCache.TryGet(ThumbCache.Key(0, "news", "s1"), out tv)
            && (string)tv == "img" && thumbCache.Hits == 1);
        Check("thumb cache org separates",
            !thumbCache.TryGet(ThumbCache.Key(1, "news", "s1"), out tv));
        Check("thumb cache stamp invalidates",
            !thumbCache.TryGet(ThumbCache.Key(0, "news", "s2"), out tv));
        Check("field group date",
            FieldGroups.Of(new FieldDef("date", "তারিখ") { IsDate = true })
                == FieldGroups.DatePlace);
        Check("field group title",
            FieldGroups.Of(new FieldDef("title", "পদবি", title: true))
                == FieldGroups.NameTitle);
        Check("field group headline text",
            FieldGroups.Of(new FieldDef("h1", "শিরোনাম"))
                == FieldGroups.Text);
        Check("preview click middle -> headline field",
            FieldGroups.FieldForPreviewClick(
                Catalog.ById("news"), 0.4) == "h1");
        Check("preview click lower -> name field",
            FieldGroups.FieldForPreviewClick(
                Catalog.ById("news"), 0.75) == "name");
        Check("preview click bottom -> date field",
            FieldGroups.FieldForPreviewClick(
                Catalog.ById("news"), 0.95) == "date");
        Check("timeline block x", Math.Abs(
            TimelineMath.BlockX(10, 600, 60) - 100) < 0.001);
        Check("timeline block width", Math.Abs(
            TimelineMath.BlockWidth(6, 600, 60) - 60) < 0.001);
        Check("timeline block min width",
            TimelineMath.BlockWidth(0.1, 600, 600) == 6);
        Check("timeline time from x roundtrip", Math.Abs(
            TimelineMath.TimeFromX(
                TimelineMath.BlockX(25, 600, 60), 600, 60) - 25) < 0.001);
        Check("timeline drag clamp start",
            TimelineMath.ClampStart(58, 6, 60) == 54
            && TimelineMath.ClampStart(-3, 6, 60) == 0);
        Check("timeline resize clamp duration",
            TimelineMath.ClampDuration(10, 0.2, 60) == 1
            && TimelineMath.ClampDuration(55, 20, 60) == 5);
        Check("timeline total covers speakers",
            TimelineMath.TotalSeconds(20, new List<SpeakerEntry> {
                new SpeakerEntry { Start = 30, Duration = 6 } }, 6) == 36);
        Check("timeline total minimum 10",
            TimelineMath.TotalSeconds(0, null, 6) == 10);
        Check("single instance may run when acquired",
            SingleInstance.MayRun(true) && !SingleInstance.MayRun(false));
        Check("single instance mutex name stable",
            SingleInstance.MutexName.Contains("BanshkhaliJamaatMediaStudio"));
        Check("version 0.9.5", AppInfo.Version == "0.9.5");


        // ================= v0.9.0 glitch phase (Phase 4) =================
        // M-31/m-07 numeric parsing: Bengali digits, comma, invariant
        double nv;
        Check("numtext bengali digits", NumText.TryParse("১২.৫", out nv) && nv == 12.5);
        Check("numtext comma decimal", NumText.TryParse("1,5", out nv) && nv == 1.5);
        Check("numtext invalid rejected", !NumText.TryParse("abc", out nv)
            && !NumText.TryParse("", out nv));
        Check("numtext format invariant", NumText.Format(2.5) == "2.5");
        // m-03/M-20 grapheme count + ellipsize never splits conjunct
        Check("grapheme count combining mark",
            TextUtil.GraphemeCount("কা") == 1
            && TextUtil.GraphemeCount("কাকাকাকা") == 4
            && TextUtil.GraphemeCount("বাংলা") < "বাংলা".Length);
        string gell = TextFit.Ellipsize("কাকাকাকাকা", t => TextUtil.GraphemeCount(t) * 10, 25);
        Check("ellipsize grapheme-safe", gell == "কা…");
        Check("placeholder detection", TextUtil.IsPlaceholder("নাম এখানে বসবে")
            && !TextUtil.IsPlaceholder("আসল নাম"));
        string cn, ct;
        Check("committee split em-dash",
            TextUtil.SplitCommitteeRow("আবদুর রহমান — আমীর", out cn, out ct)
            && cn == "আবদুর রহমান" && ct == "আমীর");
        Check("committee split last hyphen, name hyphen kept",
            TextUtil.SplitCommitteeRow("মো. আবদুল-করিম - সেক্রেটারি", out cn, out ct)
            && cn == "মো. আবদুল-করিম" && ct == "সেক্রেটারি");
        // M-12 deleted default stays deleted, order preserved, rename in place
        string tombPath = Path.Combine(dir, "tomb.json");
        var tomb = TitleStore.LoadOrSeed(tombPath);
        var tombEd = new TitleListEditor(tomb, 0);
        int delIdx = tomb.Org0.FindIndex(e => e.Title == "শ্রম সম্পাদক");
        tombEd.DeleteAt(delIdx);
        JsonStore.Save(tombPath, tomb);
        var tomb2 = TitleStore.LoadOrSeed(tombPath);
        Check("deleted default title stays deleted (M-12)",
            tomb2.Org0.FindIndex(e => e.Title == "শ্রম সম্পাদক") < 0
            && tomb2.Org0.Count == 23);
        var tombEd2 = new TitleListEditor(tomb2, 0);
        tombEd2.Save(0, "আমীরে জামায়াত", "নতুন নাম", "p.jpg");
        Check("rename in place keeps position+data (M-12)",
            tomb2.Org0[0].Title == "আমীরে জামায়াত"
            && tomb2.Org0[0].Name == "নতুন নাম" && tomb2.Org0.Count == 23);
        tombEd2.Save(0, "আমীরে জামায়াত", "নতুন নাম", "p.jpg", forceAdd: true);
        Check("force-add existing title updates, no duplicate",
            tomb2.Org0.Count == 23);
        tombEd2.Save(-1, "একদম নতুন পদবি", "", "", forceAdd: true);
        Check("force-add inserts before সদস্য",
            tomb2.Org0[tomb2.Org0.Count - 2].Title == "একদম নতুন পদবি"
            && tomb2.Org0[tomb2.Org0.Count - 1].Title == "সদস্য");
        // M-30 known/unknown ids
        Check("catalog known id", Catalog.IsKnownId("news")
            && Catalog.IsKnownId("video-live") && !Catalog.IsKnownId("nope-xyz"));
        // M-21 kicker fields on formerly-hardcoded video designs
        bool kickersOk = true;
        foreach (string vid in new[] { "video-square", "video-vertical",
                "video-wide-news", "video-speech", "video-press",
                "video-portrait" }) {
            bool has = false;
            foreach (var fd in Catalog.ById(vid).Fields)
                if (fd.Key == "kicker") has = true;
            if (!has) kickersOk = false;
        }
        Check("kicker field on all video designs (M-21)", kickersOk);
        // M-24 export validation
        var badPlan = new VideoExportPlan { DesignId = "video-wide" };
        badPlan.Clips.Add(new ClipItem { Path = "a.mp4", Duration = 0 });
        badPlan.Clips.Add(new ClipItem { Path = "b.mp4", Duration = 10, TrimStart = 12 });
        badPlan.Clips.Add(new ClipItem { Path = "c.mp4", Duration = 10,
            TrimStart = 5, TrimEnd = 5 });
        Check("export validation blocks bad clips (M-24)",
            badPlan.Validate().Count == 3);
        var goodPlan = new VideoExportPlan { DesignId = "video-wide", OutputPath = "g.mp4" };
        goodPlan.Clips.Add(new ClipItem { Path = "a.mp4", Duration = 20, HasAudio = true });
        goodPlan.Speakers.Add(new SpeakerEntry { Name = "বক্তা", Start = 25, Duration = 6 });
        Check("export validation speaker after end (M-31)",
            goodPlan.Validate().Count == 1);
        goodPlan.Speakers[0].Start = 2;
        Check("export validation clean plan passes",
            goodPlan.Validate().Count == 0);
        Check("speaker validate beyond duration warns",
            SpeakerTiming.Validate(goodPlan.Speakers, 1) != null);
        // M-25 audio pad/trim + volume after loudnorm; M-26 noautorotate
        goodPlan.Layers.Add(new LayerFile("logo", "logo.png", 1740, 30, 150, 150));
        goodPlan.Opt.Volume = 0.5;
        string gargs = FfmpegVideo.BuildExport(goodPlan);
        Check("audio apad/atrim per segment (M-25)",
            gargs.Contains("apad,atrim=0:20"));
        Check("volume after loudnorm (M-25)",
            gargs.IndexOf("loudnorm") >= 0
            && gargs.IndexOf("volume=0.5") > gargs.IndexOf("loudnorm"));
        Check("noautorotate on clip inputs (M-26)",
            gargs.Contains("-noautorotate"));
        Check("quality default fast (m-23)", new VideoOptionsData().Quality == 0);
        // M-26 displaymatrix probe
        var dmProbe = FfmpegVideo.ParseProbe(
            "Duration: 00:00:10.00\nStream #0:0: Video: h264, 1080x1920\n"
            + "Side data:\n displaymatrix: rotation of -90.00 degrees");
        Check("displaymatrix rotation parsed (M-26)",
            dmProbe.Rotation == 90 && dmProbe.NormalizedRotation == 90);
        var dm180 = FfmpegVideo.ParseProbe(
            "Duration: 00:00:10.00\nVideo: h264, 1920x1080\nrotate : 180");
        Check("rotate 180 normalized", dm180.NormalizedRotation == 180);
        // m-14/m-15 clock + progress smoothing
        Check("format clock hours", FfmpegVideo.FormatClock(3725).Contains("১:০২:০৫"));
        var pst = new FfmpegVideo.ProgressState();
        FfmpegVideo.ParseProgressLine("out_time_ms=30000000", pst);
        FfmpegVideo.ParseProgressLine("speed=1.0x", pst);
        Check("percent capped before done (m-15)", pst.Percent(30) == 99.5);
        Check("eta finishing not unknown (m-15)", pst.EtaSec(30) == 1);
        // M-29/m-17/m-19 update hardening
        Check("compare versions suffix (m-17)",
            UpdateCore.CompareVersions("0.9.1-beta", "0.9.0") > 0
            && UpdateCore.CompareVersions("0.9.0", "0.9.0-beta") == 0);
        bool httpRejected = false;
        try {
            UpdateCore.ParseManifest("{\"version\":\"9.9.9\","
                + "\"zipUrl\":\"http://example.com/x.zip\",\"sha256\":\""
                + new string('a', 64) + "\"}");
        } catch (InvalidDataException) { httpRejected = true; }
        Check("manifest http zip rejected (M-29)", httpRejected);
        Check("cache-bust skips signed url (M-29)",
            UpdateCore.CacheBustUrl("https://x/y.zip?sig=abc")
                == "https://x/y.zip?sig=abc");
        string zipSlip = Path.Combine(dir, "slip.zip");
        using (var fs = File.Create(zipSlip))
        using (var zip = new System.IO.Compression.ZipArchive(fs,
                System.IO.Compression.ZipArchiveMode.Create)) {
            var entry = zip.CreateEntry("../evil.txt");
            using (var w = new StreamWriter(entry.Open())) w.Write("x");
        }
        bool slipRejected = false;
        try {
            UpdateCore.ExtractUpdate(zipSlip, Path.Combine(dir, "slip-out"));
        } catch (InvalidDataException) { slipRejected = true; }
        Check("zip-slip entry rejected (m-19)", slipRejected
            && !File.Exists(Path.Combine(dir, "evil.txt")));
        // m-08 recent prune/remove
        string recPath = Path.Combine(dir, "rec-prune.json");
        string realProj = Path.Combine(dir, "real.bjstudio");
        File.WriteAllText(realProj, "{}");
        RecentStore.Add(recPath, Path.Combine(dir, "gone.bjstudio"), "gone");
        RecentStore.Add(recPath, realProj, "real");
        Check("recent prune missing (m-08)",
            RecentStore.PruneMissing(recPath) == 1
            && RecentStore.List(recPath).Count == 1);
        Check("recent remove (m-08)", RecentStore.Remove(recPath, realProj)
            && RecentStore.List(recPath).Count == 0);
        // m-18 backup cleanup keeps newest
        string bakDir = Path.Combine(dir, "appdir");
        Directory.CreateDirectory(Path.Combine(bakDir, "backup-v0.7.0"));
        Directory.CreateDirectory(Path.Combine(bakDir, "backup-v0.8.0"));
        Directory.SetLastWriteTime(Path.Combine(bakDir, "backup-v0.7.0"),
            DateTime.Now.AddDays(-2));
        File.WriteAllText(Path.Combine(bakDir,
            AppInfo.ExeName + ".old"), "old");
        UpdateCore.CleanupOldBackups(bakDir);
        Check("backup cleanup keeps newest, drops .old (m-18)",
            Directory.Exists(Path.Combine(bakDir, "backup-v0.8.0"))
            && !Directory.Exists(Path.Combine(bakDir, "backup-v0.7.0"))
            && !File.Exists(Path.Combine(bakDir, AppInfo.ExeName + ".old")));
        // M-18 thumb cache cap
        var capCache = new ThumbCache();
        for (int i = 0; i < 80; i++)
            capCache.Put(ThumbCache.Key(0, "t" + i, "s"), "v" + i);
        Check("thumb cache capped (M-18)",
            capCache.Count == ThumbCache.MaxItems);


        // ===== v0.9.1 audit-fix adversarial =====
        bool ThrowsInvalid(Action a){ try{a();return false;}catch(InvalidDataException){return true;} }
        Check("manifest traversal version rejected", ThrowsInvalid(()=>
            UpdateCore.ParseManifest("{\"version\":\"../../evil\",\"zipUrl\":\"https://x/y.zip\",\"sha256\":\""+new string('a',64)+"\"}")));
        Check("manifest non-hex sha rejected", ThrowsInvalid(()=>
            UpdateCore.ParseManifest("{\"version\":\"0.9.1\",\"zipUrl\":\"https://x/y.zip\",\"sha256\":\""+new string('z',64)+"\"}")));
        Check("manifest valid accepted", UpdateCore.ParseManifest(
            "{\"version\":\"0.9.1\",\"zipUrl\":\"https://x/y.zip\",\"sha256\":\""+new string('A',64)+"\"}").version=="0.9.1");
        Check("installable whitelist", UpdateCore.IsInstallableFile("Banshkhali Jamaat Media Studio.exe")
            && UpdateCore.IsInstallableFile("ffmpeg.exe")
            && !UpdateCore.IsInstallableFile("settings.ini.bak")
            && !UpdateCore.IsInstallableFile("error-log.txt")
            && !UpdateCore.IsInstallableFile("data/titles.json")
            && !UpdateCore.IsInstallableFile("evil.bat"));
        // title wrong-person
        var ts2=new TitleStoreData(); ts2.Org0.Add(new TitleEntry{Title="আমীর",Name="আসল ব্যক্তি",PhotoPath="a.jpg"});
        ts2.Org0.Add(new TitleEntry{Title="সেক্রেটারি",Name="দ্বিতীয়",PhotoPath="b.jpg"});
        ts2.Org0.Add(new TitleEntry{Title="সদস্য"});
        var ed=new TitleListEditor(ts2,0);
        ed.Save(-1,"আমীর","","",true);
        Check("force-add existing does not erase person", ts2.Org0[0].Name=="আসল ব্যক্তি"&&ts2.Org0[0].PhotoPath=="a.jpg"&&ts2.Org0.Count==3);
        ed.Save(1,"আমীর","","",false);
        Check("rename onto existing no inherit, blank honoured", ts2.Org0.Count==2&&ts2.Org0[0].Title=="আমীর"&&ts2.Org0[0].Name==""&&ts2.Org0[0].PhotoPath=="");
        Check("blank title rejected", ThrowsInvalid(()=>ed.Save(-1,"  ","x","",true)));
        // deleted speakers stay deleted
        var pd=new ProjectData{Type="video-wide",Speakers=new List<SpeakerEntry>()};
        pd.Fields["name"]="পুরনো নাম"; pd.PhotoPath="card.jpg";
        Check("deleted-all speakers stay empty", pd.EnsureSpeakers().Count==0);
        var pl=new ProjectData{Type="video-wide",Speakers=null,PhotoPath="card.jpg"};
        Check("legacy no name/title no speaker from card photo", pl.EnsureSpeakers().Count==0);
        var pl2=new ProjectData{Type="video-wide",Speakers=null,PhotoPath="card.jpg"};
        pl2.Fields["name"]="নাম"; pl2.Fields["title"]="আমীর";
        var leg=pl2.EnsureSpeakers();
        Check("legacy speaker photo not card photo", leg.Count==1&&leg[0].PhotoPath=="");
        // overlap/end blocking
        var op=new VideoExportPlan{DesignId="video-wide",OutputPath="o.mp4"};
        op.Clips.Add(new ClipItem{Path="c.mp4",Duration=20,HasAudio=true});
        op.Speakers.Add(new SpeakerEntry{Name="ক",Start=1,Duration=6});
        op.Speakers.Add(new SpeakerEntry{Name="খ",Start=5,Duration=6});
        Check("overlap speakers block export", op.Validate().Count>0);
        op.Speakers[1].Start=18; op.Speakers[1].Duration=6;
        Check("speaker end beyond footage blocks", op.Validate().Count>0);
        op.Speakers[1].Start=8; op.Speakers[1].Duration=6;
        Check("valid speakers pass", op.Validate().Count==0);
        op.Clips[0].Duration=double.PositiveInfinity;
        Check("infinity clip blocks/normalized finite", op.Validate().Count>0||!double.IsInfinity(op.Clips[0].Duration));
        // ticker/loudness/speed graph
        var tp2=new VideoExportPlan{DesignId="video-wide-news",OutputPath="o.mp4"};
        tp2.Clips.Add(new ClipItem{Path="c.mp4",Duration=30,HasAudio=true});
        tp2.Layers.Add(new LayerFile("ticker","t.png",300,980,1620,64));
        tp2.Layers.Add(new LayerFile("logo","l.png",1740,30,150,150));
        tp2.Opt.TickerOn=true; tp2.Opt.LogoShine=true;
        string ga=FfmpegVideo.BuildExport(tp2);
        Check("ticker tiled no blank loop", ga.Contains("hstack")&&!ga.Contains("pad=iw+"));
        Check("no geq anywhere", !ga.Contains("geq="));
        Check("loudnorm+limiter+superfast+bt709", ga.Contains("loudnorm=I=-14")&&ga.Contains("alimiter")&&ga.Contains("superfast")&&ga.Contains("bt709"));
        Check("compare versions overflow safe", UpdateCore.CompareVersions("99999999999.0","1.0")>0);

        // ===== v0.9.2 audit phase 3: video professionalism =====
        double hs, he, fs2, fe;
        VideoTiming.WindowFor("video-vertical", "header", defOpt, 8, out hs, out he);
        VideoTiming.WindowFor("video-vertical", "footer", defOpt, 8, out fs2, out fe);
        Check("vertical header+footer exit together", hs == fs2 && he == fe);
        VideoTiming.WindowFor("video-song", "titletext", defOpt, 6, out hs, out he);
        Check("song title after chip (no pile-up)", hs >= 1.2);
        Check("return speaker 90s rule",
            SpeakerTiming.DefaultDuration(new List<SpeakerEntry>{
                new SpeakerEntry{Name="ক",Start=0,Duration=6}}, "ক", 50) == 4.5
            && SpeakerTiming.DefaultDuration(new List<SpeakerEntry>{
                new SpeakerEntry{Name="ক",Start=0,Duration=6}}, "ক", 120) == 6);
        var blurPlan=new VideoExportPlan{DesignId="video-vertical",OutputPath="o.mp4"};
        blurPlan.Clips.Add(new ClipItem{Path="c.mp4",Duration=20,HasAudio=true});
        blurPlan.Clips.Add(new ClipItem{Path="d.mp4",Duration=10,HasAudio=true});
        blurPlan.Opt.Framing=1;
        string ba=FfmpegVideo.BuildExport(blurPlan);
        Check("blur-fill framing graph", ba.Contains("gblur=sigma=28")&&ba.Contains("overlay=(W-w)/2:(H-h)/2"));
        Check("join micro-fades, no speech-eating fade",
            ba.Contains("afade=t=out:st=19.94:d=0.06")
            && ba.Contains("afade=t=in:st=0:d=0.08"));
        Check("quality CRF23/160k defaults", ba.Contains("-crf 23")&&ba.Contains("-b:a 160k"));
        blurPlan.Opt.Framing=3;
        Check("crop-top framing", FfmpegVideo.BuildExport(blurPlan).Contains("crop=1080:1920:((iw-ow)/2):0"));
        var legacyFraming=new VideoOptionsData{Fill=false,Framing=-1};
        legacyFraming.Normalize();
        Check("legacy Fill=false maps to fit framing", legacyFraming.Framing==2);
        var cardPlan=new VideoExportPlan{DesignId="video-wide",OutputPath="o.mp4"};
        cardPlan.Clips.Add(new ClipItem{Path="c.mp4",Duration=20,HasAudio=true});
        cardPlan.Layers.Add(new LayerFile("title","t.png",0,0,1920,1080));
        cardPlan.Layers.Add(new LayerFile("titlelogo","l.png",820,160,280,280));
        string ca=FfmpegVideo.BuildExport(cardPlan);
        Check("card logo no squash flip", !ca.Contains("abs(cos(PI*t/0.9))"));
        Check("ticker speed readable", !ga.Contains("mod(t*170"));


        // ===== v0.9.3 audit phase 4: design diversity =====
        var variantIds = new[] { "news","news-visit","news-inauguration",
            "news-meeting","news-rally","news-press","news-statement",
            "news-service","news-visit-sick","news-janaza","seminar",
            "training","iftar","sports","cultural","tree","blood",
            "scholarship","welcome","farewell" };
        var variants = new HashSet<string>();
        foreach (string vid in variantIds) variants.Add(DesignLayouts.Variant(vid));
        Check("20 categories, 20 distinct layouts", variants.Count == 20);
        Check("programme set = 10", variantIds.Length == 20
            && DesignLayouts.IsProgramme("blood")
            && DesignLayouts.IsProgramme("seminar")
            && !DesignLayouts.IsProgramme("news")
            && !DesignLayouts.IsProgramme("news-rally"));
        bool timeFields = true;
        foreach (string vid in variantIds) {
            if (!DesignLayouts.IsProgramme(vid)) continue;
            bool hasTime = false, hasDate = false, hasPlace = false;
            foreach (var fd in Catalog.ById(vid).Fields) {
                if (fd.Key == "time") hasTime = fd.Default == null || fd.Default == "";
                if (fd.Key == "date") hasDate = fd.IsDate;
                if (fd.Key == "place") hasPlace = true;
            }
            if (!hasTime || !hasDate || !hasPlace) timeFields = false;
        }
        Check("programme তারিখ/সময়/স্থান fields, time default blank (old projects)",
            timeFields);
        Check("kicker repeat suppressed (seminar)",
            DesignLayouts.EffectiveKicker("seminar", "সেমিনার",
                "আলোচনা সভা ও সেমিনার") == "কর্মসূচি");
        Check("kicker repeat suppressed (welcome/blood)",
            DesignLayouts.EffectiveKicker("welcome", "স্বাগতম",
                "স্বাগতম ও সংবর্ধনা") == "কর্মসূচি"
            && DesignLayouts.EffectiveKicker("blood", "রক্তদান",
                "স্বেচ্ছায় রক্তদান কর্মসূচি") == "কর্মসূচি");
        Check("kicker kept when informative",
            DesignLayouts.EffectiveKicker("news-rally", "মিছিল-বিক্ষোভ",
                "বিক্ষোভ মিছিল ও প্রতিবাদ সমাবেশ") == "মিছিল-বিক্ষোভ"
            && DesignLayouts.EffectiveKicker("news", "সংবাদ",
                "বাঁশখালীতে সড়ক নির্মাণকাজ") == "সংবাদ");
        double goldCr = DesignLayouts.ContrastRatio(
            DesignLayouts.GoldDarkRgb[0], DesignLayouts.GoldDarkRgb[1],
            DesignLayouts.GoldDarkRgb[2], DesignLayouts.PaperRgb[0],
            DesignLayouts.PaperRgb[1], DesignLayouts.PaperRgb[2]);
        Check("gold-dark on paper contrast >= 4.5 (was 3.51)", goldCr >= 4.5);
        Check("kicker repeat hidden on news (janaza/inauguration)",
            DesignLayouts.EffectiveKicker("news-janaza", "জানাজা ও দোয়া",
                "জানাজা ও দোয়া মাহফিল") == ""
            && DesignLayouts.EffectiveKicker("news-inauguration", "উদ্বোধন",
                "ভিত্তিপ্রস্তর স্থাপন ও শুভ উদ্বোধন") == "");
        Check("contrast black/white = 21",
            Math.Abs(DesignLayouts.ContrastRatio(0,0,0,255,255,255) - 21) < 0.1);
        Check("thumbnail placeholder clear of headline",
            DesignLayouts.PlaceholderCentreFrac(1080, 650) * 1080 < 650 - 150
            && DesignLayouts.PlaceholderCentreFrac(720, 300) * 720 < 300 - 100
            && DesignLayouts.PlaceholderCentreFrac(1920, 1280) <= 0.34);
        // old programme project (no time key) still loads, fields kept
        string oldProgPath = Path.Combine(dir, "old-prog.bjstudio");
        var oldProgData = new ProjectData { Type = "blood", Org = 0 };
        oldProgData.Fields["h1"] = "রক্তদান";
        oldProgData.Fields["date"] = "2026-12-30";
        oldProgData.Fields["place"] = "বাঁশখালী";
        JsonStore.Save(oldProgPath, oldProgData);
        var oldProg = JsonStore.Load<ProjectData>(oldProgPath);
        Check("old programme project opens without time field",
            oldProg != null && oldProg.Type == "blood"
            && oldProg.Fields["h1"] == "রক্তদান"
            && !oldProg.Fields.ContainsKey("time"));


        // ===== v0.9.4 audit phase 5: preview fidelity + coverage =====
        Check("preview no clip = static -1",
            VideoTiming.PreviewTimeFor(false, 2) == -1);
        Check("preview with clip = main t",
            VideoTiming.PreviewTimeFor(true, 3.5) == 3.5
            && VideoTiming.PreviewTimeFor(true, -2) == 0);
        Check("ticker speed clamp",
            VideoTiming.TickerSpeed(600) == 70
            && VideoTiming.TickerSpeed(1800) == 100
            && VideoTiming.TickerSpeed(6000) == 120);
        Check("ticker offset wraps period",
            Math.Abs(VideoTiming.TickerOffset(0, 1800)) < 0.001
            && Math.Abs(VideoTiming.TickerOffset(18, 1800)) < 0.001
            && VideoTiming.TickerOffset(9, 1800) == 900);
        {
            double dx, dy, al, sc;
            VideoTiming.LayerAnim("speaker0", 5.8, 5.8, 11.8, true,
                800, 104, out dx, out dy, out al, out sc);
            Check("layeranim speaker at start rise28 alpha0",
                dy == 28 && al == 0);
            VideoTiming.LayerAnim("speaker0", 8, 5.8, 11.8, true,
                800, 104, out dx, out dy, out al, out sc);
            Check("layeranim speaker hold identity",
                dx == 0 && al == 1 && sc == 1);
            VideoTiming.LayerAnim("panel", 0.65, 0.4, 5.4, true,
                1080, 380, out dx, out dy, out al, out sc);
            Check("layeranim panel mid slide-up",
                dy > 0 && dy < 380 && al > 0 && al < 1);
            VideoTiming.LayerAnim("panel", 2, 0.4, 5.4, false,
                1080, 380, out dx, out dy, out al, out sc);
            Check("layeranim off identity", dy == 0 && al == 1);
            VideoTiming.LayerAnim("chip", 0.25, 0, 3.5, true,
                400, 60, out dx, out dy, out al, out sc);
            Check("layeranim chip pop 0.9-1", sc > 0.9 && sc < 1);
        }
        {
            var opt = new VideoOptionsData { TickerOn = true };
            string lab = VideoTiming.VisibleLabel("video-wide-news", opt,
                new List<SpeakerEntry>(), 6, 2);
            Check("label includes tickerbar as ticker", lab.Contains("টিকার"));
            string sig1 = VideoTiming.VisibleSignature("video-wide-news",
                opt, new List<SpeakerEntry>(), 6, 0.45);
            string sig2 = VideoTiming.VisibleSignature("video-wide-news",
                opt, new List<SpeakerEntry>(), 6, 0.55);
            Check("signature anim bucket changes in transition",
                sig1 != sig2 && sig1.Contains("anim"));
            string sigA = VideoTiming.VisibleSignature("video-wide-news",
                opt, new List<SpeakerEntry>(), 6, 2.0);
            string sigB = VideoTiming.VisibleSignature("video-wide-news",
                opt, new List<SpeakerEntry>(), 6, 2.3);
            Check("signature ticker bucket advances", sigA != sigB);
        }
        Check("eta hours", FfmpegVideo.FormatEta(5400).Contains("ঘণ্টা"));
        {
            // probe anchored to Stream lines (metadata cannot fake)
            string fake = "Metadata:\n  comment: Audio: 1920x1080\n"
                + "Duration: 00:01:40.00, start: 0\n"
                + "Stream #0:0: Video: h264, yuv420p, 848x478, 30 fps\n";
            var pr = FfmpegVideo.ParseProbe(fake);
            Check("probe metadata fake rejected",
                !pr.HasAudio && pr.Width == 848 && pr.Height == 478
                && Math.Abs(pr.Duration - 100) < 0.01);
            string real = "Duration: 100:00:00.00\n"
                + "Stream #0:0: Video: h264, 1920x1080 [SAR 1:1]\n"
                + "Stream #0:1: Audio: aac, 48000 Hz\n";
            var pr2 = FfmpegVideo.ParseProbe(real);
            Check("probe real streams + 100h",
                pr2.HasAudio && pr2.Width == 1920
                && Math.Abs(pr2.Duration - 360000) < 0.01);
        }
        {
            int measures = 0;
            string longText = new string('ক', 200);
            string ell5 = TextFit.Ellipsize(longText,
                t => { measures++; return t.Length * 10f; }, 500);
            Check("ellipsize binary search few measures",
                ell5.Length <= 51 && measures < 20);
            Check("ellipsize tiny width",
                TextFit.Ellipsize("hello", t => t.Length * 10f, 5) == "…");
            string nm5, ti5;
            Check("committee bare em-dash split",
                TextUtil.SplitCommitteeRow("নাম—আমীর", out nm5, out ti5)
                && nm5 == "নাম" && ti5 == "আমীর");
            double nv5;
            Check("numtext exponent rejected",
                !NumText.TryParse("1e2", out nv5)
                && NumText.TryParse("১,৫", out nv5) && nv5 == 1.5);
            Check("pathguard ads/trailing dot",
                PathGuard.SamePath(@"C:\a\file.mp4:stream", @"C:\a\file.mp4.")
                || PathGuard.Normalize("/tmp/file.mp4:stream")
                    == PathGuard.Normalize("/tmp/file.mp4."));
        }
        {
            // dead-field fixes
            var vert = Catalog.ById("video-vertical");
            bool vertDate = false;
            foreach (var fd5 in vert.Fields) if (fd5.Key == "date") vertDate = true;
            var wide = Catalog.ById("video-wide");
            bool wideOutro = false;
            foreach (var fd6 in wide.Fields) if (fd6.Key == "outro") wideOutro = true;
            Check("vertical no dead date, wide has outro",
                !vertDate && wideOutro);
        }

        // ===== v0.9.5 bright video + thumbnails + wheel guard =====
        {
            var o95 = new VideoOptionsData();
            Check("bright defaults: logo left, grade on medium, panel stays",
                o95.LogoPos == 1 && o95.BrightGrade && o95.BrightLevel == 1
                && o95.PersistentStrap);
            // old project JSON (no new members, logo right, strap off)
            string old95 = Path.Combine(dir, "old95.bjstudio");
            File.WriteAllText(old95, "{\"Type\":\"video-square-news\","
                + "\"VideoOptions\":{\"LogoPos\":0,\"PersistentStrap\":false}}");
            var p95 = JsonStore.Load<ProjectData>(old95);
            p95.Normalize();
            Check("old project migrates logo-left/panel-stay/grade-on",
                p95.VideoOptions.LogoPos == 1
                && p95.VideoOptions.PersistentStrap
                && p95.VideoOptions.BrightGrade);
            // user choice after migration is preserved
            p95.VideoOptions.LogoPos = 0;
            p95.VideoOptions.PersistentStrap = false;
            p95.VideoOptions.BrightGrade = false;
            p95.Normalize();
            Check("post-migration user choices preserved",
                p95.VideoOptions.LogoPos == 0
                && !p95.VideoOptions.PersistentStrap
                && !p95.VideoOptions.BrightGrade);
            Check("bright grade medium filter",
                FfmpegVideo.BrightGradeFilter(o95).Contains("saturation=1.35")
                && FfmpegVideo.BrightGradeFilter(o95).Contains("contrast=1.08"));
            Check("bright grade off empty",
                FfmpegVideo.BrightGradeFilter(
                    new VideoOptionsData { BrightGrade = false }) == "");
            var plan95 = new VideoExportPlan { DesignId = "video-square-news",
                OutputPath = "x.mp4" };
            plan95.Clips.Add(new ClipItem { Path = "c.mp4", Duration = 12,
                HasAudio = true });
            plan95.Layers.Add(new LayerFile("panel", "p.png", 0, 660, 1080, 420, 0, -1));
            plan95.Layers.Add(new LayerFile("paneltext", "t.png", 64, 692, 952, 300, 0.35, -1));
            plan95.Layers.Add(new LayerFile("logo", "l.png", 30, 30, 102, 102));
            plan95.Layers.Add(new LayerFile("frame", "f.png", 0, 0, 1080, 1080));
            plan95.Speakers.Add(new SpeakerEntry { Name = "বক্তা", Start = 5.8, Duration = 6 });
            string args95 = FfmpegVideo.BuildExport(plan95);
            Check("export graph has bright grade", args95.Contains("saturation=1.35"));
            Check("export graph panel slide 0.6 easeOutCubic",
                args95.Contains("/0.6") && args95.Contains("pow(1-"));
            Check("export graph no chip overshoot bounce",
                !args95.Contains("0.08*sin"));
            double ts, te;
            VideoTiming.WindowFor("video-square-news", "paneltext", o95, 6, out ts, out te);
            Check("paneltext stagger start 0.35 stays", ts == 0.35 && te < 0);
            VideoTiming.WindowFor("video-square-news", "frame", o95, 6, out ts, out te);
            Check("frame border whole video", ts == 0 && te < 0);
            bool hasFrame = true, hasText = true;
            foreach (var sp95 in VideoDesigns.Specs) {
                if (Array.IndexOf(sp95.Layers, "frame") < 0) hasFrame = false;
            }
            foreach (string id95 in new[] { "video-square", "video-square-news",
                    "video-portrait", "video-speech", "video-wide-news", "video-press" }) {
                bool found = false;
                foreach (string k95 in VideoDesigns.Spec(id95).Layers)
                    if (k95 == "paneltext") found = true;
                if (!found) hasText = false;
            }
            Check("all video designs have frame layer", hasFrame);
            Check("panel designs have staggered text layer", hasText);
            Check("wheel guard blocks dropdown/volume/numeric/date",
                WheelGuard.ShouldBlock("ComboBox", false)
                && WheelGuard.ShouldBlock("TrackBar", false)
                && WheelGuard.ShouldBlock("NumericUpDown", false)
                && WheelGuard.ShouldBlock("DateTimePicker", false));
            Check("wheel guard allows open dropdown + page controls",
                !WheelGuard.ShouldBlock("ComboBox", true)
                && !WheelGuard.ShouldBlock("Panel", false)
                && !WheelGuard.ShouldBlock("TextBox", false)
                && !WheelGuard.ShouldBlock("ListBox", false));
            Check("speaker default still 6s window",
                new SpeakerEntry().Duration == 6
                && Math.Abs(new SpeakerEntry().End - 11.8) < 0.01);
        }

        // export-test mode: print real export args for a design + layer dir
        if (args.Length >= 4 && args[0] == "--export-test") {
            // args: --export-test <design> <layerDir> <output> <clip1> [clip2 ...]
            // clip spec: path|duration|audio|trimStart|trimEnd|mute|rotate
            var tp = new VideoExportPlan { DesignId = args[1], OutputPath = args[3] };
            tp.Opt.Quality = 0;
            string bjFraming = Environment.GetEnvironmentVariable("BJ_FRAMING");
            if (!string.IsNullOrEmpty(bjFraming)) tp.Opt.Framing = int.Parse(bjFraming);
            if (Environment.GetEnvironmentVariable("BJ_TICKER") == "1")
                tp.Opt.TickerOn = true;
            if (Environment.GetEnvironmentVariable("BJ_SHINE") == "1")
                tp.Opt.LogoShine = true;
            if (Environment.GetEnvironmentVariable("BJ_NOANIM") == "1")
                tp.Opt.Animation = false;
            string layerDir = args[2];
            var kinds = new List<string>();
            string listPath = Path.Combine(layerDir, "layers.txt");
            if (File.Exists(listPath))
                foreach (string k in File.ReadAllLines(listPath))
                    if (k.Trim().Length > 0) kinds.Add(k.Trim());
            else {
                kinds.AddRange(VideoDesigns.Spec(args[1]).Layers);
                if (tp.Opt.EffectiveIntro(VideoDesigns.Spec(args[1])))
                    { kinds.Add("title"); kinds.Add("titlelogo"); }
                if (tp.Opt.EffectiveOutro(VideoDesigns.Spec(args[1])))
                    { kinds.Add("outro"); kinds.Add("outrologo"); }
            }
            foreach (string kind in kinds) {
                string lp = Path.Combine(layerDir, kind + ".png");
                string meta = File.ReadAllText(Path.Combine(layerDir, kind + ".txt"));
                var parts = meta.Split(',');
                double lst = parts.Length > 4 ? double.Parse(parts[4],
                    System.Globalization.CultureInfo.InvariantCulture) : 0;
                double len2 = parts.Length > 5 ? double.Parse(parts[5],
                    System.Globalization.CultureInfo.InvariantCulture) : -1;
                tp.Layers.Add(new LayerFile(kind, lp, int.Parse(parts[0]),
                    int.Parse(parts[1]), int.Parse(parts[2]), int.Parse(parts[3]),
                    lst, len2));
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
