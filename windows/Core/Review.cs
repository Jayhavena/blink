public record Reference(Guid NoteId, Guid? ThoughtId = null);
public record Review(DateOnly Start, bool Weekly, Reference[] Links);
public record Candidate(Reference Link, string Label)
{
    public override string ToString() => Label;
}

public partial class Notebook
{
    public static DateOnly StartOf(DateOnly date, bool weekly) =>
        weekly ? date.AddDays(-(((int)date.DayOfWeek + 6) % 7)) : date;

    public IEnumerable<Candidate> Candidates(DateOnly date, bool weekly)
    {
        var start = StartOf(date, weekly);
        bool InRange(long at) => StartOf(DateOnly.FromDateTime(
            DateTimeOffset.FromUnixTimeMilliseconds(at).LocalDateTime), weekly) == start;
        foreach (var note in Data.Notes)
        {
            if (note.Review is Review review)
            {
                if (weekly && !review.Weekly && StartOf(review.Start, true) == start)
                    yield return new(new(note.Id), note.Content);
            }
            else if (note.IsTodo ? note.DoneAt is long done && InRange(done) : InRange(note.CreatedAt))
                yield return new(new(note.Id), note.ToString());
            foreach (var thought in Thoughts.Where(t => t.Parent == note.Id && InRange(t.At)))
                yield return new(new(note.Id, thought.Id), "想法 · " + thought.Body);
        }
    }

    public Note? Resolve(Reference link) => Data.Notes.FirstOrDefault(n => n.Id == link.NoteId);
    public string Label(Reference link) => link.ThoughtId is Guid id
        ? Thoughts.FirstOrDefault(t => t.Id == id)?.Body ?? "想法不可用"
        : Resolve(link)?.Content ?? "原记录不可用";

    public void SaveReview(DateOnly date, bool weekly, Reference[] links, string reflection, string blockers, string next)
    {
        var allowed = Candidates(date, weekly).Select(c => c.Link).ToHashSet();
        if (links.Length == 0 || links.Any(l => !allowed.Contains(l)) ||
            string.IsNullOrWhiteSpace(reflection) || string.IsNullOrWhiteSpace(next))
            throw new ArgumentException();
        var start = StartOf(date, weekly);
        var content = weekly
            ? $"周复盘 · {start:yyyy-MM-dd}\n进展｜{reflection}\n阻碍｜{blockers}\n首要事项｜{next}"
            : $"日复盘 · {start:yyyy-MM-dd}\n反思｜{reflection}\n下一步｜{next}";
        var note = new Note(Guid.NewGuid(), content, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            false, Review: new(start, weekly, links));
        Commit(Data with { Notes = [note, .. Data.Notes] });
    }
}
