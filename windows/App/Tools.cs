using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;

partial class Capture
{
    Window Tool(string title, StackPanel panel)
    {
        panel.Margin = new(14);
        var window = new Window
        {
            Owner = this,
            Title = title,
            Width = 390,
            Height = 620,
            MinWidth = 340,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            FontSize = 15
        };
        return window;
    }

    static TextBox Field(StackPanel panel, string label, int height = 80)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new(0, 10, 0, 5), TextWrapping = TextWrapping.Wrap });
        var field = new TextBox
        {
            Height = height,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = height > 40,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new(5)
        };
        panel.Children.Add(field);
        return field;
    }

    void Clips()
    {
        var panel = new StackPanel();
        var window = Tool("连续摘录 · 仅本机", panel);
        var area = SystemParameters.WorkArea;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Top = area.Top;
        window.Height = area.Height;
        window.Left = area.Right - window.Width;
        window.Topmost = true;
        var source = Field(panel, "当前来源 · 手填标题或粘贴网址", 36);
        panel.Children.Add(ActionButton("更换来源", () => { source.IsReadOnly = false; source.SelectAll(); source.Focus(); }));
        var quote = Field(panel, "原文 · 拖入或粘贴文本，PDF 无文本时请手填", 165);
        quote.AllowDrop = true;
        quote.PreviewDragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.UnicodeText) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        };
        quote.PreviewDrop += (_, e) =>
        {
            e.Handled = true;
            if (e.Data.GetData(DataFormats.UnicodeText) is string text)
            {
                quote.AppendText(text);
                e.Effects = DragDropEffects.Copy;
            }
        };
        var comment = Field(panel, "我的评论（选填）");
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var target = book;
        panel.Children.Add(ActionButton("保存并继续", () =>
        {
            if (target != book) { info.Text = "账号已切换，请先复制未保存的内容"; return; }
            try { target.SaveClip(new(source.Text, quote.Text, comment.Text)); }
            catch { info.Text = "保存失败，请检查来源、原文和磁盘"; return; }
            info.Text = "已保存，继续使用当前来源";
            source.IsReadOnly = true;
            quote.Clear();
            comment.Clear();
            quote.Focus();
            Filter();
        }));
        panel.Children.Add(info);
        window.Closing += (_, e) =>
        {
            if (target == book && quote.Text.Length + comment.Text.Length > 0)
                e.Cancel = MessageBox.Show(window, "放弃未保存的摘录？", "Blink", MessageBoxButton.YesNo) != MessageBoxResult.Yes;
        };
        window.ShowDialog();
    }

    void Details(Note? linked = null)
    {
        if ((linked ?? recent.SelectedItem as Note) is not Note note) { status.Text = "请先选中一条记录"; return; }
        var target = book;
        var panel = new StackPanel();
        var window = Tool("查看记录", panel);
        var body = Field(panel, "原文与想法", 265);
        body.IsReadOnly = true;
        body.Text = target.Detail(note);
        if (note.Review is Review review)
            foreach (var link in review.Links)
                panel.Children.Add(ActionButton("查看原文 · " + target.Label(link).Replace("\n", " "), () =>
                {
                    if (book == target && target.Resolve(link) is Note item) Details(item);
                }));
        var input = Field(panel, "追加私人想法 · 仅本机");
        var info = new TextBlock();
        panel.Children.Add(ActionButton("追加", () =>
        {
            if (target != book) { info.Text = "账号已切换"; return; }
            try { target.Append(note.Id, input.Text); }
            catch { info.Text = "追加失败，请检查内容与磁盘"; return; }
            input.Clear();
            body.Text = target.Detail(note);
            body.ScrollToEnd();
            info.Text = "已追加";
        }));
        panel.Children.Add(info);
        window.ShowDialog();
    }

    void ReviewWindow(bool weekly)
    {
        var target = book;
        var panel = new StackPanel();
        var window = Tool(weekly ? "周复盘 · 仅本机" : "日复盘 · 仅本机", panel);
        panel.Children.Add(new TextBlock { Text = weekly ? "选择所在周（周一开始）" : "选择本地日期" });
        var date = new DatePicker { SelectedDate = DateTime.Today };
        panel.Children.Add(date);
        var choices = new ListBox { SelectionMode = SelectionMode.Multiple, Height = 160 };
        panel.Children.Add(new TextBlock { Text = "单击勾选要引用的记录，可多选" });
        panel.Children.Add(choices);
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap };
        void Reload()
        {
            choices.ItemsSource = date.SelectedDate is DateTime d
                ? target.Candidates(DateOnly.FromDateTime(d), weekly).ToArray() : null;
            info.Text = choices.Items.Count == 0 ? "此时段暂无可引用记录" : "";
        }
        date.SelectedDateChanged += (_, _) => Reload();
        Reload();
        var reflection = Field(panel, weekly ? "进展" : "反思", 65);
        var blockers = weekly ? Field(panel, "阻碍（选填）", 55) : null;
        var next = Field(panel, weekly ? "下一周最重要的一件事" : "下一步", 55);
        panel.Children.Add(ActionButton("保存复盘", () =>
        {
            if (target != book || date.SelectedDate is not DateTime day) { info.Text = "请检查账号和日期"; return; }
            var links = choices.SelectedItems.Cast<Candidate>().Select(c => c.Link).ToArray();
            try { target.SaveReview(DateOnly.FromDateTime(day), weekly, links, reflection.Text, blockers?.Text ?? "", next.Text); }
            catch (ArgumentException) { info.Text = "请选择有效记录，填写总结与下一步"; return; }
            catch { info.Text = "保存失败，请检查磁盘"; return; }
            search.Clear();
            Filter();
            recent.SelectedIndex = 0;
            window.Close();
        }));
        panel.Children.Add(info);
        window.ShowDialog();
    }
}
