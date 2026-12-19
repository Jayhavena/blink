using System.Text.Json;

public record Note(Guid Id, string Content, long CreatedAt, bool IsTodo, long? DoneAt=null)
{
    public override string ToString() =>
        $"{DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime:g}  {(DoneAt!=null ? "已完成" : IsTodo ? "待办" : "灵感")}\n{Content}";
}

public record State(string Draft, bool Todo, Note[] Notes, Pending[]? Queue=null);

public partial class Notebook(string path, Guid? owner=null)
{
    public State Data { get; private set; } = Load(path);

    static State Load(string path)
    {
        try
        {
            var data = JsonSerializer.Deserialize<State>(File.ReadAllBytes(path));
            return data is { Draft: not null, Notes: not null } ? data : throw new InvalidDataException();
        }
        catch (FileNotFoundException) { return new("", false, []); }
    }

    void Commit(State next)
    {
        var temp = path + ".new";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, next);
            file.Flush(true);
        }
        File.Move(temp, path, true);
        Data = next;
    }

    public void Edit(string text, bool todo)
    {
        var next = Data with { Draft = text, Todo = todo };
        if (next != Data) Commit(next);
    }

    public bool Save()
    {
        if (string.IsNullOrWhiteSpace(Data.Draft)) return false;
        var note = new Note(Guid.NewGuid(), Data.Draft.Trim(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Data.Todo);
        Commit(Data with { Draft="", Todo=false, Notes=[note, ..Data.Notes], Queue=Enqueue(note.Id,new { content=note.Content, isTodo=note.IsTodo, createdAt=note.CreatedAt, updatedAt=note.CreatedAt }) });
        return true;
    }
}
