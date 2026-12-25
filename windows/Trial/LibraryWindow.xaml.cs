using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

public partial class LibraryWindow : Window
{
    readonly TrialNotes notes;
    readonly Action<TrialItem?> capture;
    readonly Func<bool> quickVisible;
    readonly DispatcherTimer checkpoint = new() { Interval = TimeSpan.FromMilliseconds(500) };
    internal readonly SettingsPane Settings;
    readonly Action pageChanged;
    internal bool OnSettings => SettingsHost.Visibility == Visibility.Visible;
    internal bool Composing => composing;
    bool narrow;
    sealed record Summary(TrialItem Item, string Meta, string Preview, string Clip, bool Revision, long? CloudVersion)
    {
        public Visibility HasQuote => VisibleIf(Clip.Length > 0);
    }

    sealed class Hit : ListBoxItem
    {
        internal readonly Grid Host = new();
        internal readonly ContentPresenter Preview = new();
        internal Summary Data => (Summary)Preview.Content;
        internal TrialItem Item => Data.Item;
        internal Hit(Summary data, DataTemplate template)
        {
            Update(data);
            Preview.ContentTemplate = template;
            Host.Children.Add(Preview);
            Content = Host;
        }
        internal void Update(Summary data)
        {
            Preview.Content = data;
            System.Windows.Automation.AutomationProperties.SetName(this, data.Meta + " " + data.Preview);
        }
    }

    Hit? active;
    bool clipOpen;
    Shelf shelf;
    TrialItem? selected;
    bool refreshing, editing, showRevision, composing, loading, queued;
    static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    internal LibraryWindow(TrialNotes notes, Action<TrialItem?> capture, Func<bool> quickVisible, SettingsPane settings, Action pageChanged)
    {
        this.notes = notes;
        this.capture = capture;
        this.quickVisible = quickVisible;
        this.pageChanged = pageChanged;
        Settings = settings;
        InitializeComponent();
        SettingsHost.Content = settings;
        SizeChanged += (_, _) => ArrangeRail();
        Loaded += (_, _) => { ArrangeRail(); if (!OnSettings) Search.Focus(); };
        MenuToggle.Click += (_, _) => ShowRail(true);
        HideMenu.Click += (_, _) => ShowRail(false);
        Page.PreviewMouseDown += (_, e) =>
        {
            if (!narrow || RailPanel.Visibility != Visibility.Visible) return;
            ShowRail(false);
            e.Handled = true;
        };
        Preferences.Click += (_, _) => SetPage(true);
        Back.Click += (_, _) => SetPage(false);
        When.Click += (_, _) => CalendarRow.Visibility = VisibleIf(CalendarRow.Visibility != Visibility.Visible);
        AllDays.Click += (_, _) => { Day.SelectedDate = null; Day.Text = ""; CalendarRow.Visibility = Visibility.Collapsed; };
        Pending.Click += (_, _) =>
        {
            if (!Flush()) return;
            editing = false;
            selected = null;
            Refresh();
        };
        More.Click += (_, _) => Options.Visibility = VisibleIf(Options.Visibility != Visibility.Visible);
        Expand.Click += (_, _) => { clipOpen = !clipOpen; DisplayQuote(); };
        Activated += (_, _) => UpdateQuick();
        Deactivated += (_, _) => Settings.StopRecording();
        Closing += (_, e) => { if (!Flush()) e.Cancel = true; };
        Closed += (_, _) => { checkpoint.Stop(); notes.Changed -= QueueRefresh; };
        notes.Changed += QueueRefresh;
        TextCompositionManager.AddPreviewTextInputStartHandler(this, (_, _) => composing = true);
        TextCompositionManager.AddPreviewTextInputUpdateHandler(this, (_, e) => composing = e.TextComposition.CompositionText.Length > 0);
        AddHandler(TextCompositionManager.PreviewTextInputEvent, new TextCompositionEventHandler((_, _) => composing = false), true);
        PreviewKeyDown += OnKeys;
        Search.TextChanged += (_, _) =>
        {
            Placeholder.Visibility = VisibleIf(Search.Text.Length == 0);
            if (!refreshing) Filter();
        };
        Day.SelectedDateChanged += (_, _) => { if (!refreshing) Filter(); };
        Clear.Click += (_, _) =>
        {
            refreshing = true;
            Search.Clear();
            Day.SelectedDate = null;
            Day.Text = "";
            CalendarRow.Visibility = Visibility.Collapsed;
            refreshing = false;
            Filter();
            Search.Focus();
        };
        Records.Click += (_, _) => Choose(Shelf.Saved);
        Drafts.Click += (_, _) => Choose(Shelf.Drafts);
        Trash.Click += (_, _) => Choose(Shelf.Trash);
        Results.SelectionChanged += (_, _) =>
        {
            if (refreshing || Results.SelectedItem is not Hit hit) return;
            if (!Flush())
            {
                refreshing = true;
                Results.SelectedItem = Results.Items.OfType<Hit>().FirstOrDefault(x => x.Item == selected);
                refreshing = false;
                return;
            }
            Preview(hit);
        };
        Quick.Click += (_, _) => { if (Flush()) capture(null); };
        CopyBody.Click += (_, _) => Copy(Body.Text, "正文");
        CopyQuote.Click += (_, _) => Copy(Quote.Text, "摘录");
        Compare.Click += (_, _) =>
        {
            bool open = !OriginalPanel.IsVisible;
            OriginalPanel.Visibility = VisibleIf(open);
            Compare.Content = open ? "隐藏原文" : "查看原文";
        };
        Versions.Click += (_, _) =>
        {
            if (!Flush() || selected == null) return;
            showRevision = !editing && !showRevision && selected.Edit != null;
            editing = false;
            Render();
        };
        Primary.PreviewMouseLeftButtonDown += (_, e) => { if (composing) e.Handled = true; };
        Primary.Click += (_, _) => Act();
        Discard.Click += (_, _) =>
        {
            if (selected == null || !Confirm("放弃这条记录的未保存修改？已存内容不变。")) return;
            if (!Attempt(() => selected.Book.StageRevision(null))) return;
            FinishChange("已恢复已存内容。");
        };
        Delete.Click += (_, _) =>
        {
            var item = selected;
            if (item == null || !Flush()) return;
            bool purge = item.Shelf == Shelf.Trash;
            if (purge && !Confirm("彻底删除这一条及其修改稿？删除后无法恢复。")) return;
            if (!Attempt(() => { if (purge) notes.Purge(item); else notes.ToggleTrash(item); })) return;
            editing = false;
            Refresh();
            Feedback(purge ? "已彻底删除。" : "已移到最近删除，可以恢复。");
        };
        Body.TextChanged += Edited;
        Quote.TextChanged += Edited;
        checkpoint.Tick += (_, _) => { if (!composing) Flush(); };
        Warning.Text = notes.Unreadable > 0 ? $"有 {notes.Unreadable} 个文件无法读取，原文件已保留。" : "";
        Refresh(autoDraft: true);
    }

