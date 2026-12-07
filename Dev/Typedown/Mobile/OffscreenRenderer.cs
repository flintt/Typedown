using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Typedown.Core.Utilities;
using Typedown.Utilities;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// A page kept off screen that renders documents and nothing else (the editor's bundle opened with #render:
    /// services/renderOnly): a document that is not the one shown is rendered there for the phone, in a browser process
    /// of its own, so the editor's page - where the reader types - does none of it and no tab is switched. One for the
    /// app, made at the first use, closed when it has not been used for half a minute; a page that does not start, does
    /// not answer in time or loses its process is closed and made again at the next use (the caller then renders in the
    /// editor's own page instead: EditorViewModel.RenderXhtmlAsync with a source). Used from a window's thread only.
    /// </summary>
    internal sealed class OffscreenRenderer
    {
        /// <summary>The page could not be used (not started in time, no answer, its process gone): the caller's fallback.</summary>
        internal sealed class UnavailableException(string why) : Exception(why);

        private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(30);

        private static string Address =>
#if DEBUG
            "http://localhost:3000/";
#else
            LocalImageResource.EditorAddress;
#endif

        private static OffscreenRenderer shared;
        private static Task<OffscreenRenderer> starting;

        // What the checks read (PhoneReading's phone.renderStats): pages started, documents rendered, the last render's
        // time, how long the last start took, and the browser's renderer processes' memory before and after it.
        internal static int Started, Rendered;
        internal static long LastRenderMs, LastStartMs, MemoryBeforeStart, MemoryAfterFirst;

        private readonly nint window;
        private CoreWebView2Controller controller;
        // Kept for as long as the page is: the events are the wrapper's, and one let go is collected with its handlers -
        // the page went on rendering and nobody heard its answers (the first run of the DS cases: "no answer in 60 s"
        // some seconds after every start).
        private CoreWebView2 core;
        private readonly TaskCompletionSource<bool> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Dictionary<int, TaskCompletionSource<JToken>> waiters = new();
        private int token;
        private DateTime lastUsed = DateTime.UtcNow;
        private bool closed;
        private bool measured;

        private OffscreenRenderer(nint window) => this.window = window;

        /// <summary>
        /// The source rendered as the exports render it, as XHTML (the body element), with the settings the page's own
        /// render reads (<paramref name="options"/>, named as the page names them). Throws
        /// <see cref="UnavailableException"/> when the page cannot do it, InvalidOperationException with the page's
        /// message when the render itself failed, OperationCanceledException when stopped.
        /// </summary>
        public static async Task<string> RenderAsync(string source, object options, TimeSpan limit, CancellationToken ct)
        {
            var page = await GetAsync();
            ct.ThrowIfCancellationRequested();
            return await page.RenderOneAsync(source, options, limit, ct);
        }

        /// <summary>The page closed now (the app is going, or a check wants a new one).</summary>
        public static void CloseShared()
        {
            shared?.Close("asked");
        }

        private static async Task<OffscreenRenderer> GetAsync()
        {
            if (shared is { closed: false } page) return page;
            // One start at a time: a second caller waits for the first one's page.
            starting ??= StartAsync();
            try { return shared = await starting; }
            finally { starting = null; }
        }

        private static async Task<OffscreenRenderer> StartAsync()
        {
            var clock = Stopwatch.StartNew();
            var page = new OffscreenRenderer(PInvoke.CreateWindowEx(0, "Static", null, 0, 0, 0, 0, 0, 0, 0, 0, 0));
            try
            {
                MemoryBeforeStart = await RendererMemoryAsync();
                page.controller = await WebViewController.CreateOffscreenController(page.window);
                // A size to lay diagrams out in: with none, what measures its text against the page has nothing to go by.
                page.controller.Bounds = new global::Windows.Foundation.Rect(0, 0, 1024, 768);
                var core = page.core = page.controller.CoreWebView2;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDefaultScriptDialogsEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsBuiltInErrorPageEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
#if !DEBUG
                core.SetVirtualHostNameToFolderMapping(LocalImageResource.Host,
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources", "Statics"), CoreWebView2HostResourceAccessKind.Deny);
#endif
                // Nowhere but the page itself, no window of its own, no frames.
                core.NavigationStarting += (_, args) => { if (!WebViewPagePolicy.Matches(args.Uri, Address)) args.Cancel = true; };
                core.FrameNavigationStarting += (_, args) => args.Cancel = true;
                core.NewWindowRequested += (_, args) => args.Handled = true;
                // The documents' pictures are not this page's business (the package takes them from the disk): a rendered
                // page put in its body would fetch every picture on the web the document names. Refused here.
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.Image);
                core.WebResourceRequested += (sender, args) =>
                {
                    try { args.Response = ((CoreWebView2)sender).Environment.CreateWebResourceResponse(null, 403, "Forbidden", ""); }
                    catch (Exception ex) { Log.Debug($"offscreen renderer: refusing a picture failed: {ex.Message}"); }
                };
                core.WebMessageReceived += page.OnMessage;
                core.ProcessFailed += (_, args) =>
                {
                    Log.Debug($"offscreen renderer: process failed: {args.ProcessFailedKind} {args.Reason}");
                    page.Close("its process failed");
                };
                core.Navigate(Address + "#render");
                if (await Task.WhenAny(page.ready.Task, Task.Delay(StartLimit)) != page.ready.Task)
                    throw new UnavailableException($"the page did not start in {StartLimit.TotalSeconds} s");
                if (page.closed) throw new UnavailableException("the page closed while it started");
                Started++;
                LastStartMs = clock.ElapsedMilliseconds;
                Log.Debug($"offscreen renderer: ready in {LastStartMs} ms");
                page.WatchIdle();
                return page;
            }
            catch (Exception ex)
            {
                page.Close("not started: " + ex.Message);
                if (ex is UnavailableException) throw;
                throw new UnavailableException("the page could not be made: " + ex.Message);
            }
        }

        private void OnMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            // Nothing out of an event's handler: a message that cannot be read is dropped.
            try
            {
                if (!WebViewPagePolicy.CanReceiveMessage(e.Source, sender?.Source, Address)) return;
                var message = JObject.Parse(e.TryGetWebMessageAsString());
                var name = (string)message["name"];
                // The bundle's own modules ask the host for things as they load (the theme, a few strings): nothing of that
                // is needed here, and each is answered at once so none waits out its time.
                if ((string)message["type"] == "invoke")
                {
                    sender.PostWebMessageAsString(JsonConvert.SerializeObject(new { name = (string)message["id"], args = new { code = 1, msg = "render only" } }));
                    return;
                }
                if (name == "RenderReady") ready.TrySetResult(true);
                else if (name == "RenderedXhtml" && message["args"] is JObject args && args["token"] is { } t
                    && waiters.TryGetValue((int)t, out var waiter)) waiter.TrySetResult(args);
            }
            catch (Exception ex) { Log.Debug($"offscreen renderer: a message dropped: {ex.GetType().Name}: {ex.Message}"); }
        }

        private async Task<string> RenderOneAsync(string source, object options, TimeSpan limit, CancellationToken ct)
        {
            if (closed) throw new UnavailableException("the page is closed");
            var id = ++token;
            var waiter = new TaskCompletionSource<JToken>(TaskCreationOptions.RunContinuationsAsynchronously);
            waiters[id] = waiter;
            var clock = Stopwatch.StartNew();
            try
            {
                lastUsed = DateTime.UtcNow;
                core.PostWebMessageAsString(JsonConvert.SerializeObject(
                    new { name = "RenderXhtml", args = new { token = id, source, options, mathAsTex = false } }, Core.Config.EditorJsonSerializerSettings));
                using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var first = await Task.WhenAny(waiter.Task, Task.Delay(limit, stop.Token));
                stop.Cancel();
                if (first != waiter.Task)
                {
                    ct.ThrowIfCancellationRequested();
                    // A page that does not answer may be stuck for good: a new one next time.
                    Close($"no answer in {limit.TotalSeconds} s");
                    throw new UnavailableException($"the page did not render in {limit.TotalSeconds} s");
                }
                var reply = await waiter.Task;
                if (reply == null) throw new UnavailableException("the page closed while it rendered");
                if (reply["error"] != null) throw new InvalidOperationException(reply["error"].ToString());
                Rendered++;
                LastRenderMs = clock.ElapsedMilliseconds;
                if (!measured)
                {
                    measured = true;
                    MemoryAfterFirst = await RendererMemoryAsync();
                    Log.Debug($"offscreen renderer: first document in {LastRenderMs} ms; the browser's renderer processes hold {MemoryAfterFirst / 1048576} MB ({MemoryBeforeStart / 1048576} MB before the page)");
                }
                return reply["xhtml"]?.ToString();
            }
            finally
            {
                waiters.Remove(id);
                lastUsed = DateTime.UtcNow;
            }
        }

        // Closed once it has not been used for a while: its process and its memory go with it.
        private async void WatchIdle()
        {
            try
            {
                while (!closed)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5));
                    if (!closed && waiters.Count == 0 && DateTime.UtcNow - lastUsed > IdleLimit) Close("not used for a while");
                }
            }
            catch (Exception ex) { Log.Debug($"offscreen renderer: idle watch: {ex.Message}"); }
        }

        private void Close(string why)
        {
            if (closed) return;
            closed = true;
            if (shared == this) shared = null;
            Log.Debug($"offscreen renderer: closed ({why})");
            ready.TrySetResult(false);
            // Whoever waits for a render goes on at once (to the fallback).
            foreach (var waiter in waiters.Values.ToList()) waiter.TrySetResult(null);
            try { controller?.Close(); } catch (Exception ex) { Log.Debug($"offscreen renderer: closing the web view: {ex.Message}"); }
            controller = null;
            core = null;
            try { PInvoke.DestroyWindow(window); } catch (Exception ex) { Log.Debug($"offscreen renderer: its window: {ex.Message}"); }
        }

        /// <summary>The working sets of the browser's renderer processes, added up (0 when they cannot be read).</summary>
        private static async Task<long> RendererMemoryAsync()
        {
            try
            {
                var environment = await WebViewController.EnsureCreateEnvironment();
                long total = 0;
                foreach (var info in environment.GetProcessInfos().Where(p => p.Kind == CoreWebView2ProcessKind.Renderer))
                {
                    try { using var process = Process.GetProcessById(info.ProcessId); total += process.WorkingSet64; }
                    catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
                }
                return total;
            }
            catch (Exception ex) { Log.Debug($"offscreen renderer: memory not read: {ex.Message}"); return 0; }
        }
    }
}
#endif
