using System;
using System.Windows;
using System.Windows.Input;

public partial class KeyWindow : Window
{
    readonly Hotkeys keys;
    Chord? candidate;
    bool recording;

    internal KeyWindow(Hotkeys keys, Action refresh)
    {
        InitializeComponent();
        this.keys = keys;
        Reset("按 Ctrl 或 Alt 加字母、数字或功能键。录入后点击启用，Esc 取消录入。");
        Record.Click += (_, _) =>
        {
            recording = true;
            candidate = null;
            Record.Content = "现在按组合键…";
            Apply.IsEnabled = false;
            Message.Text = "只录入，不立即占用。Esc 取消。";
            Record.Focus();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (recording || candidate != null) Reset("已经取消录入。"); else Close();
                return;
            }
            if (!recording) return;
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab) { Reset("已经取消录入。"); return; }
            e.Handled = true;
            if (e.IsRepeat || key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.ImeProcessed) return;
            var chord = new Chord((uint)Keyboard.Modifiers, KeyInterop.VirtualKeyFromKey(key));
            if (chord.Problem is string issue) { Message.Text = issue; return; }
            candidate = chord;
            Record.Content = chord + "   ·   重新录入";
            recording = false;
            Apply.IsEnabled = true;
            Message.Text = "启用后在 Edge 和 IDEA 各试一次。Windows 允许注册的键仍可能覆盖应用命令。";
        };
        void Result(string? problem, string success)
        {
            refresh();
            Reset(problem ?? success);
        }
        Apply.Click += (_, _) =>
        {
            if (candidate != null) Result(keys.Change(candidate), "已启用。切到 Edge 或 IDEA 试按，关闭本窗后仍有效。");
        };
        Disable.Click += (_, _) => Result(keys.Change(null), "已停用快捷键，单击托盘图标即可速记。");
        Undo.Click += (_, _) => Result(keys.Undo(), "已恢复上一次设置。");
        Deactivated += (_, _) => { if (recording) Reset("已经取消录入。"); };
    }

    void Reset(string message)
    {
        candidate = null;
        recording = false;
        Status.Text = keys.Configured == null ? "当前仅用托盘" : $"当前   {keys.Configured}" + (keys.ActiveId == 0 ? "（未启用）" : "");
        Record.Content = "点击录入快捷键";
        Message.Text = message;
        Apply.IsEnabled = false;
        Undo.IsEnabled = keys.HasUndo;
        Disable.IsEnabled = keys.Configured != null;
    }
}
