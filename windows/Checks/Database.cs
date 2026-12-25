using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class Database
{
    // Only the local Supabase gateway's /rest/v1 prefix is absent in PostgREST.
    class Gateway : DelegatingHandler
    {
        public Gateway() : base(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false }) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg, CancellationToken ct)
        {
            msg.RequestUri = new Uri(msg.RequestUri!.AbsoluteUri.Replace("/rest/v1/", "/").Replace("/auth/v1/", "/"));
            return base.SendAsync(msg, ct);
        }
    }

    public static async Task Run(string port, string root)
    {
        static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        Session User(string id)
        {
            var secret = Environment.GetEnvironmentVariable("BLINK_CHECK_SECRET")!;
            var data = Encode(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" })) + "." +
                Encode(JsonSerializer.SerializeToUtf8Bytes(new { sub = id, role = "authenticated", exp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 120 }));
            var mac = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(data));
            return new(Guid.Parse(id), data + "." + Encode(mac));
        }
        var a = User("11111111-1111-4111-8111-111111111111");
        var b = User("22222222-2222-4222-8222-222222222222");
        using var http = new HttpClient(new Gateway()) { BaseAddress = new($"http://127.0.0.1:{int.Parse(port)}/") };
        var path = Path.Combine(root, "device.json");
        var device = new Notebook(path, a.Owner);
        device.Edit("多端同步", true);
        device.Save();
        var replay = new Notebook(path, a.Owner);
        await device.Sync(http, a, default);
        var second = new Notebook(Path.Combine(root, "second.json"), a.Owner);
        await second.Sync(http, a, default);
        second.Complete(second.Data.Notes.Single());
        await second.Sync(http, a, default);
        await replay.Sync(http, a, default);
        if (replay.Data.Notes.Single().DoneAt == null || replay.PendingWrites.Length != 0) throw new Exception();
        Console.WriteLine("PASS PostgreSQL lost-response replay preserves later completion");
        var other = new Notebook(Path.Combine(root, "other.json"), b.Owner);
        await other.Sync(http, b, default);
        if (other.Data.Notes.Length != 0) throw new Exception();
        other.Edit("隔离", false);
        other.Save();
        try { await other.Sync(http, b with { Token = a.Token }, default); throw new Exception(); }
        catch (HttpRequestException e) when ((int?)e.StatusCode == 403) { }
        if (other.PendingWrites.Length != 1) throw new Exception();
        Console.WriteLine("PASS PostgreSQL RLS and RPC reject cross-account access");
        // Exercise the new workbench adapter against the same disposable
        // schema and RLS policy, not a production project.
        var workbench = new TrialNotes(Path.Combine(root, "workbench-account"), a.Owner);
        workbench.Save("workbench database test", "local-only quote");
        var cloud = new TrialCloudClient(http);
        await workbench.Sync(cloud, a, default);
        var id = workbench.Find(Shelf.Saved, ["workbench", "database"]).Single().Saved!.Id;
        await second.Sync(http, a, default);
        if (second.Data.Notes.Single(n => n.Id == id).Content != "workbench database test") throw new Exception();
        var workbenchOther = new TrialNotes(Path.Combine(root, "workbench-other"), b.Owner);
        await workbenchOther.Sync(cloud, b, default);
        if (workbenchOther.Find(Shelf.Saved, ["workbench", "database"]).Length != 0) throw new Exception();
        Console.WriteLine("PASS workbench create reaches independent Web-compatible account, with RLS isolation");
    }

    public static async Task Otp(string port)
    {
        using var http = new HttpClient(new Gateway()) { BaseAddress = new($"http://127.0.0.1:{int.Parse(port)}/") };
        var mailPort = int.Parse(Environment.GetEnvironmentVariable("BLINK_MAIL_PORT")!);
        using var mail = new HttpClient(new Gateway()) { BaseAddress = new($"http://127.0.0.1:{mailPort}/api/v1/") };
        const string email = "tester@example.invalid";
        using var setup = await http.PostAsJsonAsync("signup", new { email, password = Guid.NewGuid().ToString() });
        setup.EnsureSuccessStatusCode();
        await Task.Delay(2200);
        var login = new Login(http);
        await login.Request(email);
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(300);
            var list = await mail.GetFromJsonAsync<JsonElement>("messages");
            var messages = list.GetProperty("messages");
            if (messages.GetArrayLength() < 2) continue;
            var message = await mail.GetFromJsonAsync<JsonElement>("message/" + messages[0].GetProperty("ID").GetString());
            var code = Regex.Match(message.GetProperty("Text").GetString()!, @"\b\d{6}\b");
            if (!code.Success) throw new Exception("missing code");
            var session = await login.Verify(email, code.Value);
            if (session.Owner == Guid.Empty) throw new Exception();
            Console.WriteLine("PASS isolated GoTrue OTP via Mailpit");
            return;
        }
        throw new Exception("mail timeout");
    }
}
