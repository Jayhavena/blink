using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text;
using System.Security.Cryptography;

public record TrialAccount(string Project, Guid Owner, string? Label = null)
{
    public string Caption => (string.IsNullOrWhiteSpace(Label) ? "" : Label + " · ") + Owner.ToString()[..8];

    public static string? Mask(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        int at = email.LastIndexOf('@');
        if (at <= 0 || at >= email.Length - 1 || email.Any(char.IsControl) || email.Length > 254) return null;
        return email[..Math.Min(at, 2)] + "***" + email[at..];
    }

    public static string Origin(string project)
    {
        if (!Uri.TryCreate(project.Trim(), UriKind.Absolute, out var url) ||
            url.Scheme != "https" || !url.IsDefaultPort || url.UserInfo.Length != 0 ||
            url.PathAndQuery != "/" || url.Fragment.Length != 0 ||
            !System.Text.RegularExpressions.Regex.IsMatch(url.IdnHost, @"^[a-z0-9-]+\.supabase\.co$"))
            throw new ArgumentException("请输入 Supabase 项目 HTTPS 地址（不含路径）。");
        return url.GetLeftPart(UriPartial.Authority);
    }

    public string CacheFolder(string root)
    {
        if (Owner == Guid.Empty || Origin(Project) != Project) throw new InvalidDataException("账号缓存标记无效。");
        // The same UUID on another project must never select this cache.
        string projectId = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Project)));
        return Path.Combine(root, "accounts", projectId, Owner.ToString("N"));
    }

    public static TrialAccount? ReadLast(string root) => Read(root, "last-account.json");
    public static TrialAccount? ReadActive(string root) => Read(root, "active-account.json");
    static TrialAccount? Read(string root, string name)
    {
        var path = Path.Combine(root, name);
        if (!File.Exists(path)) return null;
        var account = JsonSerializer.Deserialize<TrialAccount>(File.ReadAllBytes(path)) ?? throw new InvalidDataException();
        _ = account.CacheFolder(root);
        return account;
    }

    public void Remember(string root) => Write(root, "last-account.json");
    public static void Select(string root, TrialAccount? account)
    {
        if (account == null) File.Delete(Path.Combine(root, "active-account.json"));
        else account.Write(root, "active-account.json");
    }

    void Write(string root, string name)
    {
        _ = CacheFolder(root);
        string path = Path.Combine(root, name), temporary = path + ".new";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, this);
            file.Flush(true);
        }
        File.Move(temporary, path, true);
    }
}

// These are the same deliberately public client settings used by the Web app.
// Persisted only after the user successfully verifies an existing account.
public record TrialConnection(string Project, string PublicKey)
{
    public static TrialConnection? Read(string root) => ReadPath(Path.Combine(root, "public-connection.json"));

    // A distributor may provide only the existing Web app public client settings.
    // Reading and validating the file constructs a client but performs no network request.
    public static TrialConnection? ReadPackaged(string appDirectory) => ReadPath(Path.Combine(appDirectory, "blink-cloud-defaults.json"));

    static TrialConnection? ReadPath(string path)
    {
        if (!File.Exists(path)) return null;
        var config = JsonSerializer.Deserialize<TrialConnection>(File.ReadAllText(path)) ?? throw new InvalidDataException();
        using var client = TrialCloudClient.Connect(config.Project, config.PublicKey);
        return config;
    }

    public void Remember(string root)
    {
        using var client = TrialCloudClient.Connect(Project, PublicKey);
        string path = Path.Combine(root, "public-connection.json"), temporary = path + ".new";
        using (var file = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, this);
            file.Flush(true);
        }
        File.Move(temporary, path, true);
    }
}

public record TrialCloudSession(Session Access, string? RefreshToken, long ExpiresAt, string? MaskedEmail = null);
public record TrialCloudRow([property: JsonRequired] Guid OwnerId, [property: JsonRequired] Guid Id,
    [property: JsonRequired] string Content, [property: JsonRequired] long CreatedAt,
    [property: JsonRequired] bool IsTodo, [property: JsonRequired] long? DoneAt,
    [property: JsonRequired] long? DeletedAt, [property: JsonRequired] long Revision,
    [property: JsonRequired] bool Done, [property: JsonRequired] bool Pinned, [property: JsonRequired] long UpdatedAt);

