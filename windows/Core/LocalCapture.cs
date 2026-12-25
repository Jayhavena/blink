// The Windows trial keeps one local item per Notebook. Its saved text and
// unfinished corrections share an atomic snapshot, never a sync operation.
public partial class Notebook
{
    void RequireLocal(int count)
    {
        if (Data.CloudRevision != null || Data.Notes.Length != count || Data.DeletedAt != null)
            throw new InvalidOperationException("该条目已更改，请刷新列表。");
    }

    public void StageLocal(string body, string quote, long at)
    {
        RequireLocal(0);
        Stage(body, false, quote, at);
    }

    static Clip? Quotation(string text) =>
        string.IsNullOrWhiteSpace(text) ? null : new Clip("", text, "");

    // Invalidate the sidecar in the same commit, even if the process dies
    // before the next screen refresh or the old .draft can be removed.
    void Snapshot(State next) => Commit(next with { DraftVersion = Guid.NewGuid() });

    public void SaveLocal(long at)
    {
        RequireLocal(0);
        if (string.IsNullOrWhiteSpace(Data.Draft) && string.IsNullOrWhiteSpace(Data.DraftQuote))
            throw new InvalidOperationException("请填写正文或摘录。");
        var note = new Note(Guid.NewGuid(), Data.Draft, at, false, Excerpt: Quotation(Data.DraftQuote));
        // Account workspaces sync only a newly captured nonempty body. Excerpts are local.
        bool linked = owner != null && !string.IsNullOrWhiteSpace(note.Content);
        var queue = linked ? Enqueue(note.Id, new { content = note.Content.Trim(), isTodo = false, createdAt = at, updatedAt = at }) : PendingWrites;
        Snapshot(Data with { Draft = "", DraftQuote = "", DraftAt = null, Notes = [note], Queue = queue, CloudRevision = linked ? 0L : null });
    }

    public void StageRevision(LocalEdit? change)
    {
        RequireLocal(1);
        var saved = Data.Notes[0];
        if (change?.Body == saved.Content && change.Quote == (saved.Excerpt?.Quote ?? "")) change = null;
        if (change != Data.Revision) Snapshot(Data with { Revision = change });
    }

    public void ApplyRevision()
    {
        RequireLocal(1);
        if (Data.Revision is not { } edit) return;
        if (string.IsNullOrWhiteSpace(edit.Body) && string.IsNullOrWhiteSpace(edit.Quote))
            throw new InvalidOperationException("请保留正文或摘录。");
        var note = Data.Notes[0] with { Content = edit.Body, Excerpt = Quotation(edit.Quote) };
        Snapshot(Data with { Notes = [note], Revision = null });
    }

    public void SetLocalDeletion(long? at)
    {
        if (Data.CloudRevision != null || Data.Notes.Length > 1) throw new InvalidOperationException();
        Snapshot(Data with { DeletedAt = at });
    }

    public void PurgeLocal()
    {
        if (Data.CloudRevision != null || Data.DeletedAt == null) throw new InvalidOperationException();
        // Trash already contains the full snapshot. Remove it last so that an
        // interrupted purge cannot bring back a draft without its trash flag.
        foreach (var suffix in new[] { ".draft.new", ".new", ".draft", "" }) File.Delete(path + suffix);
    }
}
