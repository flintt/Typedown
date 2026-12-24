using System;
using System.Threading.Tasks;
using Typedown.Core.Controls;
using Typedown.Core.Utilities;

namespace System.Runtime.CompilerServices
{
    public static class IsExternalInit { }
}

namespace Typedown
{
    public class Program
    {
        [STAThread]
        public static void Main()
        {
#if AUTOMATION_TEST_HOST
            // The test host: its data root comes from the command line (or a fixed manual one), before anything else.
            var args = Environment.GetCommandLineArgs();
            var at = Array.IndexOf(args, Core.Config.AutomationTestRootArgument);
            Core.Config.UseAutomationTestHost(at >= 0 && at + 1 < args.Length ? args[at + 1]
                : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Typedown-AutomationTests", "manual"));
#endif
            // The start's stages go to debug.log from here (todo #16); this one is the .NET runtime's own start.
            StartupTiming.Reached("main");
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            // A crash that kills the process without reaching the handlers above (an exception escaping into the
            // native XAML dispatcher, a stack overflow) leaves no report at all. First-chance logging records
            // every exception as it is thrown, so the last lines of debug.log still say what happened.
            AppDomain.CurrentDomain.FirstChanceException += OnFirstChanceException;
            // Started as administrator only to open files, by a program that runs as administrator (a search tool, a reader's PC
            // 2026-12-21): Explorer is asked to open them, starting the app unelevated - an elevated window gets no drag and
            // drop - and this process ends before it holds the single-instance mutex or shows anything. Before the WinRT
            // wrappers: the shell's objects are plain COM.
            if (Utilities.ElevatedLaunch.HandOverIfElevated()) return;
            // WinUI 3 with its own Main (DISABLE_XAML_GENERATED_MAIN): the WinRT object wrappers are set up first.
            WinRT.ComWrappersSupport.InitializeComWrappers();
            App.Launch();
        }

        private static int firstChanceCount;

        private static void OnFirstChanceException(object sender, System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs e)
        {
            // A connection's read aborted by this app (995: an idle kept-alive connection dropped after 15 s, or a request
            // given up as a dialog closed): expected, a burst of identical stack traces each time, and taken for a failure
            // in reports (2026-12-04 hp, a test PC's check of 1.4.5.9: 20 at a time). One plain line now and then instead.
            if (IsAbortedRead(e.Exception))
            {
                var now = Environment.TickCount64;
                if (now - lastAbortedRead > 10000) Log.Debug("network: a connection's read ended by the app (an idle connection closed, or a request given up)");
                lastAbortedRead = now;
                return;
            }
            // handled exceptions are normal in places (settings file in use, clipboard formats); keep the flood bounded
            if (System.Threading.Interlocked.Increment(ref firstChanceCount) > 200) return;
            Log.Debug($"exception: {e.Exception.GetType().Name} (0x{e.Exception.HResult:X8}): {LogText.Error(e.Exception.Message)}\n{e.Exception.StackTrace}");
        }

        private static long lastAbortedRead = -100000;

        private static bool IsAbortedRead(Exception ex) =>
            ex is System.IO.IOException { InnerException: System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.OperationAborted } }
            || ex is System.Net.Sockets.SocketException { SocketErrorCode: System.Net.Sockets.SocketError.OperationAborted };

        private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Log.WriteLocal(e.IsTerminating ? "UnhandledException" : "UnhandledException-NonFatal", e.ExceptionObject?.ToString());
            if (e.IsTerminating)
            {
                try { Log.Report("UnhandledException", e.ExceptionObject.ToString()).Wait(3000); } catch { }
            }
        }
    }
}
