using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;

partial class Capture
{
    // Use the packaged executable, the real controls, and a disposable profile.
    internal static int SmokeTest()
    {
        var directory = Directory.CreateTempSubdirectory();
        Environment.SetEnvironmentVariable("BLINK_LOCAL_PUBLISHABLE_KEY", null);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        bool reserved = RegisterHotKey(IntPtr.Zero, 2, 0x4003, 0x42);
        try
        {
            Exercise(directory.FullName);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return 1;
        }
        finally
        {
            if (reserved) UnregisterHotKey(IntPtr.Zero, 2);
            app.Shutdown();
            directory.Delete(true);
        }
    }

    static void Exercise(string folder)
    {
        var window = new Capture(folder);
        void Pump() => window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        void Click(string title)
        {
            var buttons = LogicalTreeHelper.GetChildren((DockPanel)window.Content).OfType<WrapPanel>()
                .SelectMany(row => row.Children.OfType<Button>());
            var button = buttons.Single(b => b.Content.ToString()!.StartsWith(title, StringComparison.Ordinal));
            var peer = new ButtonAutomationPeer(button);
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
            Pump();
        }
        window.Open();
        Pump();
        if (window.registered || !window.tray.Visible || !window.IsVisible || !window.editor.IsLoaded)
            throw new Exception("startup or hotkey fallback");
        window.editor.Text = "输入中文";
        Click("收起");
        if (window.IsVisible || new Notebook(Path.Combine(folder, "local.json")).Data.Draft != "输入中文")
            throw new Exception("collapse");
        window.tray.ContextMenuStrip!.Items[0].PerformClick();
        Pump();
        if (!window.IsVisible) throw new Exception("tray reopen");
        string blocked = Path.Combine(folder, "local.json.new");
        Directory.CreateDirectory(blocked);
        Click("保存");
        if (window.editor.Text != "输入中文" || window.book.Data.Notes.Length != 0)
            throw new Exception("failed commit lost editor");
        Directory.Delete(blocked);
        Click("保存");
        Click("保存");
        if (window.editor.Text != "" || window.book.Data.Notes.Single().Content != "输入中文")
            throw new Exception("save");
        window.search.Text = "missing";
        if (window.recent.Items.Count != 0) throw new Exception("filter");
        window.search.Text = "中文";
        if (window.recent.SelectedIndex != 0) throw new Exception("select");
        var focused = System.Windows.Input.Keyboard.FocusedElement;
        Click("置顶参考");
        if (window.card is not { IsVisible: true, IsActive: false, Topmost: true } ||
            window.pinned?.Content != "输入中文" || focused != System.Windows.Input.Keyboard.FocusedElement)
            throw new Exception("reference stole focus");
        window.Collapse();
        Pump();
        if (!window.card.IsVisible) throw new Exception("reference collapsed");
        window.Open();
        window.SignOut();
        if (window.card != null) throw new Exception("reference survived signout");
        window.quitting = true;
        window.Close();
    }
}