    void ArrangeRail()
    {
        bool compact = ActualWidth <= 640;
        if (compact == narrow && HideMenu.Visibility == VisibleIf(compact)) return;
        narrow = compact;
        RailWidth.Width = new GridLength(narrow ? 0 : 176);
        Grid.SetColumn(RailPanel, narrow ? 1 : 0);
        HideMenu.Visibility = MenuToggle.Visibility = VisibleIf(narrow);
        Page.Margin = narrow ? new Thickness(10, 12, 10, 4) : new Thickness(26, 17, 26, 8);
        Placeholder.Text = narrow ? "搜索" : "搜索记录和摘录     Ctrl + F";
        ShowRail(false);
        UpdateQuick();
    }

    void ShowRail(bool open)
    {
        RailPanel.Visibility = VisibleIf(!narrow || open);
        if (open) Records.Focus();
    }

    internal void SetPage(bool settings)
    {
        ShowRail(false);
        if (settings == OnSettings || !Flush()) return;
        Settings.CancelRecording();
        SettingsHost.Visibility = Back.Visibility = VisibleIf(settings);
        FindBar.Visibility = When.Visibility = Quick.Visibility = Feed.Visibility = VisibleIf(!settings);
        UpdateLabels();
        pageChanged();
        if (settings) Settings.Record.Focus();
        else if (editing) Body.Focus();
        else Search.Focus();
    }

    void Edited(object sender, TextChangedEventArgs e)
    {
        if (!editing || loading) return;
        if (sender == Quote) CopyQuote.Visibility = VisibleIf(Quote.Text.Length != 0);
        Version.Text = "编辑中";
        checkpoint.Stop();
        checkpoint.Start();
    }

    internal bool Flush()
    {
        if (!editing || selected == null) return true;
        if (composing) { Feedback("请先完成选词。"); return false; }
        checkpoint.Stop();
        var change = new LocalEdit(Body.Text, Quote.Text, Body.CaretIndex);
        if (!Attempt(() => selected.Book.StageRevision(change))) return false;
        Version.Text = selected.Edit != null ? "修改已暂存" : "与原文相同";
        UpdatePreview();
        Feedback("Ctrl + S 保存修改");
        return true;
    }

