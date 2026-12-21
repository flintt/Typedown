using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;
using Typedown.Storage;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// Several documents sent to the phone at once (docs/design/drag-send.md): files dragged onto the window and dropped on
    /// its "Send to phone" strip (SendDropZones), files dragged there from the side bar, several chosen in the side bar and
    /// "Send n documents to phone…". Always a card first - the documents (those that cannot go greyed, with why), the
    /// phones, what the relay's allowance takes - then a queue that renders and sends them one by one without showing any
    /// of them: the tab stays, typing is not disturbed (OffscreenRenderer). The status bar says "Sending 2/5" with a
    /// cancel; a notice at the end says each one's result, and what was not sent can be tried again from it.
    /// What a drop comes to, the allowance and the queue's rules are Typedown.MobileProtocol's SendBatch and SendQueue.
    /// </summary>
    internal static partial class PhoneReading
    {
        /// <summary>A document of the queue: its file, the phones it is for (none: every phone), the window it was sent
        /// from, and once sent what was sent.</summary>
        private sealed class BatchDoc
        {
            public string Path;
            public string Name;
            public List<string> To;
            public AppViewModel App;
            public SentDocument Sent;
        }

        private static readonly SendQueue<BatchDoc> queue = NewQueue();

        /// <summary>The queue changed (a document done, more added, stopped): the status bars follow.</summary>
        private static event Action BatchChanged;

        // The window's closing stopped the queue: it said what was not sent, no notice after it.
        private static bool quietEnd;

        private static SendQueue<BatchDoc> NewQueue()
        {
            var made = new SendQueue<BatchDoc>(SendBatchDocAsync);
            made.Changed += () => { try { BatchChanged?.Invoke(); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "the queue's change: " + ex.Message); } };
            made.Finished += done => { try { OnBatchFinished(done); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "the queue's end: " + ex); } };
            return made;
        }

        // ------------------------------------------------------------------------------------------ the ways in

        /// <summary>Whether a drag of these files gets the "Send to phone" strip: the switch is on and there is a
        /// document or a folder among them. Names only (a folder looked for among the first few).</summary>
        internal static bool DropOffered(AppViewModel app, IReadOnlyList<string> dragged) =>
            Enabled(app) && dragged is { Count: > 0 }
            && (dragged.Take(SendBatch.MaxEntries).Any(SendBatch.IsDocument) || dragged.Take(20).Any(IsFolder));

        private static bool IsFolder(string path)
        {
            try { return Directory.Exists(path); }
            catch (Exception) { return false; }
        }

        /// <summary>Files (and folders) offered for the phone: the card, then the queue.</summary>
        internal static void OfferBatch(AppViewModel app, IReadOnlyList<string> dropped)
        {
            var paths = dropped.ToList();
            RunAllowed(app, () => BatchCardAsync(app, paths));
        }

        /// <summary>Several files chosen in the side bar: "Send n documents to phone…" (Markdown and text among them).</summary>
        public static IEnumerable<MenuFlyoutItemBase> SelectionMenuItems(AppViewModel app, IReadOnlyList<string> files)
        {
            if (!Enabled(app)) return Array.Empty<MenuFlyoutItemBase>();
            var documents = files.Count(SendBatch.IsDocument);
            if (documents == 0) return Array.Empty<MenuFlyoutItemBase>();
            var send = new MenuFlyoutItem { Text = string.Format(F("batchSendSelected"), documents), Icon = new FontIcon { Glyph = "" } };
            AutomationProperties.SetAutomationId(send, "TreeSendSelectedToPhoneItem");
            send.Click += (_, _) => OfferBatch(app, files);
            return new MenuFlyoutItemBase[] { send };
        }

        // ------------------------------------------------------------------------------- reading and rendering one

        /// <summary>A document's text as it is now: the editor's when the file is open (the tab shown is flushed first; a
        /// tab in the background has the text it was left with), with whether that is unsaved; else the file's.</summary>
        private sealed record DocumentText(string Text, bool Unsaved, BatchReason Problem = BatchReason.None, long Bytes = 0);

        private static async Task<DocumentText> ReadDocumentAsync(string path)
        {
            foreach (var window in Typedown.Windows.MainWindow.AllWindows.Where(w => !w.IsGoingAway))
            {
                var app = window.AppViewModel;
                if (app?.TabsViewModel?.FindByPath(path) is not { } tab) continue;
                string text;
                bool unsaved;
                if (app.TabsViewModel.ActiveTab == tab)
                {
                    await app.EditorViewModel.FlushContentAsync();
                    (text, unsaved) = (app.EditorViewModel.Markdown, !app.EditorViewModel.Saved);
                }
                else if (!tab.Pending) (text, unsaved) = (tab.Markdown, tab.IsDirty);
                else continue;
                if (text == null) continue;
                // What is on the disk is the same unless it is unsaved: said on the card only then.
                return text.Length > SendBatch.MaxSourceBytes
                    ? new DocumentText(null, unsaved, BatchReason.SourceTooLarge, text.Length)
                    : new DocumentText(text, unsaved);
            }
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return new DocumentText(null, false, BatchReason.Missing);
                if (info.Length > SendBatch.MaxSourceBytes) return new DocumentText(null, false, BatchReason.SourceTooLarge, info.Length);
                var (read, _) = await TextFileFormat.ReadAsync(path);
                return new DocumentText(read ?? "", false, Bytes: info.Length);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                return new DocumentText(null, false, BatchReason.Missing);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                Log.Debug($"phone reading: a document of the batch not read: {ex.GetType().Name}: {ex.Message}");
                return new DocumentText(null, false, BatchReason.Unreadable);
            }
        }

        // How the last documents were rendered, for the checks: by the page off screen, by the window's own page.
        private static int renderedOffscreen, renderedByPage;

        /// <summary>
        /// A source rendered for the phone without showing it: by the page kept off screen; when that cannot (not
        /// started, no answer, its process gone), by the window's own editor page, given the source. Null when neither
        /// did in time.
        /// </summary>
        private static async Task<string> RenderSourceAsync(AppViewModel app, string source, CancellationToken ct)
        {
            var settings = app.SettingsViewModel;
            // What the page's render reads of the settings, named as the page names them.
            var options = new
            {
                settings.BracketMath, settings.SuperSubScript, settings.DetailsBlocks, settings.ShowBlankLines, settings.JoinSoftBreaks,
                settings.TableColumnWidths, settings.RenderPlantUml, settings.PlantUmlServer, settings.MermaidRenderer,
            };
            var limit = TimeSpan.FromSeconds(60);
#if AUTOMATION_TEST_HOST
            if (testRender == "none") return null;
            if (testRender != "page")
#endif
            try
            {
                var xhtml = await OffscreenRenderer.RenderAsync(source, options, limit, ct);
                if (xhtml != null) { renderedOffscreen++; return xhtml; }
            }
            catch (OffscreenRenderer.UnavailableException ex)
            {
                Log.Debug($"phone reading: the page off screen did not render ({ex.Message}): the window's own page instead");
            }
            ct.ThrowIfCancellationRequested();
            var byPage = await app.EditorViewModel.RenderXhtmlAsync((int)limit.TotalMilliseconds, source: source);
            if (byPage != null) renderedByPage++;
            return byPage;
        }

        /// <summary>A rendered document's size as it would be uploaded (packed and sealed, its pictures made smaller to fit
        /// the relay's limit per document as a send does), or that it does not fit. Nothing is kept or uploaded.</summary>
        private static Task<(long Bytes, int Shrunk, bool TooLarge)> MeasureAsync(Inbox inbox, string source, string xhtml, string path, RelayLimits limits) =>
            Task.Run(async () =>
            {
                var (html, toc, resources, _) = Prepare(xhtml, path, fitted: limits != null);
                var title = toc.FirstOrDefault(t => t.Level == 1).Text ?? Path.GetFileNameWithoutExtension(path);
                var id = Ids.New();
                var doc = Ids.ToText(Ids.New());
                var machine = PcName;
                byte[] Seal(string page, IReadOnlyList<PackageResource> packed)
                {
                    var (zip, _) = PackageWriter.Build(new PackageInput(doc, 1, null, null, title, path, inbox.PcDevice, machine, DateTimeOffset.Now, toc, page, source, packed));
                    return ObjectCodec.Seal(ObjectType.Package, Ids.FromText(inbox.Id), id, Ids.FromText(inbox.KeyId), inbox.Key, zip);
                }
                try
                {
                    var (blob, shrunk) = await FitAsync(html, resources, limits, Seal);
                    return ((long)blob.Length, shrunk, false);
                }
                catch (DocumentTooLargeException tooLarge) { return (tooLarge.Bytes, 0, true); }
            });

        // ------------------------------------------------------------------------------------------- the allowance

        /// <summary>What the relay holds of this inbox and how many uploads today's allowance has seen, as far as the PC
        /// can tell (SendBatch.UploadsToday); Known: the relay was asked and answered.</summary>
        private sealed record RelayUsage(int Today, long Stored, Dictionary<string, long> Sizes, bool Known);

        private static (string Day, int Count) CountedToday()
        {
            var counted = ReadStateQuietly()?["sentDay"] as JsonObject;
            return (Str(counted?["day"]), (int)(Number(counted?["n"]) ?? 0));
        }

        /// <summary>An upload to the relay counted for today (UTC, as the relay counts), in the state.</summary>
        private static void NoteUploadToday(Inbox inbox)
        {
            if (inbox?.Own != null) return;
            try
            {
                var today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                var (day, count) = CountedToday();
                // The new number, not "one more": the change is made in memory and again on the file.
                var now = (day == today ? count : 0) + 1;
                _ = UpdateStateAsync(inbox.Id, s => s["sentDay"] = new JsonObject { ["day"] = today, ["n"] = now }, "the day's uploads");
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "counting the day's uploads: " + ex.Message); }
        }

        private static async Task<RelayUsage> UsageAsync(Inbox inbox, CancellationToken ct)
        {
#if AUTOMATION_TEST_HOST
            if (testUsage != null) return testUsage;
#endif
            var (day, count) = CountedToday();
            // Ten seconds at most: the card waits for this, and a relay that is slow to answer kept it at "Checking…" for
            // more than a minute and a half (DS14, job 1085). Not known then: the PC's own count, and the send says the rest.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(10));
            try
            {
                var objects = await new RelayClient(http, new Uri(inbox.Url)).Objects(inbox.Id, inbox.Token, limit.Token);
                var sizes = new Dictionary<string, long>();
                foreach (var o in objects)
                    if (Str(o["id"]) is { } id) sizes[id] = Number(o["size"]) ?? 0;
                return new RelayUsage(SendBatch.UploadsToday(day, count, objects.Select(o => Str(o["created"])), DateTimeOffset.UtcNow), sizes.Values.Sum(), sizes, true);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                // Not now (offline, the relay busy or slow): the PC's own count, and the send itself says what the relay says.
                Log.Debug($"phone reading: the relay's objects not listed for the allowance: {ex.GetType().Name}: {ex.Message}");
                return new RelayUsage(SendBatch.UploadsToday(day, count, Array.Empty<string>(), DateTimeOffset.UtcNow), 0, new Dictionary<string, long>(), false);
            }
        }

        // ------------------------------------------------------------------------------------------------ the card

        private sealed class BatchRow
        {
            public BatchFile File;
            public string Name;
            public bool Checked, Unsaved;
            public long Bytes, Sealed, Replaced;
            public BatchReason Reason;
            public TextBlock NameText, StateText;
        }

        private static string Kb(long bytes) => Math.Max(1, (bytes + 512) / 1024).ToString("N0", Locale.Culture);

        private static string ReasonText(BatchReason reason, long bytes, RelayLimits limits) => reason switch
        {
            BatchReason.Missing => F("batchMissing"),
            BatchReason.Unreadable => F("batchUnreadable"),
            BatchReason.SourceTooLarge => string.Format(F("batchSourceTooLarge"), Mb(bytes, up: true)),
            BatchReason.NotRendered => F("batchNotRendered"),
            BatchReason.OverDocument when limits != null => TooLargeText(bytes, limits),
            BatchReason.OverDocument => F("batchOverDocument"),
            BatchReason.OverPerDay => F("batchOverPerDay"),
            BatchReason.OverSpace => F("batchOverSpace"),
            _ => "",
        };

        /// <summary>"3 of 5 can be sent; 2 are over today's limit." - the relay's allowance against the whole batch.</summary>
        private static string AllowanceSummary(IReadOnlyList<BatchRow> rows, RelayLimits limits)
        {
            int Count(params BatchReason[] reasons) => rows.Count(r => reasons.Contains(r.Reason));
            var parts = new List<string> { string.Format(F("batchCanSend"), Count(BatchReason.None), rows.Count) };
            if (Count(BatchReason.OverPerDay) is > 0 and var day) parts.Add(string.Format(F("batchCountOverPerDay"), day, limits?.PerDay ?? 0));
            if (Count(BatchReason.OverSpace) is > 0 and var space) parts.Add(string.Format(F("batchCountOverSpace"), space));
            if (Count(BatchReason.OverDocument) is > 0 and var size) parts.Add(string.Format(F("batchCountOverDocument"), size));
            if (Count(BatchReason.Missing, BatchReason.Unreadable, BatchReason.SourceTooLarge, BatchReason.NotRendered) is > 0 and var other)
                parts.Add(string.Format(F("batchCountProblem"), other));
            return string.Format(F("batchSentence"), parts.Aggregate((all, part) => string.Format(F("batchJoin"), all, part)));
        }

        // What the card shows, for the checks (phone.batch): its mode, rows, allowance line and how many Send would send.
        private static JsonObject lastCard;

        private enum CardAnswer { Closed, Send, Pair }

        /// <summary>
        /// The card of a drop, always shown before anything is sent: the documents (name, size; one that cannot go greyed
        /// with why), the phones (a tick each from two on, as chosen last time), the relay's allowance for the whole batch,
        /// Send / Cancel. Shown at once; behind it each document is read, rendered and measured as a send would pack it,
        /// so what it says can be sent is what will be. No phone: said, with Phone reading… (the card comes back after).
        /// </summary>
        private static async Task BatchCardAsync(AppViewModel app, List<string> dropped)
        {
            var collected = await Task.Run(() => SendBatch.Collect(dropped, IsFolder,
                folder => Directory.EnumerateFiles(folder)));
            Log.Debug($"phone reading: a drop of {dropped.Count}: {collected.Found} document(s), {collected.Others} other, {collected.Duplicates} twice{(collected.TooMany ? ", too many" : "")}{(collected.Truncated ? ", not all looked at" : "")}");
            if (collected.TooMany)
            {
                lastCard = new JsonObject { ["mode"] = "toomany", ["found"] = collected.Found };
                var tooMany = AppContentDialog.Create(F("batchTitle"), string.Format(F("batchTooMany"), collected.Found, SendBatch.MaxDocuments), F("close"));
#if AUTOMATION_TEST_HOST
                openDialog = tooMany;
#endif
                await tooMany.ShowAsync(app.XamlRoot);
                lastCard = new JsonObject { ["mode"] = "closed" };
                return;
            }
            if (collected.Documents.Count == 0)
            {
                lastCard = new JsonObject { ["mode"] = "nothing" };
                app.UIViewModel.ShowNotice(new Notice { Key = "phone-batch-none", AutomationId = "PhoneBatchNoneNotice", Text = F("batchNothing"), Timeout = TimeSpan.FromSeconds(8) });
                return;
            }
            while (true)
            {
                var (answer, rows, to) = await BatchCardOnceAsync(app, collected);
                lastCard = new JsonObject { ["mode"] = "closed" };
                if (answer == CardAnswer.Pair)
                {
                    // Phone reading's dialog to add a phone; the card again after it, with the phones there then.
                    await PairingDialogAsync(app);
                    continue;
                }
                // The keyboard back in the document, whatever had it when the card opened (after a drop from another
                // program that was a button of the tab bar: the next key typed pressed it - a space opened a new tab, DS02).
                _ = FocusEditorSoonAsync(app);
                if (answer != CardAnswer.Send) return;
                var documents = rows.Where(r => r.Reason == BatchReason.None)
                    .Select(r => new BatchDoc { Path = r.File.Path, Name = r.Name, To = to, App = app }).ToList();
                Log.Debug($"phone reading: {documents.Count} document(s) to the queue{(queue.Running ? " (running: added to its end)" : "")}{(to is { Count: > 0 } ? $", for {to.Count} chosen phone(s)" : "")}");
                queue.Add(documents);
                return;
            }
        }

        // After the dialog has given the keyboard back to what had it before (it does so as it closes).
        private static async Task FocusEditorSoonAsync(AppViewModel app)
        {
            try
            {
                await Task.Delay(200);
                if (Typedown.Windows.MainWindow.AllWindows.Any(w => w.AppViewModel == app && !w.IsGoingAway)) app.MarkdownEditor?.FocusEditor();
            }
            catch (Exception ex) { Log.Debug($"phone reading: the keyboard back to the editor after the card: {ex.Message}"); }
        }

        private static async Task<(CardAnswer Answer, List<BatchRow> Rows, List<string> To)> BatchCardOnceAsync(AppViewModel app, BatchCollected collected)
        {
            var rows = collected.Documents.Select(d => new BatchRow
            {
                File = d,
                Name = d.Folder != null ? Path.Combine(Path.GetFileName(d.Folder.TrimEnd('\\', '/')), Path.GetFileName(d.Path)) : Path.GetFileName(d.Path),
            }).ToList();

            var panel = new StackPanel { Spacing = 10, MinWidth = 360, MaxWidth = 480 };
            AutomationProperties.SetAutomationId(panel, "PhoneBatchCard");
            var list = new StackPanel { Spacing = 6 };
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                row.NameText = new TextBlock { Text = row.Name, TextTrimming = TextTrimming.CharacterEllipsis };
                AutomationProperties.SetAutomationId(row.NameText, "PhoneBatchRow-" + i);
                ToolTipService.SetToolTip(row.NameText, row.File.Path);
                row.StateText = new TextBlock { Text = F("batchChecking"), FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
                AutomationProperties.SetAutomationId(row.StateText, "PhoneBatchRowState-" + i);
                list.Children.Add(new StackPanel { Children = { row.NameText, row.StateText } });
            }
            panel.Children.Add(new ScrollViewer { Content = list, MaxHeight = 280, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            if (collected.Others > 0 || collected.Truncated)
            {
                var note = collected.Others > 0 ? string.Format(F("batchOthers"), collected.Others) : "";
                if (collected.Truncated) note = (note.Length > 0 ? note + " " : "") + string.Format(F("batchTruncated"), SendBatch.MaxEntries);
                var others = new TextBlock { Text = note, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
                AutomationProperties.SetAutomationId(others, "PhoneBatchOthers");
                panel.Children.Add(others);
            }
            var phonesPanel = new StackPanel { Spacing = 2 };
            AutomationProperties.SetAutomationId(phonesPanel, "PhoneBatchPhones");
            panel.Children.Add(phonesPanel);
            var allowance = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(allowance, "PhoneBatchAllowance");
            panel.Children.Add(allowance);

            var dialog = AppContentDialog.Create(F("batchTitle"), panel, F("cancel"), string.Format(F("batchSend"), rows.Count));
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.IsPrimaryButtonEnabled = false;

            var mode = "checking";
            RelayLimits limits = null;
            var boxes = new List<(string Device, CheckBox Box)>();
            var choice = ChoiceNow();
            var closing = new CancellationTokenSource();
            Exception failed = null;

            void Publish()
            {
                var shown = new JsonArray();
                foreach (var r in rows)
                    shown.Add(new JsonObject
                    {
                        ["name"] = r.Name, ["path"] = r.File.Path, ["text"] = r.StateText.Text, ["unsaved"] = r.Unsaved, ["sealed"] = r.Sealed,
                        ["state"] = !r.Checked && mode == "checking" ? "checking" : r.Reason == BatchReason.None ? "ok" : r.Reason.ToString(),
                    });
                lastCard = new JsonObject
                {
                    ["mode"] = mode, ["rows"] = shown, ["allowance"] = allowance.Visibility == Visibility.Visible ? allowance.Text : "",
                    ["send"] = rows.Count(r => r.Checked && r.Reason == BatchReason.None), ["others"] = collected.Others,
                    ["phones"] = new JsonArray(boxes.Select(b => (JsonNode)new JsonObject { ["device"] = b.Device, ["ticked"] = b.Box.IsChecked == true }).ToArray()),
                };
            }

            void ShowSend()
            {
                var can = rows.Count(r => r.Checked && r.Reason == BatchReason.None);
                if (mode == "nophone")
                {
                    dialog.PrimaryButtonText = F("pairing");
                    dialog.IsPrimaryButtonEnabled = true;
                }
                else
                {
                    dialog.PrimaryButtonText = string.Format(F("batchSend"), mode == "ready" ? can : rows.Count);
                    dialog.IsPrimaryButtonEnabled = mode == "ready" && can > 0 && (boxes.Count == 0 || boxes.Any(b => b.Box.IsChecked == true));
                }
                Publish();
            }

            void ShowRow(BatchRow row)
            {
                var ok = row.Reason == BatchReason.None;
                row.NameText.Opacity = ok ? 1 : 0.5;
                row.StateText.Text = ok
                    ? row.Unsaved ? string.Format(F("batchJoin"), string.Format(F("batchRowSize"), Kb(row.Sealed > 0 ? row.Sealed : row.Bytes)), F("batchUnsaved")) : string.Format(F("batchRowSize"), Kb(row.Sealed > 0 ? row.Sealed : row.Bytes))
                    : ReasonText(row.Reason, row.Reason == BatchReason.OverDocument ? row.Sealed : row.Bytes, limits);
            }

            void FillPhones()
            {
                phonesPanel.Children.Clear();
                boxes.Clear();
                if (choice.Phones.Count == 0)
                {
                    var none = new TextBlock { Text = F("batchNoPhone"), TextWrapping = TextWrapping.Wrap };
                    AutomationProperties.SetAutomationId(none, "PhoneBatchNoPhone");
                    phonesPanel.Children.Add(none);
                    return;
                }
                if (choice.Phones.Count == 1)
                {
                    phonesPanel.Children.Add(new TextBlock { Text = string.Format(F("batchTo"), DisplayName(choice.Phones[0])), TextWrapping = TextWrapping.Wrap });
                    return;
                }
                // As chosen last time (those still here); nothing kept, or none of them left: every phone.
                var last = (ReadStateQuietly()?["lastTo"] as JsonArray)?.Select(Str).Where(d => d != null && choice.Phones.Contains(d)).ToList();
                phonesPanel.Children.Add(new TextBlock { Text = F("batchToWhich") });
                foreach (var d in choice.Phones)
                {
                    var always = choice.Always.Contains(d);
                    var box = new CheckBox { Content = DisplayName(d), IsChecked = !choice.Possible || always || last is not { Count: > 0 } || last.Contains(d), IsEnabled = choice.Possible && !always };
                    AutomationProperties.SetAutomationId(box, "PhoneBatchPhone-" + d);
                    box.Checked += (_, _) => ShowSend();
                    box.Unchecked += (_, _) => ShowSend();
                    boxes.Add((d, box));
                    phonesPanel.Children.Add(box);
                }
                if (choice.Why != null) phonesPanel.Children.Add(new TextBlock { Text = choice.Why, TextWrapping = TextWrapping.Wrap, Opacity = 0.8, FontSize = 12 });
            }

            async Task CheckAsync()
            {
                var ct = closing.Token;
                var inbox = await EnsureInboxAsync();
                // The phones as the relay (or the storage) lists them now, as the dialog of phones looks (one request, nothing
                // written there): one that joined since the last look, one removed, and their names - a phone whose record
                // this PC had not read yet was "Phone 2OZ6" on the card and in the result (the DS cases' second run). With
                // phones known already a look that fails (offline) leaves the card with what the PC knows.
                var known = (ReadStateQuietly()?["phones"] as JsonArray)?.Count ?? 0;
                try { await NotePhones(app, inbox, await DevicesOf(inbox, ct)); }
                catch (Exception ex) when (known > 0 && !ct.IsCancellationRequested)
                {
                    Log.Debug($"phone reading: the phones not listed again for the card: {ex.GetType().Name}: {ex.Message}");
                }
                ct.ThrowIfCancellationRequested();
                choice = ChoiceNow();
                FillPhones();
                if (choice.Phones.Count == 0)
                {
                    mode = "nophone";
                    foreach (var row in rows) row.StateText.Text = "";
                    ShowSend();
                    return;
                }
                limits = inbox.Own == null ? KnownLimits() : null;
                var usageTask = limits != null ? UsageAsync(inbox, ct) : null;
                var state = ReadStateQuietly();
                foreach (var row in rows)
                {
                    ct.ThrowIfCancellationRequested();
                    var read = await ReadDocumentAsync(row.File.Path);
                    row.Unsaved = read.Unsaved;
                    row.Bytes = read.Bytes > 0 ? read.Bytes : read.Text?.Length ?? 0;
                    row.Reason = read.Problem;
                    if (read.Problem == BatchReason.None)
                    {
                        string xhtml = null;
                        try { xhtml = await RenderSourceAsync(app, read.Text, ct); }
                        catch (InvalidOperationException ex) { Log.Debug($"phone reading: {row.Name} not rendered for the card: {ex.Message}"); }
                        if (xhtml == null) row.Reason = BatchReason.NotRendered;
                        else
                        {
                            try
                            {
                                var (bytes, _, tooLarge) = await MeasureAsync(inbox, read.Text, xhtml, row.File.Path, limits);
                                row.Sealed = bytes;
                                if (tooLarge) row.Reason = BatchReason.OverDocument;
                            }
                            catch (Exception ex) when (ex is System.Xml.XmlException or IOException or InvalidOperationException)
                            {
                                Log.Debug($"phone reading: {row.Name} not packed for the card: {ex.GetType().Name}: {ex.Message}");
                                row.Reason = BatchReason.NotRendered;
                            }
                        }
                    }
                    row.Checked = true;
                    ct.ThrowIfCancellationRequested();
                    ShowRow(row);
                    Publish();
                }
                if (limits != null)
                {
                    var usage = await usageTask;
                    ct.ThrowIfCancellationRequested();
                    // What each one's previous version holds on the relay comes free once the new one is there.
                    foreach (var row in rows)
                        if (Str((state?["docs"] as JsonObject)?[row.File.Path.ToLowerInvariant()]?["object"]) is { } previous && usage.Sizes.TryGetValue(previous, out var held))
                            row.Replaced = held;
                    var plan = SendBatch.Plan(rows.Select(r => new BatchSize(r.Sealed, r.Reason, r.Replaced)).ToList(), limits, usage.Today, usage.Stored);
                    for (var i = 0; i < rows.Count; i++)
                    {
                        if (rows[i].Reason == plan[i]) continue;
                        rows[i].Reason = plan[i];
                        ShowRow(rows[i]);
                    }
                    allowance.Text = AllowanceSummary(rows, limits) + (usage.Known ? "" : " " + F("batchUsageUnknown"));
                    allowance.Visibility = Visibility.Visible;
                    Log.Debug($"phone reading: the batch against the allowance: {rows.Count(r => r.Reason == BatchReason.None)} of {rows.Count} can go ({usage.Today} of {limits.PerDay} uploads today, {usage.Stored} of {limits.StoredBytes} bytes held{(usage.Known ? "" : ", the relay not asked")})");
                }
                else if (rows.Any(r => r.Reason != BatchReason.None))
                {
                    allowance.Text = AllowanceSummary(rows, null);
                    allowance.Visibility = Visibility.Visible;
                }
                mode = "ready";
                ShowSend();
            }

            FillPhones();
            Publish();
            dialog.Loaded += (_, _) =>
            {
                if (dialog.PrimaryButton is { } send) AutomationProperties.SetAutomationId(send, "PhoneBatchSend");
                _ = RunCheckAsync();
            };
            async Task RunCheckAsync()
            {
                try { await CheckAsync(); }
                catch (OperationCanceledException) when (closing.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    // The inbox cannot be used (lost, its storage gone, not reached at its first opening): the card goes and
                    // it is said as any send says it.
                    failed = ex;
                    try { dialog.Close(); } catch (Exception closeFailed) { Log.WriteLocal("PhoneReading", "closing the card: " + closeFailed.Message); }
                }
            }
#if AUTOMATION_TEST_HOST
            openDialog = dialog;
#endif
            ContentDialogResult answer;
            try { answer = await dialog.ShowAsync(app.XamlRoot); }
            finally { closing.Cancel(); }
            if (failed != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failed).Throw();
            if (answer != ContentDialogResult.Primary) return (CardAnswer.Closed, rows, null);
            if (mode == "nophone") return (CardAnswer.Pair, rows, null);
            // The phones ticked; all of them (or no choice here): every phone, and remembered as that.
            var ticked = boxes.Where(b => b.Box.IsChecked == true).Select(b => b.Device).ToList();
            var to = boxes.Count == 0 || !choice.Possible || ticked.Count == boxes.Count ? new List<string>() : ticked;
            if (boxes.Count > 0 && choice.Possible && Str(ReadStateQuietly()?["inbox"]) is { } inboxId)
                await UpdateStateAsync(inboxId, s => s["lastTo"] = new JsonArray(to.Select(d => (JsonNode)d).ToArray()), "the phones chosen last");
            return (CardAnswer.Send, rows, to);
        }

        // ----------------------------------------------------------------------------------------------- the queue

        /// <summary>The window to say things in: the one the documents were sent from while it is open, else another.</summary>
        private static AppViewModel LiveApp(AppViewModel preferred)
        {
            var windows = Typedown.Windows.MainWindow.AllWindows.Where(w => !w.IsGoingAway && w.AppViewModel != null).ToList();
            return windows.FirstOrDefault(w => w.AppViewModel == preferred)?.AppViewModel
                ?? (Typedown.Windows.MainWindow.LastActive is { IsGoingAway: false, AppViewModel: not null } active ? active.AppViewModel : windows.FirstOrDefault()?.AppViewModel);
        }

        /// <summary>One document of the queue: read as it is now, rendered without being shown, sent as Send to phone sends
        /// the document shown. What went wrong is said in the reader's words and sorted by what it means for the rest.</summary>
        private static async Task<SendOutcome> SendBatchDocAsync(SendQueueItem<BatchDoc> item, CancellationToken ct)
        {
            var document = item.Payload;
            // A send of the document shown (the menu, the status bar) under way: after it.
            var waited = Stopwatch.StartNew();
            while (Interlocked.CompareExchange(ref sending, 1, 0) != 0)
            {
                if (waited.Elapsed > TimeSpan.FromMinutes(3)) return new SendOutcome(SendFailure.Item, F("alreadySending"));
                await Task.Delay(200, ct);
            }
            try
            {
                var app = LiveApp(document.App);
                if (app == null) return new SendOutcome(SendFailure.Fatal, F("batchNotTried"));
                var read = await ReadDocumentAsync(document.Path);
                if (read.Problem != BatchReason.None) return new SendOutcome(SendFailure.Item, ReasonText(read.Problem, read.Bytes, null));
                ct.ThrowIfCancellationRequested();
                var inbox = await EnsureInboxAsync();
                RetryRetiredLater();
                var knownPhones = (ReadStateQuietly()?["phones"] as JsonArray)?.Count ?? 0;
                if (knownPhones == 0)
                {
                    var devices = await DevicesOf(inbox, ct);
                    await NotePhones(app, inbox, devices);
                    if (!devices.Any(d => d.Kind == "phone" && !d.Revoked)) return new SendOutcome(SendFailure.Fatal, F("batchNoPhone"));
                }
                var xhtml = await RenderSourceAsync(app, read.Text, ct);
                if (xhtml == null) return new SendOutcome(SendFailure.Item, F("batchNotRendered"));
                ct.ThrowIfCancellationRequested();
                var sent = await SendRenderedAsync(app, inbox, knownPhones, read.Text, xhtml, document.Path, null,
                    document.To is { Count: > 0 } ? new List<string>(document.To) : null, null, ct);
                if (sent == null) return new SendOutcome(SendFailure.Fatal, F("batchNoPhone"));
                document.Sent = sent;
                return SendOutcome.Sent;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Log.WriteLocal("PhoneReading", $"the queue, {document.Name}: {ex}");
                return FailureOf(ex);
            }
            finally { Volatile.Write(ref sending, 0); }
        }

        /// <summary>What a failed send means for the queue (SendFailure), with the reader's words for it.</summary>
        private static SendOutcome FailureOf(Exception ex)
        {
            var said = Explain(ex);
            var inner = ex is RotationPendingException ? ex.InnerException : ex;
            if (NeedsStartOver(ex) || inner is StorageGoneException or StorageSecretMissingException or RecipientsNotTakenException
                or ChosenPhonesGoneException or ChoiceUnavailableException)
                return new SendOutcome(SendFailure.Fatal, said, null, ex);
            if (inner is DocumentTooLargeException or TimeoutException) return new SendOutcome(SendFailure.Item, said, null, ex);
            if (inner is RelayException relay)
            {
                if (relay.Code == "rate_limited")
                {
                    if (Number(relay.Detail?["retry_after"]) is { } seconds) return new SendOutcome(SendFailure.RateLimited, said, TimeSpan.FromSeconds(Math.Max(1, seconds)), ex);
                    // "tomorrow": the day's uploads. No time said: not waited for.
                    return new SendOutcome(Str(relay.Detail?["retry_after"]) == "tomorrow" ? SendFailure.PerDay : SendFailure.RateLimited, said, null, ex);
                }
                if (relay.Code == "quota_exceeded") return new SendOutcome(SendFailure.Space, said, null, ex);
                if (relay.Code == "file_too_large") return new SendOutcome(SendFailure.Item, said, null, ex);
                if (relay.Code is "upgrade_required" or "blocked" or "too_many_devices") return new SendOutcome(SendFailure.Fatal, said, null, ex);
                // The relay itself in trouble (busy, under maintenance, full, an answer not understood): as not reached.
                return new SendOutcome(SendFailure.Offline, said, null, ex);
            }
            if (inner is HttpRequestException or IOException or UploadInterruptedException or StorageException or OperationCanceledException)
                return new SendOutcome(SendFailure.Offline, said, null, ex);
            return new SendOutcome(SendFailure.Item, said, null, ex);
        }

        /// <summary>Stops the queue (the status bar's cancel): the document under way is dropped, the rest are not sent.</summary>
        internal static void CancelBatch()
        {
            Log.Debug("phone reading: the queue stopped by the reader");
            queue.Cancel();
        }

        /// <summary>"Sending 2/5" for the status bars; null while nothing runs.</summary>
        private static string BatchStatusText() =>
            !queue.Running ? null
            : queue.Stopping ? F("batchStopping")
            : queue.WaitingForRelay ? F("batchWaiting")
            : string.Format(F("batchProgress"), queue.Position, queue.Total);

        private static string NotSentText(SendQueueItem<BatchDoc> item) =>
            item.State == SendState.Canceled ? F("batchCanceled")
            : item.NotTried ? item.Failure switch
            {
                SendFailure.Offline => F("batchNotTriedOffline"),
                SendFailure.PerDay => F("batchOverPerDay"),
                SendFailure.RateLimited => F("batchNotTriedBusy"),
                _ => F("batchNotTried"),
            }
            : item.Said ?? (item.Error != null ? Explain(item.Error) : F("somethingWrong"));

        // The last run's results, for the checks (phone.batch).
        private static JsonArray lastRun = new();
        private static int runsEnded;

        /// <summary>A run of the queue ended: one notice with every document's result; what was not sent can be tried
        /// again from it. A problem only a new inbox or another storage helps is said as any send says it.</summary>
        private static void OnBatchFinished(IReadOnlyList<SendQueueItem<BatchDoc>> done)
        {
            var results = new JsonArray();
            foreach (var item in done)
                results.Add(new JsonObject
                {
                    ["path"] = item.Payload.Path, ["name"] = item.Payload.Name, ["state"] = item.State.ToString(), ["failure"] = item.Failure.ToString(),
                    ["notTried"] = item.NotTried, ["said"] = item.State == SendState.Sent ? "" : NotSentText(item),
                    ["object"] = item.Payload.Sent?.ObjectId, ["bytes"] = item.Payload.Sent?.Bytes ?? 0, ["title"] = item.Payload.Sent?.Title,
                });
            lastRun = results;
            runsEnded++;
            var sent = done.Count(i => i.State == SendState.Sent);
            Log.Debug($"phone reading: the queue ended: {sent} of {done.Count} sent ({string.Join(", ", done.Where(i => i.State != SendState.Sent).Select(i => $"{i.Payload.Name}: {i.State} {i.Failure}"))})");
            if (quietEnd) { quietEnd = false; return; }
            if (done.Count == 0 || LiveApp(done[0].Payload.App) is not { } app) return;

            var lines = new List<string> { sent == done.Count ? string.Format(F("batchDoneAll"), sent) : string.Format(F("batchDoneSome"), sent, done.Count) };
            foreach (var item in done)
                lines.Add(item.State == SendState.Sent ? "✓ " + item.Payload.Name : "✗ " + string.Format(F("batchResultLine"), item.Payload.Name, NotSentText(item)));
            var chosen = done.Select(i => i.Payload.To).FirstOrDefault(t => t is { Count: > 0 });
            if (chosen != null && sent > 0) lines.Add(string.Format(F("sentOnlyTo"), NamesOf(chosen)));
            var shrunk = done.Sum(i => i.Payload.Sent?.Shrunk ?? 0);
            if (shrunk > 0) lines.Add(string.Format(F("shrunk"), shrunk));
            var unsent = done.Where(i => i.State != SendState.Sent).Select(i => i.Payload).ToList();
            var retry = unsent.Count == 0 ? null : new[]
            {
                new NoticeAction
                {
                    Text = string.Format(F("batchRetry"), unsent.Count), AutomationId = "PhoneBatchRetry",
                    Run = () =>
                    {
                        app.UIViewModel.HideNotice("phone-batch");
                        Log.Debug($"phone reading: {unsent.Count} unsent document(s) tried again");
                        queue.Add(unsent.Select(d => new BatchDoc { Path = d.Path, Name = d.Name, To = d.To, App = d.App }));
                    },
                },
            };
            app.UIViewModel.ShowNotice(new Notice
            {
                Key = "phone-batch",
                AutomationId = "PhoneBatchNotice",
                Text = string.Join("\n", lines),
                Actions = retry ?? Array.Empty<NoticeAction>(),
                // All sent: it goes by itself; something not sent stays until it is read.
                Timeout = unsent.Count == 0 ? TimeSpan.FromSeconds(12) : null,
                InHistory = true,
            });
            // Only a new inbox, another storage or another choice of phones helps: said with its way out, as for one document.
            if (done.FirstOrDefault(i => i.Failure == SendFailure.Fatal && !i.NotTried && i.Error != null) is { } fatal)
                Run(app, () => Task.FromException(fatal.Error));
        }

        /// <summary>
        /// A window is closing while the queue runs. With another window open the queue goes on there. The last one asks:
        /// what is not sent yet, by name - keep sending (the window stays) or stop and close (the document under way is
        /// dropped, the queue ends, then the window closes). True: close.
        /// </summary>
        internal static async Task<bool> MayCloseAsync(Typedown.Windows.MainWindow window)
        {
            try
            {
                if (Typedown.Windows.MainWindow.AllWindows.Any(w => w != window && !w.IsGoingAway)) return true;
                if (!queue.Running || queue.Stopping || queue.Unsent is not { Count: > 0 } unsent)
                {
                    OffscreenRenderer.CloseShared();
                    return true;
                }
                var names = string.Join("\n", unsent.Take(10).Select(d => "• " + d.Name)) + (unsent.Count > 10 ? "\n…" : "");
                var dialog = AppContentDialog.Create(F("batchTitle"), string.Format(F("batchCloseAsk"), unsent.Count) + "\n\n" + names, F("batchKeepSending"), F("batchStopAndClose"));
                dialog.DefaultButton = ContentDialogButton.Close;
#if AUTOMATION_TEST_HOST
                openDialog = dialog;
#endif
                if (await dialog.ShowAsync(window.AppViewModel.XamlRoot) != ContentDialogResult.Primary) return false;
                Log.Debug($"phone reading: the window closes, the queue stopped with {queue.Unsent.Count} not sent");
                if (queue.Running)
                {
                    quietEnd = true;
                    queue.Cancel();
                    try { await queue.Completion.WaitAsync(TimeSpan.FromSeconds(8)); }
                    catch (TimeoutException) { Log.WriteLocal("PhoneReading", "the queue did not stop in 8 s; closing"); }
                }
                OffscreenRenderer.CloseShared();
                return true;
            }
            catch (Exception ex)
            {
                // Never in the way of closing.
                Log.WriteLocal("PhoneReading", "asking before the window closes: " + ex);
                return true;
            }
        }

#if AUTOMATION_TEST_HOST
        // phone.render: "" (the page off screen, the window's page when it cannot), "page" (the window's page only),
        // "none" (neither renders).
        private static string testRender = "";
        // phone.usage: what the card takes the relay to hold and to have counted today.
        private static RelayUsage testUsage;
        // phone.fault: what the next uploads meet (TestFaultAsync), and how many uploads it has seen.
        private static string testFault;
        private static int testFaultCalls;

        /// <summary>phone.batchOffer: these paths (a JSON array) offered as a drop on the strip does.</summary>
        private static void TestOffer(AppViewModel app, string json) =>
            OfferBatch(app, (JsonNode.Parse(json) as JsonArray ?? new JsonArray()).Select(Str).Where(p => p != null).ToList());

        /// <summary>phone.usage: JSON {"today", "stored"}; "" for the relay's own.</summary>
        private static void SetTestUsage(string json)
        {
            var o = string.IsNullOrEmpty(json) ? null : JsonNode.Parse(json) as JsonObject;
            testUsage = o == null ? null : new RelayUsage((int)(Number(o["today"]) ?? 0), Number(o["stored"]) ?? 0, new Dictionary<string, long>(), true);
        }

        private static void SetTestFault(string value)
        {
            testFault = string.IsNullOrEmpty(value) ? null : value;
            testFaultCalls = 0;
        }

        /// <summary>
        /// phone.fault: what an upload meets instead of the relay (or the storage), parts joined by ";", each
        /// "kind[:number][@n]" - from the n-th upload since it was set (1 when left out):
        /// slow:ms (waits that long first, then goes on), offline (not reached, every time), offline-once, perday (429, the
        /// day's uploads used up), burst:seconds (429 once, try again in that many seconds), quota-once (507, no space).
        /// </summary>
        private static async Task TestFaultAsync(Inbox inbox, CancellationToken ct)
        {
            var fault = testFault;
            if (fault == null) return;
            var call = Interlocked.Increment(ref testFaultCalls);
            foreach (var part in fault.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var from = 1;
                var what = part;
                if (part.LastIndexOf('@') is > 0 and var at) { from = int.Parse(part[(at + 1)..], System.Globalization.CultureInfo.InvariantCulture); what = part[..at]; }
                if (call < from) continue;
                var colon = what.IndexOf(':');
                var kind = colon < 0 ? what : what[..colon];
                var number = colon < 0 ? 0 : long.Parse(what[(colon + 1)..], System.Globalization.CultureInfo.InvariantCulture);
                void Once() => testFault = string.Join(";", fault.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(p => p != part)) is { Length: > 0 } rest ? rest : null;
                var limits = (KnownLimits() ?? new RelayLimits("free", 2 * 1024 * 1024, 5 * 1024 * 1024, 3, 20, null)).ToJson();
                Log.Debug($"phone reading: test fault {part} at upload {call}");
                switch (kind)
                {
                    case "slow": await Task.Delay((int)number, ct); break;
                    case "offline": throw new HttpRequestException("test fault: not reached");
                    case "offline-once": Once(); throw new HttpRequestException("test fault: not reached (once)");
                    case "perday": throw new RelayException((System.Net.HttpStatusCode)429, "rate_limited", new JsonObject { ["retry_after"] = "tomorrow", ["limits"] = limits });
                    case "burst": Once(); throw new RelayException((System.Net.HttpStatusCode)429, "rate_limited", new JsonObject { ["retry_after"] = number });
                    case "quota-once": Once(); throw new RelayException((System.Net.HttpStatusCode)507, "quota_exceeded", new JsonObject { ["left"] = 0, ["limits"] = limits });
                }
            }
        }

        /// <summary>phone.batch: the card as it shows now, the queue, the last run's results and how the documents were rendered.</summary>
        private static string BatchForTests() => new JsonObject
        {
            ["card"] = lastCard?.DeepClone(),
            ["running"] = queue.Running, ["stopping"] = queue.Stopping, ["waiting"] = queue.WaitingForRelay,
            ["position"] = queue.Position, ["total"] = queue.Total, ["status"] = BatchStatusText() ?? "",
            ["last"] = lastRun.DeepClone(), ["runs"] = runsEnded,
            ["render"] = new JsonObject
            {
                ["offscreen"] = renderedOffscreen, ["page"] = renderedByPage, ["started"] = OffscreenRenderer.Started,
                ["startMs"] = OffscreenRenderer.LastStartMs, ["lastMs"] = OffscreenRenderer.LastRenderMs,
                ["memoryBefore"] = OffscreenRenderer.MemoryBeforeStart, ["memoryAfter"] = OffscreenRenderer.MemoryAfterFirst,
            },
        }.ToJsonString();
#endif
    }
}
#endif
