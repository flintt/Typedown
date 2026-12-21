using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Typedown.Automation;
using Typedown.Core.Controls;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// Send to phone for local automation (the user's no. 67, 2026-12-16: phone.list and phone.send, the MCP tools
    /// typedown_list_phones and typedown_send_to_phone, typedownctl phones and send-to-phone). The same path as the menus
    /// and the queue of several documents: the document rendered off screen (the reader's tab stays), packed, sealed and
    /// uploaded to the relay or the person's own storage, with its limits, its pictures made smaller to fit, the chosen
    /// phones. Never a dialog: the switch off, the relay not agreed to, no phone yet are errors that say who can fix it.
    /// Each send says in the window which program sent what, and goes in the log with the program's name.
    /// </summary>
    internal static partial class PhoneReading
    {
        /// <summary>The window to work in: the document's, else the one last active.</summary>
        private static RegisteredWindow<AppViewModel> AutomationWindow(RegisteredWindow<AppViewModel> preferred = null)
        {
            if (preferred != null) return preferred;
            var windows = AutomationWindows.Registry.Snapshot();
            var live = LiveApp(null);
            return windows.FirstOrDefault(w => w.Window == live) ?? windows.FirstOrDefault()
                ?? throw new AutomationException(AutomationErrorKind.window_not_found, "No window is open.");
        }

        /// <summary>On the window's thread, as the menus run, and awaited there.</summary>
        private static async Task<T> OnWindowAsync<T>(RegisteredWindow<AppViewModel> window, Func<AppViewModel, Task<T>> work) =>
            await (await window.Dispatcher.InvokeAsync(() => work(window.Window)).ConfigureAwait(false)).ConfigureAwait(false);

        /// <summary>A send would go without asking the person: own storage chosen, or the relay agreed to (an inbox here
        /// counts, as ConsentAsync takes it).</summary>
        private static bool AutomationSetUp(AppViewModel app)
        {
            if (OwnStorageState()) return true;
            if (app?.SettingsViewModel?.SendToPhoneConsented == true) return true;
#if AUTOMATION_TEST_HOST
            if (askWithInbox) return false;
#endif
            return File.Exists(StatePath);
        }

        private static async Task<PhoneState> AutomationPhonesAsync(AppViewModel app, bool refresh, CancellationToken ct)
        {
            var result = new PhoneState { Enabled = Enabled(app), SetUp = AutomationSetUp(app) };
            var state = ReadStateQuietly();
            if (result.SetUp) result.Transport = Str(state?["t"]) is "webdav" or "s3" ? Str(state["t"]) : "relay";
            var ids = (state?["phones"] as JsonArray)?.Select(Str).Where(d => d != null).ToList() ?? new List<string>();
            IReadOnlyList<RelayDevice> devices = null;
            // Nothing asked of the relay while the switch is off or before the person set it up (PR56: off sends nothing).
            if (refresh && result.Enabled && result.SetUp && Str(state?["inbox"]) != null)
            {
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limit.CancelAfter(TimeSpan.FromSeconds(20));
                    var inbox = await EnsureInboxAsync();
                    devices = await DevicesOf(inbox, limit.Token);
                    await NotePhones(app, inbox, devices);
                    ids = devices.Where(d => d.Kind == "phone" && !d.Revoked).Select(d => d.Device).ToList();
                    result.Fresh = true;
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    Log.Debug($"phone reading: automation: the phones not listed now ({ex.GetType().Name}): as last known");
                }
            }
            foreach (var id in ids)
            {
                var device = devices?.FirstOrDefault(d => d.Device == id);
                var own = result.Transport is "webdav" or "s3";
                result.Phones.Add(new PhoneInfo
                {
                    PhoneId = id,
                    Name = DisplayName(id),
                    LastSeen = own || string.IsNullOrEmpty(device?.Seen) ? null : device.Seen,
                    Added = string.IsNullOrEmpty(device?.Added) ? null : device.Added,
                });
            }
            var choice = ChoiceNow();
            result.CanChoose = choice.Possible;
            // Also when a choice is possible but some phones take every document (they are named).
            result.ChooseNote = choice.Why;
            return result;
        }

        /// <summary>The reason phone_send_failed gives for a failure, by what the queue makes of it (FailureOf).</summary>
        private static AutomationException AutomationFailure(Exception ex)
        {
            var outcome = FailureOf(ex);
            var inner = ex is RotationPendingException ? ex.InnerException : ex;
            var reason = outcome.Failure switch
            {
                SendFailure.Item => "document",
                SendFailure.Offline => "offline",
                SendFailure.PerDay => "perDay",
                SendFailure.RateLimited => "rateLimited",
                SendFailure.Space => "space",
                _ => inner is ChosenPhonesGoneException or ChoiceUnavailableException ? "choiceUnavailable" : "setup",
            };
            return PhoneMethods.Failed(reason, outcome.Said ?? Explain(ex), outcome.RetryAfter?.TotalSeconds);
        }

        /// <summary>One document sent for a program: its text (the editor's, or the file's), rendered off screen and sent.</summary>
        private static async Task<PhoneSendResult> AutomationSendAsync(AppViewModel app, string text, string path, object untitledKey, bool unsaved,
            IReadOnlyList<string> to, string client, CancellationToken ct)
        {
            if (!Enabled(app)) PhoneMethods.Ready(new PhoneState { Enabled = false });
            if (!AutomationSetUp(app)) PhoneMethods.Ready(new PhoneState { Enabled = true, SetUp = false });
            // A send of the menus or the queue under way: after it, as the queue waits.
            var waited = Stopwatch.StartNew();
            while (Interlocked.CompareExchange(ref sending, 1, 0) != 0)
            {
                if (waited.Elapsed > TimeSpan.FromMinutes(3)) throw PhoneMethods.Failed("busy", F("alreadySending"), null);
                await Task.Delay(200, ct);
            }
            try
            {
                var inbox = await EnsureInboxAsync();
                RetryRetiredLater();
                var knownPhones = (ReadStateQuietly()?["phones"] as JsonArray)?.Count ?? 0;
                if (knownPhones == 0)
                {
                    var devices = await DevicesOf(inbox, ct);
                    await NotePhones(app, inbox, devices);
                    if (!devices.Any(d => d.Kind == "phone" && !d.Revoked)) PhoneMethods.Ready(new PhoneState { Enabled = true, SetUp = true });
                }
                var xhtml = await RenderSourceAsync(app, text, ct) ?? throw PhoneMethods.Failed("document", F("batchNotRendered"), null);
                ct.ThrowIfCancellationRequested();
                var chosen = to is { Count: > 0 } ? to.ToList() : null;
                var sent = await SendRenderedAsync(app, inbox, knownPhones, text, xhtml, path, untitledKey, chosen, null, ct);
                // Every phone gone since this PC last looked (the object is deleted again).
                if (sent == null) PhoneMethods.Ready(new PhoneState { Enabled = true, SetUp = true });
                var notReached = to is { Count: > 0 } ? to.Where(d => !chosen.Contains(d)).ToList() : new List<string>();
                Log.Debug($"phone reading: automation: '{client}' sent a document ({(path != null ? "a file" : "untitled")}{(unsaved ? ", unsaved changes" : "")}), {sent.Bytes} bytes, to {(chosen == null ? "every phone" : $"{chosen.Count} chosen phone(s)")}");
                var said = string.Format(F("automationSent"), client, sent.Title);
                if (chosen is { Count: > 0 }) said += "\n" + string.Format(F("sentOnlyTo"), NamesOf(chosen));
                if (sent.Shrunk > 0) said += "\n" + string.Format(F("shrunk"), sent.Shrunk);
                if (sent.Skipped > 0) said += "\n" + string.Format(F("skipped"), sent.Skipped);
                app.UIViewModel.ShowNotice(new Notice
                {
                    Key = "phone-automation",
                    AutomationId = "PhoneAutomationSentNotice",
                    Text = said,
                    Timeout = TimeSpan.FromSeconds(10),
                    InHistory = true,
                });
                return new PhoneSendResult
                {
                    Title = sent.Title,
                    Bytes = sent.Bytes,
                    Transport = inbox.Own == null ? "relay" : Str(ReadStateQuietly()?["t"]) ?? "webdav",
                    Unsaved = unsaved,
                    NotReached = notReached,
                    PicturesMadeSmaller = sent.Shrunk,
                    PicturesLeftOut = sent.Skipped,
                };
            }
            catch (AutomationException) { throw; }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                Log.WriteLocal("PhoneReading", $"automation: '{client}': not sent: {ex}");
                NoteRelayNotice(app, ex);
                throw AutomationFailure(ex);
            }
            finally { Volatile.Write(ref sending, 0); }
        }

        /// <summary>The automation API's way into Send to phone (AutomationService registers it).</summary>
        internal sealed class AutomationHost(IAutomationHost documents) : IPhoneHost
        {
            public Task<PhoneState> GetPhonesAsync(bool refresh, CancellationToken cancellationToken) =>
                OnWindowAsync(AutomationWindow(), app => AutomationPhonesAsync(app, refresh, cancellationToken));

            public async Task<PhoneSendResult> SendAsync(PhoneSendRequest request, CancellationToken cancellationToken)
            {
                if (request.DocumentId != null)
                {
                    var found = await AutomationWindows.FindDocumentAsync(request.DocumentId)
                        ?? throw new AutomationException(AutomationErrorKind.document_not_found, "No open document has that id.",
                            new Dictionary<string, object> { ["documentId"] = request.DocumentId });
                    // The editor's latest text (what was typed and not yet reported counts), as document.get "latest" reads it.
                    var snapshot = await documents.GetDocumentAsync(request.DocumentId, true, cancellationToken);
                    var path = snapshot.Info.Path;
                    if (snapshot.Text.Length > SendBatch.MaxSourceBytes)
                        throw PhoneMethods.Failed("document", ReasonText(BatchReason.SourceTooLarge, snapshot.Text.Length, null), null);
                    return await OnWindowAsync(found.Window, app => AutomationSendAsync(app, snapshot.Text, path, path == null ? found.Tab : null,
                        !snapshot.Info.Saved, request.To, request.Client, cancellationToken));
                }
                var file = request.Path!;
                // Markdown and text files only, as the side bar's "Send n documents to phone…" takes them.
                if (!SendBatch.IsDocument(file))
                    throw Params.Invalid("path", "notADocument", "Only Markdown and text files are sent to the phone.");
                var window = AutomationWindow();
                return await OnWindowAsync(window, async app =>
                {
                    var read = await ReadDocumentAsync(file);
                    if (read.Problem == BatchReason.Missing) throw Params.Invalid("path", "notFound", "No such file.");
                    if (read.Problem != BatchReason.None) throw PhoneMethods.Failed("document", ReasonText(read.Problem, read.Bytes, null), null);
                    return await AutomationSendAsync(app, read.Text, Path.GetFullPath(file), null, read.Unsaved, request.To, request.Client, cancellationToken);
                });
            }
        }
    }
}
#endif
