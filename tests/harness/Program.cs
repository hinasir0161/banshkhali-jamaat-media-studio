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
        Check("org0 titles seeded 16", titles.Org0.Count == 16);
        Check("org1 titles seeded 9", titles.Org1.Count == 9);
        Check("org2 titles seeded 6", titles.Org2.Count == 6);
        bool allBlank = true;
        foreach (var list in new[] { titles.Org0, titles.Org1, titles.Org2 })
            foreach (var e in list) if (e.Name.Length > 0 || e.PhotoPath.Length > 0) allBlank = false;
        Check("no prefilled names/photos", allBlank);
        Check("org0 first title আমীর", titles.Org0[0].Title == "আমীর");
        Check("youth সাংস্কৃতিক সম্পাদক", titles.Org2[1].Title == "সাংস্কৃতিক সম্পাদক");

        // title edit persistence
        titles.Org0[0].Name = "পরীক্ষা নাম";
        titles.Org0.Add(new TitleEntry { Title = "নতুন পদবি" });
        JsonStore.Save(titlesPath, titles);
        var reloaded = TitleStore.LoadOrSeed(titlesPath);
        Check("title name persists", reloaded.Org0[0].Name == "পরীক্ষা নাম");
        Check("added title persists", reloaded.Org0.Count == 17);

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

        Console.WriteLine("RESULT pass=" + _pass + " fail=" + _fail);
        return _fail == 0 ? 0 : 1;
    }
}
