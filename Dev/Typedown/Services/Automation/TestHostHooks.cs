using System;
using System.Linq;
using Typedown.Automation;
using Typedown.Core.Utilities;

namespace Typedown.Services.Automation
{
    /// <summary>
    /// What only the automation test host adds: the edit barriers and the test.* methods (Typedown.Automation.TestHost).
    /// The application build compiles the empty half and never references that assembly; packaging refuses any
    /// output that contains it (Tools/Installer/assert-application-build.ps1).
    /// </summary>
    internal static class TestHostHooks
    {
#if AUTOMATION_TEST_HOST
        private static readonly Typedown.Automation.TestHost.EditBarriers barriers = new();

        public static IEditBarriers Barriers => barriers;

        private static readonly System.Collections.Generic.List<object> keptWindows = new();

        private struct NativePoint { public int X, Y; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ClientToScreen(System.IntPtr window, ref NativePoint point);

        private static readonly System.Collections.Generic.List<string> openedLinks = new();

        public static void AddMethods(MethodTable methods)
        {

            barriers.AddMethods(methods);
            // A test host opens no browser and no other program for a link: a browser that came up (a navigation the host
            // refused and opened as a link, NV01) was in front of the next case's window and took its keys.
            Core.Utilities.Common.OpenUrlOverride = url =>
            {
                lock (openedLinks) openedLinks.Add(url);
                Core.Utilities.Log.Debug($"test host: not opened (a test host opens no links): {Core.Utilities.LogText.Address(url)}");
                return true;
            };
            // Nor Explorer for a file's place: kept as "location:<path>" with the links (test.links.opened).
            Core.Utilities.Common.OpenFileLocationOverride = path =>
            {
                lock (openedLinks) openedLinks.Add("location:" + path);
                Core.Utilities.Log.Debug("test host: Explorer not opened for a file's place");
                return true;
            };
            // What the app would have opened as links since the test host started (a browser, a file's own program).
            methods.Add(new MethodDescriptor("test.links.opened", null, "test.links.opened/1", (c, ct) =>
            {
                lock (openedLinks) return System.Threading.Tasks.Task.FromResult<Newtonsoft.Json.Linq.JToken?>(new Newtonsoft.Json.Linq.JObject { ["links"] = new Newtonsoft.Json.Linq.JArray(openedLinks.ToArray()) });
            }));
            // What the page itself holds right now - lets a test wait for real input to arrive instead of sleeping.
            methods.Add(new MethodDescriptor("test.editor.pageText", null, "test.editor.pageText/1", async (c, ct) =>
            {
                var documentId = c.Params.RequiredString("documentId", allowEmpty: false);
                var found = await Core.Services.AutomationWindows.FindDocumentAsync(documentId)
                    ?? throw new AutomationException(AutomationErrorKind.document_not_found, "no such document");
                var text = await await Core.Services.AutomationWindows.Registry.OnWindowAsync(found.Window.WindowId, app =>
                    app.TabsViewModel.ActiveTab == found.Tab ? app.EditorViewModel.ReadPageTextAsync(5000) : System.Threading.Tasks.Task.FromResult<string>(null));
                return new Newtonsoft.Json.Linq.JObject { ["text"] = text };
            }));

            // The window's UI thread runs every callback posted to it, from any number of threads at once. Its dispatcher
            // numbered posts with a plain increment: two threads could take the same number, and one callback was
            // dropped - an await continuation that never ran (E2E C01 hung a minute with the UI thread idle).
            methods.Add(new MethodDescriptor("test.dispatcher.stress", null, "test.dispatcher.stress/1", async (c, ct) =>
            {
                var windowId = c.Params.RequiredString("windowId", allowEmpty: false);
                var threads = (int)(c.Params.OptionalInteger("threads") ?? 8);
                var posts = (int)(c.Params.OptionalInteger("posts") ?? 20000);
                var context = await Core.Services.AutomationWindows.Registry.OnWindowAsync(windowId, app => System.Threading.SynchronizationContext.Current);
                var ran = 0;
                var start = new System.Threading.ManualResetEventSlim();
                var senders = Enumerable.Range(0, threads).Select(_ => System.Threading.Tasks.Task.Run(() =>
                {
                    start.Wait();
                    for (var i = 0; i < posts; i++) context.Post(__ => System.Threading.Interlocked.Increment(ref ran), null);
                })).ToArray();
                start.Set();
                await System.Threading.Tasks.Task.WhenAll(senders);
                var total = threads * posts;
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (System.Threading.Volatile.Read(ref ran) < total && clock.ElapsedMilliseconds < 20000) await System.Threading.Tasks.Task.Delay(50);
                return new Newtonsoft.Json.Linq.JObject { ["posted"] = total, ["ran"] = System.Threading.Volatile.Read(ref ran), ["context"] = context?.GetType().FullName };
            }));

            // Backups: one pass now in every window, and what the backup folder holds afterwards.
            methods.Add(new MethodDescriptor("test.backup.run", null, "test.backup.run/1", async (c, ct) =>
            {
                var report = new Newtonsoft.Json.Linq.JArray();
                foreach (var window in Core.Services.AutomationWindows.Registry.Snapshot())
                {
                    var entry = await await Core.Services.AutomationWindows.Registry.OnWindowAsync(window.WindowId, async app =>
                    {
                        var busy = app.FileViewModel.SaveTimerBusy;
                        try { return new Newtonsoft.Json.Linq.JObject { ["windowId"] = window.WindowId, ["ok"] = await app.FileViewModel.BackupNowAsync(), ["timerBusy"] = busy }; }
                        catch (System.Exception e) { return new Newtonsoft.Json.Linq.JObject { ["windowId"] = window.WindowId, ["error"] = e.ToString(), ["timerBusy"] = busy }; }
                    });
                    report.Add(entry);
                }
                var folder = System.IO.Path.Combine(Core.Config.GetLocalFolderPath(), "Backup");
                var files = System.IO.Directory.Exists(folder) ? System.IO.Directory.GetFiles(folder).Select(System.IO.Path.GetFileName).ToArray() : new string[0];
                return new Newtonsoft.Json.Linq.JObject { ["windows"] = report, ["files"] = new Newtonsoft.Json.Linq.JArray(files) };
            }));

            // How a window's editor page is drawn: its font size, line height and text direction, as the page reports them.
            methods.Add(new MethodDescriptor("test.editor.style", null, "test.editor.style/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    if (app.MarkdownEditor == null) throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window has no editor page (another page is shown)");
                    return await app.EditorViewModel.QueryEditorStyleAsync(5000)
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the editor page did not answer within 5 s");
                })));
            // Keyboard focus into the window's editor page, the way the app itself gives it (the editor control's
            // focus is handed on to the web view) - independent of what a click would land on.
            methods.Add(new MethodDescriptor("test.editor.focus", null, "test.editor.focus/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var editor = app.MarkdownEditor as global::Microsoft.UI.Xaml.Controls.Control
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window shows no editor page");
                    (editor as Core.Interfaces.IMarkdownEditor)!.FocusEditor();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["focused"] = editor.FocusState != global::Microsoft.UI.Xaml.FocusState.Unfocused };
                })));
            // A slow disk: every save waits ms (0: none) after reading the file to compare, before it writes (SB11).
            methods.Add(new MethodDescriptor("test.save.holdDiskCompare", null, "test.save.holdDiskCompare/1", (c, ct) =>
            {
                Core.ViewModels.FileViewModel.TestHoldDiskCompareMs = (int)(c.Params.OptionalInteger("ms", 0, 60000) ?? 0);
                return System.Threading.Tasks.Task.FromResult((Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["ms"] = Core.ViewModels.FileViewModel.TestHoldDiskCompareMs });
            }));
            // The editor page's answers to a flush dropped (drop: true) or taken again (false): a page that does not hand over
            // its text in time, which a save must not take for saved (R03, SV10).
            methods.Add(new MethodDescriptor("test.editor.dropFlush", null, "test.editor.dropFlush/1", (c, ct) =>
            {
                Core.ViewModels.EditorViewModel.TestDropFlushAnswers = c.Params.OptionalBoolean("drop", true);
                return System.Threading.Tasks.Task.FromResult((Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["drop"] = Core.ViewModels.EditorViewModel.TestDropFlushAnswers });
            }));
            // A flush's answer waited for at least ms (0: as the app waits): a new page let go is surely there before a flush
            // it could not answer gives up (KU02, a window closed while its page loads again).
            methods.Add(new MethodDescriptor("test.editor.flushWait", null, "test.editor.flushWait/1", (c, ct) =>
            {
                Core.ViewModels.EditorViewModel.TestFlushWaitMs = (int)(c.Params.OptionalInteger("ms", 0, 60000) ?? 0);
                return System.Threading.Tasks.Task.FromResult((Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["ms"] = Core.ViewModels.EditorViewModel.TestFlushWaitMs });
            }));
            // The next new editor page held (hold: true) or let go (false): its ask for its settings waits, the page not there
            // meanwhile, and a flush posted to it is lost, as one to a page whose script has not started (KU02, KU05).
            methods.Add(new MethodDescriptor("test.editor.holdPage", null, "test.editor.holdPage/1", (c, ct) =>
            {
                var hold = c.Params.OptionalBoolean("hold", true);
                var before = Core.ViewModels.EditorViewModel.TestPageHold;
                Core.ViewModels.EditorViewModel.TestPageHold = hold ? new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously) : null;
                before?.TrySetResult(true);
                return System.Threading.Tasks.Task.FromResult((Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["hold"] = hold });
            }));
            // The window's editor page as the host sees it: no page to answer (its process gone, a new one not asking for its
            // settings yet), a new page's ask held (test.editor.holdPage), the flushes lost to it, the load given and the
            // one the page confirmed.
            methods.Add(new MethodDescriptor("test.editor.page", null, "test.editor.page/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["away"] = app.EditorViewModel.PageAway,
                        ["held"] = app.EditorViewModel.TestPageHeld,
                        ["flushesLost"] = app.EditorViewModel.TestFlushesLost,
                        ["loadId"] = app.EditorViewModel.LoadId,
                        ["confirmedLoadId"] = app.EditorViewModel.ConfirmedLoadId,
                    })));
            // The web view as the app sees it: whether WinUI counts it visible, suspended, its size, the window's state.
            methods.Add(new MethodDescriptor("test.webview.state", null, "test.webview.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var editor = app.MarkdownEditor as Typedown.Controls.MarkdownEditor;
                    var view = editor?.WebViewController?.WebView;
                    var window = Typedown.Windows.MainWindow.GetWindow(editor);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["editorVisibility"] = editor?.Visibility.ToString(),
                        ["leavingCover"] = app.EditorViewModel?.LeavingCover,
                        ["coversShown"] = app.EditorViewModel?.CoversShown,
                        ["editorLoaded"] = editor?.IsLoaded,
                        ["viewVisibility"] = view?.Visibility.ToString(),
                        ["viewOpacity"] = view?.Opacity,
                        ["viewSize"] = view == null ? null : $"{view.ActualWidth:0}x{view.ActualHeight:0}",
                        ["hostVisible"] = editor?.XamlRoot?.IsHostVisible,
                        ["suspended"] = editor?.CoreWebView2?.IsSuspended,
                        ["memoryTarget"] = editor?.CoreWebView2?.MemoryUsageTargetLevel.ToString(),
                        ["windowVisible"] = window?.AppWindow.IsVisible,
                        ["presenter"] = (window?.AppWindow.Presenter as Microsoft.UI.Windowing.OverlappedPresenter)?.State.ToString(),
                        // Where a size got stuck: the XAML root, the window's client area, the content island's window.
                        ["rootSize"] = editor?.XamlRoot == null ? null : $"{editor.XamlRoot.Size.Width:0}x{editor.XamlRoot.Size.Height:0}",
                        ["editorSize"] = editor == null ? null : $"{editor.ActualWidth:0}x{editor.ActualHeight:0}",
                        ["clientSize"] = window == null ? null : ClientSize(window.Handle),
                        ["bridgeSize"] = window == null ? null : BridgeSize(window.Handle),
                        // From the editor up to the root: each element's size, and a width or height set on it, to find
                        // the one whose layout kept the minimized window's size.
                        ["chain"] = editor == null ? null : LayoutChain(editor),
                        // What is painted where the editor is: its opacity, the web view's own colour, each element up to
                        // the root with an opacity or a background, and what shares the editor's panel (over it or under).
                        ["editorOpacity"] = editor?.Opacity,
                        ["viewColour"] = view?.DefaultBackgroundColor.ToString(),
                        ["paint"] = editor == null ? null : PaintChain(editor),
                    };
                })));
            // The tab strip's tabs as laid out: each tab's place, size, margin and selection, and its template's named parts
            // (visibility, opacity, size, place in the tab) - why a tab shown reached over its neighbour on one PC and not
            // another (TD01: 0 px on hp, 4 px on w10 and for a new tab on hp).
            methods.Add(new MethodDescriptor("test.tabs.layout", null, "test.tabs.layout/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var root = (app.MarkdownEditor as global::Microsoft.UI.Xaml.FrameworkElement)?.XamlRoot?.Content as global::Microsoft.UI.Xaml.UIElement;
                    var tabs = new Newtonsoft.Json.Linq.JArray();
                    if (root != null)
                        foreach (var item in Below(root).OfType<global::Microsoft.UI.Xaml.Controls.TabViewItem>())
                        {
                            var at = item.TransformToVisual(root).TransformPoint(default);
                            var parts = new Newtonsoft.Json.Linq.JArray();
                            foreach (var part in Below(item).OfType<global::Microsoft.UI.Xaml.FrameworkElement>().Where(e => !string.IsNullOrEmpty(e.Name)))
                            {
                                var p = part.TransformToVisual(item).TransformPoint(default);
                                parts.Add($"{part.Name} {part.Visibility} op={part.Opacity:0.##} {part.ActualWidth:0.#}x{part.ActualHeight:0.#} at {p.X:0.#},{p.Y:0.#} m={part.Margin}");
                            }
                            tabs.Add(new Newtonsoft.Json.Linq.JObject
                            {
                                ["title"] = (item.DataContext as Core.Models.DocumentTab)?.Title ?? item.Header?.ToString(),
                                ["selected"] = item.IsSelected,
                                ["x"] = Math.Round(at.X, 1),
                                ["width"] = Math.Round(item.ActualWidth, 1),
                                ["margin"] = item.Margin.ToString(),
                                ["padding"] = item.Padding.ToString(),
                                ["scale"] = item.XamlRoot?.RasterizationScale,
                                ["parts"] = parts,
                            });
                        }
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["tabs"] = tabs };
                })));
            // Runs a script in the window's editor page and returns its JSON result: for diagnosing what the page holds
            // (caret, Muya's state) when a check fails in the real window and not in the page harness.
            methods.Add(new MethodDescriptor("test.editor.eval", null, "test.editor.eval/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var editor = app.MarkdownEditor as Typedown.Controls.MarkdownEditor
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window shows no editor page");
                    var json = await editor.CoreWebView2.ExecuteScriptAsync(c.Params.RequiredString("script"));
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["result"] = Typedown.Automation.JsonText.Parse(json) };
                })));
            // A DevTools protocol call on the window's editor page (Memory.getDOMCounters, HeapProfiler.collectGarbage,
            // Memory.simulatePressureNotification, Runtime.getHeapUsage): for MM01 to tell what a growth is made of.
            methods.Add(new MethodDescriptor("test.webview.cdp", null, "test.webview.cdp/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var editor = app.MarkdownEditor as Typedown.Controls.MarkdownEditor
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window shows no editor page");
                    var json = await editor.CoreWebView2.CallDevToolsProtocolMethodAsync(c.Params.RequiredString("method"), c.Params.OptionalString("params") ?? "{}");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["result"] = Typedown.Automation.JsonText.Parse(json) };
                })));
            // The key the global shortcut has now (Services.GlobalShortcut), or null: off, no key, or another program has it.
            methods.Add(new MethodDescriptor("test.globalShortcut", null, "test.globalShortcut/1", (c, ct) =>
            {
                var key = Services.GlobalShortcut.Registered;
                return System.Threading.Tasks.Task.FromResult<Newtonsoft.Json.Linq.JToken?>(new Newtonsoft.Json.Linq.JObject
                {
                    ["registered"] = key == null ? null : $"{key.Modifiers}+{key.Key}",
                });
            }));
            // The release feed's JSON instead of the edition's feed (null: the edition's again), for Check for updates.
            methods.Add(new MethodDescriptor("test.updates.feed", null, "test.updates.feed/1", (c, ct) =>
            {
                Core.Services.UpdateCheck.FeedJsonOverride = c.Params.OptionalString("json");
                return System.Threading.Tasks.Task.FromResult<Newtonsoft.Json.Linq.JToken?>(new Newtonsoft.Json.Linq.JObject { ["available"] = Core.Services.UpdateCheck.Available });
            }));
            // The daily check made now in a window (as at a start a day after the last), and the card it left, if any.
            methods.Add(new MethodDescriptor("test.updates.autoCheck", null, "test.updates.autoCheck/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    await Core.Services.UpdateCheck.CheckAutomaticallyAsync(app, now: true);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["card"] = Core.Utilities.EditionHooks.CardShown(app) };
                })));
            // The web view's memory target (WebView2's MemoryUsageTargetLevel): low asks it to give back what it can.
            methods.Add(new MethodDescriptor("test.webview.memoryTarget", null, "test.webview.memoryTarget/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var editor = app.MarkdownEditor as Typedown.Controls.MarkdownEditor
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window shows no editor page");
                    editor.CoreWebView2.MemoryUsageTargetLevel = c.Params.RequiredString("level") == "low"
                        ? Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Low
                        : Microsoft.Web.WebView2.Core.CoreWebView2MemoryUsageTargetLevel.Normal;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["level"] = editor.CoreWebView2.MemoryUsageTargetLevel.ToString() };
                })));
            // The XHTML the editor renders for another format (RenderXhtml with diagrams as pictures and maths as TeX), for a
            // test to check what such an export receives.
            methods.Add(new MethodDescriptor("test.editor.xhtml", null, "test.editor.xhtml/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var xhtml = await app.EditorViewModel.RenderXhtmlAsync(60000, diagramsAsPictures: true, mathAsTex: true);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["xhtml"] = xhtml };
                })));
            // Where a point of the editor page (CSS pixels, as getBoundingClientRect gives them) is on the screen, in physical
            // pixels: the page's coordinates are the editor control's (the floating tools are placed by the same mapping),
            // scaled by the window's rasterization scale from its client area. The web view draws into the window without a
            // window or an automation element of its own, so a test that clicks the page has nothing else to measure.
            methods.Add(new MethodDescriptor("test.editor.screenPoint", null, "test.editor.screenPoint/1", (c, ct) =>
            {
                var x = (double)(c.Params.OptionalInteger("x") ?? 0);
                var y = (double)(c.Params.OptionalInteger("y") ?? 0);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var editor = app.MarkdownEditor as global::Microsoft.UI.Xaml.UIElement
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window has no editor page (another page is shown)");
                    var root = app.XamlRoot?.Content as global::Microsoft.UI.Xaml.UIElement
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window has no content");
                    var inRoot = editor.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(x, y));
                    var scale = app.XamlRoot.RasterizationScale;
                    var point = new NativePoint { X = (int)System.Math.Round(inRoot.X * scale), Y = (int)System.Math.Round(inRoot.Y * scale) };
                    ClientToScreen(app.MainWindow, ref point);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["x"] = point.X, ["y"] = point.Y, ["scale"] = scale };
                });
            }));
            // A state an edition takes from outside (Edition.TestSet), set for a test; an error when the edition has no
            // such name (Typedown has none).
            methods.Add(new MethodDescriptor("test.edition.set", null, "test.edition.set/1", (c, ct) =>
            {
                var name = c.Params.RequiredString("name", allowEmpty: false);
                var value = c.Params.OptionalString("value") ?? "";
                var handled = false;
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    handled = Edition.TrySet(app, name, value);
                    if (!handled) throw Params.Invalid("name", "unknown");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // A state of the edition's (Edition.TestGet), as a string; an error when the edition has no such name.
            methods.Add(new MethodDescriptor("test.edition.get", null, "test.edition.get/1", (c, ct) =>
            {
                var name = c.Params.RequiredString("name", allowEmpty: false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var value = Edition.TryGet(app, name) ?? throw Params.Invalid("name", "unknown");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["value"] = value };
                });
            }));
            // Reloads the window's editor page, as the application does after a page error or a crashed web process.
            methods.Add(new MethodDescriptor("test.editor.reload", null, "test.editor.reload/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var editor = app.MarkdownEditor as Typedown.Controls.MarkdownEditor
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window shows no editor page");
                    editor.CoreWebView2.Reload();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                })));
            // The window's native handle (HWND), for UI Automation and window messages from the driver.
            methods.Add(new MethodDescriptor("test.window.handle", null, "test.window.handle/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["hwnd"] = app.MainWindow.ToInt64() })));
            // The scratchpad (the user's 33): shown, its window's handle, over the others, its text - read on the UI thread
            // of the window named.
            methods.Add(new MethodDescriptor("test.scratchpad.state", null, "test.scratchpad.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)Newtonsoft.Json.Linq.JObject.FromObject(global::Typedown.Windows.ScratchpadWindow.State()))));
            // Its text set (a case starting from nothing), written to disk at once.
            methods.Add(new MethodDescriptor("test.scratchpad.set", null, "test.scratchpad.set/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Services.Scratchpad.Shared.SetText(c.Params.OptionalString("text") ?? "");
                    Core.Services.Scratchpad.Shared.FlushAsync().Wait(2000);
                    return (Newtonsoft.Json.Linq.JToken?)Newtonsoft.Json.Linq.JObject.FromObject(global::Typedown.Windows.ScratchpadWindow.State());
                })));
            // The titles of the window's menu bar, as drawn: the menu follows the interface language.
            methods.Add(new MethodDescriptor("test.window.menuTitles", null, "test.window.menuTitles/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var titles = new Newtonsoft.Json.Linq.JArray();
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        // The menus shown: Paragraph and Format are hidden in source mode.
                        if (node is global::Microsoft.UI.Xaml.Controls.MenuBarItem item && item.Visibility == global::Microsoft.UI.Xaml.Visibility.Visible) titles.Add(item.Title);
                        var count = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                        for (var i = 0; i < count; i++) Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    if (app.XamlRoot?.Content is global::Microsoft.UI.Xaml.DependencyObject root) Walk(root);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["titles"] = titles };
                })));
            // Every text the window's own controls show (not the editor page's): what a reader sees of the interface, to find
            // words left in another language. Collapsed parts are left out.
            methods.Add(new MethodDescriptor("test.window.texts", null, "test.window.texts/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var texts = new Newtonsoft.Json.Linq.JArray();
                    void Add(string? text, string where) { if (!string.IsNullOrWhiteSpace(text)) texts.Add(new Newtonsoft.Json.Linq.JObject { ["text"] = text, ["where"] = where }); }
                    string Where(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        var names = new System.Collections.Generic.List<string>();
                        for (var n = node; n != null && names.Count < 4; n = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(n))
                            if (n is global::Microsoft.UI.Xaml.FrameworkElement f && (!string.IsNullOrEmpty(f.Name) || n is global::Microsoft.UI.Xaml.Controls.UserControl))
                                names.Add(string.IsNullOrEmpty(f.Name) ? f.GetType().Name : f.Name);
                        return string.Join(" < ", names);
                    }
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (node is global::Microsoft.UI.Xaml.UIElement e && e.Visibility != global::Microsoft.UI.Xaml.Visibility.Visible) return;
                        if (node is global::Microsoft.UI.Xaml.Controls.WebView2) return;
                        if (node is global::Microsoft.UI.Xaml.Controls.TextBlock block) Add(block.Text, Where(node));
                        else if (node is global::Microsoft.UI.Xaml.Controls.MenuBarItem item) Add(item.Title, Where(node));
                        else if (node is global::Microsoft.UI.Xaml.Controls.TextBox box) Add(box.PlaceholderText, Where(node) + " (placeholder)");
                        var count = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                        for (var i = 0; i < count; i++) Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    if (app.XamlRoot?.Content is global::Microsoft.UI.Xaml.DependencyObject root) Walk(root);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["texts"] = texts };
                })));
            // The texts the status bar shows (its save state among them), in the order of the visual tree.
            methods.Add(new MethodDescriptor("test.window.statusTexts", null, "test.window.statusTexts/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var texts = new Newtonsoft.Json.Linq.JArray();
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node, bool inBar)
                    {
                        inBar |= node is Core.Controls.StatusBar;
                        if (inBar && node is global::Microsoft.UI.Xaml.Controls.TextBlock block && !string.IsNullOrEmpty(block.Text)) texts.Add(block.Text);
                        var count = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                        for (var i = 0; i < count; i++) Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), inBar);
                    }
                    if (app.XamlRoot?.Content is global::Microsoft.UI.Xaml.DependencyObject root) Walk(root, false);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["texts"] = texts };
                })));
            // Where the main page starts in its window, and whether the window is in full screen: in full screen nothing may
            // sit above it (a 4 px row of window background did, along the top of the screen).
            methods.Add(new MethodDescriptor("test.window.layout", null, "test.window.layout/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var root = app.XamlRoot?.Content as global::Microsoft.UI.Xaml.UIElement;
                    global::Microsoft.UI.Xaml.FrameworkElement? page = null;
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (page != null) return;
                        if (node is Core.Pages.MainPage found) { page = found; return; }
                        var count = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                        for (var i = 0; i < count; i++) Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    if (root != null) Walk(root);
                    var top = page != null && root != null ? page.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(0, 0)).Y : double.NaN;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["fullScreen"] = app.UIViewModel.IsFullScreen,
                        ["mainPageTop"] = top,
                        ["rootHeight"] = (root as global::Microsoft.UI.Xaml.FrameworkElement)?.ActualHeight ?? double.NaN,
                        ["menuBarVisible"] = (page?.FindName("MenuBarHost") as global::Microsoft.UI.Xaml.UIElement)?.Visibility == global::Microsoft.UI.Xaml.Visibility.Visible,
                        ["nonClientRegions"] = NonClientRegions(app),
                        ["revealStrip"] = RevealStrip(page),
                        ["hitAtTop"] = HitAt(root, 0.5),
                    };
                })));
            // Holds a window in memory from now on, as anything still referring to it does after it closes:
            // MainWindow.AllWindows lists a window until it has closed; the XAML Islands list kept it until finalized, closed or not.
            methods.Add(new MethodDescriptor("test.window.keep", null, "test.window.keep/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var window = Typedown.Windows.MainWindow.AllWindows.FirstOrDefault(w => w.Handle == app.MainWindow)
                        ?? throw new AutomationException(AutomationErrorKind.window_not_found, "no main window with that handle");
                    keptWindows.Add(window);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                })));
            // Moves a window to a page, as its menu would: route "Settings/Editor" opens that settings page, "Main" goes back.
            methods.Add(new MethodDescriptor("test.window.navigate", null, "test.window.navigate/1", (c, ct) =>
            {
                var route = c.Params.RequiredString("route", allowEmpty: false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    app.NavigateCommand.Execute(route);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));

            // The settings rows of a window's page as laid out: each row's title and where its control (the switch, list or
            // box at its side) is within it. UI Automation cannot tell a control clipped out of its row - it reports it with
            // no place, as one scrolled off the screen (SV01: "Join the lines of a paragraph in reading mode" had pushed its
            // switch out of the row, and nothing said so).
            methods.Add(new MethodDescriptor("test.settings.layout", null, "test.settings.layout/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var window = Typedown.Windows.MainWindow.AllWindows.FirstOrDefault(w => w.Handle == app.MainWindow)
                        ?? throw new AutomationException(AutomationErrorKind.window_not_found, "no main window with that handle");
                    var rows = new Newtonsoft.Json.Linq.JArray();
                    string section = null; // the settings section shown; none on the editor page
                    var stack = new System.Collections.Generic.Stack<Microsoft.UI.Xaml.DependencyObject>();
                    if (window.Content != null) stack.Push(window.Content);
                    while (stack.Count > 0)
                    {
                        var node = stack.Pop();
                        for (var i = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node) - 1; i >= 0; i--)
                            stack.Push(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                        if (node is Core.Pages.SettingsPage page) section = page.ShownSection;
                        if (node is not Microsoft.UI.Xaml.FrameworkElement row || !(row is Core.Controls.NormalSettingItem || row is Core.Controls.ButtonSettingItem)) continue;
                        if (row.ActualWidth <= 0 || row.Visibility != Microsoft.UI.Xaml.Visibility.Visible) continue; // in a closed expander
                        var title = row.GetType().GetProperty("Title")?.GetValue(row)?.ToString() ?? "";
                        if (row.GetType().GetProperty("Action")?.GetValue(row) is not Microsoft.UI.Xaml.FrameworkElement action || action.Visibility != Microsoft.UI.Xaml.Visibility.Visible) continue;
                        var place = action.ActualWidth > 0
                            ? action.TransformToVisual(row).TransformBounds(new global::Windows.Foundation.Rect(0, 0, action.ActualWidth, action.ActualHeight))
                            : global::Windows.Foundation.Rect.Empty;
                        rows.Add(new Newtonsoft.Json.Linq.JObject
                        {
                            ["title"] = title,
                            ["control"] = action.GetType().Name,
                            ["automationId"] = Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(action),
                            ["rowWidth"] = Math.Round(row.ActualWidth),
                            ["left"] = place.IsEmpty ? null : Math.Round(place.Left),
                            ["right"] = place.IsEmpty ? null : Math.Round(place.Right),
                            ["width"] = Math.Round(action.ActualWidth),
                        });
                    }
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["section"] = section, ["rows"] = rows };
                })));

            // The settings page as a hand sees it (SL01): where its scroller is, what has the keyboard focus (and the setting row
            // it is in), and each row wholly in view with the screen points of its title and of its control, to click.
            methods.Add(new MethodDescriptor("test.settings.focus", null, "test.settings.focus/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var window = Typedown.Windows.MainWindow.AllWindows.FirstOrDefault(w => w.Handle == app.MainWindow)
                        ?? throw new AutomationException(AutomationErrorKind.window_not_found, "no main window with that handle");
                    var root = window.Content as Microsoft.UI.Xaml.UIElement
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window has no content");
                    Core.Pages.SettingsPage page = null;
                    var stack = new System.Collections.Generic.Stack<Microsoft.UI.Xaml.DependencyObject>();
                    stack.Push(root);
                    while (stack.Count > 0 && page == null)
                    {
                        var node = stack.Pop();
                        if (node is Core.Pages.SettingsPage found) { page = found; break; }
                        for (var i = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node) - 1; i >= 0; i--)
                            stack.Push(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    if (page == null) throw new AutomationException(AutomationErrorKind.editor_not_ready, "no settings page shown");
                    var scale = app.XamlRoot.RasterizationScale;
                    Newtonsoft.Json.Linq.JObject Screen(Microsoft.UI.Xaml.FrameworkElement element)
                    {
                        var inRoot = element.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(element.ActualWidth / 2, element.ActualHeight / 2));
                        var point = new NativePoint { X = (int)System.Math.Round(inRoot.X * scale), Y = (int)System.Math.Round(inRoot.Y * scale) };
                        ClientToScreen(app.MainWindow, ref point);
                        return new Newtonsoft.Json.Linq.JObject { ["x"] = point.X, ["y"] = point.Y };
                    }
                    var scroller = page.Scroller;
                    var view = scroller.TransformToVisual(root).TransformBounds(new global::Windows.Foundation.Rect(0, 0, scroller.ActualWidth, scroller.ActualHeight));
                    var rows = new Newtonsoft.Json.Linq.JArray();
                    string first = null;
                    stack.Clear();
                    stack.Push(scroller);
                    while (stack.Count > 0)
                    {
                        var node = stack.Pop();
                        for (var i = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node) - 1; i >= 0; i--)
                            stack.Push(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                        if (node is not Core.Controls.NormalSettingItem row || row.ActualWidth <= 0 || row.Visibility != Microsoft.UI.Xaml.Visibility.Visible) continue;
                        var title = row.Title?.ToString() ?? "";
                        first ??= title;
                        var place = row.TransformToVisual(root).TransformBounds(new global::Windows.Foundation.Rect(0, 0, row.ActualWidth, row.ActualHeight));
                        if (place.Top < view.Top || place.Bottom > view.Bottom) continue; // not wholly in view
                        if (row.Action is not Microsoft.UI.Xaml.FrameworkElement action || action.ActualWidth <= 0) continue;
                        // The title: a point in the row's text column, left of the control and clear of the icon.
                        var text = row.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(56, row.ActualHeight / 2));
                        var textPoint = new NativePoint { X = (int)System.Math.Round(text.X * scale), Y = (int)System.Math.Round(text.Y * scale) };
                        ClientToScreen(app.MainWindow, ref textPoint);
                        rows.Add(new Newtonsoft.Json.Linq.JObject
                        {
                            ["title"] = title,
                            ["control"] = action.GetType().Name,
                            ["on"] = action is Microsoft.UI.Xaml.Controls.ToggleSwitch toggle ? toggle.IsOn : null,
                            ["controlAt"] = Screen(action),
                            ["textAt"] = new Newtonsoft.Json.Linq.JObject { ["x"] = textPoint.X, ["y"] = textPoint.Y },
                        });
                    }
                    var focused = Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(app.XamlRoot) as Microsoft.UI.Xaml.DependencyObject;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["section"] = page.ShownSection,
                        ["offset"] = Math.Round(scroller.VerticalOffset, 1),
                        ["extent"] = Math.Round(scroller.ExtentHeight, 1),
                        ["viewport"] = Math.Round(scroller.ViewportHeight, 1),
                        ["focused"] = Core.Pages.SettingsPage.Describe(focused),
                        ["focusedRow"] = focused != null ? Core.Pages.SettingsPage.RowOf(focused) : null,
                        ["firstRow"] = first,
                        ["rows"] = rows,
                    };
                })));

            // Opens another window, as File > New window does, and returns its windowId once it is registered.
            methods.Add(new MethodDescriptor("test.window.open", null, "test.window.open/1", async (c, ct) =>
            {
                var before = Core.Services.AutomationWindows.Registry.Snapshot().Select(w => w.WindowId).ToList();
                var first = Core.Services.AutomationWindows.Registry.Snapshot().First();
                // With a file, the window opens with it as one opened from Explorer or restored at start-up does.
                var path = c.Params.OptionalString("path", allowEmpty: false);
                await Core.Services.AutomationWindows.Registry.OnWindowAsync(first.WindowId, _ => Utilities.Common.OpenNewWindow(path != null ? new[] { path } : new string[0], forceNewWindow: true));
                for (var i = 0; i < 200; i++)
                {
                    var added = Core.Services.AutomationWindows.Registry.Snapshot().FirstOrDefault(w => !before.Contains(w.WindowId));
                    if (added != null) return new Newtonsoft.Json.Linq.JObject { ["windowId"] = added.WindowId };
                    await System.Threading.Tasks.Task.Delay(50, ct);
                }
                throw new AutomationException(AutomationErrorKind.editor_not_ready, "no new window registered");
            }));
            // Sets a property of a window's settings view model by name, as its settings page would: also the settings the
            // automation API does not expose.
            methods.Add(new MethodDescriptor("test.settings.set", null, "test.settings.set/1", (c, ct) =>
            {
                var p = c.Params;
                var name = p.RequiredString("name", allowEmpty: false);
                var value = (c.Request.Params as Newtonsoft.Json.Linq.JObject)?["value"];
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(p.RequiredString("windowId"), app =>
                {
                    var property = app.SettingsViewModel.GetType().GetProperty(name) ?? throw Params.Invalid("name", "unknown");
                    property.SetValue(app.SettingsViewModel, value!.ToObject(property.PropertyType));
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // The Markdown file icon (Settings > General, FileTypeIcon): the classes root it writes under instead of the
            // user's ("Software\<root>\Classes" under HKCU; "" back to none, when nothing is written at all), the mode it
            // takes the copy for ("installed", "portable", "store"; "" found as usual), the file Custom... is given in
            // place of the picker's ("" the picker), and with check true the start's check run now (a custom file gone).
            methods.Add(new MethodDescriptor("test.fileIcon.setup", null, "test.fileIcon.setup/1", (c, ct) =>
            {
                var p = c.Params;
                if (p.OptionalString("classesRoot") is { } root) Core.Services.FileTypeIcon.ClassesRootOverride = root == "" ? null : root;
                if (p.OptionalString("mode") is { } mode)
                    Core.Services.FileTypeIcon.ModeOverride = mode == "" ? null : System.Enum.Parse<Core.Utilities.FileTypeMode>(mode, ignoreCase: true);
                if (p.OptionalString("pick") is { } pick) Core.Services.FileTypeIcon.PickOverride = pick == "" ? null : pick;
                var check = p.OptionalBoolean("check", false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(p.RequiredString("windowId"), app =>
                {
                    if (check) Core.Services.FileTypeIcon.CheckAtStart(app.SettingsViewModel);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["mode"] = Core.Services.FileTypeIcon.Mode.ToString(),
                        ["progId"] = Core.Utilities.FileTypeKeys.ProgId(Core.Config.AppName),
                        ["appFolder"] = System.AppContext.BaseDirectory.TrimEnd('\\', '/'),
                        ["exe"] = System.Environment.ProcessPath,
                    };
                });
            }));
            // Reads a property of a window's settings view model by name.
            methods.Add(new MethodDescriptor("test.settings.get", null, "test.settings.get/1", (c, ct) =>
            {
                var p = c.Params;
                var name = p.RequiredString("name", allowEmpty: false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(p.RequiredString("windowId"), app =>
                {
                    var property = app.SettingsViewModel.GetType().GetProperty(name) ?? throw Params.Invalid("name", "unknown");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["value"] = Newtonsoft.Json.Linq.JToken.FromObject(property.GetValue(app.SettingsViewModel)) };
                });
            }));

            // Image upload without its dialogs: an enabled configuration (PowerShell or S3), chosen as Settings > Image >
            // Upload with; returns what was stored, so a test can see that the secret is not there in plain text.
            methods.Add(new MethodDescriptor("test.images.configure", null, "test.images.configure/1", async (c, ct) =>
            {
                var p = c.Params;
                var method = p.OptionalEnum("method", "powershell", "powershell", "s3", "webdav");
                var settings = p.OptionalObject("config") ?? new Newtonsoft.Json.Linq.JObject();
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(p.RequiredString("windowId"), async app =>
                {
                    var upload = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Core.Services.ImageUpload>(app.ServiceProvider);
                    var config = await upload.AddImageUploadConfig((string)settings["name"] ?? "e2e-" + method,
                        method == "s3" ? Core.Enums.ImageUploadMethod.OSS : method == "webdav" ? Core.Enums.ImageUploadMethod.WebDav : Core.Enums.ImageUploadMethod.PowerShell);
                    // A connection saved as Settings > Cloud storage saves one (its secret in the test host's locker), or one
                    // named by its id.
                    var connectionId = (string)settings["connectionId"] ?? "";
                    if (settings["connection"] is Newtonsoft.Json.Linq.JObject saved)
                        connectionId = Core.Services.StorageConnectionStore.Save(null, (string)saved["name"] ?? "", new Typedown.Storage.StorageConnection
                        {
                            Kind = method == "webdav" ? Typedown.Storage.StorageKind.WebDav : Typedown.Storage.StorageKind.S3,
                            Url = (string)saved["url"] ?? "", User = (string)saved["user"] ?? "", Secret = (string)saved["secret"] ?? "",
                            Region = (string)saved["region"] ?? "", PathStyle = (bool?)saved["pathStyle"] ?? false,
                        });
                    var enabledOnCreate = config.IsEnable;
                    config.IsEnable = true;
                    var model = config.LoadUploadConfig();
                    if (model is Core.Models.UploadConfigModels.PowerShellModel ps)
                        ps.Script = (string)settings["script"] ?? ps.Script;
                    else if (model is Core.Models.UploadConfigModels.OSSConfigModel s3)
                    {
                        s3.ServiceURL = (string)settings["endpoint"] ?? "";
                        s3.RegionEndpoint = (string)settings["region"] ?? "";
                        s3.BucketName = (string)settings["bucket"] ?? "";
                        s3.AccessKey = (string)settings["accessKey"] ?? "";
                        s3.SecretKey = (string)settings["secretKey"] ?? "";
                        s3.PathStyle = (bool?)settings["pathStyle"] ?? false;
                        s3.UploadPath = (string)settings["prefix"] ?? "";
                        s3.ExternalURL = (string)settings["publicUrl"] ?? "";
                        s3.ConnectionId = connectionId;
                    }
                    else if (model is Core.Models.UploadConfigModels.WebDavConfigModel dav)
                    {
                        dav.ConnectionId = connectionId;
                        dav.UploadPath = (string)settings["prefix"] ?? "";
                        dav.ExternalURL = (string)settings["publicUrl"] ?? "";
                    }
                    config.StoreUploadConfig(model);
                    await upload.SaveImageUploadConfig(config);
                    app.SettingsViewModel.DefaultImageUploadConfigId = config.Id;
                    // What the configuration holds: the secret must not be there in plain text.
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["id"] = config.Id, ["stored"] = config.Config, ["default"] = upload.DefaultConfig?.Id, ["enabledOnCreate"] = enabledOnCreate, ["connectionId"] = connectionId };
                });
            }));
            // The window's thread kept busy for a while, as a hang would (the UI watchdog's test, PR36): returns when done.
            methods.Add(new MethodDescriptor("test.ui.block", null, "test.ui.block/1", (c, ct) =>
            {
                var ms = (int)(c.Params.OptionalInteger("ms") ?? 3000);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Utilities.Log.Debug("test: the window's thread blocked on purpose for " + ms + " ms");
                    System.Threading.Thread.Sleep(ms);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["blocked"] = ms };
                });
            }));
            // The work counted so far (Core.Utilities.WorkCount), read off the window's thread: it answers while that thread
            // is held (test.ui.block). The cases measure by the difference before and after what they do.
            methods.Add(new MethodDescriptor("test.work.counts", null, "test.work.counts/1", (c, ct) =>
            {
                var counts = new Newtonsoft.Json.Linq.JObject();
                foreach (var pair in Core.Utilities.WorkCount.All()) counts[pair.Key] = pair.Value;
                return System.Threading.Tasks.Task.FromResult((Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["counts"] = counts, ["pid"] = System.Environment.ProcessId });
            }));
            // The image upload configurations as stored, and the saved connections (Settings > Cloud storage) without
            // their secrets - whether each has one in the locker, and when asked, whether it is the one given; "move" first
            // moves the S3 uploads' own fields over to saved connections as the first start does; "remove" forgets the
            // connections named (a case's own, at its end).
            methods.Add(new MethodDescriptor("test.images.state", null, "test.images.state/1", async (c, ct) =>
            {
                var p = c.Params;
                var move = p.OptionalBoolean("move", false);
                var remove = p.OptionalStringArray("remove") ?? System.Array.Empty<string>();
                var secretIs = p.OptionalString("secretIs");
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(p.RequiredString("windowId"), async app =>
                {
                    var result = new Newtonsoft.Json.Linq.JObject();
                    if (move)
                    {
                        var (moved, failed) = await Core.Services.ImageUpload.MoveToSavedConnectionsAsync();
                        result["moved"] = moved;
                        result["failed"] = failed;
                    }
                    foreach (var id in remove) Core.Services.StorageConnectionStore.Remove(id);
                    var upload = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Core.Services.ImageUpload>(app.ServiceProvider);
                    await upload.UpdateImageUploadConfigs();
                    result["configs"] = new Newtonsoft.Json.Linq.JArray(upload.ImageUploadConfigs.Select(x => new Newtonsoft.Json.Linq.JObject
                    {
                        ["id"] = x.Id, ["name"] = x.Name, ["method"] = x.Method.ToString(), ["config"] = x.Config,
                    }));
                    result["connections"] = new Newtonsoft.Json.Linq.JArray(Core.Services.StorageConnectionStore.All().Select(e =>
                    {
                        var secret = Core.Services.StorageConnectionStore.Get(e.Id)?.Connection.Secret ?? "";
                        var o = new Newtonsoft.Json.Linq.JObject
                        {
                            ["id"] = e.Id, ["name"] = e.Name, ["kind"] = e.Connection.Kind.ToString(), ["url"] = e.Connection.Url, ["user"] = e.Connection.User,
                            ["region"] = e.Connection.Region, ["pathStyle"] = e.Connection.PathStyle, ["hasSecret"] = secret.Length > 0,
                        };
                        if (secretIs != null) o["secretIs"] = secret == secretIs;
                        return o;
                    }));
                    return (Newtonsoft.Json.Linq.JToken?)result;
                });
            }));
            // What a drop, paste or pick of image files does: each through the local image setting, inserted together.
            methods.Add(new MethodDescriptor("test.images.insert", null, "test.images.insert/1", async (c, ct) =>
            {
                var paths = c.Params.OptionalStringArray("paths") ?? throw Params.Invalid("paths", "required");
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    await app.EditorViewModel.InsertLocalImagesAsync(paths.ToList());
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // A picture file pasted as a bitmap (a screenshot on the clipboard): the clipboard image action's result, the
            // address the editor would insert - without the clipboard itself, which other programs on the machine share.
            methods.Add(new MethodDescriptor("test.images.paste", null, "test.images.paste/1", async (c, ct) =>
            {
                var path = c.Params.RequiredString("path", allowEmpty: false);
                var file = await System.WindowsRuntimeSystemExtensions.AsTask(global::Windows.Storage.StorageFile.GetFileFromPathAsync(path));
                var image = new Utilities.ClipboardImage(global::Windows.Storage.Streams.RandomAccessStreamReference.CreateFromFile(file));
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var action = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Core.Services.ImageAction>(app.ServiceProvider);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["address"] = await action.DoClipboardAction(image) };
                });
            }));
            // A theme picked as the View menu picks it (a custom theme brings its base light/dark along), and what the
            // window then draws with.
            methods.Add(new MethodDescriptor("test.theme.apply", null, "test.theme.apply/1", async (c, ct) =>
            {
                var id = c.Params.OptionalString("customTheme") ?? "";
                var builtIn = c.Params.OptionalEnum("builtIn", "Default", "Default", "Light", "Dark", "Black");
                return await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    if (id.Length > 0)
                        app.SettingsViewModel.ApplyCustomTheme(Core.Utilities.ThemeFiles.Find(id) ?? throw Params.Invalid("customTheme", "unknown"));
                    else
                        app.SettingsViewModel.ApplyBuiltInTheme((Core.Enums.AppTheme)System.Enum.Parse(typeof(Core.Enums.AppTheme), builtIn));
                    var root = app.XamlRoot?.Content as global::Microsoft.UI.Xaml.FrameworkElement;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["appTheme"] = app.SettingsViewModel.AppTheme.ToString(), ["actualTheme"] = root?.ActualTheme.ToString() };
                });
            }));
            // View > Theme: the entries it shows, after clicking its "Reload themes" item when asked (through the item's
            // automation peer, as an assistive tool would).
            methods.Add(new MethodDescriptor("test.theme.menu", null, "test.theme.menu/1", (c, ct) =>
            {
                var click = c.Params.OptionalBoolean("reload", false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Controls.EditorControls.MenuBarItems.ViewItem? view = null;
                    void Find(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (view != null || node == null) return;
                        if (node is Core.Controls.EditorControls.MenuBarItems.ViewItem v) { view = v; return; }
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                            Find(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    Find(app.XamlRoot?.Content as global::Microsoft.UI.Xaml.DependencyObject);
                    if (view == null) throw new AutomationException(AutomationErrorKind.editor_not_ready, "no View menu in this window");
                    var (entries, reload) = view.ThemeMenu();
                    if (click && reload != null)
                        ((global::Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)new global::Microsoft.UI.Xaml.Automation.Peers.MenuFlyoutItemAutomationPeer(reload)).Invoke();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["entries"] = new Newtonsoft.Json.Linq.JArray(entries), ["reload"] = reload?.Text, ["folder"] = Core.Utilities.ThemeFiles.Folder,
                        ["actualTheme"] = (app.XamlRoot?.Content as global::Microsoft.UI.Xaml.FrameworkElement)?.ActualTheme.ToString() };
                });
            }));
            // The next loads of the window's editor come back rewritten, as a load that did not keep the text did once.
            methods.Add(new MethodDescriptor("test.editor.rewriteLoads", null, "test.editor.rewriteLoads/1", (c, ct) =>
            {
                var count = (int)(c.Params.OptionalInteger("count") ?? 1);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    app.EditorViewModel.RewriteLoadsForTest = count;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // Presses a button of the dialog open in the window (primary, secondary or close), as a click would; the
            // button's text back, with the dialog's title and its message when they are text. A test finding it through
            // UI Automation found the window's own close button first.
            methods.Add(new MethodDescriptor("test.dialog.press", null, "test.dialog.press/1", (c, ct) =>
            {
                // "none": nothing pressed - the open dialog's title, message and default button, for a case that presses a
                // real key on it (Enter does what the default button does).
                var which = c.Params.OptionalEnum("button", "close", "primary", "secondary", "close", "none");
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Controls.AppContentDialog? dialog = null;
                    void Find(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (node == null) return;
                        if (node is Core.Controls.AppContentDialog d && d.IsLoaded) dialog = d;
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                            Find(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    Find(app.XamlRoot?.Content as global::Microsoft.UI.Xaml.DependencyObject);
                    if (dialog == null) throw new AutomationException(AutomationErrorKind.editor_not_ready, "no dialog is open in this window");
                    if (which == "none")
                        return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                        {
                            ["title"] = dialog.Title as string,
                            ["content"] = dialog.Content as string,
                            ["defaultButton"] = dialog.DefaultButton.ToString().ToLowerInvariant(),
                            ["primary"] = dialog.PrimaryButtonText,
                            ["secondary"] = dialog.SecondaryButtonText,
                            ["close"] = dialog.CloseButtonText,
                        };
                    var button = which == "primary" ? dialog.PrimaryButton : which == "secondary" ? dialog.SecondaryButton : dialog.CloseButton;
                    if (button == null || button.Visibility != global::Microsoft.UI.Xaml.Visibility.Visible || !button.IsEnabled)
                        throw new AutomationException(AutomationErrorKind.editor_not_ready, $"the dialog has no {which} button to press");
                    ((global::Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)new global::Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(button)).Invoke();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["pressed"] = button.Content?.ToString(),
                        ["title"] = dialog.Title as string,
                        ["content"] = dialog.Content as string,
                    };
                });
            }));
            // Settings > Image > Insert web image: kept on the web ("none"), copied to a folder ("copy", relative to the
            // document) or uploaded ("upload").
            methods.Add(new MethodDescriptor("test.images.webAction", null, "test.images.webAction/1", (c, ct) =>
            {
                var action = c.Params.OptionalEnum("action", "none", "none", "copy", "upload");
                var path = c.Params.OptionalString("path");
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    app.SettingsViewModel.InsertWebImageAction = action == "copy" ? Core.Enums.InsertImageAction.CopyToPath
                        : action == "upload" ? Core.Enums.InsertImageAction.Upload : Core.Enums.InsertImageAction.None;
                    if (path != null) app.SettingsViewModel.InsertWebImageCopyPath = path;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // Text and HTML pasted into the window's active document as from the clipboard (the paste after the clipboard
            // is read: the page converts the HTML, then web pictures go as the setting above says); answers once done.
            methods.Add(new MethodDescriptor("test.paste.html", null, "test.paste.html/1", async (c, ct) =>
            {
                var html = c.Params.RequiredString("html", allowEmpty: false);
                var text = c.Params.OptionalString("text") ?? "";
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    await app.EditorViewModel.PasteTextAsync("normal", text, html);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // The window's editor messages with a handler that throws on the first one: how many each of two handlers got
            // of two messages (a handler that threw was detached for good, and the message went no further).
            methods.Add(new MethodDescriptor("test.events.throwingHandler", null, "test.events.throwingHandler/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var center = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetService<Core.Services.EventCenter>(app.ServiceProvider);
                    int throwing = 0, other = 0;
                    var name = "E2E.Probe." + System.Guid.NewGuid().ToString("N");
                    using (System.ObservableExtensions.Subscribe(center.GetObservable<object>(name), _ => { throwing++; if (throwing == 1) throw new System.InvalidOperationException("e2e: a handler that throws"); }))
                    using (System.ObservableExtensions.Subscribe(center.GetObservable<object>(name), _ => other++))
                    {
                        try { center.EmitEvent(name, null); } catch (System.Exception ex) { Core.Utilities.Log.Debug($"e2e: the message failed: {ex.Message}"); }
                        try { center.EmitEvent(name, null); } catch (System.Exception ex) { Core.Utilities.Log.Debug($"e2e: the message failed: {ex.Message}"); }
                    }
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["throwing"] = throwing, ["other"] = other };
                })));
            // An exception out of an event handler XAML calls (a timer's, as a click handler's would be): the process stays
            // (it ended the app), and the exception is in the log.
            methods.Add(new MethodDescriptor("test.app.throwUnhandled", null, "test.app.throwUnhandled/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var timer = new global::Microsoft.UI.Xaml.DispatcherTimer { Interval = System.TimeSpan.FromMilliseconds(50) };
                    timer.Tick += (_, _) =>
                    {
                        timer.Stop();
                        throw new System.InvalidOperationException("e2e: an exception nothing catches, out of an event handler");
                    };
                    timer.Start();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                })));
            // The popups open in a window (menus, flyouts, a number box's buttons...), by the type of what they show.
            methods.Add(new MethodDescriptor("test.window.popups", null, "test.window.popups/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var open = app.XamlRoot == null ? new System.Collections.Generic.List<string>()
                        : global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(app.XamlRoot).Select(p => p.Child?.GetType().Name ?? "empty").ToList();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["popups"] = new Newtonsoft.Json.Linq.JArray(open) };
                })));
            // The language tag of each open popup, of what it shows and of the texts in it (FrameworkElement.Language, as
            // inherited): WinUI picks the Chinese fallback font by it, and a menu made under another language kept that
            // one's after switching back (LG02).
            methods.Add(new MethodDescriptor("test.window.popupLanguages", null, "test.window.popupLanguages/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var popups = new Newtonsoft.Json.Linq.JArray();
                    if (app.XamlRoot != null)
                        foreach (var popup in global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetOpenPopupsForXamlRoot(app.XamlRoot))
                        {
                            var texts = new Newtonsoft.Json.Linq.JArray();
                            void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
                            {
                                if (node is global::Microsoft.UI.Xaml.Controls.TextBlock block && !string.IsNullOrEmpty(block.Text))
                                    texts.Add(new Newtonsoft.Json.Linq.JObject { ["text"] = block.Text, ["language"] = block.Language });
                                var count = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node);
                                for (var i = 0; i < count; i++) Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                            }
                            if (popup.Child != null) Walk(popup.Child);
                            popups.Add(new Newtonsoft.Json.Linq.JObject
                            {
                                ["type"] = popup.Child?.GetType().Name ?? "empty",
                                ["popup"] = popup.Language,
                                ["child"] = (popup.Child as global::Microsoft.UI.Xaml.FrameworkElement)?.Language,
                                ["texts"] = texts,
                            });
                        }
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["popups"] = popups,
                        ["root"] = (app.XamlRoot?.Content as global::Microsoft.UI.Xaml.FrameworkElement)?.Language,
                        ["interface"] = Core.Utilities.Locale.ElementLanguage,
                    };
                })));
            // The running E2E case and its purpose, shown in every window's title after the test host's marker (label
            // empty: none). Not tied to a window: a case sets it before it has one.
            methods.Add(new MethodDescriptor("test.app.caseLabel", null, "test.app.caseLabel/1", async (c, ct) =>
            {
                Core.ViewModels.UIViewModel.TestCaseLabel = c.Params.OptionalString("label");
                foreach (var window in Core.Services.AutomationWindows.Registry.Snapshot())
                    await Core.Services.AutomationWindows.Registry.OnWindowAsync(window.WindowId, app => { app.UIViewModel.RefreshTitle(); return true; });
                return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
            }));
            // The test host's title markers ("AUTOMATION TEST HOST ·" and the connected client's note) on (show: true)
            // or off in every window, for screenshots that are to look like the app.
            methods.Add(new MethodDescriptor("test.app.titleMarker", null, "test.app.titleMarker/1", (c, ct) =>
            {
                Core.ViewModels.UIViewModel.ShowTestHostMarker = c.Params.OptionalBoolean("show", true);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    foreach (var vm in Core.ViewModels.AppViewModel.GetInstances()) vm.UIViewModel.RefreshTitle();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["title"] = app.UIViewModel.MainWindowTitle };
                });
            }));
            // The window's active document saved as the path, as File > Save as with that file picked (an untitled one's
            // first save too); the path back, or null when it was not saved.
            methods.Add(new MethodDescriptor("test.file.saveAs", null, "test.file.saveAs/1", async (c, ct) =>
            {
                var path = c.Params.RequiredString("path", allowEmpty: false);
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["path"] = await app.FileViewModel.SaveAsTo(path) });
            }));
            // The window's active document's file renamed to the path, as Rename in the folder pane does for the open
            // document; answers whether it was renamed.
            methods.Add(new MethodDescriptor("test.file.rename", null, "test.file.rename/1", (c, ct) =>
            {
                var path = c.Params.RequiredString("path", allowEmpty: false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["renamed"] = app.FileViewModel.RenameFile(path) });
            }));
            // The window's document exported to a file, as File > Export > <type> with that file picked in the save dialog
            // (html or pdf: the first export configuration of that type); answers once the export is asked for, not done.
            methods.Add(new MethodDescriptor("test.export.run", null, "test.export.run/1", async (c, ct) =>
            {
                var type = c.Params.OptionalEnum("type", "html", "html", "pdf");
                var path = c.Params.RequiredString("path", allowEmpty: false);
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var want = type == "pdf" ? Core.Enums.ExportType.PDF : Core.Enums.ExportType.HTML;
                    var exports = app.ServiceProvider.GetService(typeof(Core.Interfaces.IFileExport)) as Core.Interfaces.IFileExport
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "no export service");
                    // A host just started seeds its configurations a moment after the window opens.
                    for (var i = 0; i < 50 && !exports.ExportConfigs.Any(x => x.Type == want); i++)
                    {
                        await System.Threading.Tasks.Task.Delay(100);
                        if (i % 10 == 9) await exports.UpdateExportConfigs();
                    }
                    var config = exports.ExportConfigs.FirstOrDefault(x => x.Type == want)
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, $"no {type} export configuration");
                    app.FileViewModel.ExportTo(config, path);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["config"] = config.Name };
                });
            }));
            // The notice an export leaves (Settings > Export > After export): the file it names, or null when none shows.
            methods.Add(new MethodDescriptor("test.export.notice", null, "test.export.notice/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["path"] = app.UIViewModel.ExportedPath, ["text"] = app.UIViewModel.Notices.FirstOrDefault(n => n.Key == "export")?.Text })));
            // The notices (Services/Notices.cs): the window's cards by key, and the list the status bar's bell opens - newest
            // first, each line's text, document and whether it came without a card - with how many are unread.
            methods.Add(new MethodDescriptor("test.notices.state", null, "test.notices.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var cards = new Newtonsoft.Json.Linq.JArray(app.UIViewModel.Notices.Select(n => n.Key).ToArray());
                    var entries = new Newtonsoft.Json.Linq.JArray(Core.Services.NoticeHistory.Entries.Select(e => new Newtonsoft.Json.Linq.JObject
                    {
                        ["key"] = e.Key, ["text"] = e.Text, ["where"] = e.Where, ["quiet"] = e.Quiet,
                        ["actions"] = new Newtonsoft.Json.Linq.JArray(e.Actions.Select(a => a.AutomationId).ToArray()),
                    }).ToArray());
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["cards"] = cards, ["entries"] = entries, ["unread"] = Core.Services.NoticeHistory.Unread };
                })));
            // A start as administrator (Utilities/ElevatedLaunch): "full" (started so), "uac-off", "not-restarted", "builtin" -
            // the notice the first window shows then, shown in this window now; "false" back to the real token. Its text.
            methods.Add(new MethodDescriptor("test.elevated.notice", null, "test.elevated.notice/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var kind = c.Params.RequiredString("kind");
                    Utilities.ElevatedLaunch.Simulated = kind == "false" ? null : Core.Utilities.ElevatedStart.FromTestName(kind);
                    if (Utilities.ElevatedLaunch.Simulated is { } token)
                    {
                        Utilities.ElevatedLaunch.ShowNoticeAtStart(app, again: true);
                        return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["text"] = Utilities.ElevatedLaunch.NoticeText(token), ["reason"] = Core.Utilities.ElevatedStart.ReasonOf(token).ToString() };
                    }
                    app.UIViewModel.HideNotice("elevated");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["text"] = null };
                })));
            // The hand-over's facts read for a file (its type's program, this app's id, the shell's elevation, the token)
            // and every step of asking Explorer to open it but the last (ShellExecute): what a real elevated start would do.
            methods.Add(new MethodDescriptor("test.elevated.probe", null, "test.elevated.probe/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var path = c.Params.RequiredString("path", allowEmpty: false);
                    var token = Utilities.ElevatedLaunch.ReadToken();
                    var facts = Utilities.ElevatedLaunch.ReadFacts(token, new[] { Environment.ProcessPath ?? "", path });
                    var opened = Utilities.ElevatedLaunch.ShellOpen(path, dryRun: true, out var said);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["token"] = Core.Utilities.ElevatedStart.Describe(token),
                        ["shellElevated"] = facts.ShellElevated,
                        ["ownHandler"] = facts.Files.Count == 1 ? facts.Files[0].OwnHandler : null,
                        ["ownAppId"] = Utilities.ElevatedLaunch.OwnAppUserModelId(),
                        ["decision"] = Core.Utilities.ElevatedStart.Decide(facts).ToString(),
                        ["whyNot"] = Core.Utilities.ElevatedStart.WhyNot(facts),
                        ["shellReached"] = opened,
                        ["shellSaid"] = said,
                    };
                })));
            // The notices list emptied (a case starting from nothing).
            methods.Add(new MethodDescriptor("test.notices.clear", null, "test.notices.clear/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Services.NoticeHistory.Clear();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["cleared"] = true };
                })));
            // The card that the first visual edit may rewrite part of the document shown (FirstEditNotice): its text and the
            // load it is for, or null text when none shows.
            methods.Add(new MethodDescriptor("test.editor.firstEditNotice", null, "test.editor.firstEditNotice/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["text"] = app.UIViewModel.FirstEditNotice, ["loadId"] = app.UIViewModel.FirstEditNoticeLoad, ["currentLoadId"] = app.EditorViewModel.LoadId })));
            // The entries of a window's File > Export submenu, as shown.
            methods.Add(new MethodDescriptor("test.export.menu", null, "test.export.menu/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Controls.EditorControls.MenuBarItems.FileItem? file = null;
                    void Find(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (file != null || node == null) return;
                        if (node is Core.Controls.EditorControls.MenuBarItems.FileItem f) { file = f; return; }
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                            Find(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    Find(app.XamlRoot?.Content as global::Microsoft.UI.Xaml.DependencyObject);
                    if (file == null) throw new AutomationException(AutomationErrorKind.editor_not_ready, "no File menu in this window");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["entries"] = new Newtonsoft.Json.Linq.JArray(file.ExportMenu()) };
                })));
            // Every dialog left open in any window, closed as its close button would: the driver asks before each case, so
            // one case's prompt (an unsaved document's "save?") does not hold the next cases' dialogs back.
            methods.Add(new MethodDescriptor("test.dialogs.dismiss", null, "test.dialogs.dismiss/1", async (c, ct) =>
            {
                var closed = new Newtonsoft.Json.Linq.JArray();
                // And what a dialog of text showed (About's license terms, its open-source notices): a read-only box UI
                // Automation did not find inside the dialog.
                var texts = new Newtonsoft.Json.Linq.JArray();
                foreach (var window in Typedown.Windows.MainWindow.AllWindows.ToList())
                {
                    var done = new System.Threading.Tasks.TaskCompletionSource<bool>();
                    if (!window.DispatcherQueue.TryEnqueueSafe(() =>
                    {
                        try
                        {
                            // A window closing in the meantime has no content to read (0x800710DD, "already closed": WV03 on
                            // hp, 2026-11-04, logged as queued work that threw).
                            if (window.IsGoingAway) return;
                            if (window.Content?.XamlRoot?.Content is global::Microsoft.UI.Xaml.Controls.Panel panel)
                                foreach (var dialog in panel.Children.OfType<Core.Controls.AppContentDialog>().ToList())
                                {
                                    lock (closed) closed.Add(dialog.Title?.ToString() ?? dialog.GetType().Name);
                                    if (dialog.Content is global::Microsoft.UI.Xaml.Controls.TextBox box) lock (texts) texts.Add(box.Text);
                                    dialog.Close();
                                }
                        }
                        finally { done.TrySetResult(true); }
                    })) continue;
                    await System.Threading.Tasks.Task.WhenAny(done.Task, System.Threading.Tasks.Task.Delay(3000));
                }
                return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["closed"] = closed, ["texts"] = texts };
            }));
            // A document closed with its changes let go and nothing asked: a case's clean-up. document.close refuses one with
            // unsaved changes (edited, or untitled with text) and has no "discard": a case's own stayed open for the cases
            // after it (DS02 met MK05's untitled one). Shown, the page's latest text taken in and counted as saved, it closes
            // as the tab's close button closes a saved one; a page that does not answer brings the question after all,
            // answered Don't save. The window's only document makes way for a new empty one first (the window stays, as
            // with document.close); one that is empty and untitled already is left as it is (closed: false).
            methods.Add(new MethodDescriptor("test.document.discard", null, "test.document.discard/1", async (c, ct) =>
            {
                var documentId = c.Params.RequiredString("documentId", allowEmpty: false);
                var found = await Core.Services.AutomationWindows.FindDocumentAsync(documentId)
                    ?? throw new AutomationException(AutomationErrorKind.document_not_found, "no such document");
                var windowId = found.Window.WindowId;
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(windowId, async app =>
                {
                    var tabs = app.TabsViewModel;
                    var file = app.FileViewModel;
                    var editor = app.EditorViewModel;
                    var tab = found.Tab;
                    Newtonsoft.Json.Linq.JToken? Result(bool closed) => new Newtonsoft.Json.Linq.JObject { ["closed"] = closed, ["windowId"] = windowId };
                    if (!tabs.Tabs.Contains(tab)) throw new AutomationException(AutomationErrorKind.document_not_found, "no such document");
                    // A tab of the last session never read: nothing in it, and its close shows and asks nothing.
                    if (tab.Pending && tab != tabs.ActiveTab && tabs.Tabs.Count > 1) return Result(await tabs.CloseTab(tab));
                    if (tabs.Tabs.Count == 1 && tab == tabs.ActiveTab && tabs.IsActiveTabBlank) return Result(false);
                    if (tab != tabs.ActiveTab) await tabs.SwitchTo(tab);
                    if (tab != tabs.ActiveTab || !tabs.Tabs.Contains(tab))
                        throw new AutomationException(AutomationErrorKind.editor_not_ready, "the document could not be shown to be let go");
                    // What the page reports later is then what was saved: it does not turn unsaved again before the close.
                    // Asked as the close asks (keepSource), so the close's own flush brings nothing new.
                    var synced = await editor.WaitForLoadAsync(5000) && await editor.FlushContentAsync(2000, keepSource: true);
                    editor.FileHash = editor.CurrentHash;
                    editor.Saved = true;
                    file.AutoBackup.DeleteBackup(file.FilePath, tab.DocumentId);
                    Core.Utilities.Log.Debug($"test host: {documentId} let go (page {(synced ? "in step" : "not answering")}, {tabs.Tabs.Count} tab(s))");
                    if (tabs.Tabs.Count == 1)
                    {
                        await AnsweringDontSave(app, async () => { await file.NewDocumentAsync(); return true; });
                        if (tabs.Tabs.Count == 1) throw new AutomationException(AutomationErrorKind.editor_not_ready, "no new document came to take the place of the window's only one");
                    }
                    return Result(await AnsweringDontSave(app, () => tabs.CloseTab(tab)));
                });
            }));
            // The open dialog's colours and the custom theme's, to tell whether the dialog wears the theme.
            methods.Add(new MethodDescriptor("test.dialog.colours", null, "test.dialog.colours/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    // The dialog showing now: loaded and visible. One left in the window's grid after it closed (it is
                    // taken out only when closed loaded) is counted, not read.
                    var all = (app.XamlRoot?.Content as global::Microsoft.UI.Xaml.Controls.Panel)?.Children.OfType<Core.Controls.AppContentDialog>().ToList()
                        ?? new System.Collections.Generic.List<Core.Controls.AppContentDialog>();
                    var dialog = all.LastOrDefault(d => d.IsLoaded && d.Visibility == global::Microsoft.UI.Xaml.Visibility.Visible);
                    string Colour(global::Microsoft.UI.Xaml.Media.Brush brush) => (brush as global::Microsoft.UI.Xaml.Media.SolidColorBrush)?.Color.ToString();
                    var theme = Core.Utilities.ThemeFiles.Find(app.SettingsViewModel?.CustomTheme);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["open"] = dialog != null,
                        ["inGrid"] = all.Count,
                        ["background"] = Colour(dialog?.Background),
                        ["foreground"] = Colour(dialog?.Foreground),
                        ["border"] = Colour(dialog?.BorderBrush),
                        ["theme"] = app.SettingsViewModel?.CustomTheme,
                        ["themeSurface"] = Colour(Core.Utilities.ThemeFiles.Brush(theme?.Surface) ?? Core.Utilities.ThemeFiles.Brush(theme?.Background)),
                        ["themeForeground"] = Colour(Core.Utilities.ThemeFiles.Brush(theme?.Foreground) ?? Core.Utilities.ThemeFiles.Readable(theme?.Surface ?? theme?.Background)),
                    };
                })));
            // The jump a click on an outline heading makes (EditorViewModel.JumpBySlug), to the heading block `slug` (HJ03).
            methods.Add(new MethodDescriptor("test.outline.jump", null, "test.outline.jump/1", (c, ct) =>
            {
                var slug = c.Params.RequiredString("slug", allowEmpty: false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    app.EditorViewModel.JumpBySlug(slug);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                });
            }));
            // The outline's expansion as the tree holds it (its nodes) and as the model holds it, row by row: the two
            // disagreeing after a tab switch is how a heading's children came to be hidden with nobody collapsing it.
            methods.Add(new MethodDescriptor("test.outline.state", null, "test.outline.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    Core.Controls.SidePanelControls.Pages.TocPage page = null;
                    void Find(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (page != null || node == null) return;
                        if (node is Core.Controls.SidePanelControls.Pages.TocPage p) { page = p; return; }
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                            Find(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    Find(app.XamlRoot?.Content as global::Microsoft.UI.Xaml.DependencyObject);
                    var tree = page?.FindName("TreeView") as global::Microsoft.UI.Xaml.Controls.TreeView;
                    var rows = new Newtonsoft.Json.Linq.JArray();
                    var nodes = new System.Collections.Generic.Dictionary<Core.Models.TocTreeItem, global::Microsoft.UI.Xaml.Controls.TreeViewNode>();
                    void Nodes(System.Collections.Generic.IList<global::Microsoft.UI.Xaml.Controls.TreeViewNode> list)
                    {
                        foreach (var n in list)
                        {
                            if (n.Content is Core.Models.TocTreeItem item) nodes[item] = n;
                            Nodes(n.Children);
                        }
                    }
                    if (tree != null) Nodes(tree.RootNodes);
                    void Model(Core.Models.TocTreeItem parent, int depth)
                    {
                        foreach (var item in parent.Children)
                        {
                            nodes.TryGetValue(item, out var n);
                            rows.Add(new Newtonsoft.Json.Linq.JObject
                            {
                                ["name"] = item.TocItem?.Content, ["depth"] = depth, ["children"] = item.Children.Count,
                                ["model"] = item.IsExpanded, ["node"] = n == null ? null : (Newtonsoft.Json.Linq.JToken)n.IsExpanded,
                                ["nodeChildren"] = n?.Children.Count,
                                // Marked as the current heading: in the model, and in the tree the pane shows (OL03).
                                ["selected"] = item.TocItem?.IsSelected == true, ["marked"] = n != null && tree.SelectedNode == n,
                            });
                            Model(item, depth + 1);
                        }
                    }
                    var toc = app.EditorViewModel?.Toc;
                    if (toc != null) Model(toc, 1);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["pane"] = page != null, ["tree"] = tree != null, ["autoExpand"] = app.SettingsViewModel?.TocAutoExpand, ["rows"] = rows,
                        // The rows the pane shows at its top level, apart from the model: a pane left with another
                        // document's rows (OL06) shows them though the model was emptied.
                        ["shown"] = tree?.RootNodes.Count,
                    };
                })));
            // The colours a custom theme changes around the editor, as they are now: the line between the side pane and
            // the editor, the side pane, the menu bar and the status bar. A theme switched off has to put back what the
            // built-in theme draws (TH06).
            methods.Add(new MethodDescriptor("test.theme.chrome", null, "test.theme.chrome/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    string Colour(global::Microsoft.UI.Xaml.Media.Brush brush) => brush switch
                    {
                        null => "none",
                        global::Microsoft.UI.Xaml.Media.SolidColorBrush solid => solid.Color.ToString() + (solid.Opacity < 1 ? $"@{solid.Opacity:0.##}" : ""),
                        _ => brush.GetType().Name,
                    };
                    var found = new Newtonsoft.Json.Linq.JObject();
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (node is global::Microsoft.UI.Xaml.FrameworkElement fe)
                        {
                            if (fe.Name == "SplitterLine" && fe is global::Microsoft.UI.Xaml.Controls.Border line) found["splitter"] = Colour(line.Background);
                            if (fe is Core.Controls.StatusBar status && status.FindName("RootGrid") is global::Microsoft.UI.Xaml.Controls.Panel statusGrid) found["statusBar"] = Colour(statusGrid.Background);
                            if (fe is Core.Controls.MenuBar menu && menu.FindName("RootGrid") is global::Microsoft.UI.Xaml.Controls.Panel menuGrid) found["menuBar"] = Colour(menuGrid.Background);
                            if (fe.Name == "LeftPane" && fe is global::Microsoft.UI.Xaml.Controls.Control pane) { found["sidePane"] = Colour(pane.Background); found["sidePaneText"] = Colour(pane.Foreground); }
                        }
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++) Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    if (app.XamlRoot?.Content is global::Microsoft.UI.Xaml.DependencyObject root) Walk(root);
                    return (Newtonsoft.Json.Linq.JToken?)found;
                })));
            // The colours the side pane marks what is chosen with: every selection indicator drawn in it (the bar under
            // Files/Outline, the pill of each outline and folder-tree row), by where it is, with its fill.
            methods.Add(new MethodDescriptor("test.pane.accent", null, "test.pane.accent/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var found = new Newtonsoft.Json.Linq.JArray();
                    string Where(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        for (; node != null; node = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
                        {
                            if (node is Core.Controls.SidePanelControls.Pages.TocPage) return "outline";
                            if (node is Core.Controls.SidePanelControls.Pages.FolderPage) return "folder";
                            if (node is Microsoft.UI.Xaml.Controls.NavigationViewItem) return "tabs";
                        }
                        return "other";
                    }
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (node is global::Microsoft.UI.Xaml.Shapes.Shape shape && shape.Name.Contains("SelectionIndicator"))
                        {
                            // What a wrong colour comes from: the mark's ancestors, whether its brush is the shared accent
                            // brush, and the row it belongs to.
                            var chain = new System.Collections.Generic.List<string>();
                            string row = null;
                            for (var up = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node); up != null && chain.Count < 8; up = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(up))
                            {
                                chain.Add(up.GetType().Name);
                                if (row == null && up is global::Microsoft.UI.Xaml.Controls.ContentControl item && item.GetType().Name.EndsWith("Item")) row = item.Content?.ToString() ?? item.DataContext?.ToString();
                            }
                            global::Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue("TreeViewItemSelectionIndicatorForeground", out var shared);
                            found.Add(new Newtonsoft.Json.Linq.JObject
                            {
                                ["where"] = Where(node), ["name"] = shape.Name, ["fill"] = (shape.Fill as global::Microsoft.UI.Xaml.Media.SolidColorBrush)?.Color.ToString(),
                                ["shared"] = ReferenceEquals(shape.Fill, shared), ["opacity"] = shape.Opacity, ["visible"] = shape.Visibility.ToString(),
                                ["row"] = row, ["chain"] = string.Join(" < ", chain),
                            });
                        }
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                            Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
                    }
                    Walk(app.XamlRoot?.Content as global::Microsoft.UI.Xaml.DependencyObject);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["indicators"] = found };
                })));
            // The last events an edition hears of around the writing (EditionHooks.Activity), oldest first: kind, mode,
            // document and path (AC01).
            var activity = new System.Collections.Generic.List<Newtonsoft.Json.Linq.JObject>();
            Core.Utilities.EditionHooks.Activity += report =>
            {
                lock (activity)
                {
                    activity.Add(new Newtonsoft.Json.Linq.JObject
                    {
                        ["kind"] = report.Kind.ToString(), ["mode"] = report.Mode, ["documentId"] = report.DocumentId,
                        ["path"] = report.Path, ["oldPath"] = report.OldPath, ["focus"] = report.FocusMode, ["typewriter"] = report.Typewriter,
                    });
                    if (activity.Count > 200) activity.RemoveAt(0);
                }
            };
            // The last events EditionHooks.Activity raised, oldest first (kind, mode, document, path, the old path of a
            // rename); with clear, forgets them after answering (AC01).
            methods.Add(new MethodDescriptor("test.activity.recent", null, "test.activity.recent/1", (c, ct) =>
            {
                lock (activity)
                {
                    var all = new Newtonsoft.Json.Linq.JArray(activity.ToArray());
                    if (c.Params.OptionalBoolean("clear", false)) activity.Clear();
                    return System.Threading.Tasks.Task.FromResult((Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["events"] = all });
                }
            }));
            // How an element of the window is drawn, by its x:Name: it and every element under it, with what decides whether
            // it shows (its opacity and its composition visual's, visibility, size, theme, colours). For a control seen
            // gone from the page while still there (TX01).
            methods.Add(new MethodDescriptor("test.element.dump", null, "test.element.dump/1", (c, ct) =>
            {
                var name = c.Params.RequiredString("name", allowEmpty: false);
                return Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    string Colour(global::Microsoft.UI.Xaml.Media.Brush brush) => brush switch
                    {
                        null => null,
                        global::Microsoft.UI.Xaml.Media.SolidColorBrush solid => solid.Color.ToString() + (solid.Opacity < 1 ? "@" + solid.Opacity : ""),
                        _ => brush.GetType().Name,
                    };
                    global::Microsoft.UI.Xaml.FrameworkElement Find(global::Microsoft.UI.Xaml.DependencyObject node)
                    {
                        if (node is global::Microsoft.UI.Xaml.FrameworkElement fe && fe.Name == name) return fe;
                        for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                            if (Find(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i)) is { } found) return found;
                        return null;
                    }
                    var root = app.XamlRoot?.Content ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the window has no content");
                    var element = Find(root) ?? throw Params.Invalid("name", "not in the window");
                    var lines = new Newtonsoft.Json.Linq.JArray();
                    void Walk(global::Microsoft.UI.Xaml.DependencyObject node, int depth)
                    {
                        if (node is global::Microsoft.UI.Xaml.FrameworkElement fe)
                        {
                            var visual = global::Microsoft.UI.Xaml.Hosting.ElementCompositionPreview.GetElementVisual(fe);
                            var brush = fe switch
                            {
                                global::Microsoft.UI.Xaml.Controls.Control control => $"fg {Colour(control.Foreground)} bg {Colour(control.Background)}",
                                global::Microsoft.UI.Xaml.Controls.Border border => $"bg {Colour(border.Background)} line {Colour(border.BorderBrush)}",
                                global::Microsoft.UI.Xaml.Controls.Panel panel => $"bg {Colour(panel.Background)}",
                                global::Microsoft.UI.Xaml.Controls.TextBlock text => $"fg {Colour(text.Foreground)} '{text.Text}'",
                                global::Microsoft.UI.Xaml.Controls.ContentPresenter presenter => $"fg {Colour(presenter.Foreground)} bg {Colour(presenter.Background)}",
                                global::Microsoft.UI.Xaml.Shapes.Shape shape => $"fill {Colour(shape.Fill)} stroke {Colour(shape.Stroke)}",
                                _ => "",
                            };
                            lines.Add($"{new string(' ', depth * 2)}{fe.GetType().Name}#{fe.Name} op {fe.Opacity} visual op {visual.Opacity} {fe.Visibility} {fe.ActualWidth:0}x{fe.ActualHeight:0} theme {fe.ActualTheme}/{fe.RequestedTheme} {brush}");
                        }
                        if (depth < 14)
                            for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                                Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), depth + 1);
                    }
                    Walk(element, 0);
                    var states = new Newtonsoft.Json.Linq.JArray();
                    if (global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(element) > 0
                        && global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(element, 0) is global::Microsoft.UI.Xaml.FrameworkElement templateRoot)
                        foreach (var group in global::Microsoft.UI.Xaml.VisualStateManager.GetVisualStateGroups(templateRoot))
                            states.Add($"{group.Name}: {group.CurrentState?.Name}");
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["tree"] = lines, ["states"] = states };
                });
            }));
            // The accent the standard controls draw with, as they draw it: a switch turned on, an accent button (the
            // dialogs' default button has its style) and a ticked check box are put up in a popup over the window, their
            // colours read from what WinUI drew, and taken down again. The settings and the dialogs stayed the system
            // blue under every theme (TH07).
            methods.Add(new MethodDescriptor("test.theme.controls", null, "test.theme.controls/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    string Colour(global::Microsoft.UI.Xaml.Media.Brush brush) => brush switch
                    {
                        null => null,
                        global::Microsoft.UI.Xaml.Media.SolidColorBrush solid => solid.Color.ToString(),
                        _ => brush.GetType().Name,
                    };
                    var toggle = new global::Microsoft.UI.Xaml.Controls.ToggleSwitch { IsOn = true };
                    var button = new global::Microsoft.UI.Xaml.Controls.Button { Content = "Accent" };
                    button.Style = (global::Microsoft.UI.Xaml.Style)global::Microsoft.UI.Xaml.Application.Current.Resources["AccentButtonStyle"];
                    var check = new global::Microsoft.UI.Xaml.Controls.CheckBox { IsChecked = true, Content = "Check" };
                    var panel = new global::Microsoft.UI.Xaml.Controls.StackPanel { Children = { toggle, button, check } };
                    var popup = new global::Microsoft.UI.Xaml.Controls.Primitives.Popup { XamlRoot = app.XamlRoot, Child = panel };
                    popup.IsOpen = true;
                    try
                    {
                        await System.Threading.Tasks.Task.Delay(600, ct);
                        var parts = new Newtonsoft.Json.Linq.JObject();
                        void Walk(global::Microsoft.UI.Xaml.DependencyObject node, string owner)
                        {
                            if (node is global::Microsoft.UI.Xaml.FrameworkElement fe && !string.IsNullOrEmpty(fe.Name))
                            {
                                var fill = node switch
                                {
                                    global::Microsoft.UI.Xaml.Shapes.Shape shape => Colour(shape.Fill),
                                    global::Microsoft.UI.Xaml.Controls.Border border => Colour(border.Background),
                                    global::Microsoft.UI.Xaml.Controls.Grid grid => Colour(grid.Background),
                                    global::Microsoft.UI.Xaml.Controls.ContentPresenter presenter => Colour(presenter.Background),
                                    _ => null,
                                };
                                if (fill != null && fe.Opacity > 0) parts[$"{owner}.{fe.Name}"] = fill;
                            }
                            for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                                Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i), owner);
                        }
                        Walk(toggle, "toggle");
                        Walk(check, "check");
                        return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                        {
                            ["accentBrushes"] = Core.Utilities.AppAccent.BrushCount,
                            ["current"] = Core.Utilities.AppAccent.Current?.ToString(),
                            ["button"] = Colour(button.Background),
                            ["buttonText"] = Colour(button.Foreground),
                            ["parts"] = parts,
                        };
                    }
                    finally
                    {
                        popup.IsOpen = false;
                    }
                })));
            // File > Upload local images on the window's active document, without its dialogs; returns the result, and as
            // Outside the picture files its first dialog would list (outside the document's folder).
            methods.Add(new MethodDescriptor("test.images.uploadAll", null, "test.images.uploadAll/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var batch = new Core.Services.ImageBatchUpload(app);
                    var outside = batch.FilesOutsideDocumentFolder(await batch.LocalImagesOfActiveDocumentAsync());
                    var result = Newtonsoft.Json.Linq.JObject.FromObject(await batch.RunAsync(null, ct));
                    result["Outside"] = new Newtonsoft.Json.Linq.JArray(outside);
                    return (Newtonsoft.Json.Linq.JToken?)result;
                })));
            AddHomeMethods(methods);
        }

        // Work on a window's thread that may ask whether to save (a tab closed, a new document in the only one's place),
        // the question answered Don't save when it comes (test.document.discard lets the changes go). Any other dialog is
        // left alone: given up on after 15 s, its title said.
        private static async System.Threading.Tasks.Task<bool> AnsweringDontSave(Core.ViewModels.AppViewModel app, Func<System.Threading.Tasks.Task<bool>> work)
        {
            var question = Core.Utilities.Locale.GetDialogString("AsKToSaveTitle");
            var answered = new System.Collections.Generic.HashSet<Core.Controls.AppContentDialog>();
            System.Collections.Generic.List<Core.Controls.AppContentDialog> Shown() =>
                (app.XamlRoot?.Content as global::Microsoft.UI.Xaml.Controls.Panel)?.Children.OfType<Core.Controls.AppContentDialog>()
                    .Where(d => d.IsLoaded && d.Visibility == global::Microsoft.UI.Xaml.Visibility.Visible).ToList()
                ?? new System.Collections.Generic.List<Core.Controls.AppContentDialog>();
            var running = work();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!running.IsCompleted && clock.ElapsedMilliseconds < 15000)
            {
                await System.Threading.Tasks.Task.WhenAny(running, System.Threading.Tasks.Task.Delay(100));
                if (running.IsCompleted) break;
                foreach (var dialog in Shown().Where(d => d.Title as string == question && !answered.Contains(d)))
                {
                    if (dialog.SecondaryButton is not { IsEnabled: true } dontSave || dontSave.Visibility != global::Microsoft.UI.Xaml.Visibility.Visible) continue;
                    answered.Add(dialog);
                    Core.Utilities.Log.Debug("test host: asked whether to save a document let go: Don't save");
                    ((global::Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)new global::Microsoft.UI.Xaml.Automation.Peers.ButtonAutomationPeer(dontSave)).Invoke();
                }
            }
            if (!running.IsCompleted)
                throw new AutomationException(AutomationErrorKind.editor_not_ready, "not done within 15 s; dialogs open: "
                    + string.Join(", ", Shown().Select(d => d.Title?.ToString() ?? d.GetType().Name)));
            return await running;
        }

        // The first element of the type in the window's tree (a menu bar item, the folder pane, the home page).
        private static T? FindInWindow<T>(Core.ViewModels.AppViewModel app) where T : class
        {
            T? found = null;
            void Walk(global::Microsoft.UI.Xaml.DependencyObject node)
            {
                if (found != null || node == null) return;
                if (node is T hit) { found = hit; return; }
                for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(node); i++)
                    Walk(global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(node, i));
            }
            Walk(app.XamlRoot?.Content as global::Microsoft.UI.Xaml.DependencyObject);
            return found;
        }

        // Recent files and folders, favourites, the folder pane's root and the home page (docs/todo.md, 2026-10-14).
        private static void AddHomeMethods(MethodTable methods)
        {
            // The entries of a window's File > Open recent menu as it builds them: kind (file, folder), text, path and
            // whether the entry is greyed out (its file or folder is not there, looked at afresh).
            methods.Add(new MethodDescriptor("test.recent.menu", null, "test.recent.menu/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    Core.Utilities.PathProbe.Forget();
                    var file = FindInWindow<Core.Controls.EditorControls.MenuBarItems.FileItem>(app)
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "no File menu in this window");
                    var entries = new Newtonsoft.Json.Linq.JArray();
                    foreach (var (kind, text, path, missing) in await file.RecentMenuAsync())
                        entries.Add(new Newtonsoft.Json.Linq.JObject { ["kind"] = kind, ["text"] = text, ["path"] = path, ["missing"] = missing });
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["entries"] = entries };
                })));
            // The recent lists emptied as their menu entries and the settings button do: what = files, folders or all.
            methods.Add(new MethodDescriptor("test.recent.clear", null, "test.recent.clear/1", async (c, ct) =>
            {
                var what = c.Params.OptionalEnum("what", "all", "all", "files", "folders");
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    var history = app.ServiceProvider.GetService(typeof(Core.Services.AccessHistory)) as Core.Services.AccessHistory
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "no history service");
                    if (what != "folders") await history.ClearFileHistory();
                    if (what != "files") await history.ClearFolderHistory();
                    Core.Utilities.PathProbe.Forget();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["files"] = new Newtonsoft.Json.Linq.JArray(history.FileRecentlyOpened),
                        ["folders"] = new Newtonsoft.Json.Linq.JArray(history.FolderRecentlyOpened),
                    };
                });
            }));
            // The folder pane: the root its tree shows (null when the pane is not loaded), the window's work folder and
            // whether it was chosen (Open folder, a recent folder, the pane's navigation) rather than following the document.
            methods.Add(new MethodDescriptor("test.folder.state", null, "test.folder.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var page = FindInWindow<Core.Controls.SidePanelControls.Pages.FolderPage>(app);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["root"] = page?.WorkFolderExplorerItem?.FullPath,
                        // The root's rows as shown (the watcher's changes in, HU03), and whether that tree is the one shown before.
                        ["rowCount"] = page?.WorkFolderExplorerItem?.Children.Count,
                        ["treeId"] = page?.WorkFolderExplorerItem == null ? null : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(page.WorkFolderExplorerItem),
                        ["workFolder"] = app.FileViewModel.WorkFolder,
                        ["explicit"] = app.FileViewModel.WorkFolderIsExplicit,
                        ["paneOpen"] = app.SettingsViewModel.SidePaneOpen,
                        // The rows outlined as a menu's (one at most, while a menu is open).
                        ["outlined"] = page == null ? null : new Newtonsoft.Json.Linq.JArray(page.OutlinedRows()),
                        // A remote root (docs/remote-tree-design.md): its app name, and the note under it.
                        ["remoteRoot"] = app.FileViewModel.RemoteRoot,
                        ["remoteNote"] = page?.RemoteNote,
                    };
                })));
            // A saved connection for the RT cases' set-up (what they test is done with the mouse): its id.
            methods.Add(new MethodDescriptor("test.remote.connection", null, "test.remote.connection/1", async (c, ct) =>
            {
                var p = c.Params;
                var connection = new Typedown.Storage.StorageConnection
                {
                    Kind = p.OptionalString("kind") == "s3" ? Typedown.Storage.StorageKind.S3 : Typedown.Storage.StorageKind.WebDav,
                    Url = p.RequiredString("url"), User = p.OptionalString("user") ?? "", Secret = p.OptionalString("secret") ?? "",
                    Region = p.OptionalString("region") ?? "", PathStyle = p.OptionalBoolean("pathStyle", false),
                };
                var id = await Core.Services.StorageConnectionStore.SaveAsync(null, p.OptionalString("name") ?? "", connection);
                return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["id"] = id };
            }));
            // A remote folder on a saved connection, the version probe run when asked (RT cases' set-up).
            methods.Add(new MethodDescriptor("test.remote.add", null, "test.remote.add/1", async (c, ct) =>
            {
                var p = c.Params;
                var location = new Typedown.Storage.StorageLocation(p.RequiredString("connection"), p.OptionalString("bucket") ?? "", p.OptionalString("folder") ?? "");
                Typedown.Storage.StorageProbeResult? probe = null;
                if (p.OptionalBoolean("probe", false))
                {
                    var saved = await Core.Services.StorageConnectionStore.GetAsync(location.ConnectionId);
                    probe = await Typedown.Storage.StorageClient.Create(Core.Services.RemoteLocations.Http, location.On(saved.Connection)).ProbeVersions("", ct);
                }
                var id = Core.Services.RemoteLocations.Shared.Add(p.OptionalString("name") ?? "remote", location, probe, probe != null ? DateTimeOffset.UtcNow : null);
                return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["id"] = id, ["mode"] = probe?.Mode.ToString() };
            }));
            // The side bar rooted at a remote path ("" back to the local folder).
            methods.Add(new MethodDescriptor("test.remote.root", null, "test.remote.root/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var path = c.Params.OptionalString("path");
                    if (string.IsNullOrEmpty(path)) app.FileViewModel.CloseRemoteFolder();
                    else app.FileViewModel.OpenRemoteFolder(path);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["root"] = app.FileViewModel.RemoteRoot };
                })));
            // A window's remote document as it is (RT05+): the file the editor has, the path the side bar and the recent files
            // know it by, the status bar's remote words and state, the active tab's title, tip and mark, its upload's state;
            // and the uploads waiting in the whole app.
            methods.Add(new MethodDescriptor("test.remote.doc", null, "test.remote.doc/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var file = app.FileViewModel;
                    var tab = app.TabsViewModel?.ActiveTab;
                    var id = file.RemoteIdentity;
                    var status = id == null ? null : Core.Services.RemoteLocations.Documents.StatusOf(id);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["filePath"] = file.FilePath, ["shownPath"] = file.ShownPath, ["remote"] = id?.AppPath,
                        ["status"] = app.EditorViewModel.RemoteStatus, ["state"] = app.EditorViewModel.RemoteState, ["saved"] = app.EditorViewModel.Saved,
                        ["tabTitle"] = tab?.DisplayTitle, ["tabRemote"] = tab?.IsRemote, ["tabTip"] = tab?.ToolTip, ["tabMark"] = tab?.RemoteMark,
                        ["uploadState"] = status?.State.ToString(), ["error"] = status?.Error?.Message, ["retryAt"] = status?.RetryAt?.ToString("O"),
                        ["pending"] = new Newtonsoft.Json.Linq.JArray(Core.Services.RemoteLocations.Documents.PendingUploads().Select(p => p.AppPath)),
                        ["recent"] = new Newtonsoft.Json.Linq.JArray(app.FileViewModel.AccessHistory.FileRecentlyOpened.Take(5)),
                        ["kept"] = app.FileViewModel.AutoBackup?.KeptFolder,
                    };
                })));
            // A remote path opened as the side bar opens one ({windowId, path}): its working copy, downloaded or not.
            methods.Add(new MethodDescriptor("test.remote.open", null, "test.remote.open/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    _ = app.FileViewModel.OpenFile(c.Params.RequiredString("path"));
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                })));
            // A remote folder's "Show 1,000 more" acted on ({folder}: its path under the location; "" the root).
            methods.Add(new MethodDescriptor("test.remote.showMore", null, "test.remote.showMore/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var folder = c.Params.OptionalString("folder") ?? "";
                    Core.Models.ExplorerItem? Find(Core.Models.ExplorerItem? item) =>
                        item == null ? null : item.IsRemote && item.RemotePath == folder ? item : item.Children.Select(Find).FirstOrDefault(x => x != null);
                    var found = Find(FindInWindow<Core.Controls.SidePanelControls.Pages.FolderPage>(app)?.WorkFolderExplorerItem);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["done"] = found?.ShowMoreForTests() == true };
                })));
            // Every remote folder taken off the list, the servers' back-offs and budgets forgotten (a case's clean-up);
            // {connections: true}: every saved storage connection removed too (a new user's start, RT26).
            methods.Add(new MethodDescriptor("test.remote.reset", null, "test.remote.reset/1", async (c, ct) =>
            {
                if (c.Params.OptionalBoolean("connections", false))
                    foreach (var e in Core.Services.StorageConnectionStore.All()) await Core.Services.StorageConnectionStore.RemoveAsync(e.Id);
                // Their documents forgotten too: an upload left waiting by one case is not the next case's notice (E2E job 1175).
                foreach (var l in Core.Services.RemoteLocations.Shared.All) { Core.Services.RemoteLocations.Documents.Forget(l.Id, ""); Core.Services.RemoteLocations.Shared.Remove(l.Id); }
                Typedown.Storage.StorageClient.ClearBackOff();
                Typedown.Storage.StorageRequestBudget.Clear();
                return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
            }));
            // The remote tree as it is (RT cases): every row shown under the root, depth first - its name, app path, kind,
            // whether it is open, a notice (and its icon) or a warning; the location's session: the requests it sent, the
            // problem stopping them, whether its server was unreachable; and the add dialog's last word and folder.
            methods.Add(new MethodDescriptor("test.remote.tree", null, "test.remote.tree/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var page = FindInWindow<Core.Controls.SidePanelControls.Pages.FolderPage>(app);
                    var root = page?.WorkFolderExplorerItem;
                    var rows = new Newtonsoft.Json.Linq.JArray();
                    void Add(Core.Models.ExplorerItem item, int depth)
                    {
                        foreach (var child in item.Children.ToList())
                        {
                            rows.Add(new Newtonsoft.Json.Linq.JObject
                            {
                                ["name"] = child.Name, ["path"] = child.FullPath, ["depth"] = depth,
                                ["folder"] = child.Type == Core.Models.ExplorerItem.ExplorerItemType.Folder,
                                ["expanded"] = child.IsExpanded, ["notice"] = child.IsNotice, ["action"] = child.NoticeAction != null,
                                ["glyph"] = child.NoticeGlyph, ["warning"] = child.Warning, ["error"] = child.RemoteError?.GetType().Name,
                            });
                            if (child.IsExpanded) Add(child, depth + 1);
                        }
                    }
                    if (root != null) Add(root, 0);
                    var session = root?.Remote;
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["root"] = root?.FullPath, ["rootName"] = root?.Name, ["remote"] = root?.IsRemote == true, ["note"] = page?.RemoteNote,
                        ["rows"] = rows,
                        ["requests"] = session?.Requests, ["problem"] = session?.Problem.ToString(), ["unreachable"] = session?.Unreachable?.Kind.ToString(),
                        ["locations"] = new Newtonsoft.Json.Linq.JArray(Core.Services.RemoteLocations.Shared.All.Select(l => (Newtonsoft.Json.Linq.JToken)new Newtonsoft.Json.Linq.JObject
                        {
                            ["id"] = l.Id, ["name"] = l.Name, ["connection"] = l.Location.ConnectionId, ["bucket"] = l.Location.Bucket, ["folder"] = l.Location.Folder,
                            ["mode"] = l.Mode.ToString(), ["notes"] = l.Probe?.Notes,
                        })),
                        ["dialog"] = new Newtonsoft.Json.Linq.JObject
                        {
                            ["open"] = Core.Controls.RemoteFolderDialog.OpenDialog != null, ["result"] = Core.Controls.RemoteFolderDialog.LastResult,
                            ["folder"] = Core.Controls.RemoteFolderDialog.ShownFolder, ["folders"] = new Newtonsoft.Json.Linq.JArray(Core.Controls.RemoteFolderDialog.ShownFolders),
                            // The connection's editor (opened from the dialog's New connection… or Edit connection…): open, what it said last.
                            ["editorOpen"] = Core.Pages.SettingPages.CloudStorageEditor.OpenDialog != null, ["editorResult"] = Core.Pages.SettingPages.CloudStorageEditor.LastResult,
                        },
                    };
                })));
            // The folder pane's root menu (its name's dropdown) as it would open now: each entry's automation id, text and path.
            methods.Add(new MethodDescriptor("test.folder.menu", null, "test.folder.menu/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var page = FindInWindow<Core.Controls.SidePanelControls.Pages.FolderPage>(app)
                        ?? throw new AutomationException(AutomationErrorKind.editor_not_ready, "the folder pane is not shown");
                    var entries = new Newtonsoft.Json.Linq.JArray();
                    foreach (var (id, text, path) in page.RootMenu())
                        entries.Add(new Newtonsoft.Json.Linq.JObject { ["id"] = id, ["text"] = text, ["path"] = path });
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["entries"] = entries };
                })));
            // The favourites: what favorites.json holds (path, folder) and what the window's folder pane shows in its group
            // (path, whether dimmed as missing; null when the pane is not shown).
            methods.Add(new MethodDescriptor("test.favorites.state", null, "test.favorites.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var stored = new Newtonsoft.Json.Linq.JArray();
                    foreach (var entry in Core.Services.Favorites.Shared.Items)
                        stored.Add(new Newtonsoft.Json.Linq.JObject { ["path"] = entry.Path, ["folder"] = entry.Folder });
                    var page = FindInWindow<Core.Controls.SidePanelControls.Pages.FolderPage>(app);
                    Newtonsoft.Json.Linq.JArray? pane = null;
                    if (page != null)
                    {
                        pane = new Newtonsoft.Json.Linq.JArray();
                        foreach (var item in page.FavoriteItems)
                            pane.Add(new Newtonsoft.Json.Linq.JObject { ["path"] = item.Path, ["missing"] = item.Missing });
                    }
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["stored"] = stored, ["pane"] = pane };
                })));
            // Every favourite taken out (a case starting from none).
            methods.Add(new MethodDescriptor("test.favorites.clear", null, "test.favorites.clear/1", async (c, ct) =>
            {
                var store = Core.Services.Favorites.Shared;
                await store.LoadAsync();
                foreach (var entry in store.Items) store.Remove(entry.Path);
                await store.FlushAsync();
                return new Newtonsoft.Json.Linq.JObject();
            }));
            // Favourites added as they are, without a menu (a case filling the list to its limit): how many were and are.
            methods.Add(new MethodDescriptor("test.favorites.add", null, "test.favorites.add/1", async (c, ct) =>
            {
                var paths = c.Params.OptionalStringArray("paths") ?? throw Params.Invalid("paths", "required");
                var store = Core.Services.Favorites.Shared;
                await store.LoadAsync();
                var added = paths.Count(p => store.Add(p, System.IO.Directory.Exists(p)));
                await store.FlushAsync();
                return new Newtonsoft.Json.Linq.JObject { ["added"] = added, ["count"] = store.Items.Count };
            }));
            // The window's home page: whether it is asked for and shown (the view model and the page on screen), the active
            // tab's document and whether it is blank, the page's lists (favourites, recent files and folders: path,
            // dimmed, the last change shown) and the ids of an edition's sections shown on it (a collapsed one is not).
            methods.Add(new MethodDescriptor("test.home.state", null, "test.home.state/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var page = FindInWindow<Core.Controls.HomePage>(app);
                    var lists = new Newtonsoft.Json.Linq.JObject();
                    if (page != null)
                        foreach (var (name, entries) in page.Lists())
                            lists[name] = new Newtonsoft.Json.Linq.JArray(entries.Select(e => new Newtonsoft.Json.Linq.JObject { ["path"] = e.Path, ["missing"] = e.Missing, ["modified"] = e.Modified }));
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["visible"] = app.HomeViewModel.IsVisible,
                        ["shown"] = page?.Visibility == global::Microsoft.UI.Xaml.Visibility.Visible,
                        ["activeDocumentId"] = app.TabsViewModel.ActiveTab?.DocumentId,
                        ["blank"] = app.TabsViewModel.IsActiveTabBlank,
                        ["tabs"] = app.TabsViewModel.Tabs.Count,
                        ["lists"] = lists,
                        ["editionSections"] = page == null ? null : new Newtonsoft.Json.Linq.JArray(page.EditionSectionIds()),
                    };
                })));
            // The settings written to Settings.json now (a case that restarts the host after test.settings.set).
            methods.Add(new MethodDescriptor("test.settings.flush", null, "test.settings.flush/1", async (c, ct) =>
                await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                {
                    await app.SettingsViewModel.FlushSettingsAsync();
                    await Core.Services.Favorites.Shared.FlushAsync();
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject();
                })));
            // Where the content starts below the window's top row, in the window's coordinates: the main page's menu bar
            // row's bottom, or the top of the page the frame shows (the settings, under their caption). E2E CM01.
            methods.Add(new MethodDescriptor("test.layout.contentTop", null, "test.layout.contentTop/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var root = app.XamlRoot?.Content as global::Microsoft.UI.Xaml.UIElement;
                    double Bottom(global::Microsoft.UI.Xaml.FrameworkElement e) => e.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(0, e.ActualHeight)).Y;
                    double Top(global::Microsoft.UI.Xaml.FrameworkElement e) => e.TransformToVisual(root).TransformPoint(new global::Windows.Foundation.Point(0, 0)).Y;
                    var menuBar = FindInWindow<Core.Controls.MenuBar>(app);
                    var settings = FindInWindow<Core.Pages.SettingsPage>(app);
                    return (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["page"] = settings != null ? "settings" : menuBar != null ? "main" : "other",
                        ["contentTop"] = settings != null ? Top(settings) : menuBar != null ? Bottom(menuBar) : -1,
                    };
                })));
            // The last trip between the main page and the settings, step by step (RootControl.NavigationTimes). E2E ST01.
            methods.Add(new MethodDescriptor("test.window.navigationTimes", null, "test.window.navigationTimes/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                {
                    var times = new Newtonsoft.Json.Linq.JObject();
                    foreach (var (step, ms) in FindInWindow<Core.Controls.RootControl>(app)?.NavigationTimes ?? new())
                        times[step] = Math.Round(ms, 1);
                    return (Newtonsoft.Json.Linq.JToken?)times;
                })));
            // How many times the window said "Opening…" over its editor, and how many long loads it had (JU01: a switch
            // between long documents does not say it).
            methods.Add(new MethodDescriptor("test.editor.opening", null, "test.editor.opening/1", (c, ct) =>
                Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject
                    {
                        ["shown"] = app.EditorViewModel.OpeningShown,
                        ["loads"] = app.EditorViewModel.OpeningLoads,
                    })));
            // A folder opened as the folder pane's root, as File > Open folder with that folder picked.
            methods.Add(new MethodDescriptor("test.folder.open", null, "test.folder.open/1", async (c, ct) =>
            {
                var path = c.Params.RequiredString("path", allowEmpty: false);
                return await await Core.Services.AutomationWindows.Registry.OnWindowAsync(c.Params.RequiredString("windowId"), async app =>
                    (Newtonsoft.Json.Linq.JToken?)new Newtonsoft.Json.Linq.JObject { ["opened"] = await app.FileViewModel.OpenFolder(path) });
            }));
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct NativeRect { public int Left, Top, Right, Bottom; }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetClientRect(nint window, out NativeRect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(nint window, out NativeRect rect);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern nint FindWindowExW(nint parent, nint after, string className, string title);

        /// <summary>
        /// From an element up to the root: each one that is not fully opaque or paints a background (its colour and
        /// opacity), and the other children of the element's own panel - where a light layer over or under the editor
        /// would show.
        /// </summary>
        private static string PaintChain(Microsoft.UI.Xaml.FrameworkElement element)
        {
            static string Brush(Microsoft.UI.Xaml.Media.Brush b) => b switch
            {
                null => null,
                Microsoft.UI.Xaml.Media.SolidColorBrush solid => $"{solid.Color}@{solid.Opacity:0.##}",
                _ => b.GetType().Name,
            };
            static string Background(Microsoft.UI.Xaml.DependencyObject d) => d switch
            {
                Microsoft.UI.Xaml.Controls.Panel panel => Brush(panel.Background),
                Microsoft.UI.Xaml.Controls.Control control => Brush(control.Background),
                Microsoft.UI.Xaml.Controls.Border border => Brush(border.Background),
                _ => null,
            };
            static string Name(Microsoft.UI.Xaml.FrameworkElement e) => e.GetType().Name + (string.IsNullOrEmpty(e.Name) ? "" : "#" + e.Name);
            var parts = new System.Collections.Generic.List<string>();
            if (Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(element) is Microsoft.UI.Xaml.Controls.Panel own)
                foreach (var child in own.Children.OfType<Microsoft.UI.Xaml.FrameworkElement>())
                    parts.Add($"[{(child == element ? "this" : Name(child))} {child.Visibility} op {child.Opacity:0.##} bg {Background(child) ?? "-"}]");
            for (Microsoft.UI.Xaml.DependencyObject d = element; d != null; d = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(d))
                if (d is Microsoft.UI.Xaml.FrameworkElement e && (e.Opacity < 1 || Background(e) != null))
                    parts.Add($"{Name(e)} op {e.Opacity:0.##} bg {Background(e) ?? "-"}");
            return string.Join(" < ", parts);
        }

        private static System.Collections.Generic.IEnumerable<global::Microsoft.UI.Xaml.DependencyObject> Below(global::Microsoft.UI.Xaml.DependencyObject root)
        {
            for (var i = 0; i < global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var d in Below(child)) yield return d;
            }
        }

        private static string LayoutChain(global::Microsoft.UI.Xaml.FrameworkElement element)
        {
            var parts = new System.Collections.Generic.List<string>();
            for (global::Microsoft.UI.Xaml.DependencyObject node = element; node != null && parts.Count < 30; node = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(node))
            {
                if (node is not global::Microsoft.UI.Xaml.FrameworkElement fe) continue;
                var set = (double.IsNaN(fe.Width) ? "" : $" W={fe.Width:0}") + (double.IsNaN(fe.Height) ? "" : $" H={fe.Height:0}")
                    + (fe.Visibility == global::Microsoft.UI.Xaml.Visibility.Visible ? "" : " collapsed");
                parts.Add($"{fe.GetType().Name}{(string.IsNullOrEmpty(fe.Name) ? "" : "#" + fe.Name)} {fe.ActualWidth:0}x{fe.ActualHeight:0}{set}");
            }
            return string.Join(" < ", parts);
        }

        private static string ClientSize(nint window) => GetClientRect(window, out var r) ? $"{r.Right - r.Left}x{r.Bottom - r.Top}" : null;

        // The window the content island draws into (Microsoft.UI.Content.DesktopChildSiteBridge), in physical pixels.
        private static string BridgeSize(nint window)
        {
            var bridge = FindWindowExW(window, 0, "Microsoft.UI.Content.DesktopChildSiteBridge", null);
            return bridge != 0 && GetWindowRect(bridge, out var r) ? $"{r.Right - r.Left}x{r.Bottom - r.Top}" : "none";
        }

        // The full-screen strip along the top edge that reveals the menu bar: there, its size and whether it takes the pointer.
        private static string RevealStrip(global::Microsoft.UI.Xaml.FrameworkElement page)
        {
            if (page?.FindName("FullScreenRevealStrip") is not global::Microsoft.UI.Xaml.FrameworkElement strip) return "not loaded";
            var at = strip.TransformToVisual(null).TransformPoint(new global::Windows.Foundation.Point(0, 0));
            return $"at {at.X},{at.Y} {strip.ActualWidth}x{strip.ActualHeight}, hit test {strip.IsHitTestVisible}, visible {strip.Visibility}";
        }

        // The elements under a point of the window's top row, the topmost first, as the pointer finds them.
        private static string HitAt(global::Microsoft.UI.Xaml.UIElement root, double y)
        {
            if (root is not global::Microsoft.UI.Xaml.FrameworkElement fe) return "no root";
            var found = global::Microsoft.UI.Xaml.Media.VisualTreeHelper.FindElementsInHostCoordinates(new global::Windows.Foundation.Point(fe.ActualWidth / 2, y), root);
            return string.Join(" | ", found.Take(6).Select(e => e.GetType().Name + (e is global::Microsoft.UI.Xaml.FrameworkElement f && !string.IsNullOrEmpty(f.Name) ? "#" + f.Name : "")));
        }

        // The window's non-client regions (where a pointer goes to the caption and borders, not to the content), in
        // physical pixels: a region over the top edge in full screen would take the pointer the menu bar is revealed by.
        private static string NonClientRegions(Core.ViewModels.AppViewModel app)
        {
            try
            {
                var window = Typedown.Windows.MainWindow.AllWindows.FirstOrDefault(w => w.Handle == app.MainWindow);
                if (window == null) return "no window";
                var source = global::Microsoft.UI.Input.InputNonClientPointerSource.GetForWindowId(window.AppWindow.Id);
                var parts = new System.Collections.Generic.List<string>();
                foreach (var kind in new[] { global::Microsoft.UI.Input.NonClientRegionKind.Caption, global::Microsoft.UI.Input.NonClientRegionKind.TopBorder, global::Microsoft.UI.Input.NonClientRegionKind.Passthrough })
                {
                    var rects = source.GetRegionRects(kind) ?? System.Array.Empty<global::Windows.Graphics.RectInt32>();
                    parts.Add(kind + ": " + string.Join(" ", rects.Select(r => $"{r.X},{r.Y} {r.Width}x{r.Height}")));
                }
                return string.Join("; ", parts);
            }
            catch (Exception ex) { return "error: " + ex.Message; }
        }

        // For E2E WV02/WV03: a start-up as on a machine without the WebView2 runtime. The environment variable
        // TYPEDOWN_TEST_WEBVIEW2_MISSING set to "install" has the runtime found again once the setup has run (the start
        // then goes on to the main window); "fail" never does (the window says so and offers the download). The setup
        // itself is a stand-in that ends at once, so nothing is installed on the test machine.
        private static string webView2Missing = Environment.GetEnvironmentVariable("TYPEDOWN_TEST_WEBVIEW2_MISSING");

        public static bool PretendWebView2Missing => webView2Missing == "install" || webView2Missing == "fail";

        public static System.Diagnostics.ProcessStartInfo WebView2SetupStandIn() => PretendWebView2Missing
            ? new System.Diagnostics.ProcessStartInfo("cmd.exe", webView2Missing == "install" ? "/c exit 0" : "/c exit 1") { UseShellExecute = false, CreateNoWindow = true }
            : null;

        public static void OnWebView2SetupExited()
        {
            if (webView2Missing == "install") webView2Missing = null;
        }

#else
        public static IEditBarriers Barriers => null;

        public static void AddMethods(MethodTable methods) { }

        public static bool PretendWebView2Missing => false;

        public static System.Diagnostics.ProcessStartInfo WebView2SetupStandIn() => null;

        public static void OnWebView2SetupExited() { }
#endif

    }
}
