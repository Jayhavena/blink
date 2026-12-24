static class WorkbenchChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string dir = Directory.CreateDirectory(Path.Combine(root, "desktop")).FullName;
        check(DesktopSettings.Read(dir) == new DesktopSettings(), "first start follows Windows with motion enabled");
        var dark = new DesktopSettings(Appearance.Dark, false);
        dark.Write(dir);
        check(DesktopSettings.Read(dir) == dark, "theme and motion survive restart");
        string path = Path.Combine(dir, "desktop.json");
        Directory.CreateDirectory(path + ".new");
        try { new DesktopSettings().Write(dir); throw new Exception("expected write failure"); }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        check(DesktopSettings.Read(dir) == dark, "preference write failure leaves previous file intact");
        File.WriteAllText(path, "{");
        check(DesktopSettings.Read(dir) == new DesktopSettings(), "partial preference file falls back to defaults");
        File.WriteAllText(path, "{\"Theme\":456}");
        check(DesktopSettings.Read(dir) == new DesktopSettings(), "unknown theme falls back to defaults");

        var notes = new TrialNotes(dir);
        notes.Save("range 的终点", "不包含 stop");
        var visible = notes.Find(Shelf.Saved, ["range"]);
        visible[0].Book.StageRevision(new LocalEdit("range 不含终点", "不包含 stop", 4));
        notes.Save("无关的内容");
        notes.Park("range 草稿");
        TrialItem[] Query() => notes.Find(Shelf.Saved, ["range"]);
        check(Workbench.NewMatches(Query(), visible) == 0, "unrelated capture and draft do not trigger pending results");
        notes.Save("第一条新记录", "RANGE(100)");
        notes.Save("range(1,100)");
        check(Workbench.NewMatches(Query(), visible) == 2 && visible.Single().Edit?.Caret == 4,
            "new body and quote matches counted without changing current revision");
        var refreshed = Query();
        check(Workbench.NewMatches(Query(), refreshed) == 0, "refresh acknowledges matches once");
        var item = visible.Single();
        item.Book.StageRevision(new LocalEdit("修改到不再匹配", "另存的原文"));
        item.Book.ApplyRevision();
        check(Workbench.NewMatches(Query(), refreshed) == 0 && !Query().Contains(item),
            "out-of-filter edit never appears as a new match");
        var sample = Workbench.Preview("01234567890🌧后续\nRANGE(1, 100)", ["range"], 12);
        check(sample.Contains("RANGE") && !sample.Contains('\n') && sample.StartsWith('…'),
            "long excerpt preview reveals match");
        check(Workbench.Preview("01234567890🌧后续", [], 12) == "01234567890🌧…", "preview keeps surrogate pair");
    }
}
