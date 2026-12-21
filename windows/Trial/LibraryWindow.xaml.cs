using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public partial class LibraryWindow : Window
{
    readonly TrialNotes notes;
    readonly Action<TrialItem?> capture;
    readonly Func<bool> quickVisible;
    readonly DispatcherTimer checkpoint = new() { Interval = TimeSpan.FromMilliseconds(500) };
    sealed record Hit(TrialItem Item, string Meta, string Preview, bool Revision);
    Shelf shelf;
    TrialItem? selected;
    bool refreshing, editing, showRevision, composing, loading, queued;
    static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    internal LibraryWindow(TrialNotes notes, Action<TrialItem?> capture, Func<bool> quickVisible)
    {
        this.notes = notes;
        this.capture = capture;
        this.quickVisible = quickVisible;
        InitializeComponent();
        Loaded += (_, _) => Search.Focus();
        Activated += (_, _) => UpdateQuick();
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
        Versions.Click += (_, _) =>
        {
            if (!Flush() || selected == null) return;
            showRevision = !editing && !showRevision && selected.Edit != null;
            editing = false;
            Render();
        };
        Primary.Click += (_, _) => Act();
        Discard.Click += (_, _) =>
        {
            if (selected == null || !Confirm("放弃这条记录的未保存修改？已存内容不变。")) return;
            if (!Attempt(() => selected.Book.StageRevision(null))) return;
            editing = false;
            Refresh();
            Feedback("已恢复已存内容。");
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

    void Edited(object sender, TextChangedEventArgs e)
    {
        if (!editing || loading) return;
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
        Feedback(selected.Edit != null ? "修改已暂存，保存后才替换原文。" : "已与保存内容一致。");
        return true;
    }

    void OnKeys(object sender, KeyEventArgs e)
    {
        if (composing || e.Key == Key.ImeProcessed) return;
        if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) { Search.Focus(); Search.SelectAll(); }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.S && editing) { if (!e.IsRepeat) Act(); }
        else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.C &&
                 Keyboard.FocusedElement is TextBox box && box.SelectionLength == 0) { }
        else if (Search.IsKeyboardFocused && e.Key is Key.Up or Key.Down && Results.Items.Count > 0)
        {
            Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, Results.Items.Count - 1);
            Results.ScrollIntoView(Results.SelectedItem);
        }
        else if ((Search.IsKeyboardFocused || Results.IsKeyboardFocusWithin) && e.Key == Key.Enter && selected != null)
            (Body.Text.Length > 0 ? Body : Quote).Focus();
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

    internal void UpdateQuick() => Quick.Content = quickVisible() ? "回到速记" : "新建速记";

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
        var buttons = new[] { Records, Drafts, Trash };
        string[] names = ["记录", "草稿", "最近删除"];
        for (int i = 0; i < buttons.Length; i++)
        {
            buttons[i].Content = $"{names[i]} {sets[i].Length}";
            buttons[i].Style = (Style)FindResource(i == (int)shelf ? (object)"Primary" : typeof(Button));
        }
        var hits = sets[(int)shelf].Select(item =>
        {
            bool original = item.Matches(words, false), changed = item.Matches(words, true);
            string tag = item == notes.Current ? "速记中" : item.Draft ? "草稿" :
                !original ? "命中修改稿" : item.Edit == null ? "记录" :
                changed && words.Length > 0 ? "两版命中" : words.Length > 0 ? "命中已存" : "有修改稿";
            return new Hit(item, $"{item.Date:yyyy-MM-dd  HH:mm}    {tag}", item.Snippet(words, !original), !original);
        }).ToArray();
        // Don't disturb the list's scroll position when the other shelf changes.
        if (passive && Results.Items.OfType<Hit>().SequenceEqual(hits)) return;
        // A background save must never replace an editor or take focus.
        if (passive && editing && !hits.Any(x => x.Item == selected)) return;
        var hit = hits.FirstOrDefault(x => x.Item == selected) ?? hits.FirstOrDefault();
        refreshing = true;
        Results.ItemsSource = hits;
        Results.SelectedItem = hit;
        if (hit != null) Results.ScrollIntoView(hit);
        refreshing = false;
        if (passive && hit != null && selected == hit.Item && !selected.Draft) return;
        Preview(hit);
    }

    void Preview(Hit? hit)
    {
        editing = false;
        selected = hit?.Item;
        showRevision = hit?.Revision == true;
        Render();
    }

    void Render()
    {
        var item = selected;
        Stamp.Text = item == null ? "" : $"{item.Date:yyyy-MM-dd  HH:mm}  ·  {(item.Draft ? "草稿" : "记录")}";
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
        Body.ScrollToHome();
        Quote.ScrollToHome();
        bool withQuote = editing || Quote.Text.Length > 0;
        QuoteBar.Visibility = Quote.Visibility = VisibleIf(withQuote);
        QuoteHeight.Height = withQuote ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        VersionBar.Visibility = VisibleIf(item.Edit != null || editing);
        Version.Text = editing ? "编辑中" : showRevision ? "修改稿 · 未保存" : "已存内容 · 另有修改稿";
        Versions.Content = editing || showRevision ? "看已存内容" : "看修改稿";
        Primary.Content = trash ? "恢复" : item.Draft ? item == notes.Current ? "回到速记" : "续写" :
            editing ? "保存修改   Ctrl + S" : item.Edit == null ? "编辑" : "继续编辑";
        Delete.Content = trash ? "彻底删除" : "删除";
        Delete.Visibility = VisibleIf(!editing && item != notes.Current);
        Discard.Visibility = VisibleIf(!trash && (editing || item.Edit != null));
        CopyBody.IsEnabled = editing || Body.Text.Length != 0;
        if (editing)
        {
            Body.Focus();
            Body.CaretIndex = Math.Clamp(edit?.Caret ?? Body.Text.Length, 0, Body.Text.Length);
        }
    }

    void Act()
    {
        var item = selected;
        if (item == null || composing) return;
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
            editing = false;
            Refresh();
            Feedback("修改已保存。");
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
        Status.Foreground = error ? Brushes.Firebrick : Brushes.DarkSlateGray;
    }
}
