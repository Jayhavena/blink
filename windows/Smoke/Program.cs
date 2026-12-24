using System;

class Smoke
{
    [STAThread]
    static int Main()
    {
        int result = Capture.SmokeTest();
        Console.WriteLine(result == 0 ? "PASS WPF startup, hotkey collision, tray, recovery, search" : "FAIL WPF smoke test");
        return result;
    }
}
