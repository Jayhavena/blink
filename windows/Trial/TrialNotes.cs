using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal enum Shelf { Saved, Drafts, Trash }

internal sealed class TrialItem(Notebook book, long fallback)
{
    public Notebook Book => book;
    public Note? Saved => book.Data.Notes.SingleOrDefault();
    public string Body => Saved?.Content ?? book.Data.Draft;
    public string Quote => Saved?.Excerpt?.Quote ?? book.Data.DraftQuote;
    public LocalEdit? Edit => book.Data.Revision;
    public bool Draft => Saved == null;
    public bool Cloud => book.CloudLinked;
    public string CloudLabel => !Cloud ? "" : book.PendingWrites.Length > 0 ? "待同步" : "账号记录";
    public Shelf Shelf => book.Data.DeletedAt.HasValue ? Shelf.Trash : Draft ? Shelf.Drafts : Shelf.Saved;
    public long Time => Saved?.CreatedAt ?? book.Data.DraftAt ?? fallback;
    public long Order => book.Data.DeletedAt ?? Time;
    public DateTime Date => DateTimeOffset.FromUnixTimeMilliseconds(Time).LocalDateTime;

    static bool Contains(string text, string word) => text.Contains(word, StringComparison.OrdinalIgnoreCase);
    public bool Matches(string[] words, bool revision)
    {
        if (revision && Edit == null) return false;
        string body = revision ? Edit!.Body : Body, quote = revision ? Edit!.Quote : Quote;
        return words.All(word => Contains(body, word) || Contains(quote, word));
    }

    public string Snippet(string[] words, bool revision)
    {
        string body = revision ? Edit!.Body : Body, quote = revision ? Edit!.Quote : Quote;
        string Part(string text, string[] terms)
        {
            text = text.Replace('\r', ' ').Replace('\n', ' ');
            int hit = terms.Select(w => text.IndexOf(w, StringComparison.OrdinalIgnoreCase))
                .Where(i => i >= 0).DefaultIfEmpty(0).Min();
            int start = Math.Max(0, hit - 8), end = Math.Min(text.Length, start + 48);
            if (start > 0 && char.IsLowSurrogate(text[start])) start--;
            if (end < text.Length && char.IsLowSurrogate(text[end])) end++;
            return (start > 0 ? "…" : "") + text[start..end] + (end < text.Length ? "…" : "");
        }
        bool inBody = !string.IsNullOrWhiteSpace(body) && (words.Length == 0 || words.Any(w => Contains(body, w)));
        bool inQuote = !string.IsNullOrWhiteSpace(quote) && (!inBody || words.Any(w => Contains(quote, w)));
        return (inBody ? Part(body, words) : "") + (inQuote ? (inBody ? "\n" : "") + "摘录 · " + Part(quote, words) : "");
    }
}

internal sealed class TrialNotes
{
    readonly string folder;
    readonly Guid? owner;
    long cursor;
    bool syncing;
    public Guid? Owner => owner;
    public int PendingCount => items.Sum(item => item.Book.PendingWrites.Length);
    readonly List<TrialItem> items = new();
    long lastDraft;
    public TrialItem? Current { get; private set; }
    public int Unreadable { get; private set; }
    public bool FailNextSave { get; set; }
    public event Action? Changed;
    static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public bool CanResume => Current == null && items.Any(x => x.Shelf == Shelf.Drafts);

