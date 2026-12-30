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
            "{\"version\":\"0.2.0\",\"zipUrl\":\"https://example.com/x.zip\",\"sha256\":\"abc\",\"notes\":\"নতুন\"}");
        Check("manifest parse", m.version == "0.2.0" && m.notes == "নতুন");
        Check("version compare newer", UpdateCore.CompareVersions("0.2.0", "0.1.0") > 0);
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
        Check("version 0.2.0", AppInfo.Version == "0.2.0");
        Check("catalog total 35", Catalog.Types.Length == 35);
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
        Check("groups 10/10/7/5/2/1", news==10 && prog==10 && card==7 && thumb==5 && video==2 && notice==1);
        Check("30 square designs", news+prog+card+3 == 30);
        Check("unique ids", ids.Count == 35);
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

        Console.WriteLine("RESULT pass=" + _pass + " fail=" + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
