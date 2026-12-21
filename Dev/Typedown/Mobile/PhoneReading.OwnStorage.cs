using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Typedown.Core;
using Typedown.Core.Controls;
using Typedown.Core.Pages.SettingPages;
using Typedown.Core.Services;
using Typedown.Core.Utilities;
using Typedown.Core.ViewModels;
using Typedown.MobileProtocol;
using Typedown.Storage;

#if !NO_SEND_TO_PHONE
namespace Typedown.Mobile
{
    /// <summary>
    /// Send to phone through the user's own WebDAV or S3 (protocol §6-§8.3; free in every edition, the user 2026-12-03):
    /// the inbox is a location - a folder, or a bucket and prefix - under one of the connections saved in Settings > Cloud
    /// storage (StorageConnectionStore, docs/remote-storage-design.md §1: connections and locations; 2026-12-04, the
    /// user: storage is set up there, not inside Send to phone), its key and the phones' credentials in the credential
    /// locker as the relay's secrets are. The relay stays the default; Phone reading's Change… (or the first use's "Use my
    /// own storage…") chooses.
    /// </summary>
    internal static partial class PhoneReading
    {
        private static readonly HttpClient storageHttp = StorageHttp.Create(TimeSpan.FromSeconds(60));

        /// <param name="Phone">Other credentials for the phones (recommended), or null: the PC's own go in the QR code.</param>
        private sealed record OwnInbox(StorageInbox Store, string ConnectionId, StorageConnection Connection, (string User, string Secret)? Phone);

        // The devices' records as last read on own storage, by device: one whose marker names the same SHA-256 is not
        // downloaded again (StorageInbox.Devices).
        private static readonly ConcurrentDictionary<string, StorageDevice> ownRecords = new();
        // This PC's pairing slots under way: the clean-up after a send leaves them alone.
        private static readonly ConcurrentDictionary<string, byte> activeSlots = new();

        private const int MinPassphrase = 6;

        /// <summary>Whether the inbox this install has is on own storage (the state file says so).</summary>
        private static bool OwnStorageState() =>
            ReadStateQuietly() is { } state && Str(state["t"]) is "webdav" or "s3";

        private static string OwnStorageDescription()
        {
            var state = ReadStateQuietly();
            return state == null ? "" : OwnStorageDescriptionUnlocked(state);
        }

        /// <summary>"name: where" for the state's location (the connection's name, then the folder's address).</summary>
        private static string OwnStorageDescriptionUnlocked(JsonObject state)
        {
            try
            {
                if (Str(state["connection"]) is not { } id) return "";
                // Removed in Settings > Cloud storage: said so, by the name the state kept.
                if (StorageConnectionStore.All().FirstOrDefault(e => e.Id == id) is not { } entry)
                    return Str(state["connectionName"]) is { Length: > 0 } gone ? "“" + gone + "” – " + F("phoneStorageRemoved") : F("phoneStorageRemoved");
                var where = LocationOf(state, null, entry).On(entry.Connection).Describe();
                return entry.Name is { Length: > 0 } name ? name + ": " + where : where;
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "describing the storage: " + ex.Message); return ""; }
        }

        /// <summary>The inbox's location: the state's (or the locker entry's), else - an inbox set before locations
        /// (1.4.5.x) - the folder and bucket its connection was saved with.</summary>
        private static StorageLocation LocationOf(JsonObject state, JsonObject own, StorageConnectionStore.Entry entry) =>
            StorageLocation.FromJson(state?["location"]) ?? StorageLocation.FromJson(own?["location"])
            ?? new StorageLocation(entry.Id, entry.Connection.Bucket, entry.Connection.Folder);