    void OnKeys(object sender, KeyEventArgs e)
    {
        if (composing || e.Key == Key.ImeProcessed) return;
        if (narrow && RailPanel.IsVisible && e.Key == Key.Escape)
        {
            ShowRail(false);
            MenuToggle.Focus();
            e.Handled = true;
            return;
        }
        if (OnSettings) return;
        if (e.Key == Key.Escape && Options.IsVisible) Options.Visibility = Visibility.Collapsed;
        else if (e.Key == Key.Escape && editing) { if (!e.IsRepeat && Flush()) FinishChange("已收起。修改稿随原条保留。"); }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) { Search.Focus(); Search.SelectAll(); }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S && editing) { if (!e.IsRepeat) Act(); }
        else if (Search.IsKeyboardFocused && e.Key is Key.Up or Key.Down && Results.Items.Count > 0)
        {
            Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, Results.Items.Count - 1);
            Results.ScrollIntoView(Results.SelectedItem);
        }
        else if ((Search.IsKeyboardFocused || Keyboard.FocusedElement is Hit) && e.Key == Key.Enter && selected != null)
        {
            if (Body.Text.Length > 0) Body.Focus();
            else { clipOpen = true; DisplayQuote(); Quote.Focus(); }
        }
        else if (e.Key == Key.Escape && Search.IsKeyboardFocused && Search.Text.Length > 0) Search.Clear();
        else return;
        e.Handled = true;
    }

    void Filter()
    {
        if (!Flush()) return;
        editing = false;
        Refresh(autoDraft: true);
    }

    void Choose(Shelf next)
    {
        if (!Flush()) return;
        editing = false;
        ShowRail(false);
        if (OnSettings) SetPage(false);
        if (next != shelf) selected = null;
        shelf = next;
        Refresh();
    }

    void QueueRefresh()
    {
        if (queued) return;
        queued = true;
        Dispatcher.InvokeAsync(() =>
        {
            if (!queued) return;
            queued = false;
            if (IsVisible) Refresh(passive: true);
        }, DispatcherPriority.Background);
    }

    internal void UpdateQuick() => Quick.Content = quickVisible() ? "回到速记" : "＋ 新记";

    void UpdateLabels()
    {
        var buttons = new[] { Records, Drafts, Trash, Preferences };
        for (int i = 0; i < buttons.Length; i++)
            buttons[i].Style = (Style)FindResource(i == (OnSettings ? 3 : (int)shelf) ? "Active" : "Quiet");
        Heading.Text = OnSettings ? "设置" : shelf == Shelf.Drafts ? "草稿" :
            shelf == Shelf.Trash ? "最近删除" : Search.Text.Length > 0 ? "搜索结果" : "我的记录";
        Title = "Blink · " + Heading.Text + (notes.Owner != null ? " · 账号空间" : " · 仅本机");
        When.Content = Day.SelectedDate?.ToString("MM-dd") ?? "日期";
        Clear.Visibility = VisibleIf(Search.Text.Length > 0 || Day.SelectedDate != null);
    }

    Summary Describe(TrialItem item, string[] words)
    {
        bool revision = !item.Matches(words, false) && item.Matches(words, true);
        string tag = item == notes.Current ? "速记中" : item.Draft ? "草稿" :
            revision ? "命中修改稿" : item.Edit != null ? "有修改稿" : item.CloudLabel;
        if (item.Cloud && item.Saved?.IsTodo == true) tag += item.Saved.DoneAt != null ? " · 已完成" : " · 待办";
        string body = revision ? item.Edit!.Body : item.Body;
        string quote = revision ? item.Edit!.Quote : item.Quote;
        return new(item, $"{item.Date:yyyy-MM-dd  HH:mm}     {tag}",
            Workbench.Preview(body, words, 130), Workbench.Preview(quote, words, 72), revision, item.Book.Data.CloudRevision);
    }

    void UpdatePreview()
    {
        if (active == null) return;
        active.Update(Describe(active.Item, TrialNotes.Words(Search.Text)));
    }

    void Refresh(bool autoDraft = false, bool passive = false)
    {
        if (!passive) queued = false;
        UpdateQuick();
        var words = TrialNotes.Words(Search.Text);
        var sets = Enum.GetValues<Shelf>().Select(s => notes.Find(s, words, Day.SelectedDate)).ToArray();
        if (autoDraft && shelf != Shelf.Trash)
        {
            if (sets[0].Length == 0 && sets[1].Length > 0) shelf = Shelf.Drafts;
            else if (sets[1].Length == 0 && sets[0].Length > 0) shelf = Shelf.Saved;
        }
        RecordsCount.Text = sets[0].Length.ToString();
        DraftsCount.Text = sets[1].Length.ToString();
        TrashCount.Text = sets[2].Length.ToString();
        UpdateLabels();
        var matches = sets[(int)shelf];
        if (passive && shelf == Shelf.Saved && Results.Items.Count > 0)
        {
            // Keep scroll position, text selection and live edits intact while capturing elsewhere.
            int count = Workbench.NewMatches(matches, Results.Items.Cast<Hit>().Select(h => h.Item));
            bool cloudChanged = Results.Items.Cast<Hit>().Any(h => h.Item.Cloud &&
                (!matches.Contains(h.Item) || Describe(h.Item, words) != h.Data));
            if (count > 0 || cloudChanged)
            {
                Pending.Content = count > 0 ? $"{count} 条新匹配，点此查看" : "账号记录已更新，点此查看";
                Pending.Visibility = Visibility.Visible;
            }
            return;
        }
        var data = matches.Select(item => Describe(item, words)).ToArray();
        if (passive && Results.Items.Cast<Hit>().Select(h => h.Data).SequenceEqual(data)) return;
        Pending.Visibility = Visibility.Collapsed;
        var template = (DataTemplate)FindResource("Row");
        var hits = data.Select(summary => new Hit(summary, template)).ToArray();
        var hit = hits.FirstOrDefault(x => x.Item == selected) ?? hits.FirstOrDefault();
        refreshing = true;
        Results.ItemsSource = hits;
        Results.SelectedItem = hit;
        refreshing = false;
        Preview(hit);
        if (hit != null) Results.ScrollIntoView(hit);
    }

    void Preview(Hit? hit)
    {
        if (active != null) active.Preview.Visibility = Visibility.Visible;
        if (Details.Parent is Panel previous) previous.Children.Remove(Details);
        active = hit;
        if (hit != null)
        {
            hit.Preview.Visibility = Visibility.Collapsed;
            hit.Host.Children.Add(Details);
        }
        else Parking.Children.Add(Details);
        editing = false;
        selected = hit?.Item;
        showRevision = hit?.Data.Revision == true;
        clipOpen = selected != null && (string.IsNullOrWhiteSpace(showRevision ? selected.Edit!.Body : selected.Body)
            || TrialNotes.Words(Search.Text).Any(word => (showRevision ? selected.Edit!.Quote : selected.Quote)
                .Contains(word, StringComparison.OrdinalIgnoreCase)));
        Render();
    }

    void DisplayQuote()
    {
        bool present = Quote.Text.Length > 0;
        QuoteBar.Visibility = VisibleIf(editing || present);
        Quote.Visibility = VisibleIf(editing || (present && clipOpen));
        CopyQuote.Visibility = VisibleIf(present);
        Expand.IsEnabled = !editing;
        string sample = Workbench.Preview(Quote.Text, TrialNotes.Words(Search.Text), 12);
        Expand.Content = editing ? "摘录" : clipOpen ? "收起摘录" : "展开摘录   " + sample;
    }

    void FinishChange(string message)
    {
        editing = showRevision = false;
        UpdatePreview();
        Render();
        bool matches = selected!.Matches(TrialNotes.Words(Search.Text), false) ||
            selected.Matches(TrialNotes.Words(Search.Text), true);
        Feedback(matches ? message : message + " 已不匹配，下次筛选时移出。");

    }

    void Render()
    {
        var item = selected;
        Stamp.Text = item == null ? "" : $"{item.Date:yyyy-MM-dd  HH:mm}  ·  {(item == notes.Current ? "速记中" : item.Draft ? "草稿" : item.Cloud ? item.CloudLabel : "仅本机")}";
        Details.Visibility = VisibleIf(item != null);
        Empty.Visibility = VisibleIf(item == null);
        Feedback("");
        if (item == null)
        {
            Empty.Text = Search.Text.Length > 0 || Day.SelectedDate != null ? "没有匹配项，试试清除筛选。" :
                shelf == Shelf.Trash ? "最近删除为空" : shelf == Shelf.Drafts ? "收起未写完的速记后，可以在这里续写。" : "保存第一条速记后，就能在这里找到它。";
            return;
        }
        bool trash = item.Shelf == Shelf.Trash;
        var edit = editing || showRevision ? item.Edit : null;
        loading = true;
        Body.IsReadOnly = Quote.IsReadOnly = !editing;
        Body.IsUndoEnabled = Quote.IsUndoEnabled = false;
        Body.Text = edit?.Body ?? item.Body;
        Quote.Text = edit?.Quote ?? item.Quote;
        Body.IsUndoEnabled = Quote.IsUndoEnabled = true;
        loading = false;
        void Reveal(TextBox box)
        {
            box.ScrollToHome();
            if (editing) return;
            int start = Workbench.FirstHit(box.Text, TrialNotes.Words(Search.Text));
            if (start < 0) return;
            string original = box.Text;
            Dispatcher.InvokeAsync(() =>
            {
                if (editing || !box.IsVisible || box.Text != original || box.SelectionLength > 0) return;
                int line = box.GetLineIndexFromCharacterIndex(start);
                if (line >= 0) box.ScrollToLine(line);
            }, DispatcherPriority.Loaded);
        }
        Reveal(Body);
        Reveal(Quote);
        DisplayQuote();
        OriginalPanel.Visibility = Visibility.Collapsed;
        Compare.Visibility = VisibleIf(editing);
        Compare.Content = "查看原文";
        Original.Text = editing ? item.Body + (item.Quote.Length > 0 ? "\r\n摘录 · " + item.Quote : "") : "";
        Options.Visibility = Visibility.Collapsed;
        Versions.Visibility = VisibleIf(item.Edit != null || editing);
        Version.Text = editing ? "编辑中" : showRevision ? "修改稿 · 未保存" : item.Edit != null ? "有修改稿" : "";
        Versions.Content = editing ? "收起" : showRevision ? "查看原文" : "看修改稿";
        Primary.Content = item.Cloud ? "继续为新记录" : trash ? "恢复" : item.Draft ? item == notes.Current ? "回到速记" : "续写" :
            editing ? "保存修改" : item.Edit == null ? "编辑" : "续改";
        Delete.Content = trash ? "彻底删除" : "删除";
        Delete.Visibility = VisibleIf(!item.Cloud && !editing && item != notes.Current);
        Discard.Visibility = VisibleIf(!trash && (editing || item.Edit != null));
        More.Visibility = VisibleIf(Delete.Visibility == Visibility.Visible || Discard.Visibility == Visibility.Visible);
        Body.Visibility = VisibleIf(editing || Body.Text.Length > 0);
        CopyBody.Visibility = VisibleIf(editing || Body.Text.Length > 0);
        CopyBody.Content = showRevision || editing ? "复制修改稿" : "复制正文";
        CopyBody.IsEnabled = editing || Body.Text.Length != 0;
        if (item.Cloud) Feedback("账号正文只读；可继续为新记录，或在网页/手机编辑。摘录仅本机。");
        if (editing)
        {
            Feedback("Ctrl + S 保存修改");
            Body.Focus();
            Body.CaretIndex = Math.Clamp(edit?.Caret ?? Body.Text.Length, 0, Body.Text.Length);
        }
    }

    void Act()
    {
        var item = selected;
        if (item == null || composing) return;
        if (item.Cloud) { capture(item); return; }
        if (shelf == Shelf.Trash)
        {
            if (!Attempt(() => notes.ToggleTrash(item))) return;
            Refresh();
            Feedback(item.Draft ? "已恢复至草稿。" : "已恢复至记录。");
        }
        else if (item.Draft) capture(item);
        else if (!editing) { editing = true; Render(); }
        else
        {
            if (!Flush() || !Attempt(item.Book.ApplyRevision)) return;
            FinishChange("已保存修改。");
            Version.Text = "已保存修改";
        }
    }

    bool Confirm(string text) => MessageBox.Show(this, text, "我的记录", MessageBoxButton.YesNo,
        MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    bool Attempt(Action action)
    {
        try { action(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Feedback(e is InvalidOperationException ? e.Message : "写入失败，内容仍在。请检查磁盘后重试。", true);
            return false;
        }
    }

    void Copy(string text, string label)
    {
        if (text.Length == 0) { Feedback("没有可复制的文字。"); return; }
        try { Clipboard.SetText(text); Feedback("已复制" + label); }
        catch (System.Runtime.InteropServices.ExternalException) { Feedback("剪贴板忙，请重试。", true); }
    }

    void Feedback(string text, bool error = false)
    {
        Status.Text = text;
        Status.SetResourceReference(TextBlock.ForegroundProperty, error ? "Danger" : "Muted");
    }
}