public sealed class TrialCloudClient(HttpClient http)
{
    public static HttpClient Connect(string project, string key)
    {
        var origin = TrialAccount.Origin(project);
        if (!System.Text.RegularExpressions.Regex.IsMatch(key, @"^sb_publishable_[A-Za-z0-9_-]{10,512}$"))
            throw new ArgumentException("只接受网页使用的公开 publishable key，不能使用私密或服务端密钥。");
        var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri(origin + "/"),
            Timeout = TimeSpan.FromSeconds(15)
        };
        client.DefaultRequestHeaders.Add("apikey", key);
        return client;
    }

    async Task<HttpResponseMessage> Send(string route, CancellationToken cancel, string? bearer = null, object? payload = null)
    {
        using var message = new HttpRequestMessage(payload == null ? HttpMethod.Get : HttpMethod.Post, route);
        if (bearer != null) message.Headers.Authorization = new("Bearer", bearer);
        if (payload != null) message.Content = JsonContent.Create(payload);
        var response = await http.SendAsync(message, cancel);
        if (!response.IsSuccessStatusCode)
        {
            try { response.EnsureSuccessStatusCode(); }
            finally { response.Dispose(); }
        }
        return response;
    }

    public async Task RequestCode(string email, CancellationToken cancel)
    {
        using var response = await Send("auth/v1/otp", cancel, payload: new { email, create_user = false });
    }

    public async Task<TrialCloudSession> Verify(string email, string code, CancellationToken cancel)
    {
        if (code.Length != 6 || code.Any(c => c is < '0' or > '9')) throw new ArgumentException("请输入六位验证码。");
        using var response = await Send("auth/v1/verify", cancel, payload: new { email, token = code, type = "email" });
        return await Parse(response, cancel);
    }

    static async Task<TrialCloudSession> Parse(HttpResponseMessage response, CancellationToken cancel)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(cancel);
        var id = json.GetProperty("user").GetProperty("id").GetGuid();
        var token = json.GetProperty("access_token").GetString();
        if (id == Guid.Empty || string.IsNullOrWhiteSpace(token) ||
            json.GetProperty("user").TryGetProperty("is_anonymous", out var anon) && anon.ValueKind == JsonValueKind.True)
            throw new InvalidDataException();
        string? refresh = json.TryGetProperty("refresh_token", out var r) ? r.GetString() : null;
        long expires = json.TryGetProperty("expires_in", out var e) && e.TryGetInt64(out long seconds) ? seconds : 3600;
        if (expires is <= 0 or > 86400) throw new InvalidDataException();
        string? email = json.GetProperty("user").TryGetProperty("email", out var address) ? address.GetString() : null;
        return new(new(id, token), refresh, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + expires, TrialAccount.Mask(email));
    }

    public async Task<TrialCloudSession> Refresh(TrialCloudSession session, CancellationToken cancel)
    {
        if (session.ExpiresAt - DateTimeOffset.UtcNow.ToUnixTimeSeconds() > 60) return session;
        if (string.IsNullOrWhiteSpace(session.RefreshToken))
            throw new HttpRequestException("请重新登录。", null, System.Net.HttpStatusCode.Unauthorized);
        using var response = await Send("auth/v1/token?grant_type=refresh_token", cancel, payload: new { refresh_token = session.RefreshToken });
        var next = await Parse(response, cancel);
        if (next.Access.Owner != session.Access.Owner) throw new InvalidDataException("刷新账号不匹配。");
        return next;
    }

    public async Task Create(Pending op, Session session, CancellationToken cancel)
    {
        if (op.Owner != session.Owner || op.Owner == Guid.Empty || op.Request == Guid.Empty ||
            op.Item == Guid.Empty || op.Patch.ValueKind != JsonValueKind.Object ||
            op.Patch.EnumerateObject().Count() != 4 || !op.Patch.TryGetProperty("createdAt", out _) ||
            !op.Patch.TryGetProperty("updatedAt", out _) || !op.Patch.TryGetProperty("content", out _) ||
            !op.Patch.TryGetProperty("isTodo", out _))
            throw new InvalidDataException("待同步记录不属于当前账号。");
        using var applied = await Send("rest/v1/rpc/blink_apply", cancel, session.Token, new
        {
            p_owner = op.Owner, p_request = op.Request, p_ids = new[] { op.Item }, p_patch = op.Patch
        });
        using var result = await Send($"rest/v1/blink_receipts?owner_id=eq.{op.Owner}&request_id=eq.{op.Request}", cancel, session.Token);
        var receipts = await result.Content.ReadFromJsonAsync<Receipt[]>(cancel);
        if (receipts is not [var receipt] || receipt != new Receipt(op.Owner, op.Request)) throw new InvalidDataException("服务器未确认该记录。");
        cancel.ThrowIfCancellationRequested();
    }

    static bool ValidTime(long value) => value is >= -62135596800000 and <= 253402300799999;

    public async Task<TrialCloudRow[]> Pull(Session session, long after, CancellationToken cancel)
    {
        if (session.Owner == Guid.Empty || after < 0) throw new InvalidDataException();
        var rows = new Dictionary<Guid, TrialCloudRow>();
        long cursor = after;
        while (true)
        {
            using var response = await Send($"rest/v1/items?ownerId=eq.{session.Owner}&revision=gt.{cursor}&order=revision.asc&limit=500", cancel, session.Token);
            var page = await response.Content.ReadFromJsonAsync<TrialCloudRow[]>(cancel) ?? throw new InvalidDataException();
            if (page.Length == 0) break;
            foreach (var row in page)
            {
                if (row.OwnerId != session.Owner || row.Id == Guid.Empty || row.Revision <= cursor ||
                    string.IsNullOrWhiteSpace(row.Content) || !ValidTime(row.CreatedAt) || !ValidTime(row.UpdatedAt) ||
                    row.DoneAt is long done && !ValidTime(done) || row.DeletedAt is long deleted && !ValidTime(deleted) ||
                    row.Done != row.DoneAt.HasValue || row.Done && !row.IsTodo)
                    throw new InvalidDataException("服务器返回无效记录。");
                cursor = row.Revision;
                rows[row.Id] = row;
            }
        }
        cancel.ThrowIfCancellationRequested();
        return rows.Values.OrderBy(row => row.Revision).ToArray();
    }
}

