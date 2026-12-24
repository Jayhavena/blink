using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

public record Pending(Guid Owner, Guid Request, Guid Item, JsonElement Patch);
public record Session(Guid Owner, string Token);
record Remote(Guid OwnerId, Guid Id, string Content, long CreatedAt, bool IsTodo, long? DoneAt, long? DeletedAt, long Revision);
record Receipt(Guid owner_id, Guid request_id);

public partial class Notebook
{
    public Guid? Owner => owner;
    public Pending[] PendingWrites => Data.Queue ?? [];
    Pending[] Enqueue(Guid id, object patch) => owner is Guid user
        ? [.. PendingWrites, new(user, Guid.NewGuid(), id, JsonSerializer.SerializeToElement(patch))]
        : PendingWrites;

    public void Complete(Note note)
    {
        if (!Data.Notes.Contains(note) || !note.IsTodo || note.DoneAt != null) return;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Commit(Data with
        {
            Notes = Data.Notes.Select(n => n == note ? n with { DoneAt = now } : n).ToArray(),
            Queue = Enqueue(note.Id, new { done = true, doneAt = now, updatedAt = now })
        });
    }

    public async Task Sync(HttpClient http, Session session, CancellationToken cancel)
    {
        if (owner != session.Owner || owner == Guid.Empty) throw new InvalidOperationException();
        async Task<HttpResponseMessage> Send(string route, object? payload = null)
        {
            using var msg = new HttpRequestMessage(payload == null ? HttpMethod.Get : HttpMethod.Post, "rest/v1/" + route);
            msg.Headers.Authorization = new("Bearer", session.Token);
            if (payload != null) msg.Content = JsonContent.Create(payload);
            var response = await http.SendAsync(msg, cancel);
            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                response.EnsureSuccessStatusCode();
            }
            return response;
        }
        while (PendingWrites.FirstOrDefault() is Pending op)
        {
            if (op.Owner != owner) throw new InvalidDataException();
            using var applied = await Send("rpc/blink_apply", new
            {
                p_owner = owner,
                p_request = op.Request,
                p_ids = new[] { op.Item },
                p_patch = op.Patch
            });
            using var result = await Send($"blink_receipts?owner_id=eq.{owner}&request_id=eq.{op.Request}");
            var receipts = await result.Content.ReadFromJsonAsync<Receipt[]>(cancel);
            if (receipts is not [var receipt] || receipt != new Receipt(op.Owner, op.Request))
                throw new InvalidDataException();
            cancel.ThrowIfCancellationRequested();
            if (PendingWrites.FirstOrDefault() != op) throw new InvalidOperationException();
            Commit(Data with { Queue = PendingWrites[1..] });
        }

        static bool ValidTime(long value) => value is >= -62135596800000 and <= 253402300799999;
        long cursor = 0;
        var rows = new Dictionary<Guid, Note?>();
        while (true)
        {
            using var result = await Send($"items?ownerId=eq.{owner}&revision=gt.{cursor}&order=revision.asc&limit=500");
            var page = await result.Content.ReadFromJsonAsync<Remote[]>(cancel) ?? throw new InvalidDataException();
            if (page.Length == 0) break;
            foreach (var row in page)
            {
                if (row.OwnerId != owner || row.Id == Guid.Empty || row.Revision <= cursor ||
                    string.IsNullOrWhiteSpace(row.Content) || !ValidTime(row.CreatedAt) ||
                    row.DoneAt is long done && !ValidTime(done))
                    throw new InvalidDataException();
                cursor = row.Revision;
                rows[row.Id] = row.DeletedAt == null ? new(row.Id, row.Content, row.CreatedAt, row.IsTodo, row.DoneAt) : null;
            }
        }
        cancel.ThrowIfCancellationRequested();
        foreach (var local in Data.Notes)
            if (!rows.ContainsKey(local.Id) || PendingWrites.Any(op => op.Item == local.Id))
                rows[local.Id] = local;
        Commit(Data with { Notes = rows.Values.OfType<Note>().OrderByDescending(n => n.CreatedAt).ToArray() });
    }
}

public class Login(HttpClient http)
{
    public async Task Request(string email)
    {
        using var response = await http.PostAsJsonAsync("auth/v1/otp", new { email, create_user = false });
        response.EnsureSuccessStatusCode();
    }

    public async Task<Session> Verify(string email, string token)
    {
        using var response = await http.PostAsJsonAsync("auth/v1/verify", new { email, token, type = "email" });
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        var id = data.GetProperty("user").GetProperty("id").GetGuid();
        var bearer = data.GetProperty("access_token").GetString();
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(bearer)) throw new InvalidDataException();
        return new(id, bearer);
    }
}
