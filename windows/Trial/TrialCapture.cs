using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Forms = System.Windows.Forms;

sealed class TrialCapture : Capture
{
    [STAThread]
    static int Main() => RunResident(@"Local\Blink.QuickTrial.Wake", "BlinkQuickTrial", path => new TrialCapture(path));

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter,
        int x, int y, int width, int height, uint flags);

    readonly TrialPane pane = new();
    readonly TrialNotes notes;
    readonly TranslateTransform move = new();
    readonly Forms.ToolStripMenuItem motion = new("窗口动画") { Checked = true, CheckOnClick = true };
    readonly Forms.ToolStripMenuItem key = new("启用 Alt + X");
    readonly Forms.ToolStripMenuItem fail = new("模拟下一次保存失败") { CheckOnClick = true };
    readonly IntPtr handle;
    IntPtr source;
    uint sourceProcess;
    bool fading, registered, saving;
    int transition;
    bool Animate => motion.Checked && SystemParameters.ClientAreaAnimation;

    TrialCapture(string folder) : base(folder, trial: true)
    {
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
        editor.Foreground = pane.Foreground;
        editor.CaretBrush = Brushes.Teal;
        editor.FocusVisualStyle = null;
        System.Windows.Automation.AutomationProperties.SetName(editor, "速记正文");
        pane.InputArea.Children.Add(editor);
        FocusManager.SetFocusedElement(this, editor);
        Activated += (_, _) => { if (!fading) editor.Focus(); };
        editor.TextChanged += (_, _) => UpdateActions();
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
        pane.Hotkey.Click += (_, _) => { ToggleKey(); editor.Focus(); };
        key.Click += (_, _) => ToggleKey();
        fail.CheckedChanged += (_, _) => notes.FailNextSave = fail.Checked;
        tray.Text = "Blink 速记 · 试玩";
        var items = tray.ContextMenuStrip!.Items;
        items.Insert(1, key);
        items.Insert(2, motion);
        items.Insert(3, fail);
        items.Insert(4, new Forms.ToolStripSeparator());
        Application.Current.Exit += (_, _) => { if (registered) UnregisterHotKey(handle, 1); };
        UpdateActions();
    }

    void ToggleKey()
    {
        if (registered)
        {
            if (!UnregisterHotKey(handle, 1)) { pane.Hotkey.Content = "停用失败 · 请退出"; return; }
            registered = false;
        }
        else
        {
            registered = RegisterHotKey(handle, 1, 0x4001, 0x58); // ALT | NOREPEAT, X
            if (!registered)
            {
                pane.Hotkey.Content = "已占用 · 用托盘";
                tray.ShowBalloonTip(2000, Title, "Alt + X 不可用，请单击托盘图标速记。", Forms.ToolTipIcon.Info);
                return;
            }
        }
        key.Checked = registered;
        pane.Hotkey.Content = registered ? "Alt + X" : "启用 Alt + X";
        pane.Hotkey.ToolTip = registered ? "停用试玩快捷键" : "仅本次运行有效";
    }

    void UpdateActions(string error = "")
    {
        bool blank = string.IsNullOrWhiteSpace(editor.Text);
        bool resume = blank && notes.CanResume && error.Length == 0;
        pane.Hint.Visibility = editor.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        pane.Submit.IsEnabled = !blank;
        pane.Submit.Content = error.Length != 0 && !blank ? "重试保存" : "保存";
        pane.Resume.Visibility = resume ? Visibility.Visible : Visibility.Collapsed;
        pane.Help.Visibility = !resume && error.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        pane.Error.Text = error;
        pane.Error.Visibility = error.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    void SetText(string text)
    {
        editor.IsUndoEnabled = false;
        editor.Text = text;
        editor.IsUndoEnabled = true;
        editor.CaretIndex = text.Length;
        UpdateActions();
    }

    void Resume()
    {
        if (composing || fading || !pane.Resume.IsVisible) return;
        SetText(notes.Resume());
        editor.Focus();
    }

    protected override bool Persist()
    {
        if (fading || !IsVisible) return true;
        if (composing || saving) return false;
        try { notes.Park(editor.Text); return true; }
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
        saving = true;
        try
        {
            if (notes.Save(editor.Text)) ReturnToSource(saved: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            UpdateActions("未保存。请重试或复制备份。");
            editor.Focus();
        }
        finally { saving = false; fail.Checked = notes.FailNextSave; }
    }

    protected override void Open()
    {
        IntPtr previous = GetForegroundWindow();
        if (IsVisible && !fading)
        {
            if (previous == handle || composing || saving || !Persist())
            {
                Activate();
                editor.Focus();
                return;
            }
        }
        StopMotion();
        source = previous == handle ? IntPtr.Zero : previous;
        GetWindowThreadProcessId(source, out sourceProcess);
        SetText("");
        PositionNearSource();
        // Make the editor live synchronously. No Loaded, timer or completion wait.
        bool animate = Animate;
        if (animate) { pane.Opacity = .68; move.Y = 5; }
        base.Open();
        if (IsActive) Keyboard.Focus(editor);
        if (animate)
        {
            pane.BeginAnimation(OpacityProperty, Ease(pane.Opacity, 1, 120));
            move.BeginAnimation(TranslateTransform.YProperty, Ease(move.Y, 0, 120));
        }
        else { pane.Opacity = 1; move.Y = 0; }
    }

    void PositionNearSource()
    {
        var area = Forms.Screen.FromHandle(source).WorkingArea;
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
