using System.Net.Http.Json;

class SyncFaults(Guid owner) : HttpMessageHandler
{
    public long Created = long.MaxValue;
    public bool Pause;
    readonly TaskCompletionSource reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly TaskCompletionSource resume = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg, CancellationToken token)
    {
        var uri=msg.RequestUri!;
        if (!uri.Query.Contains(owner.ToString())) throw new Exception("owner filter missing");
        if (Pause)
        {
            reading.TrySetResult();
            await resume.Task;
        }
        if (!uri.Query.Contains("revision=gt.0")) return new() { Content=JsonContent.Create(Array.Empty<object>()) };
        return new() { Content=JsonContent.Create(new[]{new { ownerId=owner, id=Guid.NewGuid(), content="远程记录", createdAt=Created, revision=1 }}) };
    }

    public static async Task Run(string root, Action<bool,string> check)
    {
        var a=new Session(Guid.NewGuid(),"A");
        var b=new Session(Guid.NewGuid(),"B");
        var path=Path.Combine(root,a.Owner+".json");
        var book=new Notebook(path,a.Owner);
        book.Edit("甲草稿",false);
        var handler=new SyncFaults(a.Owner);
        using var http=new HttpClient(handler){ BaseAddress=new Uri("http://localhost/") };
        try { await book.Sync(http,a,default); }
        catch (InvalidDataException) {}
        check(new Notebook(path,a.Owner).Data.Notes.Length==0,"unrenderable timestamp rejected before commit");

        handler.Created=100;
        handler.Pause=true;
        using var cts=new CancellationTokenSource();
        var late=book.Sync(http,a,cts.Token);
        await handler.reading.Task.WaitAsync(TimeSpan.FromSeconds(3));
        cts.Cancel();
        var other=new Notebook(Path.Combine(root,b.Owner+".json"),b.Owner);
        other.Edit("乙记录",false);
        other.Save();
        handler.resume.SetResult();
        try { await late; throw new Exception("unexpected sync"); }
        catch (OperationCanceledException) {}
        book=new(path,a.Owner);
        check(book.Data.Notes.Length==0 && book.Data.Draft=="甲草稿" && other.Data.Notes.Single().Content=="乙记录" &&
            other.PendingWrites.Single().Owner==b.Owner,"late response after signout never lands in either account");
        book.Save();
        var op=book.PendingWrites.Single();
        try { _ = new Notebook(path,b.Owner); throw new Exception("wrong file was visible"); }
        catch (InvalidDataException) {}
        check(new Notebook(path,a.Owner).PendingWrites.Single().Request==op.Request,"wrong owner file rejected without mutating queue");
    }
}