    public TrialNotes(string folder, Guid? owner = null)
    {
        this.folder = folder;
        this.owner = owner;
        if (owner == Guid.Empty) throw new ArgumentException();
        Directory.CreateDirectory(folder);
        var files = Directory.EnumerateFiles(folder, "trial-*.json*")
            .Where(p => p.EndsWith(".json") || p.EndsWith(".json.draft"))
            .GroupBy(p => p.EndsWith(".draft") ? p[..^6] : p);
        foreach (var group in files)
        {
            if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(group.Key)[6..], "N", out _)) continue;
            try
            {
                var at = new DateTimeOffset(group.Max(File.GetLastWriteTimeUtc)).ToUnixTimeMilliseconds();
                var book = new Notebook(group.Key, owner);
                var state = book.Data;
                if (state.Notes.Length > 1 || state.DraftQuote == null ||
                    state.Notes.Any(n => n?.Content == null) ||
                    state.Revision is { Body: null } or { Quote: null }) throw new InvalidDataException();
                var item = new TrialItem(book, at);
                _ = item.Date;
                if (!Empty(item.Body, item.Quote)) items.Add(item);
                if (item.Draft) lastDraft = Math.Max(lastDraft, item.Time);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                or JsonException or ArgumentOutOfRangeException) { Unreadable++; }
        }
    }

    Notebook NewBook() => new(Path.Combine(folder, $"trial-{Guid.NewGuid():N}.json"), owner);

    public async Task Sync(TrialCloudClient client, Session session, CancellationToken cancel)
    {
        if (owner == null || owner != session.Owner || syncing) throw new InvalidOperationException("同步账号不匹配或正在同步。");
        if (Unreadable > 0) throw new InvalidDataException("账号中有无法读取的文件，先保留原文件并暂停同步，避免重复记录。");
        syncing = true;
        try
        {
            foreach (var item in items.Where(i => i.Book.PendingWrites.Length > 0).ToArray())
            {
                while (item.Book.PendingWrites.FirstOrDefault() is Pending op)
                {
                    item.Book.ValidateTrialCreate(op);
                    await client.Create(op, session, cancel);
                    cancel.ThrowIfCancellationRequested();
                    item.Book.AcknowledgeTrial(op);
                    Changed?.Invoke();
                }
            }
            var remote = await client.Pull(session, cursor, cancel);
            foreach (var row in remote)
            {
                cancel.ThrowIfCancellationRequested();
                var known = items.SingleOrDefault(i => i.Saved?.Id == row.Id);
                if (known == null)
                {
                    var book = NewBook();
                    book.MirrorTrial(row);
                    items.Add(new TrialItem(book, row.CreatedAt));
                }
                else if (known.Book.PendingWrites.Length == 0) known.Book.MirrorTrial(row);
                else throw new InvalidDataException("远端记录与尚未确认的本地操作重叠。");
            }
            if (remote.Length > 0)
            {
                cursor = remote[^1].Revision;
                Changed?.Invoke();
            }
        }
        finally { syncing = false; }
    }

    public static bool Empty(string body, string quote) =>
        string.IsNullOrWhiteSpace(body) && string.IsNullOrWhiteSpace(quote);
    public static string[] Words(string query) => query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    public TrialItem[] Find(Shelf shelf, string[] words, DateTime? day = null) =>
        items.Where(x => x.Shelf == shelf && (day == null || x.Date.Date == day.Value.Date)
            && (x.Matches(words, false) || x.Matches(words, true)))
            .OrderByDescending(x => x.Order).ToArray();

    public string Resume(TrialItem? selected = null)
    {
        selected ??= Find(Shelf.Drafts, []).FirstOrDefault();
        if (Current != null || selected == null || !items.Contains(selected) || selected.Shelf != Shelf.Drafts)
            throw new InvalidOperationException("草稿不可用。");
        Current = selected;
        Changed?.Invoke();
        return selected.Body;
    }

    public void Checkpoint(string body, string quote)
    {
        if (Empty(body, quote)) return;
        var item = Current ?? new TrialItem(NewBook(), Now);
        if (item.Body == body && item.Quote == quote) return;
        lastDraft = Math.Max(Now, lastDraft + 1);
        item.Book.StageLocal(body, quote, lastDraft);
        if (Current == null) items.Add(item);
        Current = item;
        Changed?.Invoke();
    }

    public void Park(string text, string quote = "")
    {
        Checkpoint(text, quote);
        if (Current == null) return;
        // An intentionally emptied draft remains recoverable under Recently deleted.
        if (Empty(text, quote)) Current.Book.SetLocalDeletion(Now);
        Current = null;
        Changed?.Invoke();
    }

    public bool Save(string text, string quote = "")
    {
        if (Empty(text, quote)) return false;
        Checkpoint(text, quote);
        if (FailNextSave)
        {
            FailNextSave = false;
            throw new IOException("试玩模拟写入失败");
        }
        Current!.Book.SaveLocal(Now);
        Current = null;
        Changed?.Invoke();
        return true;
    }

    public void ToggleTrash(TrialItem item)
    {
        if (item == Current || !items.Contains(item)) throw new InvalidOperationException("请先收起正在续写的草稿。");
        item.Book.SetLocalDeletion(item.Shelf == Shelf.Trash ? null : Now);
        Changed?.Invoke();
    }

    public void Purge(TrialItem item)
    {
        if (!items.Contains(item) || item.Shelf != Shelf.Trash) throw new InvalidOperationException();
        item.Book.PurgeLocal();
        items.Remove(item);
        Changed?.Invoke();
    }
}
