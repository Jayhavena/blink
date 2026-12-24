using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

partial class Capture
{
    // Deliberately separate from modal editors: collapsing capture leaves the
    // reference visible, and it must never block sync or hotkey activation.
    Window? card;
    Note? pinned;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    static extern int GetStyle(IntPtr handle, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    static extern int SetStyle(IntPtr handle, int index, int value);
    const int ExtendedStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80;

    void Pin()
    {
        if (recent.SelectedItem is not Note note) { status.Text = "请先选择一条记录"; return; }
        card?.Close();
        var area = SystemParameters.WorkArea;
        var panel = new DockPanel { Margin = new(14) };
        var close = ActionButton("关闭", () => card?.Close());
        close.Focusable = false;
        var bar = new DockPanel();
        DockPanel.SetDock(close, Dock.Right);
        bar.Children.Add(close);
        bar.Children.Add(new TextBlock
        {
            Text = "Blink   /   参考", Foreground = Brushes.DimGray,
            VerticalAlignment = VerticalAlignment.Center, FontSize = 13
        });
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        panel.Children.Add(new ScrollViewer
        {
            Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new TextBlock { Text = note.Content, TextWrapping = TextWrapping.Wrap, Margin = new(0, 8, 0, 0) }
        });
        var view = new Window
        {
            WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            ShowActivated = false, ShowInTaskbar = false, Topmost = true, Focusable = false,
            Title = "Blink 参考", Width = 330, Height = 235,
            Left = Math.Max(area.Left, area.Right - 346), Top = area.Top + 16,
            FontSize = 16, Foreground = Brushes.Black, Background = Brushes.White,
            Content = new Border { Child = panel, BorderBrush = Brushes.Gray, BorderThickness = new(1) }
        };
        var handle = new WindowInteropHelper(view).EnsureHandle();
        SetStyle(handle, ExtendedStyle, GetStyle(handle, ExtendedStyle) | NoActivate | ToolWindow);
        if ((GetStyle(handle, ExtendedStyle) & NoActivate) == 0)
        {
            view.Close();
            status.Text = "无法保证输入焦点，参考卡未打开";
            return;
        }
        view.Closed += (_, _) => { card = null; pinned = null; };
        card = view;
        pinned = note;
        view.Show();
        status.Text = "已置顶原文 · Esc 收起速记后可继续查看";
    }

    void CheckReference()
    {
        if (pinned != null && !book.Data.Notes.Contains(pinned)) card?.Close();
    }
}