public partial class Notebook
{
    public bool CloudLinked => Data.CloudRevision.HasValue;

    public void ValidateTrialCreate(Pending op)
    {
        var note = Data.Notes.Single();
        if (!CloudLinked || owner != op.Owner || PendingWrites.FirstOrDefault() != op ||
            note.Id != op.Item || op.Patch.ValueKind != JsonValueKind.Object ||
            op.Patch.EnumerateObject().Count() != 4 || !op.Patch.TryGetProperty("content", out var body) ||
            body.ValueKind != JsonValueKind.String || body.GetString() != note.Content.Trim() ||
            !op.Patch.TryGetProperty("createdAt", out var created) || !created.TryGetInt64(out var at) || at != note.CreatedAt ||
            !op.Patch.TryGetProperty("updatedAt", out var updated) || !updated.TryGetInt64(out var revision) || revision != note.CreatedAt ||
            !op.Patch.TryGetProperty("isTodo", out var todo) || todo.ValueKind != JsonValueKind.False || note.IsTodo)
            throw new InvalidDataException("等待上传的记录与本机原文不符，已暂停同步。");
    }

    public void AcknowledgeTrial(Pending op)
    {
        ValidateTrialCreate(op);
        Snapshot(Data with { Queue = PendingWrites[1..] });
    }

    // Cloud records are intentionally read-only in the first Windows sync slice:
    // the existing server RPC has no conditional revision edit. Keep excerpts
    // on the originating device and retain soft-deleted rows for reference.
    public void MirrorTrial(TrialCloudRow remote)
    {
        if (owner != remote.OwnerId || owner == Guid.Empty || PendingWrites.Length != 0 ||
            Data.Notes.Length > 1 || Data.Notes.Length == 1 && (!CloudLinked || Data.Notes[0].Id != remote.Id) ||
            Data.Revision != null || Data.Draft.Length != 0 || Data.DraftQuote.Length != 0)
            throw new InvalidDataException("服务器记录与本地缓存冲突。");
        if (Data.CloudRevision is long old && old >= remote.Revision) return;
        var previous = Data.Notes.SingleOrDefault();
        // Web saves trimmed text. Preserve exact original capture whitespace
        // when the remote body is merely its normalized representation.
        string body = previous != null && previous.Content.Trim() == remote.Content ? previous.Content : remote.Content;
        var record = new Note(remote.Id, body, remote.CreatedAt, remote.IsTodo, remote.DoneAt, previous?.Excerpt);
        Snapshot(Data with { Notes = [record], DeletedAt = remote.DeletedAt, CloudRevision = remote.Revision });
    }
}
