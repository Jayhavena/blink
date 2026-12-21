using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

partial class Capture : Window
{
    [DllImport("user32.dll")] protected static extern bool RegisterHotKey(IntPtr handle, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] protected static extern bool UnregisterHotKey(IntPtr handle, int id);

    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--smoke-test"]) return SmokeTest();
        return RunResident(@"Local\Blink.Native.Wake", "BlinkNative", path => new Capture(path));
    }

    protected static int RunResident(string eventName, string profile, Func<string, Capture> create)
    {
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, eventName, out bool first);
        if (!first) { wake.Set(); return 0; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            var root = Directory.CreateDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), profile));
            var window = create(root.FullName);
            var registration = ThreadPool.RegisterWaitForSingleObject(wake,
                (_, _) => window.Dispatcher.InvokeAsync(window.Open), null, Timeout.Infinite, false);
            window.Open();
            app.Run();
            registration.Unregister(null);
            return 0;
        }
        catch (Exception e) { MessageBox.Show("Blink 无法运行，请检查本机数据和权限。\n" + e.Message); return 1; }
    }

    readonly string root;
    Notebook book;
    protected readonly TextBox editor = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 115, Padding = new(8), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly CheckBox todo = new() { Content = "待办", VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 8) };
    readonly TextBox search = new() { Padding = new(5), ToolTip = "Ctrl+F 搜索，方向键选择，Ctrl+Shift+C 复制原文" };
    readonly ListBox recent = new();
    protected readonly Forms.NotifyIcon tray = new() { Icon = System.Drawing.SystemIcons.Application, Text = "Blink", ContextMenuStrip = new() };
    readonly bool registered;
    protected bool composing;
    bool loading, quitting;

    static Button ActionButton(string title, Action action)
    {
        var b = new Button { Content = title, Padding = new(10, 5, 10, 5), Margin = new(4) };
        b.Click += (_, _) => action();
        return b;
    }

    protected Capture(string directory, bool trial = false)
    {
        root = directory;
        book = new(Path.Combine(root, "local.json"));
        var heading = new TextBlock { FontSize = 16, Margin = new(0, 0, 0, 12) };
        if (!trial) BuildFullView(heading);
        else
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = System.Windows.Media.Brushes.Transparent;
        }
        SetupInput(trial);
        SetupTray();
        var handle = new WindowInteropHelper(this).EnsureHandle();
        HwndSource.FromHwnd(handle).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (msg == 0x312 && IsCaptureKey(w)) { handled = true; Open(); }
            if (msg == 0x10D) composing = true;
            if (msg == 0x10E) composing = false;
            return IntPtr.Zero;
        });
        if (!trial)
        {
            registered = RegisterHotKey(handle, 1, 0x4003, 0x42);
            heading.Text = registered ? "Blink   /   Ctrl+Alt+B 唤起" : "快捷键不可用，点击托盘图标唤起";
        }
        Application.Current.Exit += (_, _) => { if (registered) UnregisterHotKey(handle, 1); tray.Dispose(); };
    }

    void BuildFullView(TextBlock heading)
    {
        Title = "Blink"; Width = 470; Height = 610; MinWidth = 360; MinHeight = 550; FontSize = 15;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var panel = new DockPanel { Margin = new(16) };
        Content = panel;
        void Top(UIElement child) { DockPanel.SetDock(child, Dock.Top); panel.Children.Add(child); }
        Top(heading);
        Top(editor);
        var actions = new WrapPanel();
        actions.Children.Add(todo);
        actions.Children.Add(ActionButton("保存  Ctrl+Enter", Save));
        actions.Children.Add(ActionButton("收起  Esc", Collapse));
        Top(actions);
        Top(status);
        SetupSync(Top);
        actions.Children.Add(ActionButton("摘录", Clips));
        actions.Children.Add(ActionButton("置顶参考", Pin));
        actions.Children.Add(ActionButton("查看与追加", () => Details()));
        actions.Children.Add(ActionButton("日复盘", () => ReviewWindow(false)));
        actions.Children.Add(ActionButton("周复盘", () => ReviewWindow(true)));
        recent.MouseDoubleClick += (_, _) => Details();
        Top(new TextBlock { Text = "搜索本地记录   Ctrl+F     ↑ ↓ 选择", Margin = new(0, 6, 0, 4) });
        Top(search);
        search.TextChanged += (_, _) => Filter();
        Top(ActionButton("复制原文  Ctrl+Shift+C", Copy));
        ScrollViewer.SetHorizontalScrollBarVisibility(recent, ScrollBarVisibility.Disabled);
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding { StringFormat = "{0}" });
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        text.SetValue(TextBlock.MarginProperty, new Thickness(3, 5, 3, 5));
        recent.ItemTemplate = new DataTemplate { VisualTree = text };
        panel.Children.Add(recent);
        Restore();
        editor.TextChanged += (_, _) => Persist();
        todo.Click += (_, _) => Persist();
    }

    void SetupInput(bool trial)
    {
        TextCompositionManager.AddPreviewTextInputStartHandler(this, (_, _) => composing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(this, (_, e) => composing = e.TextComposition.CompositionText.Length > 0);
        AddHandler(TextCompositionManager.PreviewTextInputEvent, new TextCompositionEventHandler((_, _) => composing = false), true);
        PreviewKeyDown += (_, e) =>
        {
            if (composing || e.Key == Key.ImeProcessed) return;
            if (e.IsRepeat && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; return; }
            if (!trial && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
            { e.Handled = true; search.Focus(); search.SelectAll(); }
            if (!trial && e.Key == Key.C && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            { e.Handled = true; Copy(); }
            if (search.IsKeyboardFocused && e.Key is Key.Down or Key.Up && recent.Items.Count > 0)
            {
                e.Handled = true;
                recent.SelectedIndex = Math.Clamp(recent.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, recent.Items.Count - 1);
                recent.ScrollIntoView(recent.SelectedItem);
            }
            if (e.Key == Key.Escape) { e.Handled = true; if (!trial || !e.IsRepeat) Collapse(); }
            if (editor.IsKeyboardFocused && e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            { e.Handled = true; Save(); }
        };
        Closing += (_, e) =>
        {
            if (quitting) return;
            e.Cancel = true;
            // Do not call Hide from inside WPF's Closing event.
            if (trial) Dispatcher.InvokeAsync(Collapse);
            else Collapse();
        };
    }

    void SetupTray()
    {
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) Open(); };
        tray.ContextMenuStrip!.Items.Add("速记", null, (_, _) => Open());
        tray.ContextMenuStrip.Items.Add("退出", null, (_, _) =>
        {
            if (OwnedWindows.Count > 0) { Open(); return; }
            if (!ReadyToQuit()) return;
            if (!Persist()) { Open(); return; }
            quitting = true;
            Application.Current.Shutdown();
        });
        tray.Visible = true;
    }

    // The layered window must not catch a click meant for Edge during fade-out.
    protected static void SetClickThrough(IntPtr handle, bool enable)
    {
        const int transparent = 0x20;
        int flags = GetStyle(handle, ExtendedStyle);
        SetStyle(handle, ExtendedStyle, enable ? flags | transparent | NoActivate : flags & ~(transparent | NoActivate));
    }

    protected virtual bool ReadyToQuit() => true;

    protected virtual bool IsCaptureKey(IntPtr id) => id == 1;

    protected virtual void Open()
    {
        Show();
        WindowState = WindowState.Normal;
        if (OwnedWindows.Count > 0) { OwnedWindows[0].Activate(); return; }
        if (Activate()) editor.Focus();
        else tray.ShowBalloonTip(2000, "Blink", "请点击任务栏中的 Blink 开始输入", Forms.ToolTipIcon.Info);
    }

    protected virtual void Collapse() { if (Persist()) Hide(); }

    void Restore()
    {
        loading = true;
        editor.IsUndoEnabled = false;
        editor.Text = book.Data.Draft;
        editor.IsUndoEnabled = true;
        editor.CaretIndex = editor.Text.Length;
        todo.IsChecked = book.Data.Todo;
        loading = false;
        Filter();
        status.Text = book.Owner == null ? "近期记录 · 仅本机" : $"账号 {book.Owner} · 待同步 {book.PendingWrites.Length}";
    }

    protected virtual bool Persist()
    {
        if (loading) return true;
        try { book.Edit(editor.Text, todo.IsChecked == true); return true; }
        catch { status.Text = "草稿未写入，请保留窗口并检查磁盘"; return false; }
    }

    protected virtual void Save()
    {
        if (composing || !Persist()) return;
        try { if (!book.Save()) return; }
        catch { status.Text = "保存失败，草稿已保留"; return; }
        Restore();
        editor.Focus();
        _ = Refresh();
    }

    void Filter()
    {
        CheckReference();
        var selected = recent.SelectedItem as Note;
        recent.ItemsSource = book.Find(search.Text);
        recent.SelectedItem = selected;
        if (recent.SelectedIndex < 0 && recent.Items.Count > 0) recent.SelectedIndex = 0;
    }

    void Copy()
    {
        if (recent.SelectedItem is not Note n) return;
        try { Clipboard.SetText(n.Content); status.Text = "已复制"; }
        catch { status.Text = "剪贴板忙，请重试"; }
    }
}
