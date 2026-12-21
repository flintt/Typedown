using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace Typedown.Automation
{
    /// <summary>A phone paired with this PC, as Phone reading's dialog lists it.</summary>
    public sealed class PhoneInfo
    {
        /// <summary>The phone's device id in the inbox (26 characters).</summary>
        public string PhoneId { get; set; } = "";
        /// <summary>The name the dialog shows: the one given on this PC, else the phone's own, else "Phone XXXX".</summary>
        public string Name { get; set; } = "";
        /// <summary>When the relay last heard from it (ISO 8601); null on one's own storage, which does not know.</summary>
        public string? LastSeen { get; set; }
        /// <summary>When it was added (ISO 8601), where known.</summary>
        public string? Added { get; set; }
    }

    /// <summary>Send to phone as it stands on this PC.</summary>
    public sealed class PhoneState
    {
        /// <summary>Settings > Export > Send to phone is on.</summary>
        public bool Enabled { get; set; }
        /// <summary>A send would go without asking the person anything first: the relay agreed to, or one's own storage
        /// chosen, and an inbox made. False: they have to set it up once in the app (File > Export > Phone reading…).</summary>
        public bool SetUp { get; set; }
        /// <summary><c>relay</c>, <c>webdav</c> or <c>s3</c>; null when not set up.</summary>
        public string? Transport { get; set; }
        /// <summary>A document can go to some of the phones only (the relay or every phone's app takes it).</summary>
        public bool CanChoose { get; set; }
        /// <summary>Why not, in the person's words, when <see cref="CanChoose"/> is false.</summary>
        public string? ChooseNote { get; set; }
        /// <summary>The list was just read from the relay or the storage (false: as this PC last knew it).</summary>
        public bool Fresh { get; set; }
        public List<PhoneInfo> Phones { get; set; } = new();
    }

    /// <summary>What phone.send asks for: one document - an open one, or a file - for these phones (null: every one).</summary>
    public sealed class PhoneSendRequest
    {
        public string? DocumentId { get; set; }
        public string? Path { get; set; }
        /// <summary>Phone ids; null for every phone.</summary>
        public IReadOnlyList<string>? To { get; set; }
        /// <summary>The client's display name (for the log and the window's notice).</summary>
        public string Client { get; set; } = "";
    }

    /// <summary>A document sent: it is in the inbox (the relay's or one's own storage) until the phones fetch it.</summary>
    public sealed class PhoneSendResult
    {
        public string Title { get; set; } = "";
        /// <summary>The sealed package's size.</summary>
        public long Bytes { get; set; }
        public string Transport { get; set; } = "relay";
        /// <summary>The document's text had changes not saved to its file: what was sent is the text in the editor.</summary>
        public bool Unsaved { get; set; }
        /// <summary>Chosen phones the relay said were no longer in the inbox (the rest were sent to).</summary>
        public List<string> NotReached { get; set; } = new();
        public int PicturesMadeSmaller { get; set; }
        public int PicturesLeftOut { get; set; }
    }

    /// <summary>
    /// What phone.list and phone.send need from the application: Send to phone's own way of sending (PhoneReading on
    /// Windows). The host never shows a dialog: what would need the person (the switch off, the relay not agreed to, no
    /// phone yet) is an error that says so. It throws <c>phone_send_failed</c> (with <c>data.reason</c>) for a send that
    /// did not go, <c>document_not_found</c> for an unknown document, <c>invalid_params</c> for a path it does not send.
    /// </summary>
    public interface IPhoneHost
    {
        /// <param name="refresh">Ask the relay or the storage for the list now (a network request); when that fails the list
        /// this PC knows is returned with <see cref="PhoneState.Fresh"/> false.</param>
        Task<PhoneState> GetPhonesAsync(bool refresh, CancellationToken cancellationToken);

        /// <summary>Renders, packs, seals and uploads the document as File > Export > Send to phone does, without showing it.</summary>
        Task<PhoneSendResult> SendAsync(PhoneSendRequest request, CancellationToken cancellationToken);
    }

    /// <summary>
    /// phone.list and phone.send (docs/automation-api-spec.md, section 3.5): the paired phones, and a document sent to
    /// them through Send to phone's own path - the relay or the person's own storage, its limits and its results. Only to
    /// this PC's own paired phones; refused while Settings > Export > Send to phone is off or before the person has set it
    /// up. Each send is logged and shown in the window with the client's name (<paramref name="onSend"/>).
    /// </summary>
    public static class PhoneMethods
    {
        /// <param name="onSend">After each successful send: the client's display name, what was sent (a document id or a
        /// path) and the result.</param>
        public static MethodTable AddTo(MethodTable table, IPhoneHost host, Action<string, PhoneSendRequest, PhoneSendResult>? onSend = null)
        {
            table.Add(new MethodDescriptor("phone.list", Scopes.PhoneRead, "phone.list/1", async (c, ct) =>
            {
                var refresh = c.Params.OptionalBoolean("refresh", true);
                var state = await host.GetPhonesAsync(refresh, ct).ConfigureAwait(false);
                var result = new JObject
                {
                    ["enabled"] = state.Enabled,
                    ["setUp"] = state.SetUp,
                    ["transport"] = state.Transport is string t ? (JToken)t : JValue.CreateNull(),
                    ["canChoose"] = state.CanChoose,
                    ["fresh"] = state.Fresh,
                    ["phones"] = new JArray(state.Phones.Select(Phone)),
                };
                // Why there is no choice, or which phones take every document whatever is chosen.
                if (state.ChooseNote != null) result["chooseNote"] = state.ChooseNote;
                return result;
            }));
            table.Add(new MethodDescriptor("phone.send", Scopes.PhoneSend, "phone.send/1", async (c, ct) =>
            {
                var p = c.Params;
                var documentId = p.OptionalString("documentId", allowEmpty: false);
                var path = p.OptionalString("path", allowEmpty: false);
                if ((documentId == null) == (path == null))
                    throw Params.Invalid(documentId == null ? "documentId" : "path", "oneOfDocumentIdOrPath", "Give documentId or path, not both.");
                if (path != null && !IsAbsolute(path)) throw Params.Invalid("path", "notAbsolute", "path must be an absolute path.");
                var asked = p.OptionalStringArray("phones");
                if (asked != null && asked.Count == 0) throw Params.Invalid("phones", "empty", "phones names at least one phone; leave it out to send to every phone.");

                // What needs the person is said before anything is read or rendered.
                var state = await host.GetPhonesAsync(refresh: false, ct).ConfigureAwait(false);
                Ready(state);
                var to = asked == null ? null : Resolve(state, asked);
                // Every phone named: the same as none named (the document replaces its earlier version on all of them).
                if (to != null && state.Phones.All(ph => to.Contains(ph.PhoneId))) to = null;
                if (to != null && !state.CanChoose)
                    throw Failed("choiceUnavailable", state.ChooseNote ?? "A document cannot go to some of the phones only here.", null);

                var request = new PhoneSendRequest
                {
                    DocumentId = documentId,
                    Path = path,
                    To = to,
                    Client = AutomationServer.DisplayName(c.Session.Client?.Name),
                };
                var sent = await host.SendAsync(request, ct).ConfigureAwait(false);
                try { onSend?.Invoke(request.Client, request, sent); } catch { }

                // The names as this PC knows them now (a send may have learnt new ones).
                var known = await KnownAsync(host, state, ct).ConfigureAwait(false);
                var reached = (to ?? (IEnumerable<string>)state.Phones.Select(ph => ph.PhoneId).ToList()).Where(id => !sent.NotReached.Contains(id));
                var result = new JObject
                {
                    ["status"] = "sent",
                    ["title"] = sent.Title,
                    ["bytes"] = sent.Bytes,
                    ["transport"] = sent.Transport,
                    ["unsaved"] = sent.Unsaved,
                    ["allPhones"] = to == null,
                    ["to"] = new JArray(reached.Select(id => Named(known, id))),
                    ["notReached"] = new JArray(sent.NotReached.Select(id => Named(known, id))),
                    ["picturesMadeSmaller"] = sent.PicturesMadeSmaller,
                    ["picturesLeftOut"] = sent.PicturesLeftOut,
                };
                if (documentId != null) result["documentId"] = documentId;
                if (path != null) result["path"] = path;
                return result;
            }));
            return table;
        }

        private static async Task<PhoneState> KnownAsync(IPhoneHost host, PhoneState before, CancellationToken ct)
        {
            try { return await host.GetPhonesAsync(refresh: false, ct).ConfigureAwait(false); }
            catch (Exception) { return before; }
        }

        /// <summary>The send can go without the person: on, set up, a phone there. Otherwise the error says what they do.</summary>
        public static void Ready(PhoneState state)
        {
            if (!state.Enabled)
                throw new AutomationException(AutomationErrorKind.send_to_phone_off,
                    "Send to phone is turned off (Settings > Export > Send to phone). Only the person can turn it on.");
            if (!state.SetUp)
                throw new AutomationException(AutomationErrorKind.phone_setup_required,
                    "Send to phone is not set up on this PC yet: the person has to choose how documents go (the relay or their own storage) and pair a phone once, in File > Export > Phone reading.");
            if (state.Phones.Count == 0)
                throw new AutomationException(AutomationErrorKind.no_phones,
                    "No phone is paired with this PC. The person adds one in File > Export > Phone reading.");
        }

        /// <summary>The phones asked for, by id or by name (case and surrounding spaces do not matter), as ids.</summary>
        public static List<string> Resolve(PhoneState state, IReadOnlyList<string> asked)
        {
            var ids = new List<string>();
            foreach (var wanted in asked)
            {
                var w = wanted.Trim();
                var byId = state.Phones.FirstOrDefault(ph => string.Equals(ph.PhoneId, w, StringComparison.OrdinalIgnoreCase));
                var matches = byId != null ? new List<PhoneInfo> { byId }
                    : state.Phones.Where(ph => string.Equals(ph.Name.Trim(), w, StringComparison.CurrentCultureIgnoreCase)).ToList();
                if (matches.Count == 1)
                {
                    if (!ids.Contains(matches[0].PhoneId)) ids.Add(matches[0].PhoneId);
                    continue;
                }
                var data = new Dictionary<string, object?>
                {
                    ["phone"] = wanted,
                    ["reason"] = matches.Count == 0 ? "unknown" : "ambiguous",
                    ["phones"] = state.Phones.Select(ph => new Dictionary<string, object?> { ["phoneId"] = ph.PhoneId, ["name"] = ph.Name }).ToList(),
                };
                throw new AutomationException(AutomationErrorKind.phone_not_found,
                    matches.Count == 0 ? $"No paired phone is called '{wanted}'." : $"{matches.Count} paired phones are called '{wanted}': name it by its phoneId.", data);
            }
            return ids;
        }

        /// <summary>A send that did not go: <paramref name="reason"/> says what kind of failure (see the spec, 3.5), said
        /// the person's words for it.</summary>
        public static AutomationException Failed(string reason, string said, double? retryAfterSeconds)
        {
            var data = new Dictionary<string, object?> { ["reason"] = reason, ["said"] = said };
            if (retryAfterSeconds is double s) data["retryAfterSeconds"] = Math.Ceiling(s);
            return new AutomationException(AutomationErrorKind.phone_send_failed, "The document was not sent: " + said, data);
        }

        /// <summary>The reasons phone_send_failed gives.</summary>
        public static readonly IReadOnlyList<string> FailureReasons = new[]
        {
            // This document's own problem: too large even with its pictures made smaller, not rendered, its file gone.
            "document",
            // The relay or the storage not reached (or the relay in trouble): try again later.
            "offline",
            // The relay asks to wait a while (retryAfterSeconds when it says how long).
            "rateLimited",
            // Today's uploads are used up.
            "perDay",
            // The inbox's space is full until the phones fetch what waits or it expires.
            "space",
            // Only the person can fix it in the app (the inbox lost, the storage removed, the relay refuses this app).
            "setup",
            // The phones chosen cannot be chosen here, or none of them is in the inbox any more.
            "choiceUnavailable",
            // Another send kept Send to phone busy too long.
            "busy",
        };

        private static bool IsAbsolute(string path) =>
            path.StartsWith("/", StringComparison.Ordinal) || path.StartsWith(@"\\", StringComparison.Ordinal)
            || (path.Length >= 3 && char.IsLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'));

        private static JObject Phone(PhoneInfo ph) => new()
        {
            ["phoneId"] = ph.PhoneId,
            ["name"] = ph.Name,
            ["lastSeen"] = ph.LastSeen is string s ? (JToken)s : JValue.CreateNull(),
            ["added"] = ph.Added is string a ? (JToken)a : JValue.CreateNull(),
        };

        private static JObject Named(PhoneState known, string id) => new()
        {
            ["phoneId"] = id,
            ["name"] = known.Phones.FirstOrDefault(ph => ph.PhoneId == id)?.Name ?? id,
        };
    }
}
