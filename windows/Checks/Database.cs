using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

static class Database
{
    // Only the local Supabase gateway's /rest/v1 prefix is absent in PostgREST.
    class Gateway : DelegatingHandler
    {
        public Gateway() : base(new HttpClientHandler { UseProxy=false,AllowAutoRedirect=false }) {}
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage msg,CancellationToken ct)
        {
            msg.RequestUri=new Uri(msg.RequestUri!.AbsoluteUri.Replace("/rest/v1/","/"));
            return base.SendAsync(msg,ct);
        }
    }

    public static async Task Run(string port,string root)
    {
        static string Encode(byte[] bytes)=>Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');
        Session User(string id)
        {
            var secret=Environment.GetEnvironmentVariable("BLINK_CHECK_SECRET")!;
            var data=Encode(JsonSerializer.SerializeToUtf8Bytes(new{alg="HS256",typ="JWT"}))+"."+
                Encode(JsonSerializer.SerializeToUtf8Bytes(new{sub=id,role="authenticated",exp=DateTimeOffset.UtcNow.ToUnixTimeSeconds()+120}));
            var mac=HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret),Encoding.UTF8.GetBytes(data));
            return new(Guid.Parse(id),data+"."+Encode(mac));
        }
        var a=User("11111111-1111-4111-8111-111111111111");
        var b=User("22222222-2222-4222-8222-222222222222");
        using var http=new HttpClient(new Gateway()){BaseAddress=new($"http://127.0.0.1:{int.Parse(port)}/")};
        var path=Path.Combine(root,"device.json");
        var device=new Notebook(path,a.Owner);
        device.Edit("多端同步",true);
        device.Save();
        var replay=new Notebook(path,a.Owner);
        await device.Sync(http,a,default);
        var second=new Notebook(Path.Combine(root,"second.json"),a.Owner);
        await second.Sync(http,a,default);
        second.Complete(second.Data.Notes.Single());
        await second.Sync(http,a,default);
        await replay.Sync(http,a,default);
        if (replay.Data.Notes.Single().DoneAt==null || replay.PendingWrites.Length!=0) throw new Exception();
        Console.WriteLine("PASS PostgreSQL lost-response replay preserves later completion");
        var other=new Notebook(Path.Combine(root,"other.json"),b.Owner);
        await other.Sync(http,b,default);
        if (other.Data.Notes.Length!=0) throw new Exception();
        other.Edit("隔离",false);
        other.Save();
        try { await other.Sync(http,b with { Token=a.Token },default); throw new Exception(); }
        catch (HttpRequestException e) when ((int?)e.StatusCode==403) {}
        if(other.PendingWrites.Length!=1) throw new Exception();
        Console.WriteLine("PASS PostgreSQL RLS and RPC reject cross-account access");
    }
}
