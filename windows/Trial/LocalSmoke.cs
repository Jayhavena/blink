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
            window.motion.Checked = false;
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
            if (window.settings is not { IsVisible: true } || window.keys.ActiveId != 0) return 2;
            window.settings.Close();
            window.editor.Text = "订单";
            window.ChangeQuote("请求超时");
            Click(window.pane.Library);
            var list = window.library!;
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
            Click(list.Delete);
            Click(list.Trash);
            Click(list.Primary);
            Click(list.Records);
            if (list.Body.Text != "订单更新" || list.Results.Items.Count != 1) return 8;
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