        /// <summary>The inbox on own storage the state and the locker name (with the inbox lock held).</summary>
        private static Inbox LoadOwnInbox(JsonObject state, string id, Secrets s)
        {
            var connectionId = Str(s.Own["connection"]) ?? Str(state["connection"]) ?? throw new InboxLostException("no storage connection named");
            // Off the window's thread (the inbox is loaded on the thread pool); a secret still in the credential locker is
            // taken from there if it answers in a few seconds.
            var entry = StorageConnectionStore.GetAsync(connectionId).GetAwaiter().GetResult(); // ui-wait-ok: off the window's thread, a few seconds at most
            if (entry == null) throw new StorageGoneException(Str(state["connectionName"]) ?? Str(s.Own["connectionName"]));
            if (!entry.SecretKept) throw new StorageSecretMissingException(connectionId);
            // An inbox from before the name was kept: kept now, for the day the connection is removed.
            if (Str(state["connectionName"]) == null)
            {
                try { UpdateState(id, st => st["connectionName"] = entry.Shown); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "keeping the storage's name: " + ex.Message); }
            }
            var location = LocationOf(state, s.Own, entry);
            var connection = location.On(entry.Connection);
            var client = StorageClient.Create(storageHttp, connection);
            var keyId = s.KeyId ?? Str(state["kid"]) ?? throw new InboxLostException($"no key id for inbox {id}");
            return new Inbox(connection.Describe(), id, Str(s.Own["pc"]) ?? Str(state["pc"]), keyId, "", s.Key,
                new OwnInbox(new StorageInbox(client, id), entry.Id, connection, PhoneCredentials(s.Own)));
        }

        private static (string, string)? PhoneCredentials(JsonObject own) =>
            Str(own?["phoneUser"]) is { Length: > 0 } user ? (user, Str(own["phoneSecret"]) ?? "") : null;

        /// <summary>
        /// A new inbox in the connection's folder (with the inbox lock held): whatever was there removed (the caller has
        /// asked when another inbox was), tlm-inbox.json and this PC's record written, the key in the locker.
        /// </summary>
        private static async Task<Inbox> OpenOwnInboxAsync(StorageLocation location, StorageConnection saved, (string User, string Secret)? phone)
        {
            var connectionId = location.ConnectionId;
            var connection = location.On(saved);
            var client = StorageClient.Create(storageHttp, connection);
            var inbox = Ids.ToText(Ids.New());
            var pc = Ids.ToText(Ids.New());
            var keyId = Ids.ToText(Ids.New());
            var key = RandomNumberGenerator.GetBytes(32);
            var now = DateTimeOffset.UtcNow;
            var store = await StorageInbox.Create(client, inbox, now);
            await store.WriteDevice(pc, "pc", PcName, keyId, key, now);
            var t = connection.Kind == StorageKind.WebDav ? "webdav" : "s3";
            // Its name kept too: said when the connection is removed later.
            var connectionName = StorageConnectionStore.All().FirstOrDefault(e => e.Id == connectionId)?.Shown ?? "";
            var own = new JsonObject { ["t"] = t, ["connection"] = connectionId, ["connectionName"] = connectionName, ["pc"] = pc, ["location"] = location.ToJson() };
            if (phone is { } p) { own["phoneUser"] = p.User; own["phoneSecret"] = p.Secret; }
            WriteSecrets(inbox, new Secrets("", key, keyId, null, own));
            RemoveOtherSecrets(inbox);
            var state = new JsonObject { ["v"] = 1, ["t"] = t, ["connection"] = connectionId, ["connectionName"] = connectionName, ["location"] = location.ToJson(), ["inbox"] = inbox, ["pc"] = pc, ["kid"] = keyId, ["docs"] = CarriedDocs(), ["phones"] = new JsonArray() };
            WithStateLock(() => { WriteState(state); return true; });
            Log.Debug($"phone reading: inbox {inbox} opened on own storage ({t})");
            return new Inbox(connection.Describe(), inbox, pc, keyId, "", key, new OwnInbox(store, connectionId, connection, phone));
        }

        /// <summary>Start over on own storage (with the lock held): a new inbox in the same folder; false on the relay.</summary>
        private static async Task<bool> StartOverOwnAsync()
        {
            var state = ReadStateQuietly();
            if (Str(state?["t"]) is not ("webdav" or "s3")) return false;
            // Off the window's thread: the secrets may still be in the credential locker.
            var s = Str(state["inbox"]) is { } id ? await Task.Run(() => ReadSecrets(id)) : null;
            var connectionId = Str(s?.Own?["connection"]) ?? Str(state["connection"]);
            var entry = connectionId == null ? null : await StorageConnectionStore.GetAsync(connectionId);
            if (entry == null) throw new StorageGoneException(Str(state["connectionName"]) ?? Str(s?.Own?["connectionName"]));
            if (!entry.SecretKept) throw new StorageSecretMissingException(connectionId);
            await OpenOwnInboxAsync(LocationOf(state, s?.Own, entry), entry.Connection, PhoneCredentials(s?.Own));
            return true;
        }

        /// <summary>The devices of the inbox as the relay lists them: on own storage from their sealed records (their names kept).</summary>
        private static async Task<IReadOnlyList<RelayDevice>> DevicesOf(Inbox inbox, CancellationToken ct = default)
        {
            if (inbox.Own == null)
            {
                // With the inbox's limits (kept when they changed: the dialog says them), what of the second revision the
                // relay does, and the phones' records fetched where they changed (their names, protocol §4.5).
                var relay = new RelayClient(http, new Uri(inbox.Url));
                var look = await relay.Look(inbox.Id, inbox.Token, ct);
                NoteLimits(inbox, look.Limits);
                await NoteRelayRecordsAsync(inbox, relay, look, ct);
                return look.Devices;
            }
            var kid = Ids.FromText(inbox.KeyId);
            var unreadable = new List<string>();
            var devices = await inbox.Own.Store.Devices(id => id.AsSpan().SequenceEqual(kid) ? inbox.Key : null, ct, ownRecords, unreadable);
            // A phone removed here whose record came back (a rename crossing the removal): removed again, not listed.
            var again = await RemoveReturnedAsync(inbox, devices.Select(d => d.Device).Concat(unreadable));
            if (again.Count > 0)
            {
                devices = devices.Where(d => !again.Contains(d.Device)).ToList();
                unreadable.RemoveAll(again.Contains);
            }
            foreach (var d in devices) ownRecords[d.Device] = d;
            // A listed device whose record does not open now (a phone rewriting it, a PUT cut off) is still a phone of the
            // inbox: waited for, not taken for removed (the own-storage simulation's B1). Shown by the name it had, but
            // taken not to read "to" until its record opens again (V2-a).
            var phones = devices.Where(d => d.Kind == "phone" && d.Device != inbox.PcDevice).ToList();
            foreach (var id in unreadable.Where(id => id != inbox.PcDevice))
                phones.Add(new StorageDevice(id, "phone", ownRecords.TryGetValue(id, out var before) ? before.Name : "", before?.Added ?? "",
                    new HashSet<string>(), RecordSha: ""));
            await NoteOwnRecordsAsync(inbox, phones);
            return devices.Where(d => d.Kind != "phone" || d.Device == inbox.PcDevice).Concat(phones)
                .Select(d => new RelayDevice(d.Device, d.Device == inbox.PcDevice ? "pc" : d.Kind, d.Added, d.Added, false)).ToList();
        }

        /// <summary>The phones removed on this own-storage inbox in the last 180 days (the state's "removed": when, and the
        /// "added" their record said then; no secret).</summary>
        private static Dictionary<string, StorageInbox.RemovedPhone> RemovedPhones(Inbox inbox)
        {
            var result = new Dictionary<string, StorageInbox.RemovedPhone>();
            var state = ReadStateQuietly();
            if (Str(state?["inbox"]) != inbox.Id || state["removed"] is not JsonObject removed) return result;
            foreach (var (device, value) in removed)
            {
                var at = Str(value) ?? Str(value?["at"]);
                if (DateTimeOffset.TryParse(at, out var when) && DateTimeOffset.UtcNow - when < StorageInbox.RemovedKept)
                    result[device] = new StorageInbox.RemovedPhone(when, Str(value?["added"]));
            }
            return result;
        }

        /// <summary>
        /// Protocol §6.3 (2026-12-05/06): a phone this PC removed whose record is listed again. Its record decides: added
        /// again (paired again, by a QR code or a pairing code, however late) - off the removed list, a phone of the inbox;
        /// otherwise (a rename that crossed the removal) removed again, and it finds itself missing and stops. Returns
        /// the ones removed again.
        /// </summary>
        private static async Task<IReadOnlyCollection<string>> RemoveReturnedAsync(Inbox inbox, IEnumerable<string> listed)
        {
            var removed = RemovedPhones(inbox);
            if (removed.Count == 0) return Array.Empty<string>();
            var kid = Ids.FromText(inbox.KeyId);
            var (again, rejoined) = await inbox.Own.Store.RemoveAgain(removed, listed, id => id.AsSpan().SequenceEqual(kid) ? inbox.Key : null);
            if (again.Count > 0) Log.Debug($"phone reading: {again.Count} removed phone(s) had written their record again: removed again");
            if (rejoined.Count > 0)
            {
                Log.Debug($"phone reading: {rejoined.Count} removed phone(s) paired again: kept");
                await ForgetRemovedAsync(inbox, rejoined);
            }
            return again;
        }

        /// <summary>Of the device ids a code's watcher found new on own storage: those not removed here, and those removed
        /// whose record says they paired again (§6.3) - not one back from a rename that crossed its removal, nor one whose
        /// record does not open yet (being written: looked at again next time).</summary>
        private static async Task<List<string>> PairedNowAsync(Inbox inbox, List<string> fresh, CancellationToken ct)
        {
            var removed = RemovedPhones(inbox);
            if (!fresh.Any(removed.ContainsKey)) return fresh;
            var kid = Ids.FromText(inbox.KeyId);
            var records = (await inbox.Own.Store.Devices(id => id.AsSpan().SequenceEqual(kid) ? inbox.Key : null, ct, ownRecords))
                .ToDictionary(d => d.Device);
            return fresh.Where(id => !removed.TryGetValue(id, out var r)
                || records.TryGetValue(id, out var d) && StorageInbox.PairedAgain(r, d.Added)).ToList();
        }

        /// <summary>A phone that paired again: off the removed list.</summary>
        private static async Task ForgetRemovedAsync(Inbox inbox, IEnumerable<string> joined)
        {
            var ids = joined.ToList();
            if (inbox?.Own == null || !ids.Any(RemovedPhones(inbox).ContainsKey)) return;
            await UpdateStateAsync(inbox.Id, state => { if (state["removed"] is JsonObject removed) foreach (var id in ids) removed.Remove(id); }, "a removed phone paired again");
        }

        /// <summary>The devices an object on own storage waits for (§6.4): every listed device but this PC, readable or not.</summary>
        private static HashSet<string> WaitedFor(Inbox inbox, IEnumerable<RelayDevice> devices) =>
            devices.Where(d => d.Kind == "phone" && !d.Revoked && d.Device != inbox.PcDevice).Select(d => d.Device).ToHashSet();

        /// <summary>A phone removed on own storage: its record and acks deleted, nothing waits for it. The key stays: it
        /// keeps the credentials and would read a key update (protocol §6.3); the panel says how to cut it off.</summary>
        private static async Task<Inbox> RemoveOwnPhoneAsync(Inbox inbox, string device)
        {
            var addedThen = ownRecords.TryGetValue(device, out var record) && record.Added is { Length: > 0 } a ? a : null;
            // Only in our own inbox: a folder another PC or install took over has its phones - perhaps this very one.
            await inbox.Own.Store.CheckId();
            await inbox.Own.Store.RemoveDevice(device);
            try
            {
                UpdateState(inbox.Id, state =>
                {
                    if (state["phones"] is JsonArray known) state["phones"] = new JsonArray(known.Select(Str).Where(d => d != null && d != device).Select(d => (JsonNode)d).ToArray());
                    // Remembered (180 days, or until a start over): its record is removed again if it comes back (§6.3).
                    if (state["removed"] is not JsonObject removed) state["removed"] = removed = new JsonObject();
                    // With the "added" its record said: a record back with another one is the phone paired again.
                    removed[device] = new JsonObject { ["at"] = PackageWriter.Time(DateTimeOffset.UtcNow), ["added"] = addedThen };
                    foreach (var old in removed.Where(p => !DateTimeOffset.TryParse(Str(p.Value) ?? Str(p.Value?["at"]), out var at) || DateTimeOffset.UtcNow - at >= StorageInbox.RemovedKept).Select(p => p.Key).ToList())
                        removed.Remove(old);
                });
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", "known phones: " + ex.Message); }
            Log.Debug($"phone reading: phone {device} removed from the own-storage inbox");
            return inbox;
        }

        private static JsonObject OwnPayload(Inbox inbox) =>
            OwnStorageQr.Payload(inbox.Own.Connection, inbox.Own.Phone, PcName, inbox.Id, inbox.KeyId, inbox.Key);

#if AUTOMATION_TEST_HOST
        private static string lastQrText;
#endif

        /// <summary>The QR code's text for own storage, locked by the passphrase (Argon2id: a second or so, off the UI thread).</summary>
        /// <param name="compact">The smaller form (TLP2:L:, protocol §7.2), when the payload can be written so (no value
        /// over 255 bytes); else, and by default, the JSON form every phone reads.</param>
        private static async Task<string> OwnQrTextAsync(Inbox inbox, string passphrase, bool compact = false)
        {
            var payload = OwnPayload(inbox);
            var text = await Task.Run(() =>
            {
                if (compact && OwnCompactQr.Encode(payload, passphrase) is { } smaller) return smaller;
                if (compact) Log.Debug("phone reading: the smaller QR code cannot hold this storage's settings: the JSON form");
                return PairingQr.EncodeLocked(payload, passphrase);
            });
#if AUTOMATION_TEST_HOST
            lastQrText = text;
#endif
            return text;
        }

        /// <summary>The 8-letter code over the inbox's folder (protocol §8.3): shown once its slot is made, run until a phone registered.</summary>
        private static async Task PairOwnByCodeAsync(Inbox inbox, Action<string> show, CancellationToken ct)
        {
            var store = inbox.Own.Store;
            var code = await StoragePairing.NewCodeAsync(store, ct) ?? throw new RelayException(System.Net.HttpStatusCode.Conflict, "busy", null);
            activeSlots[code[..3]] = 0;
            try
            {
                show(code);
                var phone = await StoragePairing.RunPcAsync(store, code, OwnStorageQr.Bundle(OwnPayload(inbox)), ct);
                Log.Debug($"phone reading: phone {phone} added by pairing code on own storage");
            }
            finally { activeSlots.TryRemove(code[..3], out _); }
        }

        /// <summary>
        /// A sealed object to the inbox's folder (content, then its marker), then: none of the phones left - deleted again,
        /// false; the document's previous object deleted (a newer version replaces it, protocol §6.4); the clean-up the
        /// relay's server would do run in the background (§6.5).
        /// </summary>
        /// <param name="to">The phones chosen (the marker's "to", protocol §4.6; only when every phone reads it, ChoiceNow);
        /// null: every phone.</param>
        private static async Task<bool> UploadOwnAsync(AppViewModel app, Inbox inbox, string objectId, byte[] blob, string previousObject,
            IReadOnlyList<string> previousTo = null, IReadOnlyList<string> to = null)
        {
            var store = inbox.Own.Store;
#if AUTOMATION_TEST_HOST
            await TestFaultAsync(inbox, default);
#endif
            await store.CheckId();
            if (to is { Count: > 0 })
            {
                // "to" only while every phone listed NOW reads it (§4.6): one that joined since, or whose record does not
                // open, would take the document anyway (V2-a, V2-b) - so no choice then, said as the dialog says it.
                await NotePhones(app, inbox, await DevicesOf(inbox));
                var now = ChoiceNow();
                if (!now.Possible) throw new ChoiceUnavailableException(now.Why);
                // A phone that does not read "to" (one that joined since, or was not updated) takes it anyway: listed too.
                to = now.WithAlways(to);
            }
            try { await store.Upload(objectId, blob, DateTimeOffset.UtcNow, to); }
            catch (Exception)
            {
                // A send that failed leaves nothing behind where it can: a marker cut off half way is one no phone can read
                // (until it expires, 30 days later).
                try { await store.DeleteObject(objectId, []); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "the failed send's object: " + ex.Message); }
                throw;
            }
            var devices = await DevicesOf(inbox);
            await NotePhones(app, inbox, devices);
            var phones = WaitedFor(inbox, devices);
            if (phones.Count == 0)
            {
                try { await store.DeleteObject(objectId, []); } catch (Exception ex) { Log.WriteLocal("PhoneReading", "delete unread: " + ex.Message); }
                // No phone left: the clean-up still runs (what expired, what was left half written, old slots).
                CleanUpOwnLater(inbox, "no phone");
                return false;
            }
            // The previous version goes only when this one is for everyone it was for (§4.6: sent to A, then to B, A's stays).
            if (previousObject != null && previousObject != objectId && Recipients.Replaces(previousTo, to))
            {
                try { await store.DeleteObject(previousObject); }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "the previous version: " + ex.Message); }
            }
            CleanUpOwnLater(inbox, "after a send");
            return true;
        }

        // ------------------------------------------------------------------------------------------- the clean-up

        // A clean-up running now, and the loop that repeats it while objects wait (one each per process): every 30 minutes,
        // longer while nothing changes (CleanupBackoff: up to 6 h); a send or the dialog brings it back to 30 minutes and
        // wakes the loop (cleanupWake).
        private static int cleaning, cleanupLoop;
        private static readonly TimeSpan CleanupAfterStart = TimeSpan.FromMinutes(1);
        private const string CleanupLoopWhy = "while objects wait";
        private static TimeSpan cleanupWait = CleanupBackoff.First;
        private static string cleanupSeen;
        private static TaskCompletionSource cleanupWake = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// Own storage's clean-up (protocol §6.5), on the thread pool: after a send, when the Phone reading dialog opens,
        /// a minute after the app starts, and every 30 minutes while objects still wait - with no phone left too (two
        /// phones acknowledged and nothing more sent: the files stayed for good, Jianguoyun 2026-12-05). The folder's
        /// tlm-inbox.json is checked first: one that holds another inbox now is left alone. Never two at once.
        /// </summary>
        private static void CleanUpOwnLater(Inbox inbox, string why) => _ = Task.Run(() => CleanUpOwnAsync(inbox, why));

        private static async Task<bool> CleanUpOwnAsync(Inbox inbox, string why)
        {
            if (inbox?.Own == null || Interlocked.CompareExchange(ref cleaning, 1, 0) != 0) return false;
            try
            {
                var store = inbox.Own.Store;
                var unreadable = new List<string>();
                var kid = Ids.FromText(inbox.KeyId);
                var devices = await store.Devices(id => id.AsSpan().SequenceEqual(kid) ? inbox.Key : null, default, ownRecords, unreadable);
                var again = await RemoveReturnedAsync(inbox, devices.Select(d => d.Device).Concat(unreadable));
                devices = devices.Where(d => !again.Contains(d.Device)).ToList();
                unreadable.RemoveAll(again.Contains);
                var phones = devices.Where(d => d.Kind == "phone").Select(d => d.Device).Concat(unreadable).Where(d => d != inbox.PcDevice).ToHashSet();
                var r = await store.Cleanup(phones, DateTimeOffset.UtcNow, activeSlots.Keys.ToList());
                if (r.NotOurs) { Log.Debug($"phone reading: own storage clean-up ({why}): the folder holds another inbox now, left alone"); return false; }
                // The loop's own round that saw what the one before saw waits longer next time; anything else - a send,
                // the dialog, something removed or new - brings it back to 30 minutes, and wakes a loop that waits longer.
                var changed = why != CleanupLoopWhy || CleanupBackoff.Changed(r, cleanupSeen);
                var before = cleanupWait;
                cleanupWait = CleanupBackoff.Next(cleanupWait, changed);
                cleanupSeen = r.Seen;
                Log.Debug($"phone reading: own storage cleaned up ({why}: {r.Objects} read or expired, {r.Partial} half written, {r.Acks} acks, {r.Slots} slots; {r.Left} waiting{(r.Left > 0 ? $", next in {cleanupWait.TotalMinutes:0} min" : "")})");
                if (cleanupWait < before) Interlocked.Exchange(ref cleanupWake, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
                if (r.Left > 0) StartCleanupLoop(TimeSpan.Zero);
                return r.Left > 0;
            }
            catch (Exception ex) { Log.WriteLocal("PhoneReading", $"cleaning up own storage ({why}): " + ex.Message); return true; }
            finally { Volatile.Write(ref cleaning, 0); }
        }

        /// <summary>The clean-up a minute after the app starts (Injection), then every 30 minutes while objects wait on own
        /// storage; it ends when none waits (a send, the dialog start it again).</summary>
        internal static void StartCleanupLoop() => StartCleanupLoop(CleanupAfterStart);

        private static void StartCleanupLoop(TimeSpan first)
        {
            if (Interlocked.CompareExchange(ref cleanupLoop, 1, 0) != 0) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    if (first != TimeSpan.Zero) await Task.Delay(first);
                    else await CleanupPauseAsync();
                    while (true)
                    {
                        if (!OwnStorageState()) return;
                        Inbox inbox;
                        try { inbox = await EnsureInboxAsync(); }
                        catch (Exception ex) { Log.WriteLocal("PhoneReading", "the clean-up's inbox: " + ex.Message); return; }
                        Volatile.Write(ref cleanupLoop, 1);
                        var more = await CleanUpOwnAsync(inbox, CleanupLoopWhy);
                        if (!more) return;
                        await CleanupPauseAsync();
                    }
                }
                finally { Volatile.Write(ref cleanupLoop, 0); }
            });
        }

        /// <summary>The loop's wait (cleanupWait), started again from its beginning when a round shortens it.</summary>
        private static async Task CleanupPauseAsync()
        {
            while (true)
            {
                var wake = Volatile.Read(ref cleanupWake).Task;
                if (await Task.WhenAny(Task.Delay(cleanupWait), wake) != wake) return;
            }
        }

        private static string ExplainStorage(StorageException e) => CloudStorageEditor.Explain(e);

        /// <summary>A folder of this PC's and install's own under "&lt;brand&gt; Inbox/" (StorageInbox.DefaultFolder): two PCs or
        /// installs on one account each get theirs, rather than the second taking the first's inbox over.</summary>
        private static string DefaultInboxFolder() => StorageInbox.DefaultFolder(Typedown.Automation.Brand.Name, Environment.MachineName,
            Typedown.Core.Config.IsAutomationTestHost ? "test" : Typedown.Core.Config.IsPackaged ? null : "exe");

        // ------------------------------------------------------------------------------------------ the storage dialog

