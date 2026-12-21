using System.Text.Json;

static class LibraryChecks
{
    public static void Run(string root, Action<bool, string> check)
    {
        string dir = Directory.CreateDirectory(Path.Combine(root, "library")).FullName;
        string FileFor(Guid id) => Path.Combine(dir, $"trial-{id:N}.json");
        string legacy = FileFor(Guid.NewGuid()), oldDraft = FileFor(Guid.NewGuid());
        var noteId = Guid.NewGuid();
        File.WriteAllText(legacy, JsonSerializer.Serialize(new
        {
            Draft = "", Todo = false,
            Notes = new[] { new { Id = noteId, Content = "第一版试玩记录", CreatedAt = 1710000000000L, IsTodo = false } }
        }));
        File.WriteAllText(oldDraft + ".draft", JsonSerializer.Serialize(new { Version = Guid.Empty, Text = "早期草稿", Todo = false }));
        var bytes = File.ReadAllBytes(legacy);
        var notes = new TrialNotes(dir);
        TrialItem[] Find(Shelf shelf, string query = "") => notes.Find(shelf, TrialNotes.Words(query));
        check(notes.Unreadable == 0 && Find(Shelf.Saved).Single().Saved!.Id == noteId &&
            Find(Shelf.Drafts).Single().Body == "早期草稿" && bytes.SequenceEqual(File.ReadAllBytes(legacy)),
            "legacy snapshots and independent sidecars load without migration");
        const string body = "  订单检查\r\n保留空格  ", quote = "server TIMEOUT\r\n摘录原文 🌧  ";
        notes.Checkpoint(body, quote);
        var active = notes.Current!;
        try { notes.ToggleTrash(active); throw new Exception(); } catch (InvalidOperationException) { }
        check(Find(Shelf.Drafts).Length == 2 && !notes.CanResume, "active draft cannot be deleted or opened twice");
        notes = new(dir);
        var first = Find(Shelf.Drafts, "订单 timeout").Single();
        check(first.Body == body && first.Quote == quote && first.Snippet(["timeout"], false).Contains("摘录"),
            "crash checkpoint preserves body and clip separately");
        notes.Park("下一个草稿", "另一段");
        check(notes.Resume(first) == body && notes.Current!.Quote == quote, "resume selected draft independent of order");
        notes.FailNextSave = true;
        try { notes.Save(body, quote); throw new Exception(); } catch (IOException) { }
        check(Find(Shelf.Saved).Length == 1 && notes.Current == first && notes.Save(body, quote), "clip survives failed save and retry");
        notes = new(dir);
        var item = Find(Shelf.Saved, "订单\t TIMEout").Single();
        check(item.Body == body && item.Quote == quote && !Find(Shelf.Drafts, "订单").Any() &&
            notes.Find(Shelf.Saved, ["订单"], item.Date.Date).Single() == item &&
            notes.Find(Shelf.Saved, ["订单"], item.Date.Date.AddDays(1)).Length == 0, "all words across fields, immutable local save date");
        var original = item.Saved!;
        item.Book.StageRevision(new("已更改正文", "编辑中的引文", 3));
        notes = new(dir);
        item = Find(Shelf.Saved, "编辑中").Single();
        check(item == Find(Shelf.Saved, "订单").Single() && item.Edit!.Caret == 3 &&
            Find(Shelf.Saved, "订单 编辑中").Length == 0 && item.Saved == original, "pending edit searchable without mixing versions");
        item.Book.StageRevision(null);
        check(item.Saved == original && item.Edit == null, "discard keeps original");
        item.Book.StageRevision(new("更改正文", "新引文"));
        item.Book.ApplyRevision();
        check(item.Saved!.Id == original.Id && item.Saved.CreatedAt == original.CreatedAt && item.Edit == null &&
            item.Body == "更改正文" && item.Quote == "新引文", "edit in place preserves id and date");
        notes.ToggleTrash(item);
        var draft = Find(Shelf.Drafts, "下一个").Single();
        notes.ToggleTrash(draft);
        notes = new(dir);
        check(Find(Shelf.Trash).Length == 2 && Find(Shelf.Saved, "更改").Length == 0 && Find(Shelf.Drafts, "另一段").Length == 0,
            "deleted items excluded after restart");
        foreach (var deleted in Find(Shelf.Trash)) notes.ToggleTrash(deleted);
        check(Find(Shelf.Drafts, "另一段").Single().Body == "下一个草稿" &&
            Find(Shelf.Saved, "更改").Single().Saved!.Id == original.Id, "restore retains record and draft categories");
        draft = Find(Shelf.Drafts, "早期").Single();
        notes.ToggleTrash(draft);
        notes.Purge(draft);
        notes = new(dir);
        check(!File.Exists(oldDraft) && !File.Exists(oldDraft + ".draft") && !Find(Shelf.Drafts, "早期").Any(),
            "purge removes snapshot and sidecar without resurrection");
        notes.Park("", quote);
        notes = new(dir);
        check(notes.Resume() == "" && notes.Current!.Quote == quote && notes.Save("", quote) &&
            Find(Shelf.Saved, "TIMEOUT").Single().Body.Length == 0, "quote-only resume and save");
        notes.Checkpoint("移除测试", "被替换");
        notes.Checkpoint("移除测试", "替换结果");
        notes.Park("移除测试", "");
        notes = new(dir);
        check(Find(Shelf.Drafts, "移除测试").Single().Quote.Length == 0, "removed quote stays removed");
        var fresh = Directory.CreateDirectory(Path.Combine(root, "clip-fault")).FullName;
        var fault = new TrialNotes(fresh);
        fault.Checkpoint(body, quote);
        string path = Directory.GetFiles(fresh, "*.draft").Single()[..^6];
        Directory.CreateDirectory(path + ".new");
        try { fault.Save(body + "补", quote); throw new Exception("expected IO failure"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        fault = new TrialNotes(fresh);
        check(fault.Resume() == body + "补" && fault.Current!.Quote == quote && fault.Find(Shelf.Saved, []).Length == 0,
            "real write failure with clip survives restart");
        Directory.Delete(path + ".new");
        fault.Save(body + "补", quote);
        var saved = fault.Find(Shelf.Saved, []).Single();
        saved.Book.StageRevision(new("改稿", "改后的原文"));
        Directory.CreateDirectory(path + ".new");
        try { saved.Book.ApplyRevision(); throw new Exception("expected edit failure"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        saved = new TrialNotes(fresh).Find(Shelf.Saved, []).Single();
        check(saved.Body == body + "补" && saved.Quote == quote && saved.Edit!.Quote == "改后的原文",
            "failed edit retains original and staged version");
        Directory.Delete(path + ".new");
        saved.Book.ApplyRevision();
        check(new TrialNotes(fresh).Find(Shelf.Saved, []).Single().Body == "改稿", "retry edit remains a single record");
        var bad = FileFor(Guid.NewGuid());
        File.WriteAllText(bad, "{");
        notes = new(dir);
        check(notes.Unreadable == 1 && File.ReadAllText(bad) == "{" && Find(Shelf.Saved).Length == 3,
            "corrupt file isolated without rewriting");
    }
}
