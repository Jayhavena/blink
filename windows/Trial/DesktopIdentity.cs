using System.Runtime.InteropServices;
using System.Threading;

/// <summary>The stable Windows shell identity shared with the installed shortcuts.</summary>
internal static class DesktopIdentity
{
    internal const string AppUserModelId = "Jayhavena.Blink.Workbench";
    internal const string RunningMutex = @"Local\Blink.Workbench.Running";
    internal const string WakeEvent = @"Local\Blink.QuickTrial.Wake";

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

    // Set the AppUserModelID before creating WPF windows. An unavailable shell
    // identity must not prevent the user from accessing local records.
    internal static void Register() =>
        _ = SetCurrentProcessExplicitAppUserModelID(AppUserModelId);

    // This is an existence marker, not a second single-instance lock: the
    // existing WakeEvent is still the authority for capture and activation.
    internal static Mutex MarkRunning() => new(false, RunningMutex);
}
