using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Typedown.Core.Utilities;

namespace Typedown.Utilities
{
    /// <summary>
    /// A WebView2 for the editor page and the print preview: WinUI 3's WebView2 control in a host panel, on the one
    /// browser environment the app shares (its data folder and arguments). On XAML Islands this was a composition-hosted
    /// CoreWebView2 with the pointer, focus and scale forwarded by hand; the control does all of that itself.
    /// </summary>
    public class WebViewController : IDisposable
    {
        private static Task<CoreWebView2Environment> environmentTask;

        public FrameworkElement Container { get; private set; }

        /// <summary>A web view's core was made (at a window's start, after its browser ended, a print preview's): its own
        /// child windows - each with the browser's drop target - are there from now on.</summary>
        public static event Action<WebViewController> Made;

        public WebView2 WebView { get; private set; }

        public CoreWebView2 CoreWebView2 => WebView?.CoreWebView2;

        /// <summary>
        /// The web view put first in <paramref name="host"/> (under anything laid over it), its core ready. With a
        /// <paramref name="background"/> it starts hidden, in that colour: shown and clear while its core started (a second
        /// and more), WinUI filled it with a light grey of its own - a white flash between the theme's colour and the
        /// document at every start (hp88, Sepia). The caller shows it once its page is there.
        /// </summary>
        public async Task<bool> InitializeAsync(Panel host, global::Windows.UI.Color? background = null)
        {
            try
            {
                Container = host;
                var environment = await EnsureCreateEnvironment();
                WebView = new WebView2
                {
                    DefaultBackgroundColor = background ?? Colors.Transparent,
                    Opacity = background.HasValue ? 0 : 1,
                };
                host.Children.Insert(0, WebView);
                StartupTiming.Reached("web view added");
                await WebView.EnsureCoreWebView2Async(environment);
                StartupTiming.Reached("web view ready");
                if (WebView.CoreWebView2 is { } core) Harden(core);
                // Its windows are there now: whoever puts their own drop targets on a window's children does it again.
                try { Made?.Invoke(this); } catch (Exception ex) { Log.Debug($"webview: told of the new web view: {ex.Message}"); }
                return WebView.CoreWebView2 != null;
            }
            catch (Exception ex)
            {
                Log.WriteLocal("WebViewInitializeException", ex.ToString());
                _ = Log.Report("WebViewInitializeException", ex.ToString());
                return false;
            }
        }

        public static async Task<CoreWebView2Environment> EnsureCreateEnvironment()
        {
            var task = environmentTask;
            if (task == null)
            {
                var commandLineArgs = Core.Config.WebView2Args.ToList();
#if DEBUG
                commandLineArgs.Add("--remote-debugging-port=9222");
#endif
                var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = string.Join(" ", commandLineArgs) };
                // A running older build may still use the insecure browser switches. Its environment cannot be
                // reused with different arguments, so keep the isolated browser cache separate from that build.
                var userDataFolder = Path.Combine(Core.Config.LocalAppDataFolder, "WebView2Isolated");
                Directory.CreateDirectory(userDataFolder);
                environmentTask = task = CoreWebView2Environment.CreateWithOptionsAsync(null, userDataFolder, options).AsTask();
                var environment = await task;
                StartupTiming.Reached("web view environment");
                environment.BrowserProcessExited += OnEnvironmentBrowserProcessExited;
                return environment;
            }
            return await task;
        }

        // The browser gone (crashed, updated): the next web view starts a new one.
        private static void OnEnvironmentBrowserProcessExited(CoreWebView2Environment sender, CoreWebView2BrowserProcessExitedEventArgs e) => Forget(sender);

        /// <summary>
        /// The environment whose browser is gone let go of, so the next web view starts a new browser - also when a web
        /// view hears of it (ProcessFailed) before the environment does.
        /// </summary>
        public static void Forget(CoreWebView2Environment sender)
        {
            if (sender == null) return;
            var task = environmentTask;
            if (task != null && task.IsCompletedSuccessfully && task.Result == sender)
            {
                environmentTask = null;
                sender.BrowserProcessExited -= OnEnvironmentBrowserProcessExited;
            }
        }

        /// <summary>A web view drawn nowhere (exports render pages in one), parented to a window of its own.</summary>
        public static async Task<CoreWebView2Controller> CreateOffscreenController(nint parent)
        {
            var environment = await EnsureCreateEnvironment();
            var controller = await environment.CreateCoreWebView2ControllerAsync(CoreWebView2ControllerWindowReference.CreateFromWindowHandle((ulong)parent));
            Harden(controller.CoreWebView2);
            return controller;
        }

        /// <summary>
        /// What a page's script could ask of the browser that none of ours ever does (the audit of 2026-12-23, L12): a
        /// permission (camera, microphone, location, notifications, reading the clipboard...) is denied without the
        /// browser's prompt, and a download is cancelled without the browser's download bar - exports and printing go
        /// through the host, never a download. Each is written to the debug log.
        /// </summary>
        public static void Harden(CoreWebView2 core)
        {
            if (core == null) return;
            core.PermissionRequested += (_, e) =>
            {
                e.State = CoreWebView2PermissionState.Deny;
                Log.Debug($"webview: permission {e.PermissionKind} denied");
            };
            try
            {
                core.DownloadStarting += (_, e) =>
                {
                    e.Cancel = true;
                    e.Handled = true;
                    Log.Debug($"webview: a download cancelled ({e.DownloadOperation?.MimeType})");
                };
            }
            catch (Exception ex) { Log.Debug($"webview: no download hook: {ex.Message}"); }
        }

        public void EnsureFocus()
        {
            WebView?.Focus(FocusState.Programmatic);
        }

        public void Dispose()
        {
            try
            {
                if (WebView != null)
                {
                    (Container as Panel)?.Children.Remove(WebView);
                    WebView.Close();
                }
            }
            catch (Exception ex)
            {
                Log.Debug($"webview: dispose: {ex.Message}");
            }
            WebView = null;
            Container = null;
        }
    }
}
