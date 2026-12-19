using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Threading;

class Smoke
{
    [STAThread]
    static void Main()
    {
        var directory = Directory.CreateTempSubdirectory();
        Environment.SetEnvironmentVariable("BLINK_LOCAL_PUBLISHABLE_KEY", null);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            Capture.Exercise(directory.FullName);
            Console.WriteLine("PASS WPF buttons, collapse, reopen, draft, duplicate save, search");
        }
        finally
        {
            app.Shutdown();
            directory.Delete(true);
        }
    }
}

partial class Capture
{
    internal static void Exercise(string folder)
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
        window.editor.Text = "输入中文";
        Click("收起");
        if (window.IsVisible || new Notebook(Path.Combine(folder, "local.json")).Data.Draft != "输入中文")
            throw new Exception("collapse");
        window.Open();
        Pump();
        Click("保存");
        Click("保存");
        if (window.editor.Text != "" || window.book.Data.Notes.Single().Content != "输入中文")
            throw new Exception("save");
        window.search.Text = "missing";
        if (window.recent.Items.Count != 0) throw new Exception("filter");
        window.search.Text = "中文";
        if (window.recent.SelectedIndex != 0) throw new Exception("select");
        window.quitting = true;
        window.Close();
    }
}
