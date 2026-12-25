using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

sealed partial class TrialCapture
{
    TrialAccount? scope;
    HttpClient? cloudHttp;
    TrialCloudSession? cloudSession;
    CancellationTokenSource? cloudActive;
    bool cloudBusy;
    readonly DispatcherTimer cloudTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    string cloudStatus = "仅本机";
    string scopeWarning = "";

    void SetupCloud()
    {
        // Respect the explicitly selected workspace across restarts. No
        // credential is stored, so this starts offline until the next login.
        try
        {
            if (TrialAccount.ReadActive(directory) is TrialAccount cached)
            {
                var workspace = new TrialNotes(cached.CacheFolder(directory), cached.Owner);
                notes.Changed -= NotesChanged;
                notes = workspace;
                notes.Changed += NotesChanged;
                scope = cached;
                cloudStatus = "离线缓存 · 重新登录以同步";
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            scopeWarning = "上次账号空间不可用，已留在仅本机；未删除原文件。";
        }
        cloudTimer.Tick += (_, _) => _ = RefreshCloud();
        cloudTimer.Start();
        Application.Current.Exit += (_, _) =>
        {
            cloudTimer.Stop();
            StopCloud();
        };
        UpdateCloudLabel();
    }

    void NotesChanged()
    {
        if (!saving && !loading) UpdateResume();
        UpdateCloudLabel();
    }

    void UpdateCloudLabel()
    {
        if (pane.ScopeLabel != null)
        {
            pane.ScopeLabel.Text = scope == null ? "速记" : cloudActive == null ? "离线账号" : "账号速记";
            pane.ScopeLabel.ToolTip = scope == null ? "仅保存于本机" :
                $"{scope.Caption} · {cloudStatus} · 新记录正文会同步，草稿与摘录仅本机";
        }
        if (library?.Settings is SettingsPane settings)
        {
            settings.AccountStatus.Text = scope == null ? "仅本机" + (scopeWarning.Length == 0 ? "" : "\n" + scopeWarning) :
                $"账号 {scope.Caption} · {cloudStatus}\n待上传 {notes.PendingCount} 条";
            settings.SyncNow.IsEnabled = cloudActive != null && !cloudBusy;
        }
    }

    void StopCloud()
    {
        cloudActive?.Cancel();
        cloudActive?.Dispose();
        cloudActive = null;
        cloudSession = null;
        cloudHttp?.Dispose();
        cloudHttp = null;
    }

    bool SetWorkspace(TrialAccount? next, HttpClient? http, TrialCloudSession? session, TrialConnection? connection)
    {
        if (next != null && session != null && session.Access.Owner != next.Owner) return false;
        try
        {
            // Persist first; a failed edit or draft must never be handed to another account.
            if (library?.Flush() == false || QuickOpen && !Persist()) return false;
            var workspace = next == null ? new TrialNotes(directory) :
                new TrialNotes(next.CacheFolder(directory), next.Owner);
            if (next != null && session != null)
            {
                connection!.Remember(directory);
                next.Remember(directory);
            }
            TrialAccount.Select(directory, next);
            // The old notes and their handlers remain intact until the next
            // workspace has been successfully opened.
            StopCloud();
            library?.Close();
            if (library != null) throw new InvalidOperationException("记录窗口未收起。");
            Hide();
            paused = false;
            notes.Changed -= NotesChanged;
            notes = workspace;
            notes.Changed += NotesChanged;
            fail.Checked = false;
            scope = next;
            scopeWarning = "";
            cloudHttp = http;
            cloudSession = session;
            cloudActive = session != null ? new CancellationTokenSource() : null;
            cloudStatus = session != null ? "准备同步" : "离线缓存 · 未登录";
            SetText("");
            OpenLibrary(settings: true);
            UpdateCloudLabel();
            _ = RefreshCloud();
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or JsonException)
        {
            return false;
        }
    }

    async Task RefreshCloud()
    {
        if (cloudBusy || cloudHttp == null || cloudSession == null || cloudActive == null) return;
        cloudBusy = true;
        var active = cloudActive;
        var token = active.Token;
        var client = new TrialCloudClient(cloudHttp);
        var target = notes;
        var session = cloudSession;
        cloudStatus = "同步中";
        UpdateCloudLabel();
        try
        {
            // Renew only this in-memory session, not the Web/Android session.
            try { session = await client.Refresh(session, token); }
            catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
            {
                if (cloudActive == active)
                {
                    StopCloud();
                    cloudStatus = "授权过期 · 账号缓存仍可用，请重新登录";
                    UpdateCloudLabel();
                }
                return;
            }
            token.ThrowIfCancellationRequested();
            if (cloudActive != active) return;
            cloudSession = session;
            await target.Sync(client, session.Access, token);
            if (cloudActive != active) return;
            cloudStatus = target.PendingCount == 0 ? "已同步" : "还有待上传记录，稍后重试";
        }
        catch (HttpRequestException e) when (e.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            if (cloudActive == active)
            {
                StopCloud();
                cloudStatus = "授权过期或无权限 · 账号缓存仍可用";
            }
        }
        catch
        {
            if (cloudActive == active)
                cloudStatus = target.Unreadable > 0 ? "缓存文件异常 · 已暂停同步，原文件保留" : "未同步 · 记录仍在本机，稍后重试";
        }
        finally
        {
            cloudBusy = false;
            UpdateCloudLabel();
        }
    }

    void OpenAccountDialog()
    {
        if (library == null || library.Flush() == false) return;
        var host = library;
        TrialConnection? previous = null, packaged = null, environment = null;
        TrialAccount? last = null;
        string warning = "";
        try { previous = TrialConnection.Read(directory); last = TrialAccount.ReadLast(directory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        { warning = "上次账号配置无法读取；原缓存未删除。"; }
        try { packaged = TrialConnection.ReadPackaged(AppContext.BaseDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        { warning += " 随包公开配置无效，可手动填写。"; }
        var configuredProject = Environment.GetEnvironmentVariable("BLINK_SUPABASE_URL");
        var configuredKey = Environment.GetEnvironmentVariable("BLINK_SUPABASE_PUBLISHABLE_KEY");
        if (!string.IsNullOrWhiteSpace(configuredProject) && !string.IsNullOrWhiteSpace(configuredKey))
        {
            try
            {
                using var validation = TrialCloudClient.Connect(configuredProject, configuredKey);
                environment = new TrialConnection(TrialAccount.Origin(configuredProject), configuredKey);
            }
            catch (ArgumentException) { warning += " 启动配置无效，可手动填写。"; }
        }
        var content = new StackPanel { Margin = new Thickness(18) };
        var dialog = new Window { Owner = host, Title = "Blink · 同步账号", Width = 430, SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Min(680, SystemParameters.WorkArea.Height - 32), WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content },
            ResizeMode = ResizeMode.NoResize };
        var message = new TextBlock { Text = warning, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) };
        void Text(string text) => content.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 5) });
        void Button(string name, RoutedEventHandler action, bool enabled = true)
        {
            var button = new Button { Content = name, IsEnabled = enabled, Margin = new Thickness(0, 5, 0, 5), Padding = new Thickness(6) };
            button.Click += action;
            content.Children.Add(button);
        }
        TrialAccount? selected = null;
        bool leaveLocal = false;
        HttpClient? selectedHttp = null;
        TrialCloudSession? selectedSession = null;
        TrialConnection? selectedConfig = null;
        using var cancel = new CancellationTokenSource();
        dialog.Closed += (_, _) => cancel.Cancel();
        Text("当前：" + (scope == null ? "仅本机" : "账号 " + scope.Caption + " · " + cloudStatus));
        Text("账号空间与此前本机记录分开。登录不会上传旧记录；今后在账号空间保存的新正文会跨设备同步，草稿和摘录不上传。");
        Button("返回仅本机（停止账号同步）", (_, _) => { leaveLocal = true; dialog.Close(); }, scope != null);
        Button(last == null ? "还没有账号离线缓存" : "打开上次账号离线缓存（" + last.Caption + "）", (_, _) =>
        {
            selected = last; dialog.Close();
        }, last != null);
        Text("使用你在 Blink 网页 / 手机上的已有 Supabase 邮箱账号");
        Text("项目 URL（与网页使用的同一地址）");
        var project = new TextBox { Text = previous?.Project ?? environment?.Project ?? packaged?.Project ?? last?.Project ?? "",
            Padding = new Thickness(5) };
        // PasswordBox deliberately does not expose even the public key in the UI.
        content.Children.Add(project);
        Text("公开 publishable key（sb_publishable_…，不是服务端密钥）");
        var publicKey = new PasswordBox { Password = previous?.PublicKey ?? environment?.PublicKey ?? packaged?.PublicKey ?? "", Padding = new Thickness(5) };
        content.Children.Add(publicKey);
        Text("邮箱");
        var email = new TextBox { Padding = new Thickness(5) };
        content.Children.Add(email);
        Button("发送验证码", async (_, _) =>
        {
            content.IsEnabled = false;
            try
            {
                using var client = TrialCloudClient.Connect(project.Text, publicKey.Password);
                await new TrialCloudClient(client).RequestCode(email.Text.Trim(), cancel.Token);
                if (dialog.IsVisible) message.Text = "验证码已发送，请检查邮箱。";
            }
            catch (ArgumentException ex) { message.Text = ex.Message; }
            catch { if (dialog.IsVisible) message.Text = "发送失败，请检查地址、公开客户端键、邮箱与网络。"; }
            finally { content.IsEnabled = true; }
        });
        Text("六位验证码");
        var code = new PasswordBox { MaxLength = 6, Padding = new Thickness(5) };
        content.Children.Add(code);
        Button("登录并启用新正文同步", async (_, _) =>
        {
            content.IsEnabled = false;
            HttpClient? http = null;
            try
            {
                var config = new TrialConnection(TrialAccount.Origin(project.Text), publicKey.Password);
                http = TrialCloudClient.Connect(config.Project, config.PublicKey);
                var login = await new TrialCloudClient(http).Verify(email.Text.Trim(), code.Password, cancel.Token);
                if (!dialog.IsVisible) return;
                selected = new TrialAccount(config.Project, login.Access.Owner, login.MaskedEmail);
                selectedSession = login;
                selectedConfig = config;
                selectedHttp = http;
                http = null;
                dialog.Close();
            }
            catch (ArgumentException ex) { message.Text = ex.Message; }
            catch { if (dialog.IsVisible) message.Text = "登录失败。原账号数据和草稿没有改动。"; }
            finally { http?.Dispose(); content.IsEnabled = true; }
        });
        content.Children.Add(message);
        dialog.ShowDialog();
        if (!leaveLocal && selected == null) return;
        if (!SetWorkspace(selected, selectedHttp, selectedSession, selectedConfig))
        {
            selectedHttp?.Dispose();
            MessageBox.Show("无法安全切换空间。请先保存当前内容并检查磁盘权限，原记录保留。", "Blink",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
