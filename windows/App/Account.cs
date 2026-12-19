using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

partial class Capture
{
    readonly HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = false })
    { BaseAddress = new Uri("http://127.0.0.1:54321/"), Timeout = TimeSpan.FromSeconds(12) };
    readonly Button account = new() { Content = "登录隔离测试账号", Padding = new(5) };
    Session? session;
    CancellationTokenSource? active;
    bool syncing;
    Notebook local = null!;

    void SetupSync(Action<UIElement> top)
    {
        local = book;
        var key = Environment.GetEnvironmentVariable("BLINK_LOCAL_PUBLISHABLE_KEY");
        var row = new WrapPanel();
        top(row);
        row.Children.Add(ActionButton("完成待办", () =>
        {
            if (recent.SelectedItem is not Note n || !Persist()) return;
            try { book.Complete(n); Restore(); _ = Refresh(); }
            catch { status.Text = "未能写入完成状态"; }
        }));
        if (string.IsNullOrWhiteSpace(key)) return;
        http.DefaultRequestHeaders.Add("apikey", key);
        row.Children.Add(account);
        account.Click += (_, _) => { if (book == local) SignIn(); else SignOut(); };
        row.Children.Add(ActionButton("同步", () => _ = Refresh()));
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        timer.Tick += (_, _) => _ = Refresh();
        timer.Start();
    }

    void SignIn()
    {
        if (!Persist()) return;
        var panel = new StackPanel { Margin = new(18) };
        var dialog = new Window
        {
            Owner = this,
            Title = "本地测试服务 · 邮箱验证码",
            Content = panel,
            Width = 350,
            Height = 250,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var email = new TextBox();
        var code = new PasswordBox();
        var message = new TextBlock { Text = "仅支持本地测试服务已有账号" };
        var login = new Login(http);
        panel.Children.Add(message);
        panel.Children.Add(email);
        panel.Children.Add(ActionButton("发送验证码", async () =>
        {
            try { await login.Request(email.Text.Trim()); message.Text = "请输入邮箱收到的验证码"; }
            catch { message.Text = "发送失败，请检查本地测试服务"; }
        }));
        panel.Children.Add(code);
        panel.Children.Add(ActionButton("登录", async () =>
        {
            panel.IsEnabled = false;
            try
            {
                var result = await login.Verify(email.Text.Trim(), code.Password);
                if (!dialog.IsVisible || !Persist()) return;
                var next = new Notebook(Path.Combine(root, result.Owner + ".json"), result.Owner);
                card?.Close();
                book = next;
                search.IsUndoEnabled = false; search.Clear(); search.IsUndoEnabled = true;
                session = result;
                active = new();
                account.Content = "退出账号";
                Restore();
                dialog.Close();
                await Refresh();
            }
            catch { message.Text = "登录或打开账号数据失败"; }
            finally { panel.IsEnabled = true; }
        }));
        dialog.ShowDialog();
    }

    void SignOut()
    {
        card?.Close();
        active?.Cancel();
        active = null;
        session = null;
        if (!Persist())
        {
            account.Content = "重试退出";
            return;
        }
        book = local;
        search.IsUndoEnabled = false; search.Clear(); search.IsUndoEnabled = true;
        account.Content = "登录隔离测试账号";
        Restore();
    }

    async Task Refresh()
    {
        if (syncing || session == null || active == null || OwnedWindows.Count > 0) return;
        syncing = true;
        var current = active;
        var target = book;
        try
        {
            await target.Sync(http, session, current.Token);
            if (active != current) return;
            Filter();
            status.Text = $"账号 {book.Owner} · 待同步 {book.PendingWrites.Length}";
        }
        catch (HttpRequestException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
        {
            if (active == current)
            {
                // Let an open editor finish locally before hiding its account.
                card?.Close();
                current.Cancel();
                session = null;
                void Expire()
                {
                    if (active != current) return;
                    if (OwnedWindows.Count > 0)
                    {
                        OwnedWindows[0].Closed += (_, _) => Dispatcher.InvokeAsync(Expire);
                        return;
                    }
                    SignOut();
                    if (book == local) status.Text = "授权过期 · 仅本机，重新登录继续同步";
                }
                Expire();
            }
        }
        catch { if (active == current) status.Text = "未同步，保留账号数据，稍后重试"; }
        finally { syncing = false; }
    }
}
