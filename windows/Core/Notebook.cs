using System.Text.Json;

public record Note(Guid Id, string Content, long CreatedAt, bool IsTodo)
{
    public override string ToString() =>
        $"{DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime:g}  {(IsTodo ? "待办" : "灵感")}\n{Content}";
}

public record State(string Draft, bool Todo, Note[] Notes);

public class Notebook(string path)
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
        Commit(new("", false, [note, ..Data.Notes]));
        return true;
    }
}
