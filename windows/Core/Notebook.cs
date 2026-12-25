using System.Text.Json;

public record Note(Guid Id, string Content, long CreatedAt, bool IsTodo, long? DoneAt = null, Clip? Excerpt = null, Review? Review = null)
{
    public override string ToString() =>
        $"{DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime:g}  {(DoneAt != null ? "已完成" : IsTodo ? "待办" : "灵感")}{(Excerpt != null || Review != null ? " · 仅本机" : "")}\n{Content}";
}

public record State(string Draft, bool Todo, Note[] Notes, Pending[]? Queue = null, Thought[]? Thoughts = null, Guid DraftVersion = default, Guid? Scope = null,
    string DraftQuote = "", long? DeletedAt = null, LocalEdit? Revision = null, long? DraftAt = null, long? CloudRevision = null);
record DraftFile(Guid Version, string Text, bool Todo, Guid? Scope = null, string Quote = "", long? At = null);
public record LocalEdit(string Body, string Quote, int Caret = 0);

public partial class Notebook(string path, Guid? owner = null)
{
    public State Data { get; private set; } = Load(path, owner);

    static T? Read<T>(string file) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(File.ReadAllBytes(file)) ?? throw new InvalidDataException(); }
        catch (FileNotFoundException) { return null; }
    }

    static State Load(string path, Guid? owner)
    {
        var state = Read<State>(path) ?? new("", false, []);
        if (state.Draft is null || state.Notes is null) throw new InvalidDataException();
        var draft = Read<DraftFile>(path + ".draft");
        var scope = owner ?? Guid.Empty;
        // Legacy snapshots had no scope. Pending operations still carry their owner.
        if (owner == Guid.Empty || state.Scope is Guid saved && saved != scope ||
            draft?.Scope is Guid edited && edited != scope ||
            state.Queue?.Any(op => owner == null || op.Owner != owner) == true ||
            state.CloudRevision != null && (owner == null || state.Scope != owner || state.Notes.Length != 1 || state.Revision != null))
            throw new InvalidDataException("本地数据与当前账号不匹配");
        state = state with { Scope = scope };
        return draft != null && draft.Version == state.DraftVersion
            ? state with { Draft = draft.Text, Todo = draft.Todo, DraftQuote = draft.Quote, DraftAt = draft.At } : state;
    }

    static void Write<T>(string destination, T value)
    {
        var temp = destination + ".new";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, value);
            file.Flush(true);
        }
        File.Move(temp, destination, true);
    }

    void Commit(State next)
    {
        Write(path, next);
        Data = next;
    }

    public void Edit(string text, bool todo) => Stage(text, todo, "", null);

    void Stage(string text, bool todo, string quote, long? at)
    {
        var next = Data with { Draft = text, Todo = todo, DraftQuote = quote };
        if (next == Data) return;
        next = next with { DraftAt = at };
        try
        {
            Write(path + ".draft", new DraftFile(Data.DraftVersion, text, todo, Data.Scope, quote, at));
            Data = next;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A locked staging file need not block the main snapshot. Rotate
            // the version so an older sidecar cannot undo this edit on load.
            Commit(next with { DraftVersion = Guid.NewGuid() });
        }
    }

    public bool Save()
    {
        if (string.IsNullOrWhiteSpace(Data.Draft)) return false;
        var note = new Note(Guid.NewGuid(), Data.Draft.Trim(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Data.Todo);
        Commit(Data with { Draft = "", DraftVersion = Guid.NewGuid(), Todo = false, Notes = [note, .. Data.Notes], Queue = Enqueue(note.Id, new { content = note.Content, isTodo = note.IsTodo, createdAt = note.CreatedAt, updatedAt = note.CreatedAt }) });
        return true;
    }
}

public record Clip(string Source, string Quote, string Comment);
public partial class Notebook
{
    public void SaveClip(Clip clip)
    {
        if (string.IsNullOrWhiteSpace(clip.Quote) || string.IsNullOrWhiteSpace(clip.Source))
            throw new ArgumentException();
        var note = new Note(Guid.NewGuid(), $"摘录｜{clip.Source}\n{clip.Quote}\n我的评论｜{clip.Comment}",
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), false, Excerpt: clip);
        Commit(Data with { Notes = [note, .. Data.Notes] });
    }
}

public record Thought(Guid Id, Guid Parent, long At, string Body);
public partial class Notebook
{
    public Thought[] Thoughts => Data.Thoughts ?? [];
    public void Append(Guid id, string text)
    {
        if (!Data.Notes.Any(n => n.Id == id) || string.IsNullOrWhiteSpace(text)) throw new ArgumentException();
        var thought = new Thought(Guid.NewGuid(), id, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), text.Trim());
        Commit(Data with { Thoughts = [.. Thoughts, thought] });
    }
    public Note[] Find(string query) => Data.Notes.Where(n => string.IsNullOrWhiteSpace(query) || Detail(n).Contains(query.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
    public string Detail(Note note) => note + string.Concat(Thoughts.Where(t => t.Parent == note.Id)
        .Select(t => $"\n\n想法 · {DateTimeOffset.FromUnixTimeMilliseconds(t.At).LocalDateTime:g}\n{t.Body}"));
}
