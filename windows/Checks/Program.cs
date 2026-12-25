static void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    Console.WriteLine("PASS " + name);
}
var dir = Directory.CreateTempSubdirectory();
Recovery.Run(dir.FullName, Check);
TrialChecks.Run(dir.FullName, Check);
LibraryChecks.Run(dir.FullName, Check);
WorkbenchChecks.Run(dir.FullName, Check);
KeyChecks.Run(dir.FullName, Check);
await SyncFaults.Run(dir.FullName, Check);
await TrialCloudChecks.Run(dir.FullName, Check);
var path = Path.Combine(dir.FullName, "local.json");
var book = new Notebook(path);
book.Edit("  ", false);
Check(!book.Save(), "empty");
book.Edit("选择\n原文", true);
book = new(path);
Check(book.Data.Draft == "选择\n原文" && book.Data.Todo, "restart draft");
Directory.CreateDirectory(path + ".new");
try { book.Save(); throw new Exception("expected IO error"); }
catch (UnauthorizedAccessException) { }
Check(new Notebook(path).Data.Draft == book.Data.Draft && book.Data.Notes.Length == 0, "failed save");
Directory.Delete(path + ".new");
Check(book.Save() && !book.Save(), "double submit");
File.WriteAllText(path + ".new", "partial");
book = new(path);
Check(!book.Save() && book.Data.Notes.Single().Content == "选择\n原文", "restart after commit");

var snapshot = File.ReadAllBytes(path);
book.Edit("下一条", false);
Check(File.ReadAllBytes(path).SequenceEqual(snapshot) && new Notebook(path).Data.Draft == "下一条", "independent draft recovery");
book.Edit("", false);
var service = new TestService();
using var http = new HttpClient(service) { BaseAddress = new("http://localhost/") };
var login = new Login(http);
await login.Request("test@example.invalid");
var user = await login.Verify("test@example.invalid", "123456");
var userPath = Path.Combine(dir.FullName, user.Owner + ".json");
var owned = new Notebook(userPath, user.Owner);
owned.Edit("同步", true);
owned.Save();
var pending = owned.PendingWrites.Single();
Check(book.PendingWrites.Length == 0 && owned.Data.Notes.Length == 1, "local isolation");
try { await owned.Sync(http, user with { Owner = Guid.NewGuid() }, default); throw new Exception(); }
catch (InvalidOperationException) { }
Check(service.Calls == 0, "wrong owner blocked");
foreach (string mode in new[] { "offline", "lost", "wrong", "missing", "401", "ack-write", "cancel" })
{
    service.Mode = mode;
    if (mode == "ack-write") Directory.CreateDirectory(userPath + ".new");
    try { await owned.Sync(http, user, service.Cancel.Token); throw new Exception(); }
    catch (HttpRequestException e) when (mode is "offline" or "lost" || mode == "401" && e.StatusCode == System.Net.HttpStatusCode.Unauthorized) { }
    catch (InvalidDataException) when (mode is "wrong" or "missing") { }
    catch (OperationCanceledException) when (mode == "cancel") { }
    catch (UnauthorizedAccessException) when (mode == "ack-write") { Directory.Delete(userPath + ".new"); }
    owned = new(userPath, user.Owner);
    var retry = owned.PendingWrites.Single();
    Check(retry.Request == pending.Request && retry.Item == pending.Item, mode + " retains IDs");
}
service.Mode = "ok";
await owned.Sync(http, user, default);
Check(owned.PendingWrites.Length == 0 && service.Applied.Count == 1 && owned.Data.Notes.Length == 2, "receipt replay and pull");

book.SaveClip(new("来源", "原文", "评论"));
book = new(path);
Check(book.Data.Notes[0].Excerpt == new Clip("来源", "原文", "评论"), "structured clipping");
var original = book.Data.Notes[0];
book.Append(original.Id, "后来想到");
book = new(path);
Check(book.Data.Notes[0] == original && book.Detail(original).Contains("后来想到"), "append preserves original");
Check(book.Find("后来").Single() == original && book.Find("无匹配").Length == 0, "recall thoughts");
var today = DateOnly.FromDateTime(DateTime.Now);
var task = book.Data.Notes.Single(n => n.IsTodo);
book.Complete(task);
var links = book.Candidates(today, false).Select(c => c.Link).ToArray();
Check(links.Length == 3 && links.Any(l => l.ThoughtId != null), "local day includes completion and thought");
book.SaveReview(today, false, links, "反思", "", "下一步");
var week = book.Candidates(today, true).Select(c => c.Link).ToArray();
Check(week.Length == 4 && Notebook.StartOf(new(2026, 1, 4), true) == new DateOnly(2025, 12, 29), "week includes daily and originals");
book.SaveReview(today, true, week, "进展", "难点", "优先");
book = new(path);
Check(book.Data.Notes[0].Review!.Links.All(l => book.Resolve(l) != null), "review links restart");
if (Environment.GetEnvironmentVariable("BLINK_CHECK_PORT") is string port) await Database.Run(port, dir.FullName);
if (Environment.GetEnvironmentVariable("BLINK_AUTH_PORT") is string authPort) await Database.Otp(authPort);
dir.Delete(true);
class TestService : HttpMessageHandler
{
    public int Calls;
    public string Mode = "";
    public Guid Owner = Guid.NewGuid();
    public HashSet<(Guid, Guid)> Applied = new();
    public CancellationTokenSource Cancel = new();
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        HttpResponseMessage Json(object value) => new() { Content = System.Net.Http.Json.JsonContent.Create(value) };
        var uri = request.RequestUri!;
        if (uri.AbsolutePath.EndsWith("/otp")) return Json(new { });
        if (uri.AbsolutePath.EndsWith("/verify")) return Json(new { user = new { id = Owner }, access_token = "fake" });
        Calls++;
        if (request.Headers.Authorization?.Parameter != "fake") throw new Exception();
        if (Mode == "offline") throw new HttpRequestException("unreachable");
        if (Mode == "401") return new(System.Net.HttpStatusCode.Unauthorized);
        if (uri.AbsolutePath.EndsWith("/blink_apply"))
        {
            var p = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(await request.Content!.ReadAsStringAsync());
            if (p.GetProperty("p_owner").GetGuid() != Owner) throw new Exception();
            Applied.Add((p.GetProperty("p_request").GetGuid(), p.GetProperty("p_ids")[0].GetGuid()));
            if (Mode == "lost") throw new HttpRequestException();
            return new(System.Net.HttpStatusCode.NoContent);
        }
        if (uri.AbsolutePath.EndsWith("/blink_receipts"))
        {
            if (Mode == "missing") return Json(Array.Empty<object>());
            if (Mode == "cancel") Cancel.Cancel();
            return Json(new[] { new { owner_id = Mode == "wrong" ? Guid.NewGuid() : Owner, request_id = Applied.Single().Item1 } });
        }
        if (!uri.Query.Contains("revision=gt.0")) return Json(Array.Empty<object>());
        return Json(new[] { new { ownerId = Owner, id = Guid.NewGuid(), content = "远端", createdAt = 100, revision = 1 } });
    }
}
