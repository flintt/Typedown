using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Typedown.Core;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;

namespace Typedown.Utilities
{
    /// <summary>
    /// A start as administrator on Windows (the decisions: Core/Utilities/ElevatedStart.cs). Before anything else, a start
    /// that only opens files, elevated where the shell is not, asks Explorer to open them (HandOverIfElevated): Explorer
    /// starts the app unelevated, and this process ends before a window shows. Any other elevated start says so in a notice
    /// once its first window shows (ShowNoticeAtStart).
    /// </summary>
    internal static class ElevatedLaunch
    {
        private static bool handedOver;

        /// <summary>The process token as read at the start (null till then).</summary>
        private static ElevatedStart.Token? token;

        /// <summary>The test host's elevated start (test.elevated.notice), in place of the token.</summary>
        internal static ElevatedStart.Token? Simulated;

        private static bool noticeShown;

        public static ElevatedStart.Token Token => Simulated ?? (token ??= ReadToken());

        /// <summary>
        /// Called first thing in Main: true when the files of this start were handed to Explorer and the process is to end.
        /// Never throws; anything that fails leaves the start as it was.
        /// </summary>
        public static bool HandOverIfElevated()
        {
            try
            {
                var own = Token;
                if (!ElevatedStart.IsElevated(own)) return false;
                Log.Debug($"elevated start: {ElevatedStart.Describe(own)}");
                if (!ElevatedStart.CanStartUnelevated(own) || Config.IsAutomationTestHost || handedOver)
                {
                    Log.Debug($"elevated start: not handed over: {ElevatedStart.WhyNot(new ElevatedStart.Facts(own, Array.Empty<ElevatedStart.OpenedFile>(), null, handedOver, Config.IsAutomationTestHost))}");
                    return false;
                }
                var facts = ReadFacts(own, Config.StripHostArguments(Environment.GetCommandLineArgs()));
                Log.Debug($"elevated start: shell {(facts.ShellElevated switch { true => "elevated", false => "not elevated", null => "elevation unread" })}; "
                    + $"files: {(facts.Files.Count == 0 ? "none" : string.Join(", ", facts.Files.Select(f => f.Path + (f.OwnHandler switch { true => " (this app opens it)", false => " (another program opens it)", null => " (its program not known)" }))))}");
                if (ElevatedStart.Decide(facts) != ElevatedStart.Choice.HandOver)
                {
                    Log.Debug($"elevated start: not handed over: {ElevatedStart.WhyNot(facts)}");
                    return false;
                }
                handedOver = true;
                foreach (var file in facts.Files)
                {
                    if (!ShellOpen(file.Path, dryRun: false, out var said))
                    {
                        Log.Debug($"elevated start: Explorer could not be asked to open {file.Path}: {said}; starting as administrator");
                        // A file handed over already opens in the app Explorer started; this start goes on as it would have.
                        return false;
                    }
                    Log.Debug($"elevated start: Explorer asked to open {file.Path} ({said}); this process ends");
                }
                Log.Flush();
                return true;
            }
            catch (Exception ex)
            {
                Log.Debug($"elevated start: the hand-over failed ({ex.GetType().Name}: {LogText.Error(ex.Message)}); starting as administrator");
                return false;
            }
        }

        /// <summary>
        /// Running as administrator: a notice in the first window, saying drag and drop does not work and what to do. Once
        /// per launch; closed, it does not come back.
        /// </summary>
        public static void ShowNoticeAtStart(AppViewModel app, bool again = false)
        {
            try
            {
                if (app?.UIViewModel == null || (noticeShown && !again)) return;
                var own = Token;
                if (!ElevatedStart.IsElevated(own)) return;
                // The test host only when a case asks (test.elevated.notice): on a PC whose whole desktop runs elevated
                // (the Windows test PC) every case's window would have the card.
                if (Config.IsAutomationTestHost && Simulated == null)
                {
                    Log.Debug("elevated start: running as administrator; no notice in the test host");
                    return;
                }
                noticeShown = true;
                var text = NoticeText(own);
                Log.Debug($"elevated start: the notice shown ({ElevatedStart.ReasonOf(own)})");
                app.UIViewModel.ShowNotice(new Core.Services.Notice
                {
                    Key = "elevated",
                    AutomationId = "ElevatedNotice",
                    Text = text,
                    InHistory = true,
                });
            }
            catch (Exception ex)
            {
                Log.Debug($"elevated start: the notice could not be shown: {LogText.Error(ex.Message)}");
            }
        }

        public static string NoticeText(ElevatedStart.Token own) =>
            string.Format(Locale.GetString("ElevatedNotice.Running") ?? "{0} is running as administrator.", Config.AppName)
            + " " + string.Format(Locale.GetString(ElevatedStart.ReasonKey(ElevatedStart.ReasonOf(own))) ?? "", Config.AppName);

