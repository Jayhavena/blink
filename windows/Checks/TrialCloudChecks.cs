using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

static class TrialCloudChecks
{
    public static async Task Run(string root, Action<bool, string> check)
    {
        string folder = Directory.CreateDirectory(Path.Combine(root, "workbench-cloud")).FullName;
        var a = new TrialAccount("https://project-a.supabase.co", Guid.NewGuid());
        var anotherProject = a with { Project = "https://project-b.supabase.co" };
        var b = a with { Owner = Guid.NewGuid() };
        check(a.CacheFolder(folder) != b.CacheFolder(folder) && a.CacheFolder(folder) != anotherProject.CacheFolder(folder),
            "workbench account and project isolate caches");
        a.Remember(folder);
        TrialAccount.Select(folder, a);
        check(TrialAccount.ReadLast(folder) == a && TrialAccount.ReadActive(folder) == a, "explicit account selection persists without bearer");
        TrialAccount.Select(folder, null);
        check(TrialAccount.ReadActive(folder) == null && TrialAccount.ReadLast(folder) == a, "return to local clears active scope but retains offline access");
        try { using var invalid = TrialCloudClient.Connect("https://other.example", "sb_publishable_dummy123"); throw new Exception(); }
        catch (ArgumentException) { }
        try { using var invalid = TrialCloudClient.Connect(a.Project, "sb_secret_dummy123"); throw new Exception(); }
        catch (ArgumentException) { }
        check(true, "only hosted HTTPS Supabase and publishable client keys allowed");
        var defaultsFolder = Directory.CreateDirectory(Path.Combine(folder, "packaged")).FullName;
        var defaultsPath = Path.Combine(defaultsFolder, "blink-cloud-defaults.json");
        check(TrialConnection.ReadPackaged(defaultsFolder) == null, "missing packaged defaults leave manual opt-in available");
        var packaged = new TrialConnection(a.Project, "sb_publishable_dummy1234567");
        File.WriteAllText(defaultsPath, JsonSerializer.Serialize(packaged));
        check(TrialConnection.ReadPackaged(defaultsFolder) == packaged, "packaged public settings load without account or network");
        File.WriteAllText(defaultsPath, JsonSerializer.Serialize(packaged with { PublicKey = "sb_secret_dummy123" }));
        try { TrialConnection.ReadPackaged(defaultsFolder); throw new Exception(); }
        catch (ArgumentException) { }
        check(true, "packaged defaults reject secret keys");

        var local = new TrialNotes(folder);
        local.Save("旧本机记录");
        local.Park("旧本机草稿", "不要上传");
        var account = new TrialNotes(a.CacheFolder(folder), a.Owner);
        account.Park("账号草稿", "私有摘录");
        check(account.PendingCount == 0 && local.Find(Shelf.Saved, []).Length == 1 && account.Find(Shelf.Saved, []).Length == 0,
            "login does not upload or expose old local records or drafts");
        check(account.Save("", "仅摘录") && account.PendingCount == 0, "quote-only record stays local within account");
        check(account.Save(" 新想法 ", "账号正文的私有摘录") && account.PendingCount == 1, "saved account body atomically queues one create");
        var own = account.Find(Shelf.Saved, ["新想法"]).Single();
        var op = own.Book.PendingWrites.Single();
        var patch = op.Patch;
        check(patch.GetProperty("content").GetString() == "新想法" && !patch.GetRawText().Contains("私有摘录") &&
            !patch.GetRawText().Contains("草稿"), "wire payload contains trimmed body only");
        account = new TrialNotes(a.CacheFolder(folder), a.Owner);
        check(account.Find(Shelf.Saved, ["新想法"]).Single().Book.PendingWrites.Single().Request == op.Request &&
            account.Find(Shelf.Drafts, ["账号草稿"]).Length == 1, "offline restart retains request identity and separate drafts");

        var backend = new Fixture(a.Owner);
        using var http = new HttpClient(backend) { BaseAddress = new Uri("http://localhost/") };
        var client = new TrialCloudClient(http);
        await client.RequestCode("tester@example.invalid", default);
        var auth = await client.Verify("tester@example.invalid", "123456", default);
        check(auth.Access.Owner == a.Owner && backend.OtpRequested, "email OTP verifies the existing account");
        var refreshed = await client.Refresh(auth with { ExpiresAt = 0 }, default);
        check(refreshed.Access.Owner == a.Owner && refreshed.RefreshToken == "new-refresh", "refresh retains authenticated owner");
        backend.BadRefreshOwner = true;
        try { await client.Refresh(auth with { ExpiresAt = 0 }, default); throw new Exception(); }
        catch (InvalidDataException) { }
        backend.BadRefreshOwner = false;
        check(true, "refresh cannot substitute another account");

        try { await account.Sync(client, auth.Access with { Owner = b.Owner }, default); throw new Exception(); }
        catch (InvalidOperationException) { }
        check(backend.Applies == 0, "wrong account blocked before any write");
        backend.Mode = "lost";
        try { await account.Sync(client, auth.Access, default); throw new Exception(); }
        catch (HttpRequestException) { }
        check(backend.Rows.Count == 1 && account.PendingCount == 1, "lost create response retains queue");
        account = new TrialNotes(a.CacheFolder(folder), a.Owner);
        // A later phone edit must not be reverted by replay of the accepted create.
        backend.Change(op.Item, "手机改过了");
        backend.Mode = "missing";
        try { await account.Sync(client, auth.Access, default); throw new Exception(); }
        catch (InvalidDataException) { }
        check(account.PendingCount == 1, "missing receipt does not acknowledge operation");
        backend.Mode = "ok";
        await account.Sync(client, auth.Access, default);
        own = account.Find(Shelf.Saved, ["手机改过了"]).Single();
        check(account.PendingCount == 0 && backend.Rows.Count == 1 && backend.Applies == 1 &&
            own.Saved!.Id == op.Item && own.Quote == "账号正文的私有摘录",
            "receipt replay deduplicates create and mirrors later phone edit without losing local excerpt");

        var remote = backend.PhoneNote("iPad 的待办");
        await account.Sync(client, auth.Access, default);
        check(account.Find(Shelf.Saved, ["iPad"]).Single().Saved!.IsTodo, "poll pulls remote todo using same item ID");
        backend.Change(remote, "iPad 最新正文");
        await account.Sync(client, auth.Access, default);
        check(account.Find(Shelf.Saved, ["最新正文"]).Single().Saved!.Id == remote, "delta updates remote record in place");
        backend.Delete(remote);
        await account.Sync(client, auth.Access, default);
        check(account.Find(Shelf.Saved, ["iPad"]).Length == 0 && account.Find(Shelf.Trash, ["iPad"]).Length == 1,
            "remote tombstone mirrors into recent deletion");
        backend.Delete(remote, undo: true);
        await account.Sync(client, auth.Access, default);
        check(account.Find(Shelf.Saved, ["iPad"]).Length == 1 && account.Find(Shelf.Trash, ["iPad"]).Length == 0,
            "remote undo restores original cloud ID");
        own = account.Find(Shelf.Saved, ["手机"]).Single();
        try { own.Book.StageRevision(new("不要覆盖", "")); throw new Exception(); }
        catch (InvalidOperationException) { }
        try { account.ToggleTrash(own); throw new Exception(); }
        catch (InvalidOperationException) { }
        check(backend.Rows.Single(r => r.Id == op.Item).Content == "手机改过了", "unsupported cloud write/delete cannot corrupt remote data");

        // The explicit continuation is another item. Prior cloud text is a
        // local quote and not silently included in the transmitted body.
        account.Save("我的继续思考", own.Body);
        await account.Sync(client, auth.Access, default);
        check(backend.Rows.Any(r => r.Content == "我的继续思考") && backend.Rows.Any(r => r.Content == "手机改过了") &&
            account.Find(Shelf.Saved, ["继续思考"]).Single().Quote == own.Body, "continuation creates distinct record and preserves its reference locally");
        var reopened = new TrialNotes(a.CacheFolder(folder), a.Owner);
        await reopened.Sync(client, auth.Access, default);
        check(reopened.Find(Shelf.Saved, ["iPad"]).Length == 1 && reopened.Find(Shelf.Drafts, ["账号草稿"]).Length == 1 &&
            new TrialNotes(b.CacheFolder(folder), b.Owner).Find(Shelf.Saved, []).Length == 0 &&
            new TrialNotes(anotherProject.CacheFolder(folder), a.Owner).Find(Shelf.Saved, []).Length == 0 &&
            new TrialNotes(folder).Find(Shelf.Saved, []).Single().Body == "旧本机记录",
            "account switch and restart preserve isolated caches without duplicates");

        backend.Mode = "wrong-owner";
        backend.PhoneNote("恶意跨账号记录");
        try { await reopened.Sync(client, auth.Access, default); throw new Exception(); }
        catch (InvalidDataException) { }
        check(reopened.Find(Shelf.Saved, ["恶意跨账号"]).Length == 0, "reject mismatched owner before local import");

        backend.Mode = "ok";
        reopened.Save("取消测试");
        backend.Cancel = new CancellationTokenSource();
        backend.Mode = "cancel";
        try { await reopened.Sync(client, auth.Access, backend.Cancel.Token); throw new Exception(); }
        catch (OperationCanceledException) { }
        check(reopened.PendingCount == 1, "account switch cancellation preserves pending receipt and prevents late commit");

        backend.Mode = "ok";
        var pendingItem = reopened.Find(Shelf.Saved, ["取消测试"]).Single();
        var path = Directory.GetFiles(a.CacheFolder(folder), "trial-*.json").Single(file =>
            new Notebook(file, a.Owner).Data.Notes.SingleOrDefault()?.Id == pendingItem.Saved!.Id);
        Directory.CreateDirectory(path + ".new");
        try { await reopened.Sync(client, auth.Access, default); throw new Exception("expected disk failure"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Directory.Delete(path + ".new");
        reopened = new TrialNotes(a.CacheFolder(folder), a.Owner);
        check(reopened.PendingCount == 1, "receipt ack disk failure keeps the original queued request");
        await reopened.Sync(client, auth.Access, default);
        check(reopened.PendingCount == 0 && backend.Rows.Count(r => r.Content == "取消测试") == 1, "ack retry is exactly once");

        // A corrupted account snapshot must not transmit a modified payload.
        reopened.Save("合法正文");
        var corrupt = reopened.Find(Shelf.Saved, ["合法正文"]).Single();
        var corruptFile = Directory.GetFiles(a.CacheFolder(folder), "trial-*.json").Single(file =>
            new Notebook(file, a.Owner).Data.Notes.SingleOrDefault()?.Id == corrupt.Saved!.Id);
        var corruptState = JsonSerializer.Deserialize<State>(File.ReadAllText(corruptFile))!;
        var badOp = corruptState.Queue!.Single() with { Patch = JsonSerializer.SerializeToElement(new { content = "private payload",
            isTodo = false, createdAt = corrupt.Saved!.CreatedAt, updatedAt = corrupt.Saved.CreatedAt }) };
        File.WriteAllText(corruptFile, JsonSerializer.Serialize(corruptState with { Queue = [badOp] }));
        reopened = new TrialNotes(a.CacheFolder(folder), a.Owner);
        int applied = backend.Applies;
        try { await reopened.Sync(client, auth.Access, default); throw new Exception(); }
        catch (InvalidDataException) { }
        check(reopened.PendingCount == 1 && backend.Applies == applied, "corrupted queued content rejected before any network create");
    }

    sealed class Fixture(Guid owner) : HttpMessageHandler
    {
        public string Mode = "ok";
        public int Applies;
        public bool OtpRequested, BadRefreshOwner;
        public CancellationTokenSource? Cancel;
        public List<TrialCloudRow> Rows = [];
        readonly HashSet<Guid> receipts = [];
        long revision;

        public void Change(Guid id, string text)
        {
            var index = Rows.FindIndex(r => r.Id == id);
            Rows[index] = Rows[index] with { Content = text, Revision = ++revision };
        }

        public Guid PhoneNote(string text)
        {
            var id = Guid.NewGuid();
            Rows.Add(new(owner, id, text, 100, true, null, null, ++revision, false, false, 100));
            return id;
        }

        public void Delete(Guid id, bool undo = false)
        {
            var index = Rows.FindIndex(r => r.Id == id);
            Rows[index] = Rows[index] with { DeletedAt = undo ? null : 200L, Revision = ++revision };
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            static HttpResponseMessage Json(object value) => new() { Content = JsonContent.Create(value, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) };
            string path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/otp"))
            {
                var otp = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
                if (otp.GetProperty("create_user").GetBoolean()) throw new Exception();
                OtpRequested = true;
                return Json(new { });
            }
            if (path.EndsWith("/verify") || path.EndsWith("/token"))
            {
                bool refresh = path.EndsWith("/token");
                return Json(new { user = new { id = refresh && BadRefreshOwner ? Guid.NewGuid() : owner },
                    access_token = "fixture-access", refresh_token = refresh ? "new-refresh" : "fixture-refresh", expires_in = 3600 });
            }
            if (request.Headers.Authorization?.Parameter != "fixture-access") throw new Exception("wrong bearer");
            if (path.EndsWith("/blink_apply"))
            {
                var p = await request.Content!.ReadFromJsonAsync<JsonElement>(token);
                if (p.GetProperty("p_owner").GetGuid() != owner) throw new Exception("wrong owner");
                if (receipts.Add(p.GetProperty("p_request").GetGuid()))
                {
                    Applies++;
                    var patch = p.GetProperty("p_patch");
                    Rows.Add(new(owner, p.GetProperty("p_ids")[0].GetGuid(), patch.GetProperty("content").GetString()!,
                        patch.GetProperty("createdAt").GetInt64(), false, null, null, ++revision, false, false, patch.GetProperty("updatedAt").GetInt64()));
                }
                if (Mode == "lost") throw new HttpRequestException("lost response");
                return new(HttpStatusCode.NoContent);
            }
            if (path.EndsWith("/blink_receipts"))
            {
                if (Mode == "missing") return Json(Array.Empty<object>());
                if (Mode == "cancel") Cancel!.Cancel();
                var q = request.RequestUri.Query.Split('&').Single(s => s.StartsWith("request_id=eq."));
                var id = Guid.Parse(q["request_id=eq.".Length..]);
                if (!receipts.Contains(id)) throw new Exception();
                return Json(new[] { new { owner_id = owner, request_id = id } });
            }
            var cursor = long.Parse(request.RequestUri.Query.Split('&').Single(s => s.StartsWith("revision=gt."))["revision=gt.".Length..]);
            var page = Rows.Where(r => r.Revision > cursor).OrderBy(r => r.Revision).Take(500);
            return Json(page.Select(r => Mode == "wrong-owner" ? r with { OwnerId = Guid.NewGuid() } : r).ToArray());
        }
    }
}
