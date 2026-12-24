using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// Optional packaged Windows UI check. No profile, clipboard or global hotkey.
sealed partial class TrialCapture
{
    static int CheckLocal()
    {
        var dir = Directory.CreateTempSubdirectory("Blink-check-");
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            var window = new TrialCapture(dir.FullName);
            if (!window.SaveSettings(new(Animation: false))) return 17;
            void Pump() => app.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            void Click(Button button)
            {
                if (!button.IsVisible || !button.IsEnabled) throw new Exception(button.Name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Pump();
            }
            window.Open();
            Pump();
            Click(window.pane.Hotkey);
            var list = window.library!;
            if (!list.OnSettings || !list.Settings.IsVisible || window.keys.ActiveId != 0) return 2;
            Click(list.Settings.Dark);
            if (DesktopSettings.Read(dir.FullName).Theme != Appearance.Dark) return 10;
            Click(list.Settings.Light);
            Click(list.Back);
            list.Width = 368;
            Pump();
            if (list.RailPanel.IsVisible || !list.MenuToggle.IsVisible) return 11;
            Click(list.MenuToggle);
            Click(list.Records);
            if (list.RailPanel.IsVisible) return 12;
            list.Width = 904;
            Pump();
            Click(list.Quick);
            window.editor.Text = "订单";
            window.ChangeQuote("请求超时");
            Click(window.pane.Library);
            if (window.library != list) return 13;
            Click(list.Drafts);
            if (list.Results.Items.Count != 1 || list.Quote.Text != "请求超时") return 3;
            Click(list.Quick);
            Click(window.pane.Dismiss);
            if (window.IsVisible) return 4;
            Click(list.Primary);
            if (window.editor.Text != "订单" || window.quote != "请求超时") return 5;
            window.fail.Checked = true;
            Click(window.pane.Submit);
            if (!window.IsVisible || window.editor.Text != "订单" || !window.pane.Notice.IsVisible) return 6;
            Click(window.pane.Submit);
            Click(list.Records);
            list.Search.Text = "订单 超时";
            Pump();
            if (list.Results.Items.Count != 1 || list.Quote.Text != "请求超时" || list.Body.Text != "订单") return 7;
            Click(list.Primary);
            list.Body.Text = "订单更新";
            Click(list.Primary);
            Click(list.More);
            Click(list.Delete);
            Click(list.Trash);
            Click(list.Primary);
            Click(list.Records);
            if (list.Body.Text != "订单更新" || list.Results.Items.Count != 1) return 8;
            Click(list.Primary);
            list.Body.Text = "订单新修改";
            Click(list.Compare);
            if (!list.OriginalPanel.IsVisible || !list.Original.Text.Contains("订单更新")) return 18;
            Click(list.Compare);
            Click(list.Preferences);
            Click(list.Settings.Dark);
            Click(list.Back);
            if (list.Body.Text != "订单新修改" || list.Body.IsReadOnly) return 14;
            Click(list.Quick);
            window.editor.Text = "订单超时第二条";
            Click(window.pane.Submit);
            if (!list.Pending.IsVisible || list.Results.Items.Count != 1 || list.Body.Text != "订单新修改") return 15;
            Click(list.Pending);
            if (list.Results.Items.Count != 2) return 16;
            list.Close();
            var restored = new TrialNotes(dir.FullName);
            return restored.Find(Shelf.Saved, ["订单更新", "超时"]).Length == 1 && !restored.CanResume ? 0 : 9;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            app.Shutdown();
            dir.Delete(true);
        }
    }
}
