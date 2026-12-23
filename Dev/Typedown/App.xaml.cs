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
            bool first;
            try { first = mutex.WaitOne(TimeSpan.Zero, true); }
            // The instance that held it ended without letting go (it crashed): it is this one's now.
            catch (AbandonedMutexException) { first = true; }
            if (first)
            {
                ListenPipe();
                LaunchNewApplication();
            }
            else
            {
                OpenNewWindow();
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
            // Launches handed over before now (the pipe listens from the start) open their windows from here.
            windowsQueue.TrySetResult(window.DispatcherQueue);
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

        /// <summary>The windows' thread's queue, once the first window is open: what other launches handed over waits for it.</summary>
        private static readonly TaskCompletionSource<DispatcherQueue> windowsQueue = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>The first line of the answer to a launch handed over: its command line taken, its window to come.</summary>
        private const string Taken = "taken";

        /// <summary>
        /// The pipe other launches hand their command line over, listened on from the moment this process holds the
        /// mutex, on the thread pool: it used to be made only once the first window was up and to be served on the windows'
        /// thread, one launch at a time, so a launch while this one was starting or busy (a file opened from Explorer twice,
        /// several files at once) waited out its 3 s or 10 s and started a whole second instance of its own (the audit of
        /// 2026-12-23, P6). Each launch is answered at once that its command line is taken; its window is opened on the
        /// windows' thread when that thread gets to it, and its handle sent after.
        /// </summary>
        private static void ListenPipe()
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
            _ = Task.Run(async () =>
            {
                var refused = false;
                while (true)
                {
                    try
                    {
                        var server = await listener.AcceptAsync(CancellationToken.None).ConfigureAwait(false);
                        refused = false;
                        _ = ServeLaunch(server);
                    }
                    catch (Exception ex)
                    {
                        // Taken by another process (it is not answered as if it were us): said once, tried again each second.
                        if (!refused) Log.Debug($"single instance: the pipe could not be made ({ex.GetType().Name}: {ex.Message})");
                        refused = true;
                        await Task.Delay(1000).ConfigureAwait(false);
                    }
                }
            });
        }

        private static async Task ServeLaunch(Stream server)
        {
            try
            {
                using (server)
                {
                    using var reader = new StreamReader(server);
                    using var writer = new StreamWriter(server);
                    var line = await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false);
                    if (line == null) return;
                    var args = line.Split("\0");
                    Log.Debug($"another launch handed its arguments to this process: {string.Join(" ", args.Skip(1))}");
                    await writer.WriteLineAsync(Taken).ConfigureAwait(false);
                    await writer.FlushAsync().ConfigureAwait(false);
                    var dispatcher = await windowsQueue.Task.ConfigureAwait(false);
                    IntPtr handle;
                    try
                    {
                        handle = await dispatcher.RunIdleAsync(() => Utilities.Common.OpenNewWindow(args)).ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        // A process that cannot open a window any more (its files replaced under it by an installer, say)
                        // must not keep the mutex: the launch that asked starts afresh, and this one goes.
                        Log.Debug($"could not open a window for another launch, exiting: {ex}");
                        try { await writer.WriteLineAsync("0"); await writer.FlushAsync(); } catch { }
                        Environment.Exit(1);
                        return;
                    }
                    await writer.WriteLineAsync(handle.ToString()).ConfigureAwait(false);
                    await writer.FlushAsync().ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                // The launch gone before its window's handle was sent (it waits a minute): its window opened all the same.
                Log.Debug($"single instance: a launch handed over was not answered to the end ({ex.GetType().Name})");
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", ExactSpelling = true)]
        private static extern bool AllowSetForegroundWindow(int processId);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
        private static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out int processId);

        /// <summary>
        /// Another process holds the mutex: the command line handed to it. While it holds it, a pipe that is not there yet
        /// or a hand-over cut short is tried again (for up to half a minute): a second full instance is started only when
        /// the pipe never answers (taken by something else), so a file opened while the running one starts or is busy is
        /// not opened in a second instance of its own (a pipe that is not the user's own is not sent anything, and this launch
        /// starts its own at once, as before). Once the running one said it took the command line, this launch
        /// waits for the window's handle (up to a minute, to bring it to the front) and ends; the file opens there either way.
        /// The mutex let go meanwhile (that process ended): this launch becomes the first.
        /// </summary>
        internal static void OpenNewWindow()
        {
            var sid = "";
            try { sid = Services.Automation.SecurePipeListener.CurrentUserSid(); }
            catch (Exception ex) { Log.Debug($"single instance: no user SID ({ex.Message}); starting afresh"); LaunchNewApplication(); return; }
            var line = string.Join("\0", Config.StripHostArguments(Environment.GetCommandLineArgs()));
            var until = DateTime.UtcNow + TimeSpan.FromSeconds(30);
            var attempt = 0;
            while (true)
            {
                attempt++;
                // Not done: not answered, cut short, or the running one could not open a window and is ending (its mutex
                // is waited for below).
                var result = HandOver(sid, line);
                if (result == HandOverResult.Done) return;
                // Not the user's own pipe (an elevated instance's, owned by Administrators; or something that took the name):
                // nothing is sent to it, and this launch starts its own at once, as before (the audit's L9).
                if (result == HandOverResult.NotOurs) { LaunchNewApplication(); return; }
                bool first;
                try { first = mutex.WaitOne(TimeSpan.FromMilliseconds(500), true); }
                catch (AbandonedMutexException) { first = true; }
                if (first)
                {
                    Log.Debug($"single instance: the running instance ended; this launch is the first now (attempt {attempt})");
                    ListenPipe();
                    LaunchNewApplication();
                    return;
                }
                if (DateTime.UtcNow > until) break;
            }
            Log.Debug("single instance: the running instance did not take the command line in 30 s; starting afresh");
            LaunchNewApplication();
        }

        private enum HandOverResult { Done, Failed, NoAnswer, NotOurs }

        private static HandOverResult HandOver(string sid, string line)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", InstancePipeName(sid), PipeDirection.InOut);
                client.Connect(2000);
                // Sent only to a pipe the user's own process made (owned by the user's SID, or by the token's default
                // owner - Administrators when both ends are elevated), as typedownctl checks the automation pipe.
                var owner = Typedown.Automation.WindowsUser.ObjectOwnerSid(client.SafePipeHandle);
                if (!string.Equals(owner, sid, StringComparison.OrdinalIgnoreCase) && !string.Equals(owner, Typedown.Automation.WindowsUser.CurrentOwnerSid(), StringComparison.OrdinalIgnoreCase))
                    throw new UnauthorizedAccessException("the instance pipe is not the user's own");
                // The running one may bring its window to the front (this launch has the right to, from the click).
                if (GetNamedPipeServerProcessId(client.SafePipeHandle, out var serverPid)) AllowSetForegroundWindow(serverPid);
                using var reader = new StreamReader(client);
                using var writer = new StreamWriter(client);
                writer.WriteLine(line);
                writer.Flush();
                var first = reader.ReadLineAsync();
                if (!first.Wait(TimeSpan.FromSeconds(10)) || first.Result == null)
                {
                    Log.Debug("single instance: the running instance did not answer; trying again");
                    return HandOverResult.NoAnswer;
                }
                var reply = first.Result;
                if (reply == Taken)
                {
                    var handleLine = reader.ReadLineAsync();
                    if (!handleLine.Wait(TimeSpan.FromSeconds(60)))
                    {
                        Log.Debug("single instance: the running instance took the command line and has not opened its window in a minute; leaving it to");
                        return HandOverResult.Done;
                    }
                    if (handleLine.Result == null)
                    {
                        // Cut short: that process ended before it opened the window. Handed over again (or this launch is the first).
                        Log.Debug("single instance: the running instance went before it opened the window; trying again");
                        return HandOverResult.NoAnswer;
                    }
                    reply = handleLine.Result;
                }
                // An older version answers with the handle alone.
                if (long.TryParse(reply, out var handle) && handle != 0)
                {
                    PInvoke.SetForegroundWindow((nint)handle);
                    return HandOverResult.Done;
                }
                Log.Debug("single instance: the running instance could not open a window");
                return HandOverResult.Failed;
            }
            catch (UnauthorizedAccessException ex)
            {
                Log.Debug($"single instance: {ex.Message}; starting afresh");
                return HandOverResult.NotOurs;
            }
            catch (Exception ex)
            {
                Log.Debug($"single instance: could not hand over to the running instance ({ex.GetType().Name}); trying again");
                return HandOverResult.NoAnswer;
            }
        }
    }
}