        /// <summary>What the start knows: the files it carries (each with whether this app opens its type) and the shell's elevation.</summary>
        public static ElevatedStart.Facts ReadFacts(ElevatedStart.Token own, string[] commandLine)
        {
            var paths = ElevatedStart.FilesOf(commandLine, File.Exists);
            var files = new List<ElevatedStart.OpenedFile>();
            if (paths == null)
            {
                // Something other than files (a switch, a folder): not handed over, marked so for the log.
                files.Add(new ElevatedStart.OpenedFile("", null));
            }
            else
            {
                var ownAppId = OwnAppUserModelId();
                var ownExe = Environment.ProcessPath;
                foreach (var path in paths)
                {
                    var extension = Path.GetExtension(path);
                    string appId = null, exe = null;
                    if (!string.IsNullOrEmpty(extension))
                    {
                        appId = AssocQuery(AssocStrAppId, extension);
                        exe = AssocQuery(AssocStrExecutable, extension);
                    }
                    var ours = string.IsNullOrEmpty(extension) ? (bool?)null : ElevatedStart.IsOwnHandler(appId, exe, ownAppId, ownExe);
                    Log.Debug($"elevated start: {extension} opens with app id {appId ?? "(none)"}, program {(exe == null ? "(none)" : exe)}; this app {ownAppId ?? "(unpackaged)"}, {ownExe ?? ""}");
                    files.Add(new ElevatedStart.OpenedFile(path, ours));
                }
            }
            return new ElevatedStart.Facts(own, files, IsShellElevated(), handedOver, Config.IsAutomationTestHost);
        }

