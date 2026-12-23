using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Core;
using Typedown.Core.Utilities;
using Typedown.Windows;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Typedown
{
    public partial class App : Application
    {
        // Named after the instance (Config.InstanceName) - the application's own name, or the test host's, which is tied
        // to its data root.
        private static readonly Mutex mutex = new(true, Config.InstanceName + ".Mutex");

        private App()
        {
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                // Before the XAML exception hook exists: written down here, or a start that fails leaves no trace.
                Log.WriteLocal("AppConstruct", ex.ToString());
                throw;
            }
        }

        public static void Launch()
        {
            try
            {
                if (mutex.WaitOne(TimeSpan.Zero, true))
                {
                    LaunchNewApplication();
                }
                else
                {
                    OpenNewWindow();
                }
            }
            catch (AbandonedMutexException)
            {
                mutex.ReleaseMutex();
                Launch();
            }
        }

        [System.Runtime.InteropServices.DllImport("shell32.dll", ExactSpelling = true)]
        private static extern bool IsUserAnAdmin();

        private static bool IsElevated()
        {
            try { return IsUserAnAdmin(); } catch { return false; }
        }

        public static void LaunchNewApplication()
        {
            Start(callback =>
            {
                // Awaits come back to the window thread, as they did on XAML Islands' CoreDispatcher.
                SynchronizationContext.SetSynchronizationContext(new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
                _ = new App();
            });
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs launchArgs)
        {
            StartupTiming.Reached("launched");
            Log.Debug($"startup: version={Core.Controls.AboutApp.GetAppVersion()} windowsBuild={Config.WindowsBuild} osVersion={Environment.OSVersion.VersionString} mica={Config.IsMicaSupported} packaged={Config.IsPackaged} elevated={IsElevated()} exe={AppDomain.CurrentDomain.BaseDirectory}");
            try
            {
                // Logged and handled: an exception out of a click handler or an async void method ended the process,
                // with whatever was not saved yet. Out of memory is left to end it.
                Current.UnhandledException += (_, e) =>
                {
                    Log.WriteLocal("XamlUnhandledException", $"{e.Message}\n{e.Exception}");
                    if (e.Exception is not OutOfMemoryException) e.Handled = true;
                };
            }
            catch (Exception ex)
            {
                Log.WriteLocal("XamlUnhandledExceptionHook", ex.ToString());
            }
            // The test host only: a window closed as the interface language changed ended the process now and then
            // (0xc000027b: a callback on the window's queue threw 0x800710dd, and the queue ends the process for it, before
            // the debug log is written out). Each such throw is written down at once, with where it came from.
            if (Config.IsAutomationTestHost)
            {
                var noted = 0;
                AppDomain.CurrentDomain.FirstChanceException += (_, e) =>
                {
                    if (e.Exception.HResult == unchecked((int)0x800710DD) && System.Threading.Interlocked.Increment(ref noted) <= 20)
                        Log.WriteLocal("InvalidOperation800710DD", $"{e.Exception.GetType().FullName}: {e.Exception.Message}\nthread {Environment.CurrentManagedThreadId}\n{e.Exception.StackTrace}\nthrown from:\n{Environment.StackTrace}");
                };
            }
            var dispatcher = DispatcherQueue.GetForCurrentThread();
            if (!await EnvCheck.EnsureWebView2Installed())
            {
                Exit();
                return;
            }
            // The main window is made on the window thread: after the install window the await is to come back here,
            // and is put back explicitly if it did not.
            if (dispatcher != null && !dispatcher.HasThreadAccess)
            {
                Log.Debug("startup: the runtime check ended off the window thread; going back to it");
                dispatcher.TryEnqueueSafe(OpenFirstWindow);
                return;
            }
            OpenFirstWindow();
        }

        private void OpenFirstWindow()
        {
            StartupTiming.Reached("runtime checked");
            var window = new MainWindow();
            StartupTiming.Reached("window made");
            window.Start();
            StartupTiming.Reached("window shown");
            // Running as administrator (not handed to Explorer in Program.Main): said at once, with what to do - dragging
            // files and items does not work in an elevated window.
            Utilities.ElevatedLaunch.ShowNoticeAtStart(window.AppViewModel);
            // The runtime installed just now: the install window waited for the main window.
            WebViewInstallWindow.CloseKept();
            ListenPipe(window.DispatcherQueue);
            // Print and PDF pages, upload scripts a crash left behind (older than a day).
            Core.Utilities.Common.SweepTempFiles();
            // Local automation: nothing listens until the setting is turned on (docs/automation-api-spec.md, 5.1).
            Services.Automation.AutomationService.Initialize();
            // New from Clipboard from other programs: registered only when Settings > General has it on.
            Services.GlobalShortcut.Initialize(window.DispatcherQueue);
            // The scratchpad's window, the app's own (View > Scratchpad, Put in Scratchpad; Settings > General has it on).
            Core.Services.Scratchpad.Toggle = ScratchpadWindow.Toggle;
            Core.Services.Scratchpad.Show = ScratchpadWindow.ShowIt;
            // The daily look for a newer release, where Settings > About has it on and the edition has a feed.
            _ = Core.Services.UpdateCheck.CheckAutomaticallyAsync(window.AppViewModel);
            // The first start after an update offers what is new in it (a card; Settings > About can turn it off).
            _ = Core.Services.WhatsNew.CheckAtStartAsync(window.AppViewModel);
            // The Markdown file icon (Settings > General): a custom icon file gone goes back to the default, a portable copy
            // moved registers itself from where it is now.
            Core.Services.FileTypeIcon.CheckAtStart(window.AppViewModel.SettingsViewModel);
        }

        /// <summary>
        /// The pipe a second launch hands its command line over: named after the instance, the user's SID and the session
        /// (pipe names are machine-wide; the mutex is per session), made with an ACL for the current user only and as the
        /// name's first instance (Services.Automation.SecurePipeListener). It had the default ACL and one name for the
        /// machine: a second user's instance could never make it, and any local account could take the name first and be
        /// sent the paths of the documents another user opened (the audit of 2026-12-23, L9).
        /// </summary>
        private static string InstancePipeName(string sid) =>
            $"{Config.InstanceName}.{sid}.{System.Diagnostics.Process.GetCurrentProcess().SessionId}.PiPe";

        private static async void ListenPipe(DispatcherQueue dispatcher)
        {
            Services.Automation.SecurePipeListener listener;
            try
            {
                var sid = Services.Automation.SecurePipeListener.CurrentUserSid();
                listener = new Services.Automation.SecurePipeListener(InstancePipeName(sid), sid);
            }
            catch (Exception ex)
            {
                Log.Debug($"single instance: no pipe for other launches ({ex.Message})");
                return;
            }
            var refused = false;
            while (true)
            {
                try
                {
                    using var server = await listener.AcceptAsync(CancellationToken.None);
                    refused = false;
                    using var reader = new StreamReader(server);
                    using var writer = new StreamWriter(server);
                    var args = (await reader.ReadLineAsync()).Split("\0");
                    Log.Debug($"another launch handed its arguments to this process: {string.Join(" ", args.Skip(1))}");
                    IntPtr handle;
                    try
                    {
                        handle = await dispatcher.RunIdleAsync(() => Utilities.Common.OpenNewWindow(args));
                    }
                    catch (Exception ex)
                    {
                        // A process that cannot open a window any more (its files replaced under it by an
                        // installer, say) must not keep the mutex: the launch that asked falls back to starting
                        // afresh, and this one goes.
                        Log.Debug($"could not open a window for another launch, exiting: {ex}");
                        try { await writer.WriteLineAsync("0"); await writer.FlushAsync(); } catch { }
                        Environment.Exit(1);
                        return;
                    }
                    await writer.WriteLineAsync(handle.ToString());
                    await writer.FlushAsync();
                }
                catch (Exception ex)
                {
                    // Taken by another process (it is not answered as if it were us): said once, tried again each second.
                    if (!refused) Log.Debug($"single instance: the pipe could not be made ({ex.GetType().Name}: {ex.Message})");
                    refused = true;
                    await Task.Delay(1000);
                }
            }
        }

        internal static void OpenNewWindow()
        {
            // Another process holds the mutex: ask it for a window. Bounded waits throughout — a process that
            // holds the mutex but answers nothing (headless, hung, its files replaced) used to leave this
            // launch waiting invisibly, which reads as "clicked the icon and no window came".
            try
            {
                var sid = Services.Automation.SecurePipeListener.CurrentUserSid();
                using var client = new NamedPipeClientStream(".", InstancePipeName(sid), PipeDirection.InOut);
                client.Connect(3000);
                // Sent only to a pipe the user's own process made (owned by the user's SID, or by the token's default
                // owner - Administrators when both ends are elevated), as typedownctl checks the automation pipe.
                var owner = Typedown.Automation.WindowsUser.ObjectOwnerSid(client.SafePipeHandle);
                if (!string.Equals(owner, sid, StringComparison.OrdinalIgnoreCase) && !string.Equals(owner, Typedown.Automation.WindowsUser.CurrentOwnerSid(), StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("the instance pipe is not the user's own");
                using var reader = new StreamReader(client);
                using var writer = new StreamWriter(client);
                writer.WriteLine(string.Join("\0", Config.StripHostArguments(Environment.GetCommandLineArgs())));
                writer.Flush();
                var reply = reader.ReadLineAsync();
                if (reply.Wait(TimeSpan.FromSeconds(10)) && long.TryParse(reply.Result, out var handle) && handle != 0)
                {
                    PInvoke.SetForegroundWindow((nint)handle);
                    return;
                }
                Log.Debug("the running instance did not produce a window in time; starting afresh");
            }
            catch (Exception ex)
            {
                Log.Debug($"could not hand over to the running instance ({ex.GetType().Name}); starting afresh");
            }
            LaunchNewApplication();
        }
    }
}