#if AUTOMATION_TEST_HOST
        private static PasswordBox openPhoneSecretBox, openPassphraseBox;
        private static AppContentDialog openDialog;
        // What the storage dialog said last, as a kind (connected, Unauthorized, ...): the cases read it in any language.
        private static string lastStorageResult;

        private static void SetStorageSecret(string value)
        {
            var (which, text) = value.IndexOf(':') is var i and > 0 ? (value[..i], value[(i + 1)..]) : ("secret", value);
            // "qr": the Phone reading dialog's QR code passphrase.
            var box = which == "phone" ? openPhoneSecretBox : which == "qr" ? openPassphraseBox : CloudStorageEditor.OpenSecretBox;
            if (box != null) box.Password = text;
        }

        private static string InboxForTests()
        {
            // As the windows see it (no lock: never waited for where a test asks from).
            var state = ReadStateQuietly();
            if (state == null) return "";
            var t = Str(state["t"]) ?? "relay";
            return new JsonObject { ["inbox"] = Str(state["inbox"]), ["t"] = t, ["where"] = t == "relay" ? Str(state["url"]) : OwnStorageDescriptionUnlocked(state) }.ToJsonString();
        }

        /// <summary>Own storage set from JSON as the dialog's Save and use does (the folder taken over).</summary>
        private static async Task TestStorage(string json)
        {
            testPhone = null;
            try
            {
                var o = JsonNode.Parse(json) as JsonObject ?? throw new InvalidDataException("not a JSON object");
                var connection = StorageConnection.FromJson(o, Str(o["secret"]) ?? "");
                // The connection as Settings > Cloud storage saves it (no folder, no bucket), the inbox a location under it.
                var id = StorageConnectionStore.Save(null, Str(o["name"]) ?? "", connection with { Folder = "", Bucket = "" });
                (string, string)? phone = Str(o["phoneUser"]) is { Length: > 0 } u ? (u, Str(o["phoneSecret"]) ?? "") : null;
                await inboxLock.WaitAsync();
                try { await Task.Run(() => OpenOwnInboxAsync(new StorageLocation(id, connection.Bucket, connection.Folder), StorageConnectionStore.Get(id).Connection, phone)); }
                finally { inboxLock.Release(); }
                testPhone = "reset";
            }
            catch (Exception ex) { testPhone = "error: " + ex.Message; }
        }
