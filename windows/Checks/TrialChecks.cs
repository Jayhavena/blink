static class TrialChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "trial")).FullName;
        var sentinel = Path.Combine(folder, "local.json");
        File.WriteAllText(sentinel, "unrelated");
        TrialNotes notes = new(folder);
        Note[] Records() => Directory.GetFiles(folder, "trial-*.json")
            .SelectMany(path => new Notebook(path).Data.Notes).ToArray();
        notes.Park("  ");
        check(!notes.CanResume && !notes.Save("\r\n") && Directory.GetFiles(folder).Length == 1, "trial empty");
        const string draft = "先查订单\r\n再重试";
        notes.Park(draft);
        check(notes.CanResume && Records().Length == 0, "trial park does not submit");
        notes = new(folder);
        check(notes.Save("另写一句") && notes.CanResume && Records().Single().Content == "另写一句",
            "trial fresh save keeps parked draft");
        notes = new(folder);
        check(notes.Resume() == draft && !notes.CanResume, "trial explicit resume after restart");
        notes.Park(draft + "。");
        notes.Park("第二份");
        check(notes.Resume() == "第二份" && notes.Save("第二份补完") && notes.Resume() == draft + "。",
            "trial separate draft identities");
        notes.FailNextSave = true;
        try { notes.Save("重试一次"); throw new Exception("expected failure"); }
        catch (IOException) { }
        check(!notes.FailNextSave && Records().Length == 2, "trial injected save failure");
        notes.Park("重试一次");
        notes = new(folder);
        string retry = notes.Resume();
        check(retry == "重试一次" && notes.Save(retry) && !notes.Save("") && Records().Count(r => r.Content == retry) == 1,
            "trial retry writes exactly one");
        notes = new(folder);
        check(!notes.CanResume && File.ReadAllText(sentinel) == "unrelated", "trial no stale draft or unrelated edits");

        notes.Park("写入失败前");
        var active = Directory.GetFiles(folder, "trial-*.json.draft")
            .Select(p => p[..^6]).Single(p => !File.Exists(p));
        notes.Resume();
        Directory.CreateDirectory(active + ".new");
        try { notes.Save("新内容"); throw new Exception("write should fail"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        check(new Notebook(active).Data.Draft == "新内容" && Records().Length == 3, "trial real commit failure");
        Directory.CreateDirectory(active + ".draft.new");
        try { notes.Park("未能落盘"); throw new Exception("park should fail"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        check(!notes.CanResume && new Notebook(active).Data.Draft == "新内容", "trial failed park keeps active draft");
        Directory.Delete(active + ".draft.new");
        Directory.Delete(active + ".new");
        check(notes.Save("未能落盘") && new Notebook(active).Data.Notes.Single().Content == "未能落盘" &&
            !new TrialNotes(folder).CanResume, "trial recovery uses same item");
    }
}
