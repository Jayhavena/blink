using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

sealed partial class TrialCapture : Capture
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--check-local"]) return CheckLocal();
        DesktopIdentity.Register();
        using var running = DesktopIdentity.MarkRunning();
        return RunResident(DesktopIdentity.WakeEvent, "BlinkQuickTrial", path => new TrialCapture(path));
    }

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    readonly TrialPane pane = new();
    TrialNotes notes;
    readonly TranslateTransform move = new();
    readonly Forms.ToolStripMenuItem motion = new("窗口动画") { Checked = true, CheckOnClick = true };
    readonly Forms.ToolStripMenuItem key = new("设置快捷键…");
    readonly Forms.ToolStripMenuItem undo = new("撤销上次改键");
    readonly Hotkeys keys;
    readonly DispatcherTimer draftTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    LibraryWindow? library;
    readonly string directory;
    DesktopSettings preferences;
    readonly System.Drawing.Icon appIcon;
    bool pendingTheme;
    string quote = "";
    bool loading, expanded, failed;
    readonly Forms.ToolStripMenuItem fail = new("模拟下一次保存失败") { CheckOnClick = true };
    readonly IntPtr handle;
    IntPtr source;
    uint sourceProcess;
    bool fading, saving, paused;
    bool QuickOpen => paused || (IsVisible && !fading);
    int transition;
    bool Animate => motion.Checked && SystemParameters.ClientAreaAnimation;

    TrialCapture(string folder) : base(folder, trial: true)
    {
        directory = folder;
        preferences = DesktopSettings.Read(folder);
        motion.Checked = preferences.Animation;
        var iconUri = new Uri("pack://application:,,,/Blink.ico");
        using (var source = Application.GetResourceStream(iconUri).Stream)
        using (var icon = new System.Drawing.Icon(source, Forms.SystemInformation.SmallIconSize))
            appIcon = (System.Drawing.Icon)icon.Clone();
        tray.Icon = appIcon;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(iconUri);
        ApplyAppearance();
        Microsoft.Win32.SystemEvents.UserPreferenceChanged += SystemChanged;
        Application.Current.Exit += (_, _) =>
        {
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= SystemChanged;
            appIcon.Dispose();
        };
        motion.Click += (_, _) =>
        {
            if (!SaveSettings(preferences with { Animation = motion.Checked }))
            {
                motion.Checked = preferences.Animation;
                tray.ShowBalloonTip(2000, Title, "动画偏好未保存。", Forms.ToolTipIcon.Warning);
            }
        };
        notes = new TrialNotes(folder);
        handle = new WindowInteropHelper(this).Handle;
        Title = "Blink 速记 · 试玩";
        Width = 508;
        Height = 216;
        pane.InitializeComponent();
        pane.RenderTransform = move;
        Content = pane;
        pane.Grip.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed && !fading) DragMove();
        };
        editor.Height = double.NaN;
        editor.BorderThickness = new Thickness(0);
        editor.Padding = new Thickness(3, 1, 3, 0);
        editor.FontSize = 19;
        editor.Background = Brushes.Transparent;
        editor.SetResourceReference(ForegroundProperty, "Ink");
        editor.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Accent");
        editor.FocusVisualStyle = null;
        System.Windows.Automation.AutomationProperties.SetName(editor, "速记正文");
        pane.InputArea.Children.Add(editor);
        FocusManager.SetFocusedElement(this, editor);
        Activated += (_, _) => { if (!fading) editor.Focus(); };
        editor.TextChanged += (_, _) =>
        {
            if (loading) return;
            ScheduleDraft();
            UpdateActions();
        };
        draftTimer.Tick += (_, _) =>
        {
            if (composing) return;
            draftTimer.Stop();
            Checkpoint();
        };
        pane.Library.Click += (_, _) => OpenLibrary();
        pane.Attach.Click += (_, _) => Attach();
        pane.Replace.Click += (_, _) => Attach();
        pane.Remove.Click += (_, _) => ChangeQuote("");
        pane.Expand.Click += (_, _) =>
        {
            expanded = !expanded;
            ShowQuote();
            editor.Focus();
        };
        pane.Backup.Click += (_, _) =>
        {
            try
            {
                string all = editor.Text + (quote.Length == 0 ? "" : "\r\n\r\n摘录原文\r\n" + quote);
                if (all.Length > 0) Clipboard.SetText(all);
                pane.Error.Text = "已复制备份。原文仍在，请重试。";
            }
            catch (ExternalException) { pane.Error.Text = "复制失败，请手动选择文字。"; }
            editor.Focus();
        };
        pane.Resume.Click += (_, _) => Resume();
        pane.Dismiss.Click += (_, _) => Collapse();
        pane.Submit.Click += (_, _) => Save();
        // Don't let a click finish a composition and submit in that same gesture.
        pane.Submit.PreviewMouseLeftButtonDown += (_, e) => { if (composing) e.Handled = true; };
        PreviewKeyDown += (_, e) =>
        {
            if (!composing && e.Key == Key.System && e.SystemKey == Key.R &&
                Keyboard.Modifiers == ModifierKeys.Alt && pane.Resume.IsVisible)
            {
                e.Handled = true;
                if (!e.IsRepeat) Resume();
            }
        };
        keys = new Hotkeys(folder, (id, chord) => RegisterHotKey(handle, id, 0x4000 | chord.Mods, (uint)chord.Key),
            id => UnregisterHotKey(handle, id));
        pane.Hotkey.Click += (_, _) => OpenSettings();
        key.Click += (_, _) => OpenSettings();
        undo.Click += (_, _) =>
        {
            var issue = keys.Undo();
            UpdateKey();
            tray.ShowBalloonTip(2000, Title, issue ?? "已撤销改键。当前为 " +
                (keys.Configured?.ToString() ?? "仅用托盘"), Forms.ToolTipIcon.Info);
        };
        fail.CheckedChanged += (_, _) => notes.FailNextSave = fail.Checked;
        tray.Text = "Blink · 速记与我的记录";
        var items = tray.ContextMenuStrip!.Items;
        items.Insert(1, new Forms.ToolStripMenuItem("我的记录", null, (_, _) => OpenLibrary()));
        items.Insert(2, key);
        items.Insert(3, undo);
        items.Insert(4, motion);
        items.Insert(5, fail);
        items.Insert(6, new Forms.ToolStripSeparator());
        Application.Current.Exit += (_, _) => { if (keys.ActiveId != 0) UnregisterHotKey(handle, keys.ActiveId); };
        var issue = keys.Start();
        UpdateKey();
        if (issue != null) tray.ShowBalloonTip(2500, Title, issue, Forms.ToolTipIcon.Info);
        notes.Changed += NotesChanged;
        SetupCloud();
        UpdateActions();
    }

    protected override bool IsCaptureKey(IntPtr id) => keys is { ActiveId: > 0 } && id == keys.ActiveId;

    void UpdateKey()
    {
        pane.Hotkey.Content = keys.Label;
        key.Text = "设置…" + (keys.Configured == null ? "" : "    " + keys.Label);
        undo.Enabled = keys.HasUndo && library?.OnSettings != true;
    }

    void SystemChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
    {
        if (!Dispatcher.HasShutdownStarted) Dispatcher.InvokeAsync(ApplyAppearance);
    }

    void ApplyAppearance()
    {
        if (composing || library?.Composing == true)
        {
            if (pendingTheme) return;
            pendingTheme = true;
            var retry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            retry.Tick += (_, _) => { retry.Stop(); pendingTheme = false; ApplyAppearance(); };
            retry.Start();
            return;
        }
        DesktopTheme.Apply(preferences.Theme, tray.ContextMenuStrip!);
    }

    bool SaveSettings(DesktopSettings next)
    {
        try { next.Write(directory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        bool recolor = next.Theme != preferences.Theme;
        preferences = next;
        motion.Checked = next.Animation;
        library?.Settings.Sync(next);
        if (recolor) ApplyAppearance();
        return true;
    }

    void OpenSettings() => OpenLibrary(true);

    protected override bool ReadyToQuit()
    {
        if (library?.Flush() == false) { library.Activate(); return false; }
        if (paused && !Persist()) { RestoreQuick(); return false; }
        return true;
    }

    void OpenLibrary(bool settings = false)
    {
        if (IsVisible && !fading && (composing || !Checkpoint()))
        {
            Activate();
            editor.Focus();
            return;
        }
        if (library == null)
        {
            var panel = new SettingsPane(keys, UpdateKey, SaveSettings);
            panel.Sync(preferences);
            panel.ManageAccount.Click += (_, _) => OpenAccountDialog();
            panel.SyncNow.Click += (_, _) => _ = RefreshCloud();
            library = new LibraryWindow(notes, FromLibrary, () => QuickOpen, panel, UpdateKey) { Icon = Icon };
            UpdateCloudLabel();
            library.Closed += (_, _) =>
            {
                library = null;
                UpdateKey();
                if (paused && !Dispatcher.HasShutdownStarted) RestoreQuick();
            };
        }
        library.SetPage(settings);
        library.Show();
        if (library.WindowState == WindowState.Minimized) library.WindowState = WindowState.Normal;
        library.Activate();
        if (IsVisible && !fading && library.IsActive)
        {
            draftTimer.Stop();
            paused = true;
            Hide();
        }
    }

    void RestoreQuick()
    {
        paused = false;
        StopMotion();
        base.Open();
        editor.Focus();
        library?.UpdateQuick();
    }

    void FromLibrary(TrialItem? item)
    {
        if (item?.Cloud == true)
        {
            if (QuickOpen && !Persist()) { RestoreQuick(); return; }
            // An explicit continuation is a new note, not a concurrent edit.
            BeginCapture(GetForegroundWindow(), null);
            ChangeQuote(item.Body + (item.Quote.Length == 0 ? "" : "\r\n\r\n本机摘录\r\n" + item.Quote));
            return;
        }
        if (QuickOpen && (item == null || item == notes.Current))
        {
            RestoreQuick();
            return;
        }
        if (item != null && (item.Shelf != Shelf.Drafts || item == notes.Current)) return;
        if (QuickOpen && !Persist()) { RestoreQuick(); return; }
        BeginCapture(GetForegroundWindow(), item);
    }

    void ScheduleDraft()
    {
        draftTimer.Stop();
        draftTimer.Start();
    }

    bool Checkpoint()
    {
        if (!IsVisible || fading || saving || loading || composing) return false;
        try { notes.Checkpoint(editor.Text, quote); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UpdateActions("草稿未写入，请保留窗口或复制备份。");
            return false;
        }
    }

    void Attach()
    {
        if (composing || fading) return;
        try
        {
            string text = Clipboard.GetText(TextDataFormat.UnicodeText);
            if (string.IsNullOrWhiteSpace(text)) UpdateActions("剪贴板没有可用文字，原内容已保留。");
            else if (quote.Length == 0 || MessageBox.Show(this, "用剪贴板文字替换当前摘录？", "Blink",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                ChangeQuote(text);
        }
        catch (ExternalException) { UpdateActions("无法读取剪贴板，请重试。"); }
        editor.Focus();
    }

    void ChangeQuote(string text)
    {
        quote = text;
        expanded = false;
        UpdateActions();
        ScheduleDraft();
        editor.Focus();
    }

    void UpdateResume()
    {
        bool resume = editor.Text.Length == 0 && quote.Length == 0 && notes.CanResume;
        pane.Resume.Visibility = resume ? Visibility.Visible : Visibility.Collapsed;
        pane.Help.Visibility = resume ? Visibility.Collapsed : Visibility.Visible;
    }

    void UpdateActions(string error = "")
    {
        bool blank = TrialNotes.Empty(editor.Text, quote);
        pane.Hint.Visibility = editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        pane.Submit.IsEnabled = !blank;
        pane.Submit.Content = failed && !blank ? "重试保存" : "保存";
        pane.Error.Text = error;
        pane.Backup.Visibility = blank ? Visibility.Collapsed : Visibility.Visible;
        pane.Notice.Visibility = error.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowQuote();
        UpdateResume();
    }

    void ShowQuote()
    {
        bool attached = quote.Length != 0;
        pane.AttachRow.Visibility = attached ? Visibility.Collapsed : Visibility.Visible;
        pane.QuoteRow.Visibility = attached ? Visibility.Visible : Visibility.Collapsed;
        pane.FullQuote.Visibility = expanded && attached ? Visibility.Visible : Visibility.Collapsed;
        if (pane.FullQuote.Text != quote)
        {
            pane.FullQuote.Text = quote;
            pane.FullQuote.ScrollToHome();
        }
        int length = Math.Min(quote.Length, 64);
        if (length > 0 && char.IsHighSurrogate(quote[length - 1])) length--;
        string sample = quote.Length > length ? quote[..length] + "…" : quote;
        pane.Summary.Text = expanded ? "收起摘录" : "摘录 · " + sample.Replace('\r', ' ').Replace('\n', ' ');
        Height = 216 + (expanded && attached ? 104 : 0) + (pane.Notice.Visibility == Visibility.Visible ? 48 : 0);
    }

    void SetText(string text, string excerpt = "")
    {
        draftTimer.Stop();
        loading = true;
        failed = expanded = false;
        quote = excerpt;
        editor.IsUndoEnabled = false;
        editor.Text = text;
        editor.IsUndoEnabled = true;
        editor.CaretIndex = text.Length;
        loading = false;
        UpdateActions();
    }

    void Resume()
    {
        if (composing || fading || !pane.Resume.IsVisible || !notes.CanResume) return;
        string body = notes.Resume();
        SetText(body, notes.Current!.Quote);
        editor.Focus();
    }

    protected override bool Persist()
    {
        if (!QuickOpen) return true;
        if (composing || saving) return false;
        draftTimer.Stop();
        try
        {
            notes.Park(editor.Text, quote);
            paused = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UpdateActions("草稿未写入，请保留窗口或复制备份。");
            editor.Focus();
            return false;
        }
    }

    protected override void Collapse()
    {
        if (IsVisible && !fading && Persist()) ReturnToSource(saved: false);
    }

    protected override void Save()
    {
        if (composing || saving || fading || !IsVisible || !pane.Submit.IsEnabled) return;
        draftTimer.Stop();
        saving = true;
        try
        {
            if (notes.Save(editor.Text, quote))
            {
                ReturnToSource(saved: true);
                _ = Dispatcher.InvokeAsync(() => _ = RefreshCloud(), DispatcherPriority.Background);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            failed = true;
            UpdateActions("未保存。请重试或复制备份。");
            editor.Focus();
        }
        finally { saving = false; fail.Checked = notes.FailNextSave; }
    }

    protected override void Open()
    {
        IntPtr previous = GetForegroundWindow();
        if (paused && library?.IsActive == true) { RestoreQuick(); return; }
        if (QuickOpen)
        {
            if (previous == handle || composing || saving || !Persist())
            {
                RestoreQuick();
                return;
            }
        }
        BeginCapture(previous, null);
    }

    void BeginCapture(IntPtr previous, TrialItem? item)
    {
        paused = false;
        StopMotion();
        source = previous == handle ? IntPtr.Zero : previous;
        GetWindowThreadProcessId(source, out sourceProcess);
        if (item == null) SetText("");
        else SetText(notes.Resume(item), item.Quote);
        PositionNearSource();
        // Make the editor live synchronously. No Loaded, timer or completion wait.
        bool animate = Animate;
        if (animate) { pane.Opacity = .68; move.Y = 5; }
        base.Open();
        library?.UpdateQuick();
        if (IsActive) Keyboard.Focus(editor);
        if (animate)
        {
            pane.BeginAnimation(OpacityProperty, Ease(pane.Opacity, 1, 120));
            move.BeginAnimation(TranslateTransform.YProperty, Ease(move.Y, 0, 120));
        }
        else { pane.Opacity = 1; move.Y = 0; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BoundsRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out BoundsRect rect);

    void PositionNearSource()
    {
        var area = Forms.Screen.FromHandle(source).WorkingArea;
        // Keep the reference pane unobscured when the originating editor is snapped.
        if (source != IntPtr.Zero && GetWindowRect(source, out var bounds))
        {
            var visible = System.Drawing.Rectangle.Intersect(area, System.Drawing.Rectangle.FromLTRB(
                bounds.Left, bounds.Top, bounds.Right, bounds.Bottom));
            if (visible.Width >= Width * VisualTreeHelper.GetDpi(this).DpiScaleX &&
                visible.Height >= Height * VisualTreeHelper.GetDpi(this).DpiScaleY) area = visible;
        }
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = (int)Math.Round(Width * dpi.DpiScaleX);
        int height = (int)Math.Round(Height * dpi.DpiScaleY);
        // Work-area coordinates can be negative on a monitor to the left.
        SetWindowPos(handle, IntPtr.Zero, area.Left + Math.Max(0, (area.Width - width) / 2),
            area.Top + (int)(Math.Max(0, area.Height - height) * .63), width, height, 0x14);
    }

    static DoubleAnimation Ease(double from, double to, int ms) => new(from, to, TimeSpan.FromMilliseconds(ms))
    {
        EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
    };

    void StopMotion()
    {
        transition++;
        pane.BeginAnimation(OpacityProperty, null);
        move.BeginAnimation(TranslateTransform.YProperty, null);
        pane.Opacity = 1;
        move.Y = 0;
        if (!fading) return;
        fading = false;
        Topmost = false;
        SetClickThrough(handle, false);
    }

    void ReturnToSource(bool saved)
    {
        bool ours = GetForegroundWindow() == handle;
        bool valid = source != IntPtr.Zero && IsWindowVisible(source) && !IsIconic(source) &&
            GetWindowThreadProcessId(source, out uint pid) != 0 && pid == sourceProcess;
        double opacity = pane.Opacity, y = move.Y;
        StopMotion();
        fading = true;
        library?.UpdateQuick();
        int token = transition;
        void Finish()
        {
            if (!fading || token != transition) return;
            Hide();
            StopMotion();
            SetText("");
        }
        if (!ours) { Finish(); return; } // Never chase focus into a third app.
        bool animate = valid && Animate;
        if (animate)
        {
            Topmost = true;
            SetClickThrough(handle, true);
            move.Y = y;
        }
        // Give the keyboard back now, while the old pixels finish fading.
        if (!valid || !SetForegroundWindow(source))
        {
            Finish();
            if (saved) tray.ShowBalloonTip(1800, Title, "已保存，请手动切回原窗口。", Forms.ToolTipIcon.Info);
            return;
        }
        if (!animate) { Finish(); return; }
        var fade = Ease(opacity, 0, 90);
        fade.Completed += (_, _) => Finish();
        pane.BeginAnimation(OpacityProperty, fade);
    }
}