#endif

        /// <summary>
        /// Where documents go (Phone reading's Change…, the first use's "Use my own storage…"): Typeleaf's relay, or a
        /// location under one of the connections saved in Settings > Cloud storage - its folder (S3: its bucket and the
        /// prefix in it), and the phones' own credentials (recommended). "Save and use" tries the location as it will be
        /// used (written, read, listed, deleted) and asks - by a second click - before taking over a folder that holds
        /// another inbox or leaving phones behind. None saved yet: "Add cloud storage…" opens Settings > Cloud storage,
        /// whose "Back to Phone reading" comes back here. True when something else was chosen.
        /// </summary>
        private static async Task<bool> WhereDialogAsync(AppViewModel app)
        {
            var state = ReadStateQuietly();
            var isOwn = Str(state?["t"]) is "webdav" or "s3";
            JsonObject currentOwn = null;
            StorageLocation currentLocation = null;
            if (isOwn)
            {
                try
                {
                    currentOwn = Str(state["inbox"]) is { } iid ? (await Task.Run(() => ReadSecrets(iid)))?.Own : null;
                    if (Str(state["connection"]) is { } cid && StorageConnectionStore.All().FirstOrDefault(e => e.Id == cid) is { } e)
                        currentLocation = LocationOf(state, currentOwn, e);
                }
                catch (Exception ex) { Log.WriteLocal("PhoneReading", "reading the storage settings: " + ex.Message); }
            }
            var entries = StorageConnectionStore.All();

            var panel = new StackPanel { Spacing = 8 };
            var relay = new RadioButton { Content = F("whereRelayOption"), GroupName = "phone-where", IsChecked = !isOwn };
            AutomationProperties.SetAutomationId(relay, "PhoneWhereRelay");
            panel.Children.Add(relay);
            var options = new List<(RadioButton Button, StorageConnectionStore.Entry Entry)>();
            panel.Children.Add(new TextBlock { Text = F("whereCloud"), FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
            foreach (var entry in entries.OrderBy(e => e.Shown, StringComparer.CurrentCultureIgnoreCase))
            {
                var option = new RadioButton
                {
                    Content = entry.Shown + "  ·  " + (entry.Connection.Kind == StorageKind.WebDav ? "WebDAV" : "S3"),
                    GroupName = "phone-where", IsChecked = currentLocation?.ConnectionId == entry.Id,
                };
                AutomationProperties.SetAutomationId(option, "PhoneWhereCloud-" + entry.Id);
                options.Add((option, entry));
                panel.Children.Add(option);
            }
            if (entries.Count == 0)
            {
                var none = new TextBlock { Text = F("whereNoCloud"), TextWrapping = TextWrapping.Wrap, Opacity = 0.75 };
                AutomationProperties.SetAutomationId(none, "PhoneWhereNoCloud");
                panel.Children.Add(none);
            }
            var addCloud = new HyperlinkButton { Content = F("cloudAdd"), Padding = new Thickness(0) };
            AutomationProperties.SetAutomationId(addCloud, "PhoneWhereAddCloud");
            panel.Children.Add(addCloud);

            // The location under the connection chosen.
            var locationPanel = new StackPanel { Spacing = 8, Margin = new Thickness(0, 8, 0, 0) };
            locationPanel.Children.Add(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = F("storageIntro"), Opacity = 0.75 });
            TextBox Field(string header, string id, string text)
            {
                var box = new TextBox { Header = header, Text = text ?? "" };
                AutomationProperties.SetAutomationId(box, id);
                AutomationProperties.SetName(box, header);
                return box;
            }
            var bucket = Field(F("storageBucket"), "PhoneStorageBucket", currentLocation?.Bucket);
            var folder = Field(F("whereFolder"), "PhoneStorageFolder", currentLocation?.Folder ?? DefaultInboxFolder());
            var phoneOwn = PhoneCredentials(currentOwn);
            var phoneCreds = new CheckBox { Content = F("storagePhoneCreds"), IsChecked = phoneOwn != null };
            AutomationProperties.SetAutomationId(phoneCreds, "PhoneStoragePhoneCreds");
            var phoneUser = Field(F("storagePhoneUser"), "PhoneStoragePhoneUser", phoneOwn?.Item1);
            var phoneSecret = new PasswordBox { Header = F("storagePhoneSecret"), Password = phoneOwn?.Item2 ?? "" };
            AutomationProperties.SetAutomationId(phoneSecret, "PhoneStoragePhoneSecret");
            AutomationProperties.SetName(phoneSecret, F("storagePhoneSecret"));
            // Jianguoyun: a folder at the top of /dav/ becomes a new sync folder (the user, 2026-12-04).
            var jianguoyun = new TextBlock { Text = F("storageJianguoyunFolder"), TextWrapping = TextWrapping.Wrap, Opacity = 0.8, FontSize = 12, Visibility = Visibility.Collapsed };
            AutomationProperties.SetAutomationId(jianguoyun, "PhoneStorageJianguoyunHint");
            foreach (var e in new UIElement[] { bucket, folder, jianguoyun, phoneCreds, phoneUser, phoneSecret }) locationPanel.Children.Add(e);
            panel.Children.Add(locationPanel);
            var result = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            AutomationProperties.SetAutomationId(result, "PhoneStorageResult");
            panel.Children.Add(result);

            StorageConnectionStore.Entry Chosen() => options.FirstOrDefault(o => o.Button.IsChecked == true).Entry;
            void Follow()
            {
                var chosen = Chosen();
                locationPanel.Visibility = chosen != null ? Visibility.Visible : Visibility.Collapsed;
                bucket.Visibility = chosen?.Connection.Kind == StorageKind.S3 ? Visibility.Visible : Visibility.Collapsed;
                phoneUser.Visibility = phoneSecret.Visibility = phoneCreds.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
                jianguoyun.Visibility = chosen != null && CloudStorageEditor.NeedsJianguoyunHint(chosen.Connection, folder.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
            folder.TextChanged += (_, _) => Follow();
            relay.Checked += (_, _) => Follow();
            foreach (var (button, _) in options) button.Checked += (_, _) => Follow();
            phoneCreds.Checked += (_, _) => Follow();
            phoneCreds.Unchecked += (_, _) => Follow();
            Follow();

            var scroll = new ScrollViewer { Content = panel, Padding = new Thickness(0, 0, 14, 0) };
            void FitScroll() { if (scroll.XamlRoot is { } root) scroll.MaxHeight = Math.Max(220, root.Size.Height - 180); }
            void OnRootChanged(XamlRoot sender, XamlRootChangedEventArgs e) => FitScroll();
            scroll.Loaded += (_, _) => { FitScroll(); if (scroll.XamlRoot is { } r) r.Changed += OnRootChanged; };
            scroll.Unloaded += (_, _) => { if (scroll.XamlRoot is { } r) r.Changed -= OnRootChanged; };

            void Say(string text, bool ok, string kind = null)
            {
#if AUTOMATION_TEST_HOST
                lastStorageResult = kind ?? (ok ? "ok" : "error");
#endif
                result.Text = text;
                if (ok) result.ClearValue(TextBlock.ForegroundProperty);
                else if (Application.Current.Resources.TryGetValue("SystemFillColorCriticalBrush", out var brush) && brush is Microsoft.UI.Xaml.Media.Brush b) result.Foreground = b;
                result.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = false });
            }

            var dialog = AppContentDialog.Create(F("whereTitle"), scroll, F("cancel"), F("storageSave"));
            dialog.DefaultButton = ContentDialogButton.Primary;
            dialog.Loaded += (_, _) => { if (dialog.PrimaryButton is { } save) AutomationProperties.SetAutomationId(save, "PhoneStorageSave"); };
            var goToSettings = false;
            addCloud.Click += (_, _) => { goToSettings = true; dialog.Hide(); };
            var saved = false;
            var useRelay = false;
            string confirmed = null;
            dialog.PrimaryButtonClick += async (_, e) =>
            {
                // Kept open while it works (the click's own answer is synchronous): closed by Hide once saved.
                e.Cancel = true;
                if (relay.IsChecked == true)
                {
                    useRelay = isOwn;
                    dialog.Hide();
                    return;
                }
                var chosen = Chosen();
                if (chosen == null) { Say(F("whereNoCloud"), false, "missing"); return; }
                dialog.IsPrimaryButtonEnabled = false;
                try
                {
                    Log.Debug("phone reading: where: save and use clicked");
                    var entry = await StorageConnectionStore.GetAsync(chosen.Id) ?? throw new InvalidOperationException("the connection is gone");
                    // Its password left in the credential locker by an earlier version, which did not give it back.
                    if (!entry.SecretKept) { Say(F("phoneStorageNeedsSecret"), false, "NeedsSecret"); return; }
                    var location = new StorageLocation(entry.Id, entry.Connection.Kind == StorageKind.S3 ? bucket.Text.Trim() : "", folder.Text);
                    if (entry.Connection.Kind == StorageKind.S3 && location.Bucket.Length == 0) { Say(F("storageMissing"), false, "missing"); return; }
                    (string, string)? phone = phoneCreds.IsChecked == true && phoneUser.Text.Trim().Length > 0 ? (phoneUser.Text.Trim(), phoneSecret.Password) : null;
                    var connection = location.On(entry.Connection);
                    Say(F("storageTesting"), true, "testing");
                    StorageClient client;
                    try
                    {
                        client = StorageClient.Create(storageHttp, connection);
                        var r = await client.Test();
                        Say(string.Format(F("storageOk"), (int)r.Elapsed.TotalMilliseconds), true, "connected");
                    }
                    catch (Exception ex) when (ex is StorageException or InvalidOperationException or UriFormatException)
                    {
                        Log.WriteLocal("PhoneReading", "storage test: " + ex.Message);
                        Say(ex is StorageException se ? ExplainStorage(se) : F("storageBadAddress"), false, ex is StorageException k ? k.Kind.ToString() : "BadAddress");
                        return;
                    }
                    var found = await StorageInbox.ReadId(client);
                    var sameFolder = currentLocation != null && currentLocation.ConnectionId == location.ConnectionId
                        && (currentLocation.Bucket ?? "") == location.Bucket && StorageConnection.NormalizeFolder(currentLocation.Folder) == StorageConnection.NormalizeFolder(location.Folder);
                    var ownInbox = Str(state?["inbox"]);
                    if (sameFolder && found != null && found == ownInbox)
                    {
                        // The same inbox: the phones' credentials kept as given, nothing else changes.
                        // The secrets off the window's thread.
                        await Task.Run(() =>
                        {
                            var s = ReadSecrets(ownInbox);
                            var own = (JsonObject)s.Own.DeepClone();
                            own.Remove("phoneUser"); own.Remove("phoneSecret");
                            if (phone is { } p) { own["phoneUser"] = p.Item1; own["phoneSecret"] = p.Item2; }
                            WriteSecrets(ownInbox, s with { Own = own });
                        });
                        saved = true;
                        dialog.Hide();
                        return;
                    }
                    var phones = (state?["phones"] as JsonArray)?.Count ?? 0;
                    var warning = found != null && found != ownInbox ? F("storageReplace") : phones > 0 ? F("storageSwitch") : null;
                    var key = location.ToJson().ToJsonString();
                    if (warning != null && confirmed != key)
                    {
                        confirmed = key;
                        Say(warning, false, "confirm");
                        return;
                    }
                    Say(F("cloudSaving"), true, "saving");
                    await inboxLock.WaitAsync();
                    try { await Task.Run(() => OpenOwnInboxAsync(location, entry.Connection, phone)); }
                    finally { inboxLock.Release(); }
                    saved = true;
                    Log.Debug("phone reading: where: saved, dialog closed");
                    dialog.Hide();
                }
                catch (Exception ex)
                {
                    Log.WriteLocal("PhoneReading", "saving own storage: " + ex);
                    Say(Explain(ex), false);
                }
                finally { dialog.IsPrimaryButtonEnabled = true; }
            };
#if AUTOMATION_TEST_HOST
            openDialog = dialog;
            openPhoneSecretBox = phoneSecret;
#endif
            try { await dialog.ShowAsync(app.XamlRoot); }
            finally
            {
#if AUTOMATION_TEST_HOST
                openPhoneSecretBox = null;
#endif
            }
            if (goToSettings)
            {
                // Settings > Cloud storage, with a way back here (and on to Phone reading).
                CloudStoragePage.ReturnTo = (F("cloudBack"), () => { app.NavigateCommand.Execute("Main"); RunAllowed(app, () => PairingDialogAsync(app, chooseWhere: true)); });
                WhereLeftForSettings = true;
                app.NavigateCommand.Execute("Settings/CloudStorage");
                Log.Debug("phone reading: to Settings > Cloud storage to add one");
                return false;
            }
            if (useRelay)
            {
                if (!await RelayConsentAsync(app, true)) return false;
                await inboxLock.WaitAsync();
                try { await Task.Run(OpenInboxAsync); }
                finally { inboxLock.Release(); }
                Log.Debug("phone reading: back to the relay");
                return true;
            }
            Log.Debug("phone reading: own storage " + (saved ? "saved" : "not changed"));
            return saved;
        }
    }
}
#endif