        /// <summary>The process token's elevation and its type, EnableLUA, and whether it is the built-in Administrator; null where not read.</summary>
        public static ElevatedStart.Token ReadToken()
        {
            bool? elevated = null;
            int? type = null;
            int? lua = null;
            var builtIn = false;
            try
            {
                if (OpenProcessToken(GetCurrentProcess(), TokenQuery, out var handle))
                {
                    try
                    {
                        if (GetTokenInformation(handle, TokenElevationType, out var value, sizeof(int), out _)) type = value;
                        if (GetTokenInformation(handle, TokenElevation, out value, sizeof(int), out _)) elevated = value != 0;
                    }
                    finally { CloseHandle(handle); }
                }
            }
            catch { }
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System");
                // A missing value is User Account Control on, Windows' default.
                lua = key == null ? null : key.GetValue("EnableLUA") is int v ? (v == 0 ? 0 : 1) : 1;
            }
            catch { }
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                builtIn = identity.User?.IsWellKnown(System.Security.Principal.WellKnownSidType.AccountAdministratorSid) == true;
            }
            catch { }
            return new ElevatedStart.Token(elevated, type, lua, builtIn);
        }

        /// <summary>Whether the desktop's process (Explorer) runs elevated; null when it could not be read (no shell).</summary>
        public static bool? IsShellElevated()
        {
            try
            {
                var shell = GetShellWindow();
                if (shell == IntPtr.Zero) return null;
                GetWindowThreadProcessId(shell, out var pid);
                if (pid == 0) return null;
                var process = OpenProcess(ProcessQueryLimitedInformation, false, pid);
                if (process == IntPtr.Zero) return null;
                try
                {
                    if (!OpenProcessToken(process, TokenQuery, out var handle)) return null;
                    try { return GetTokenInformation(handle, TokenElevation, out var value, sizeof(int), out _) ? value != 0 : null; }
                    finally { CloseHandle(handle); }
                }
                finally { CloseHandle(process); }
            }
            catch { return null; }
        }

        /// <summary>The packaged app's AppUserModelId (PackageFamilyName!App); null unpackaged.</summary>
        public static string OwnAppUserModelId()
        {
            try
            {
                uint length = 0;
                if (GetCurrentApplicationUserModelId(ref length, null) != ErrorInsufficientBuffer || length == 0) return null;
                var buffer = new StringBuilder((int)length);
                return GetCurrentApplicationUserModelId(ref length, buffer) == 0 ? buffer.ToString() : null;
            }
            catch { return null; }
        }

        private static string AssocQuery(int what, string extension)
        {
            try
            {
                uint size = 2048;
                var buffer = new StringBuilder((int)size);
                var hr = AssocQueryString(0, what, extension, null, buffer, ref size);
                return hr == 0 && buffer.Length > 0 ? buffer.ToString() : null;
            }
            catch { return null; }
        }

        /// <summary>
        /// A file opened by Explorer as a double-click there opens it, in Explorer's process: the desktop's view (the
        /// shell windows' desktop) -> its top-level browser -> the active shell view -> the view's background object
        /// (IShellFolderViewDual) -> its Application (IShellDispatch2) -> ShellExecute. <paramref name="dryRun"/>: every
        /// step but the last (the test host's test.elevated.probe). <paramref name="said"/> is the step reached.
        /// </summary>
        public static bool ShellOpen(string path, bool dryRun, out string said)
        {
            var step = "ShellWindows";
            object windows = null, desktop = null, browser = null, view = null, background = null, application = null;
            try
            {
                windows = Activator.CreateInstance(Type.GetTypeFromCLSID(ClsidShellWindows, true));
                step = "FindWindowSW";
                object location = CsidlDesktop, root = null;
                var hr = ((IShellWindows)windows).FindWindowSW(ref location, ref root, SwcDesktop, out _, SwfoNeedDispatch, out desktop);
                if (hr != 0 || desktop == null) { said = $"{step}: 0x{hr:X8}, no desktop"; return false; }
                step = "QueryService(SID_STopLevelBrowser)";
                var sid = SidSTopLevelBrowser;
                var iid = IidIShellBrowser;
                hr = ((IServiceProvider)desktop).QueryService(ref sid, ref iid, out browser);
                if (hr != 0 || browser == null) { said = $"{step}: 0x{hr:X8}"; return false; }
                step = "QueryActiveShellView";
                hr = ((IShellBrowser)browser).QueryActiveShellView(out view);
                if (hr != 0 || view == null) { said = $"{step}: 0x{hr:X8}"; return false; }
                step = "GetItemObject(SVGIO_BACKGROUND)";
                var dispatch = IidIDispatch;
                hr = ((IShellView)view).GetItemObject(SvgioBackground, ref dispatch, out background);
                if (hr != 0 || background == null) { said = $"{step}: 0x{hr:X8}"; return false; }
                step = "IShellFolderViewDual.Application";
                application = background.GetType().InvokeMember("Application", System.Reflection.BindingFlags.GetProperty, null, background, null);
                if (application == null) { said = $"{step}: none"; return false; }
                if (dryRun)
                {
                    step = "IShellDispatch2.IsRestricted";
                    var restricted = application.GetType().InvokeMember("IsRestricted", System.Reflection.BindingFlags.InvokeMethod, null, application, new object[] { "Explorer", "NoRun" });
                    said = $"every step but ShellExecute (IsRestricted NoRun: {restricted})";
                    return true;
                }
                step = "IShellDispatch2.ShellExecute";
                application.GetType().InvokeMember("ShellExecute", System.Reflection.BindingFlags.InvokeMethod, null, application,
                    new object[] { path, "", Path.GetDirectoryName(path) ?? "", "open", SwShowNormal });
                said = "ShellExecute done";
                return true;
            }
            catch (Exception ex)
            {
                said = $"{step}: {ex.GetType().Name} 0x{ex.HResult:X8}";
                return false;
            }
            finally
            {
                foreach (var o in new[] { application, background, view, browser, desktop, windows })
                    if (o != null && Marshal.IsComObject(o)) try { Marshal.ReleaseComObject(o); } catch { }
            }
        }

        private static readonly Guid ClsidShellWindows = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
        private static readonly Guid SidSTopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
        private static readonly Guid IidIShellBrowser = new("000214E2-0000-0000-C000-000000000046");
        private static readonly Guid IidIDispatch = new("00020400-0000-0000-C000-000000000046");
        private const int CsidlDesktop = 0, SwcDesktop = 8, SwfoNeedDispatch = 1, SwShowNormal = 1;
        private const uint SvgioBackground = 0;
        private const int AssocStrExecutable = 2, AssocStrAppId = 21;
        private const uint TokenQuery = 0x0008, ProcessQueryLimitedInformation = 0x1000;
        private const int TokenElevationType = 18, TokenElevation = 20;
        private const int ErrorInsufficientBuffer = 122;

        // Only the slots before the one called matter; the placeholders are never called.
        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        private interface IShellWindows
        {
            void get_Count();
            void Item();
            void _NewEnum();
            void Register();
            void RegisterPending();
            void Revoke();
            void OnNavigate();
            void OnActivated();
            [PreserveSig]
            int FindWindowSW([In, MarshalAs(UnmanagedType.Struct)] ref object pvarLoc, [In, MarshalAs(UnmanagedType.Struct)] ref object pvarLocRoot,
                int swClass, out int phwnd, int swfwOptions, [MarshalAs(UnmanagedType.IDispatch)] out object ppdispOut);
        }

        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IServiceProvider
        {
            [PreserveSig]
            int QueryService(ref Guid guidService, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppvObject);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellBrowser
        {
            void GetWindow();
            void ContextSensitiveHelp();
            void InsertMenusSB();
            void SetMenuSB();
            void RemoveMenusSB();
            void SetStatusTextSB();
            void EnableModelessSB();
            void TranslateAcceleratorSB();
            void BrowseObject();
            void GetViewStateStream();
            void GetControlWindow();
            void SendControlMsg();
            [PreserveSig]
            int QueryActiveShellView([MarshalAs(UnmanagedType.IUnknown)] out object ppshv);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellView
        {
            void GetWindow();
            void ContextSensitiveHelp();
            void TranslateAccelerator();
            void EnableModeless();
            void UIActivate();
            void Refresh();
            void CreateViewWindow();
            void DestroyViewWindow();
            void GetCurrentInfo();
            void AddPropertySheetPages();
            void SaveViewState();
            void SelectItem();
            [PreserveSig]
            int GetItemObject(uint uItem, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
        [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int infoClass, out int info, int length, out int returned);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetCurrentApplicationUserModelId(ref uint length, StringBuilder id);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode, EntryPoint = "AssocQueryStringW")]
        private static extern int AssocQueryString(uint flags, int str, string assoc, string extra, StringBuilder result, ref uint size);
    }
}
